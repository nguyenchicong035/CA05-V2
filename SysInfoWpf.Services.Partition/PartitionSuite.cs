using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public static class PartitionSuite
{
	public sealed class StepResult
	{
		public string Name = "";

		public bool Ok;

		public double Seconds;

		public string Detail = "";
	}

	public sealed class Report
	{
		public List<StepResult> Steps = new List<StepResult>();

		public string Text = "";

		public bool Passed
		{
			get
			{
				if (Steps.Count > 0)
				{
					return Steps.All((StepResult s) => s.Ok);
				}
				return false;
			}
		}
	}

	private sealed class Ctx
	{
		public string PathA = "";

		public string PathB = "";

		public int A = -1;

		public int B = -1;

		public List<DiskLayout> Lay = new List<DiskLayout>();

		public Action<string> L;

		public DiskLayout DA => Lay.First((DiskLayout x) => x.Number == A);

		public DiskLayout DB => Lay.First((DiskLayout x) => x.Number == B);
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct ShFileOp
	{
		public nint hwnd;

		public uint wFunc;

		public string pFrom;

		public string pTo;

		public ushort fFlags;

		public int fAnyOperationsAborted;

		public nint hNameMappings;

		public string lpszProgressTitle;
	}

	public const string Arg = "--partition-suite";

	private const long M = 1048576L;

	private const long G = 1073741824L;

	public static Report Run(Action<string> echo = null, CancellationToken ct = default(CancellationToken))
	{
		Report rep = new Report();
		StringBuilder log = new StringBuilder();
		if (!ElevationService.IsElevated)
		{
			L("CẦN QUYỀN ADMINISTRATOR: bộ tự kiểm tra chia ổ phải tạo / gắn 2 ổ ảo VHDX. Chuột phải CA05 → Run as administrator rồi chạy lại.");
			rep.Text = log.ToString();
			return rep;
		}
		Ctx c = new Ctx
		{
			L = L
		};
		string text = Guid.NewGuid().ToString("N").Substring(0, 6);
		c.PathA = Path.Combine(Path.GetTempPath(), "qa98_suiteA_" + text + ".vhdx");
		c.PathB = Path.Combine(Path.GetTempPath(), "qa98_suiteB_" + text + ".vhdx");
		Dictionary<string, string> hashes = new Dictionary<string, string>();
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			bool flag = Step("Chuẩn bị 2 ổ ảo (GPT 48 GB + MBR 4 GB)", () =>
			{
				c.A = TestVhdService.CreateRaw(c.PathA, 49152);
				c.B = TestVhdService.CreateRaw(c.PathB, 4096);
				L("   ổ ảo A = ổ " + c.A + " · ổ ảo B = ổ " + c.B);
				(int, string, string) tuple = DiskPartitionManagerService.RunPs("Initialize-Disk -Number " + c.A + " -PartitionStyle GPT; Initialize-Disk -Number " + c.B + " -PartitionStyle MBR", 300000);
				if (tuple.Item1 != 0)
				{
					throw new InvalidOperationException("Khởi tạo ổ ảo lỗi: " + tuple.Item3);
				}
				Reload(c);
				if (c.DA.Style != "GPT" || c.DB.Style != "MBR")
				{
					throw new InvalidOperationException("Kiểu bảng ổ ảo không đúng (" + c.DA.Style + " / " + c.DB.Style + ").");
				}
			});
			if (flag)
			{
				flag = Step("Tạo phân vùng NTFS 8 GB (đường IOCTL + FormatEx)", () =>
				{
					PartInfo partInfo = c.DA.Parts.First((PartInfo p) => p.Kind == PartKind.Unallocated);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.A,
							CreateOffset = partInfo.Offset,
							CreateSize = 8589934592L,
							NewLetter = Free(c, 0),
							Label = "SUITE1",
							FileSystem = "NTFS",
							Description = "Tạo SUITE1 8 GB"
						}
					});
					PartInfo partInfo2 = P();
					Require(partInfo2.Size == 8589934592L, "SUITE1 sai kích thước " + PartFmt.Size(partInfo2.Size));
					Require(Fs(partInfo2.Letter) == "NTFS", "SUITE1 không phải NTFS (" + Fs(partInfo2.Letter) + ")");
				});
			}
			if (flag)
			{
				flag = Step("Ghi dữ liệu thử + đặt 1 tệp ở CUỐI ổ (buộc phải dời khi thu nhỏ)", () =>
				{
					PartInfo partInfo = P();
					Write(partInfo.Letter, "data", 150, 20000, 1500000, hashes, 1);
					byte[] array = new byte[67108864];
					new Random(9).NextBytes(array);
					File.WriteAllBytes(partInfo.Letter + ":\\data\\tail.bin", array);
					hashes["data\\tail.bin"] = Convert.ToHexString(SHA256.HashData(array));
					Require(NativeDisk.PlaceFileAt(partInfo.Letter, "data\\tail.bin", 0.9), "không đặt được tệp ở cuối ổ (FSCTL_MOVE_FILE)");
					L("   " + hashes.Count + " tệp, tail.bin nằm ở ~90 % dung lượng");
				});
			}
			if (flag)
			{
				flag = Step("Chia SUITE1 3 lần → tối ưu thành 1 lần thu nhỏ + 3 lần tạo (có dời dữ liệu)", () =>
				{
					List<PartitionOperation> list = new List<PartitionOperation>();
					DiskLayout[] real = new DiskLayout[1] { c.DA };
					char[] array = new char[3]
					{
						Free(c, 0),
						Free(c, 1),
						Free(c, 2)
					};
					long[] array2 = new long[3] { 6442450944L, 4831838208L, 3758096384L };
					for (int i = 0; i < 3; i++)
					{
						PartInfo partInfo = OperationPlanner.Simulate(real, list)[0].Parts.First((PartInfo x) => x.PartitionNumber == P().PartitionNumber);
						long num = PartFmt.AlignUp(partInfo.Offset + array2[i]);
						list.Add(new PartitionOperation
						{
							Kind = OpKind.Split,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldSize = partInfo.Size,
							NewSize = array2[i],
							OldLetter = partInfo.Letter,
							CreateOffset = num,
							CreateSize = PartFmt.AlignDown(partInfo.Offset + partInfo.Size - num),
							NewLetter = array[i],
							Label = "N" + (i + 1),
							FileSystem = "NTFS",
							Consolidate = true,
							AllowDeleteShadows = false,
							Description = "Chia lần " + (i + 1)
						});
					}
					List<string> list2 = new List<string>();
					Stamp(c, list);
					List<PartitionOperation> list3 = OperationPlanner.OptimizeSmart(c.Lay, list, list2);
					L("   tối ưu: " + list.Count + " → " + list3.Count + " thao tác · " + string.Join(" ; ", list2));
					Require(Enumerable.Count(list3, (PartitionOperation o) => o.Kind == OpKind.Resize || o.Kind == OpKind.Split) == 1, "tối ưu hàng đợi không gộp được 3 lần thu nhỏ");
					Exec(c, list);
					Require(Math.Abs(P().Size - 3758096384u) <= 1048576, "SUITE1 sau chia = " + PartFmt.Size(P().Size));
					int i2;
					for (i2 = 1; i2 <= 3; i2++)
					{
						Require(c.DA.Parts.Any((PartInfo x) => x.Label == "N" + i2 && Fs(x.Letter) == "NTFS"), "thiếu phân vùng N" + i2);
					}
					Verify(P().Letter, hashes);
				});
			}
			if (flag)
			{
				flag = Step("Tạo + định dạng FAT32 34 GB (lớn hơn giới hạn 32 GB của Windows)", () =>
				{
					PartInfo partInfo = (from p in c.DA.Parts
						where p.Kind == PartKind.Unallocated
						orderby p.Size descending
						select p).First();
					Require(partInfo.Size >= 36507222016L, "không đủ vùng trống cho FAT32 34 GB");
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.A,
							CreateOffset = partInfo.Offset,
							CreateSize = 36507222016L,
							NewLetter = Free(c, 0),
							Label = "Dữ liệu FAT",
							FileSystem = "FAT32",
							Description = "Tạo FAT32 34 GB"
						}
					});
					PartInfo partInfo2 = c.DA.Parts.First((PartInfo p) => p.Size == 36507222016L);
					Require(Fs(partInfo2.Letter) == "FAT32", "phân vùng 34 GB không phải FAT32 (" + Fs(partInfo2.Letter) + ")");
					Dictionary<string, string> hashes2 = new Dictionary<string, string>();
					Write(partInfo2.Letter, "fat", 20, 10000, 3000000, hashes2, 2);
					Verify(partInfo2.Letter, hashes2);
				});
			}
			if (flag)
			{
				flag = Step("Đặt tên + đổi ký tự ổ", () =>
				{
					PartInfo partInfo = N(1);
					char c2 = Free(c, 0);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Label,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo.Letter,
							Label = "NHAN1",
							Description = "Đặt tên N1"
						},
						new PartitionOperation
						{
							Kind = OpKind.ChangeLetter,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo.Letter,
							NewLetter = c2,
							Description = "Đổi ký tự N1"
						}
					});
					PartInfo partInfo2 = N(1);
					Require(partInfo2.Letter == c2 && partInfo2.Label == "NHAN1", "N1 = " + partInfo2.LetterText + " " + partInfo2.Label);
				});
			}
			if (flag)
			{
				flag = Step("Ẩn rồi hiện phân vùng (GPT)", () =>
				{
					PartInfo n2 = N(2);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.SetHidden,
							DiskNumber = c.A,
							PartitionNumber = n2.PartitionNumber,
							OldLetter = n2.Letter,
							Value = "1",
							AuxLetter = 'G',
							Description = "Ẩn N2"
						}
					});
					PartInfo partInfo = c.DA.Parts.First((PartInfo x) => x.PartitionNumber == n2.PartitionNumber);
					Require(partInfo.IsHidden && partInfo.Letter == '\0', "N2 chưa ẩn (ẩn=" + partInfo.IsHidden + ", ký tự=" + partInfo.LetterText + ")");
					char newLetter = Free(c, 0);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.SetHidden,
							DiskNumber = c.A,
							PartitionNumber = n2.PartitionNumber,
							NewLetter = newLetter,
							Value = "0",
							AuxLetter = 'G',
							Description = "Hiện N2"
						}
					});
					PartInfo partInfo2 = c.DA.Parts.First((PartInfo x) => x.PartitionNumber == n2.PartitionNumber);
					Require(!partInfo2.IsHidden && partInfo2.Letter != '\0', "N2 chưa hiện lại");
				});
			}
			if (flag)
			{
				flag = Step("Xóa N2 rồi DỜI N1 (có dữ liệu) sang trái vào chỗ trống", () =>
				{
					PartInfo partInfo = N(1);
					PartInfo partInfo2 = N(2);
					Require(partInfo2.Offset < partInfo.Offset, "bố cục không như mong đợi (N2 phải nằm trước N1)");
					Dictionary<string, string> hashes2 = new Dictionary<string, string>();
					Write(partInfo.Letter, "move", 60, 10000, 1000000, hashes2, 3);
					long offset = partInfo2.Offset;
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Delete,
							DiskNumber = c.A,
							PartitionNumber = partInfo2.PartitionNumber,
							OldLetter = partInfo2.Letter,
							Description = "Xóa N2"
						}
					});
					partInfo = N(1);
					Exec(c, OperationPlanner.CompileResizeMove(c.DA, partInfo, offset, partInfo.Size, 0L));
					partInfo = N(1);
					Require(partInfo.Offset == offset, "N1 chưa dời tới " + offset + " (đang ở " + partInfo.Offset + ")");
					Verify(partInfo.Letter, hashes2);
				});
			}
			if (flag)
			{
				flag = Step("Xóa N3 rồi MỞ RỘNG SUITE1 vào chỗ trống (IOCTL GROW + EXTEND)", () =>
				{
					PartInfo partInfo = N(3);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Delete,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo.Letter,
							Description = "Xóa N3"
						}
					});
					PartInfo p = P();
					PartInfo partInfo2 = c.DA.Parts.FirstOrDefault((PartInfo x) => x.Kind == PartKind.Unallocated && x.Offset >= p.End && x.Offset <= p.End + 1048576);
					Require(partInfo2 != null, "không có vùng trống liền sau SUITE1");
					long num = p.Size + PartFmt.AlignDown(partInfo2.Size);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Resize,
							DiskNumber = c.A,
							PartitionNumber = p.PartitionNumber,
							OldSize = p.Size,
							NewSize = num,
							OldLetter = p.Letter,
							Description = "Mở rộng SUITE1"
						}
					});
					Require(P().Size == num, "SUITE1 = " + PartFmt.Size(P().Size) + " (mong đợi " + PartFmt.Size(num) + ")");
					Require(new DriveInfo(P().Letter + ":").TotalSize > num - 67108864, "hệ thống tệp chưa lớn theo phân vùng");
					Verify(P().Letter, hashes);
				});
			}
			Dictionary<string, string> hN1 = new Dictionary<string, string>();
			Dictionary<string, string> hG1 = new Dictionary<string, string>();
			long copyOff = -1L;
			if (flag)
			{
				flag = Step("Dời PHẢI N1 1 GB (có dữ liệu)", () =>
				{
					PartInfo n1 = N(1);
					Write(n1.Letter, "right", 50, 10000, 1500000, hN1, 4);
					PartInfo partInfo = c.DA.Parts.FirstOrDefault((PartInfo x) => x.Kind == PartKind.Unallocated && x.Offset >= n1.End && x.Offset <= n1.End + 1048576);
					Require(partInfo != null && partInfo.Size >= 1073741824, "không có ≥ 1 GB trống ngay sau N1");
					long num = n1.Offset + 1073741824;
					Exec(c, OperationPlanner.CompileResizeMove(c.DA, n1, num, n1.Size, 0L));
					n1 = N(1);
					Require(n1.Offset == num, "N1 chưa dời tới " + num + " (đang ở " + n1.Offset + ")");
					Verify(n1.Letter, hN1);
				});
			}
			if (flag)
			{
				flag = Step("Sao chép phân vùng N1 → vùng trống cuối ổ (cùng ổ)", () =>
				{
					PartInfo partInfo = N(1);
					PartInfo gap = Tail();
					Require(gap.Size >= partInfo.Size + 1048576, "vùng trống cuối ổ không đủ cho bản sao");
					char newLetter = Free(c, 0);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.CopyPartition,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldSize = partInfo.Size,
							OldLetter = partInfo.Letter,
							CreateOffset = PartFmt.AlignUp(gap.Offset),
							NewLetter = newLetter,
							DestDisk = -1,
							Label = "COPY1",
							Description = "Sao chép N1"
						}
					});
					PartInfo partInfo2 = c.DA.Parts.FirstOrDefault((PartInfo x) => x.Offset == PartFmt.AlignUp(gap.Offset) && x.Kind != PartKind.Unallocated);
					Require(partInfo2 != null && partInfo2.Letter != '\0', "chưa thấy bản sao có ký tự ổ");
					copyOff = partInfo2.Offset;
					Verify(partInfo2.Letter, hN1);
					Verify(N(1).Letter, hN1);
				});
			}
			if (flag)
			{
				flag = Step("Gộp 2 phân vùng liền kề (dữ liệu bên phải vào thư mục, so SHA-256 cả 2 bên)", () =>
				{
					PartInfo partInfo = Tail();
					Require(partInfo.Size >= 2149580800u, "không đủ chỗ tạo 2 phân vùng để gộp");
					long num = PartFmt.AlignUp(partInfo.Offset);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.A,
							CreateOffset = num,
							CreateSize = 1073741824L,
							NewLetter = Free(c, 0),
							Label = "G1",
							FileSystem = "NTFS",
							Description = "Tạo G1"
						},
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.A,
							CreateOffset = num + 1073741824,
							CreateSize = 1073741824L,
							NewLetter = Free(c, 1),
							Label = "G2",
							FileSystem = "NTFS",
							Description = "Tạo G2"
						}
					});
					PartInfo g1 = c.DA.Parts.First((PartInfo x) => x.Label == "G1");
					PartInfo partInfo2 = c.DA.Parts.First((PartInfo x) => x.Label == "G2");
					Dictionary<string, string> dictionary = new Dictionary<string, string>();
					Dictionary<string, string> dictionary2 = new Dictionary<string, string>();
					Write(g1.Letter, "g1", 30, 5000, 800000, dictionary, 5);
					Write(partInfo2.Letter, "g2", 30, 5000, 800000, dictionary2, 6);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Merge,
							DiskNumber = c.A,
							PartitionNumber = g1.PartitionNumber,
							OldSize = g1.Size,
							OldLetter = g1.Letter,
							NewSize = PartFmt.AlignDown(partInfo2.End - g1.Offset),
							AuxPartition = partInfo2.PartitionNumber,
							AuxOffset = partInfo2.Offset,
							AuxSize = partInfo2.Size,
							AuxLetter = partInfo2.Letter,
							Value = "GOP",
							Description = "Gộp G2 vào G1"
						}
					});
					g1 = c.DA.Parts.First((PartInfo x) => x.Offset == g1.Offset && x.Kind != PartKind.Unallocated);
					Require(!c.DA.Parts.Any((PartInfo x) => x.Label == "G2"), "G2 vẫn còn sau khi gộp");
					Require(g1.Size >= 2146435072, "G1 chưa lớn ra sau khi gộp (" + PartFmt.Size(g1.Size) + ")");
					Verify(g1.Letter, dictionary);
					Verify(g1.Letter, dictionary2.ToDictionary((KeyValuePair<string, string> k) => "GOP\\" + k.Key, (KeyValuePair<string, string> k) => k.Value));
					foreach (KeyValuePair<string, string> item in dictionary2)
					{
						hG1["GOP\\" + item.Key] = item.Value;
					}
					foreach (KeyValuePair<string, string> item2 in dictionary)
					{
						hG1[item2.Key] = item2.Value;
					}
				});
			}
			if (flag)
			{
				flag = Step("Đổi cỡ cluster GIỮ dữ liệu (G1 → 16 KB, chép tạm sang SUITE1)", () =>
				{
					PartInfo partInfo = G();
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.ChangeClusterKeep,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo.Letter,
							AuxLetter = P().Letter,
							Label = "G1",
							ClusterSize = 16384,
							Description = "Đổi cluster G1 → 16 KB"
						}
					});
					Require(ClusterBytes(G().Letter) == 16384, "cluster G1 = " + ClusterBytes(G().Letter) + " byte (mong đợi 16384)");
					Verify(G().Letter, hG1);
					Require(!Directory.EnumerateDirectories(P().Letter + ":\\", "CA05_TamGiu_*").Any(), "còn thư mục tạm trên SUITE1");
				});
			}
			if (flag)
			{
				flag = Step("NTFS → FAT32 GIỮ dữ liệu (G1), rồi FAT32 → NTFS (convert)", () =>
				{
					PartInfo partInfo = G();
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.NtfsToFat32,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo.Letter,
							AuxLetter = P().Letter,
							Label = "G1",
							Description = "G1 NTFS → FAT32"
						}
					});
					Require(Fs(G().Letter) == "FAT32", "G1 chưa là FAT32 (" + Fs(G().Letter) + ")");
					Verify(G().Letter, hG1);
					partInfo = G();
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.ConvertToNtfs,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo.Letter,
							Label = "G1",
							Description = "G1 FAT32 → NTFS"
						}
					});
					Require(Fs(G().Letter) == "NTFS", "G1 chưa về NTFS (" + Fs(G().Letter) + ")");
					Verify(G().Letter, hG1);
				});
			}
			if (flag)
			{
				flag = Step("Khôi phục theo ĐƯỜNG DẪN (NTFS): xóa hẳn + qua Thùng rác đã dọn + tệp NÉN", () =>
				{
					char s = P().Letter;
					char letter = N(1).Letter;
					Dictionary<string, string> dictionary = new Dictionary<string, string>();
					Dictionary<string, string> hashes2 = new Dictionary<string, string>();
					Dictionary<string, string> dictionary2 = new Dictionary<string, string>();
					Write(s, "KeToan\\2026\\Q3", 25, 3000, 900000, dictionary, 7);
					Write(s, "KeToan\\2026", 5, 3000, 200000, dictionary, 8);
					Write(s, "Khac", 10, 3000, 200000, hashes2, 9);
					Write(s, "KeToan\\Rac", 6, 3000, 300000, dictionary2, 10);
					StringBuilder stringBuilder2 = new StringBuilder();
					for (int i = 0; i < 40000; i++)
					{
						stringBuilder2.Append("Doanh thu thang ").Append(i % 12 + 1).Append(" - CA05\n");
					}
					byte[] bytes = Encoding.UTF8.GetBytes(stringBuilder2.ToString());
					File.WriteAllBytes(s + ":\\KeToan\\2026\\nen.txt", bytes);
					dictionary["KeToan\\2026\\nen.txt"] = Convert.ToHexString(SHA256.HashData(bytes));
					Require(DiskPartitionManagerService.Run("compact.exe", "/c /q \"" + s + ":\\KeToan\\2026\\nen.txt\"", out var _) == 0 && (File.GetAttributes(s + ":\\KeToan\\2026\\nen.txt") & FileAttributes.Compressed) != 0, "không nén được tệp thử (compact /c)");
					FlushVolume(s);
					foreach (string key in dictionary2.Keys)
					{
						Recycle(s + ":\\" + key);
					}
					Require(!File.Exists(s + ":\\" + dictionary2.Keys.First()), "chưa đưa được tệp vào Thùng rác");
					SHEmptyRecycleBin(IntPtr.Zero, s + ":\\", 7u);
					Directory.Delete(s + ":\\KeToan\\2026", recursive: true);
					FlushVolume(s);
					using (PhysicalDiskDevice dev = new PhysicalDiskDevice("\\\\.\\" + s + ":", 512, write: false))
					{
						using NtfsUndelete.Volume v = NtfsUndelete.Open(dev);
						List<DeletedFile> list = NtfsUndelete.Scan(v, null, CancellationToken.None);
						List<DeletedFile> list2 = list.Where((DeletedFile f) => RecoveryPath.Under(f, s + ":\\KeToan")).ToList();
						L("   tìm thấy " + list.Count + " tệp đã xóa · trong \\KeToan: " + list2.Count + " (nén: " + Enumerable.Count(list2, (DeletedFile f) => f.Compressed) + ", từ Thùng rác: " + Enumerable.Count(list2, (DeletedFile f) => f.Note.Length > 0) + ")");
						Require(!list2.Any((DeletedFile f) => f.OrigFolder.StartsWith("\\Khac", StringComparison.OrdinalIgnoreCase)), "lọc đường dẫn lẫn tệp ngoài thư mục");
						string path = letter + ":\\cuu_duongdan";
						int num = 0;
						foreach (DeletedFile item3 in list2)
						{
							string path2 = RecoveryPath.Relative(item3, s + ":\\KeToan");
							Directory.CreateDirectory(Path.Combine(path, path2));
							try
							{
								NtfsUndelete.Recover(v, item3, Path.Combine(path, path2, item3.Name));
							}
							catch (Exception ex2)
							{
								num++;
								L("     ✖ " + item3.Name + ": " + ex2.Message);
							}
						}
						Require(num == 0, num + " tệp cứu lỗi");
					}
					Dictionary<string, string> hashes3 = dictionary.Concat(dictionary2).ToDictionary((KeyValuePair<string, string> k) => "cuu_duongdan\\" + k.Key, (KeyValuePair<string, string> k) => k.Value);
					Verify(letter, hashes3);
					Require(Directory.Exists(letter + ":\\cuu_duongdan\\KeToan\\2026\\Q3"), "cây thư mục gốc chưa được dựng lại");
				});
			}
			if (flag)
			{
				flag = Step("Cứu TOÀN BỘ phân vùng (cả tệp chưa xóa): NTFS SUITE1 + FAT32 34 GB", () =>
				{
					char letter = N(1).Letter;
					char letter2 = P().Letter;
					FlushVolume(letter2);
					using (PhysicalDiskDevice dev = new PhysicalDiskDevice("\\\\.\\" + letter2 + ":", 512, write: false))
					{
						using NtfsUndelete.Volume v = NtfsUndelete.Open(dev);
						List<DeletedFile> list = (from f in NtfsUndelete.Scan(v, null, CancellationToken.None, 3000000, includeLive: true)
							where RecoveryPath.Under(f, "\\data")
							select f).ToList();
						Require(list.Count == hashes.Count, "cứu cả phân vùng: thấy " + list.Count + "/" + hashes.Count + " tệp \\data");
						foreach (DeletedFile item4 in list)
						{
							string text2 = Path.Combine(letter + ":\\cuu_ntfs", RecoveryPath.Relative(item4, ""));
							Directory.CreateDirectory(text2);
							NtfsUndelete.Recover(v, item4, Path.Combine(text2, item4.Name));
						}
					}
					Verify(letter, hashes.ToDictionary((KeyValuePair<string, string> k) => "cuu_ntfs\\" + k.Key, (KeyValuePair<string, string> k) => k.Value));
					char letter3 = c.DA.Parts.First((PartInfo p) => p.Size == 36507222016L).Letter;
					Dictionary<string, string> dictionary = new Dictionary<string, string>();
					Dictionary<string, string> dictionary2 = new Dictionary<string, string>();
					Write(letter3, "song", 15, 5000, 2000000, dictionary, 11);
					Random random = new Random(12);
					Directory.CreateDirectory(letter3 + ":\\Tai lieu da xoa");
					for (int num = 0; num < 15; num++)
					{
						byte[] array = new byte[random.Next(5000, 2000000)];
						random.NextBytes(array);
						string text3 = "Tai lieu da xoa\\Bao cao thang " + num + ".bin";
						File.WriteAllBytes(letter3 + ":\\" + text3, array);
						dictionary2[text3] = Convert.ToHexString(SHA256.HashData(array));
					}
					FlushVolume(letter3);
					Directory.Delete(letter3 + ":\\Tai lieu da xoa", recursive: true);
					FlushVolume(letter3);
					using (PhysicalDiskDevice dev2 = new PhysicalDiskDevice("\\\\.\\" + letter3 + ":", 512, write: false))
					{
						List<DeletedFile> list2 = FatUndelete.Scan(dev2, null, CancellationToken.None, 3000000, includeLive: true);
						List<DeletedFile> list3 = list2.Where((DeletedFile f) => RecoveryPath.Under(f, "\\song") || RecoveryPath.Under(f, "\\Tai lieu da xoa")).ToList();
						L("   FAT32: " + list2.Count + " mục · " + string.Join(", ", from f in list2
							group f by f.OrigFolder + (f.Deleted ? " (xóa)" : "") into g
							select g.Key + "=" + g.Count()));
						Require(list3.Count == dictionary.Count + dictionary2.Count, "FAT32: thấy " + list3.Count + "/" + (dictionary.Count + dictionary2.Count) + " tệp");
						Require(Enumerable.Count(list3, (DeletedFile f) => !f.Deleted) == dictionary.Count, "FAT32: số tệp chưa xóa sai");
						Require(list3.Any((DeletedFile f) => f.OrigFolder == "\\song" && f.Name == "f0.bin"), "FAT32: tên 8.3 chữ thường bị đổi thành chữ HOA");
						foreach (DeletedFile item5 in list3)
						{
							string text4 = Path.Combine(letter + ":\\cuu_fat", RecoveryPath.Relative(item5, ""));
							Directory.CreateDirectory(text4);
							NtfsUndelete.RecoverRaw(dev2, item5, Path.Combine(text4, item5.Name));
						}
					}
					Verify(letter, dictionary.Concat(dictionary2).ToDictionary((KeyValuePair<string, string> k) => "cuu_fat\\" + k.Key, (KeyValuePair<string, string> k) => k.Value));
				});
			}
			if (flag)
			{
				flag = Step("Xóa sạch phân vùng (ghi 0) - bản sao COPY1", () =>
				{
					PartInfo cp = c.DA.Parts.First((PartInfo x) => x.Offset == copyOff && x.Kind != PartKind.Unallocated);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.WipePartition,
							DiskNumber = c.A,
							PartitionNumber = cp.PartitionNumber,
							OldLetter = cp.Letter,
							Label = "COPY1",
							FileSystem = "NTFS",
							Value = WipeMethod.Zero.ToString(),
							Description = "Xóa sạch COPY1"
						}
					});
					PartInfo partInfo = c.DA.Parts.First((PartInfo x) => x.Offset == cp.Offset);
					using (PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice("\\\\.\\PhysicalDrive" + c.A, 512, write: false))
					{
						byte[] array = new byte[1048576];
						long[] array2 = new long[3]
						{
							cp.Offset + 67108864,
							cp.Offset + cp.Size / 2,
							cp.End - 2097152
						};
						for (int num = 0; num < array2.Length; num++)
						{
							long o = array2[num];
							physicalDiskDevice.Read(o, array, array.Length);
							Require(array.All((byte x) => x == 0), "còn dữ liệu cũ tại byte " + o + " sau khi xóa sạch");
						}
					}
					Require(partInfo.Kind != PartKind.Unallocated, "phân vùng bị mất sau khi xóa sạch (chỉ được xóa dữ liệu)");
					Verify(N(1).Letter, hN1);
				});
			}
			if (flag)
			{
				flag = Step("TỪ CHỐI khi phân vùng / ký tự ổ đã khác lúc xếp hàng (không ghi gì)", () =>
				{
					PartInfo partInfo = N(1);
					PartInfo partInfo2 = G();
					List<string> lines = new List<string>();
					List<PartitionOperation> ops = new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Label,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo2.Letter,
							Label = "SAI",
							Description = "Đặt tên sai ổ"
						}
					};
					Stamp(c, ops);
					Require(!DiskPartitionExecutor.Run(ops, (string l) =>
					{
						lines.Add(l);
					}, CancellationToken.None), "bộ thực thi KHÔNG từ chối ký tự ổ sai phân vùng");
					List<PartitionOperation> ops2 = new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Label,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo.Letter,
							Label = "SAI",
							SourceOffset = partInfo.Offset + 1048576,
							Description = "Vị trí sai"
						}
					};
					Stamp(c, ops2);
					Require(!DiskPartitionExecutor.Run(ops2, (string l) =>
					{
						lines.Add(l);
					}, CancellationToken.None), "bộ thực thi KHÔNG từ chối vị trí phân vùng đã đổi");
					Reload(c);
					Require(N(1).Label == "NHAN1" && G().Label == "G1", "tên ổ đã bị đổi dù thao tác bị từ chối");
					Verify(N(1).Letter, hN1);
				});
			}
			if (flag)
			{
				flag = Step("Ổ MBR: tạo 2 phân vùng, Đặt Active, Ẩn / Hiện (mã loại 0x17)", () =>
				{
					PartInfo partInfo = c.DB.Parts.First((PartInfo p) => p.Kind == PartKind.Unallocated);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.B,
							CreateOffset = partInfo.Offset,
							CreateSize = 1073741824L,
							NewLetter = Free(c, 0),
							Label = "MB1",
							FileSystem = "NTFS",
							Description = "Tạo MB1"
						},
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.B,
							CreateOffset = partInfo.Offset + 1073741824,
							CreateSize = 1073741824L,
							NewLetter = Free(c, 1),
							Label = "MB2",
							FileSystem = "NTFS",
							Description = "Tạo MB2"
						}
					});
					PartInfo m2 = c.DB.Parts.First((PartInfo x) => x.Label == "MB2");
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.SetActive,
							DiskNumber = c.B,
							PartitionNumber = m2.PartitionNumber,
							Value = "1",
							Description = "Active MB2"
						}
					});
					Require(c.DB.Parts.First((PartInfo x) => x.PartitionNumber == m2.PartitionNumber).IsActive, "MB2 chưa Active");
					Require(c.DB.Parts.First((PartInfo x) => x.PartitionNumber == m2.PartitionNumber).Kind == PartKind.Data, "phân vùng Active trên ổ phụ bị coi là hệ thống (lỗi v81)");
					PartInfo m3 = c.DB.Parts.First((PartInfo x) => x.Label == "MB1");
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.SetHidden,
							DiskNumber = c.B,
							PartitionNumber = m3.PartitionNumber,
							OldLetter = m3.Letter,
							Value = "1",
							AuxLetter = 'M',
							OldValue = m3.MbrType.ToString("X2"),
							Description = "Ẩn MB1"
						}
					});
					PartInfo partInfo2 = c.DB.Parts.First((PartInfo x) => x.PartitionNumber == m3.PartitionNumber);
					Require(partInfo2.IsHidden && partInfo2.MbrType == (m3.MbrType | 0x10), "MB1 chưa ẩn (mã loại 0x" + partInfo2.MbrType.ToString("X2") + ")");
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.SetHidden,
							DiskNumber = c.B,
							PartitionNumber = m3.PartitionNumber,
							NewLetter = Free(c, 0),
							Value = "0",
							AuxLetter = 'M',
							OldValue = partInfo2.MbrType.ToString("X2"),
							Description = "Hiện MB1"
						}
					});
					Require(!c.DB.Parts.First((PartInfo x) => x.PartitionNumber == m3.PartitionNumber).IsHidden, "MB1 chưa hiện lại");
				});
			}
			if (flag)
			{
				flag = Step("Chạy SONG SONG trên 2 ổ cùng lúc", () =>
				{
					PartInfo partInfo = P();
					PartInfo partInfo2 = (from x in c.DB.Parts
						where x.Kind == PartKind.Unallocated
						orderby x.Size descending
						select x).First();
					List<string> list = new List<string>();
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Label,
							DiskNumber = c.A,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo.Letter,
							Label = "SUITE1",
							Description = "Đặt tên A"
						},
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.B,
							CreateOffset = partInfo2.Offset,
							CreateSize = PartFmt.AlignDown(Math.Min(partInfo2.Size, 1073741824L)),
							NewLetter = Free(c, 0),
							Label = "MB3",
							FileSystem = "exFAT",
							Description = "Tạo MB3 exFAT"
						}
					}, list);
					Require(list.Any((string l) => l.Contains("Chạy song song")), "không chạy song song (thiếu dòng ⇉)");
					Require(c.DB.Parts.Any((PartInfo x) => x.Label == "MB3"), "chưa tạo MB3 trên ổ B");
				});
			}
			if (flag)
			{
				flag = Step("Chuyển MBR → GPT GIỮ dữ liệu rồi GPT → MBR (ổ B)", () =>
				{
					PartInfo m1 = c.DB.Parts.First((PartInfo x) => x.Label == "MB1");
					Dictionary<string, string> hashes2 = new Dictionary<string, string>();
					Require(m1.Letter != '\0', "MB1 chưa có ký tự ổ");
					Write(m1.Letter, "conv", 20, 5000, 500000, hashes2, 13);
					FlushVolume(m1.Letter);
					string[] array = new string[2] { "GPT", "MBR" };
					foreach (string text2 in array)
					{
						List<LayoutEntry> e = LayoutConvert.Plan(c.DB, text2);
						Exec(c, new List<PartitionOperation>
						{
							new PartitionOperation
							{
								Kind = OpKind.ConvertKeep,
								DiskNumber = c.B,
								FileSystem = text2,
								Value = LayoutConvert.Encode(e),
								Description = "Ổ B → " + text2
							}
						});
						Require(c.DB.Style == text2, "ổ B chưa là " + text2 + " (" + c.DB.Style + ")");
						PartInfo partInfo = c.DB.Parts.First((PartInfo x) => x.Offset == m1.Offset && x.Kind != PartKind.Unallocated);
						char c2 = partInfo.Letter;
						if (c2 == '\0')
						{
							c2 = Free(c, 0);
							Exec(c, new List<PartitionOperation>
							{
								new PartitionOperation
								{
									Kind = OpKind.ChangeLetter,
									DiskNumber = c.B,
									PartitionNumber = partInfo.PartitionNumber,
									NewLetter = c2,
									Description = "Gán ký tự MB1"
								}
							});
						}
						Verify(c2, hashes2);
					}
				});
			}
			if (flag)
			{
				flag = Step("Xóa phân vùng (kể cả phân vùng ẩn)", () =>
				{
					PartInfo partInfo = c.DB.Parts.First((PartInfo x) => x.Label == "MB2");
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.SetHidden,
							DiskNumber = c.B,
							PartitionNumber = partInfo.PartitionNumber,
							OldLetter = partInfo.Letter,
							Value = "1",
							AuxLetter = 'M',
							OldValue = partInfo.MbrType.ToString("X2"),
							Description = "Ẩn MB2"
						}
					});
					List<PartitionOperation> ops = (from x in c.DB.Parts
						where x.Kind != PartKind.Unallocated
						select new PartitionOperation
						{
							Kind = OpKind.Delete,
							DiskNumber = c.B,
							PartitionNumber = x.PartitionNumber,
							OldLetter = x.Letter,
							Description = "Xóa " + x.PartitionNumber
						}).ToList();
					Exec(c, ops);
					Require(c.DB.Parts.All((PartInfo x) => x.Kind == PartKind.Unallocated), "ổ B vẫn còn phân vùng");
				});
			}
			Dictionary<string, string> hExA = new Dictionary<string, string>();
			if (flag)
			{
				flag = Step("exFAT: tạo 2 phân vùng, ghi dữ liệu, định dạng lại 1 phân vùng (phân vùng bên cạnh nguyên vẹn)", () =>
				{
					PartInfo partInfo = c.DB.Parts.First((PartInfo p) => p.Kind == PartKind.Unallocated);
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.B,
							CreateOffset = partInfo.Offset,
							CreateSize = 1073741824L,
							NewLetter = Free(c, 0),
							Label = "EXA",
							FileSystem = "exFAT",
							Description = "Tạo EXA 1 GB exFAT"
						},
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.B,
							CreateOffset = partInfo.Offset + 1073741824,
							CreateSize = 1073741824L,
							NewLetter = Free(c, 1),
							Label = "EXB",
							FileSystem = "exFAT",
							Description = "Tạo EXB 1 GB exFAT"
						}
					});
					PartInfo partInfo2 = c.DB.Parts.First((PartInfo x) => x.Label == "EXA");
					PartInfo partInfo3 = c.DB.Parts.First((PartInfo x) => x.Label == "EXB");
					Require(Fs(partInfo2.Letter) == "exFAT" && Fs(partInfo3.Letter) == "exFAT", "phân vùng mới không phải exFAT (" + Fs(partInfo2.Letter) + " / " + Fs(partInfo3.Letter) + ")");
					Dictionary<string, string> hashes2 = new Dictionary<string, string>();
					Write(partInfo2.Letter, "ex", 40, 10000, 800000, hExA, 21);
					Write(partInfo3.Letter, "ex", 40, 10000, 800000, hashes2, 22);
					Verify(partInfo3.Letter, hashes2);
					int bn = partInfo3.PartitionNumber;
					Exec(c, new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Format,
							DiskNumber = c.B,
							PartitionNumber = bn,
							OldLetter = partInfo3.Letter,
							Label = "EXB2",
							FileSystem = "exFAT",
							Description = "Định dạng lại EXB (exFAT)"
						}
					});
					partInfo3 = c.DB.Parts.First((PartInfo x) => x.PartitionNumber == bn && x.Kind != PartKind.Unallocated);
					Require(Fs(partInfo3.Letter) == "exFAT", "sau định dạng không còn exFAT (" + Fs(partInfo3.Letter) + ")");
					Require(!Directory.Exists(partInfo3.Letter + ":\\ex"), "định dạng lại mà dữ liệu cũ vẫn còn");
					Verify(c.DB.Parts.First((PartInfo x) => x.Label == "EXA").Letter, hExA);
				});
			}
			if (flag)
			{
				flag = Step("HỦY giữa chừng: bấm Hủy khi bước 1/2 đang chạy → bước 1 xong trọn, bước 2 không chạy, không hỏng phân vùng", () =>
				{
					PartInfo gap = (from p in c.DB.Parts
						where p.Kind == PartKind.Unallocated && p.Size >= 629145600
						orderby p.Offset
						select p).First();
					List<PartitionOperation> ops = new List<PartitionOperation>
					{
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.B,
							CreateOffset = gap.Offset,
							CreateSize = 268435456L,
							NewLetter = Free(c, 0),
							Label = "CAN1",
							FileSystem = "NTFS",
							Description = "Tạo CAN1 256 MB"
						},
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = c.B,
							CreateOffset = gap.Offset + 268435456,
							CreateSize = 268435456L,
							NewLetter = Free(c, 1),
							Label = "CAN2",
							FileSystem = "NTFS",
							Description = "Tạo CAN2 256 MB"
						}
					};
					List<string> list = new List<string>();
					Require(!ExecCancelDuringFirstStep(c, ops, list), "bộ thực thi không báo dừng khi đã bấm Hủy");
					Require(list.Any((string l) => l.Contains("⏹")), "không có dòng báo đã dừng trước bước sau");
					PartInfo partInfo = c.DB.Parts.FirstOrDefault((PartInfo x) => x.Label == "CAN1");
					Require(partInfo != null && Fs(partInfo.Letter) == "NTFS", "bước 1 (đang chạy lúc Hủy) phải xong trọn: CAN1 thiếu hoặc không phải NTFS");
					Require(!c.DB.Parts.Any((PartInfo x) => x.Label == "CAN2"), "bước 2 vẫn chạy dù đã Hủy");
					PartInfo partInfo2 = c.DB.Parts.FirstOrDefault((PartInfo x) => x.Offset == gap.Offset + 268435456);
					Require(partInfo2 == null || partInfo2.Kind == PartKind.Unallocated, "vùng của bước 2 không còn trống sau khi Hủy");
					Verify(c.DB.Parts.First((PartInfo x) => x.Label == "EXA").Letter, hExA);
				});
			}
			if (flag)
			{
				Verify(P().Letter, hashes);
			}
		}
		catch (Exception ex)
		{
			L("LỖI NGOÀI DỰ KIẾN: " + ex);
			rep.Steps.Add(new StepResult
			{
				Name = "(lỗi ngoài dự kiến)",
				Ok = false,
				Detail = ex.Message
			});
		}
		finally
		{
			if (rep.Passed)
			{
				TestVhdService.Detach(c.PathA);
				TestVhdService.Detach(c.PathB);
				L("Đã gỡ + xóa 2 ổ ảo.");
			}
			else if (c.A >= 0 || c.B >= 0)
			{
				L("GIỮ NGUYÊN 2 ổ ảo để chẩn đoán: " + c.PathA + " · " + c.PathB);
				L("Gỡ tay: PowerShell (Admin) → Dismount-DiskImage -ImagePath '<đường dẫn>' rồi xóa tệp (hoặc chạy lại Tự kiểm tra - ổ ảo cũ không ảnh hưởng).");
			}
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("CA05 - TỰ KIỂM TRA CHIA Ổ TRÊN Ổ ẢO · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " · " + Environment.OSVersion?.ToString() + " · tổng " + stopwatch.Elapsed.TotalSeconds.ToString("0") + " s");
			stringBuilder.AppendLine("KẾT QUẢ: " + (rep.Passed ? "ĐẠT " : "KHÔNG ĐẠT ") + Enumerable.Count(rep.Steps, (StepResult s) => s.Ok) + "/" + rep.Steps.Count + " bước");
			foreach (StepResult step in rep.Steps)
			{
				stringBuilder.AppendLine((step.Ok ? "  ✔ " : "  ✖ ") + step.Name + " (" + step.Seconds.ToString("0.0") + " s)" + ((step.Detail.Length > 0) ? (" - " + step.Detail) : ""));
			}
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("NHẬT KÝ CHI TIẾT");
			lock (log)
			{
				stringBuilder.Append(log);
			}
			rep.Text = stringBuilder.ToString();
		}
		return rep;
		PartInfo G()
		{
			return c.DA.Parts.First((PartInfo x) => x.Label == "G1");
		}
		void L(string s)
		{
			string text2 = DateTime.Now.ToString("HH:mm:ss") + "  " + s;
			lock (log)
			{
				log.AppendLine(text2);
			}
			try
			{
				echo?.Invoke(text2);
			}
			catch (Exception ex2)
			{
				Diag.Silent("PartitionSuite.Catch", ex2);
			}
		}
		PartInfo N(int i)
		{
			return c.DA.Parts.First((PartInfo x) => x.Label == "N" + i || x.Label == "NHAN" + i);
		}
		PartInfo P()
		{
			return c.DA.Parts.First((PartInfo p) => p.Label == "SUITE1");
		}
		bool Step(string name, Action body)
		{
			if (ct.IsCancellationRequested)
			{
				rep.Steps.Add(new StepResult
				{
					Name = name,
					Ok = false,
					Detail = "đã dừng"
				});
				return false;
			}
			L("━━ " + name);
			Stopwatch stopwatch2 = Stopwatch.StartNew();
			StepResult stepResult = new StepResult
			{
				Name = name
			};
			try
			{
				body();
				stepResult.Ok = true;
				L("   ✔ ĐẠT (" + stopwatch2.Elapsed.TotalSeconds.ToString("0.0") + " s)");
			}
			catch (Exception ex2)
			{
				stepResult.Ok = false;
				stepResult.Detail = ex2.Message;
				L("   ✖ KHÔNG ĐẠT: " + ex2.Message);
			}
			stepResult.Seconds = stopwatch2.Elapsed.TotalSeconds;
			rep.Steps.Add(stepResult);
			return stepResult.Ok;
		}
		PartInfo Tail()
		{
			return (from x in c.DA.Parts
				where x.Kind == PartKind.Unallocated
				orderby x.Offset descending
				select x).First();
		}
	}

	private static void Require(bool cond, string why)
	{
		if (!cond)
		{
			throw new InvalidOperationException(why);
		}
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHEmptyRecycleBin(nint hwnd, string root, uint flags);

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHFileOperationW(ref ShFileOp op);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool FlushFileBuffers(SafeFileHandle h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool GetDiskFreeSpaceW(string root, out uint spc, out uint bps, out uint free, out uint total);

	private static void Recycle(string path)
	{
		ShFileOp op = new ShFileOp
		{
			wFunc = 3u,
			pFrom = path + "\0\0",
			fFlags = 1108
		};
		int num = SHFileOperationW(ref op);
		if (num != 0)
		{
			throw new InvalidOperationException("Không đưa được " + path + " vào Thùng rác (mã " + num + ")");
		}
	}

	private static void FlushVolume(char letter)
	{
		using (SafeFileHandle safeFileHandle = CreateFileW("\\\\.\\" + letter + ":", 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero))
		{
			if (!safeFileHandle.IsInvalid)
			{
				FlushFileBuffers(safeFileHandle);
			}
		}
		Thread.Sleep(500);
	}

	private static long ClusterBytes(char letter)
	{
		if (!GetDiskFreeSpaceW(letter + ":\\", out var spc, out var bps, out var _, out var _))
		{
			return -1L;
		}
		return (long)spc * (long)bps;
	}

	private static string Fs(char letter)
	{
		try
		{
			return (letter == '\0') ? "" : new DriveInfo(letter + ":").DriveFormat;
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static void Reload(Ctx c)
	{
		Thread.Sleep(1500);
		c.Lay = DiskPartitionManagerService.ReadLayout();
		if (!c.Lay.Any((DiskLayout x) => x.Number == c.A) || !c.Lay.Any((DiskLayout x) => x.Number == c.B))
		{
			throw new InvalidOperationException("Không thấy ổ ảo sau khi đọc lại.");
		}
	}

	private static char Free(Ctx c, int skip)
	{
		List<char> list = DiskPartitionManagerService.FreeLetters(c.Lay);
		if (list.Count <= skip)
		{
			throw new InvalidOperationException("Hết ký tự ổ trống.");
		}
		return list[skip];
	}

	private static void Stamp(Ctx c, List<PartitionOperation> ops)
	{
		foreach (PartitionOperation o in ops)
		{
			DiskLayout diskLayout = c.Lay.FirstOrDefault((DiskLayout x) => x.Number == o.DiskNumber);
			if (diskLayout == null)
			{
				continue;
			}
			o.DiskUniqueId = diskLayout.UniqueId ?? "";
			PartInfo partInfo = diskLayout.Parts.FirstOrDefault((PartInfo x) => x.PartitionNumber == o.PartitionNumber && x.Kind != PartKind.Unallocated);
			if (partInfo != null && o.PartitionNumber > 0)
			{
				if (o.SourceOffset <= 0)
				{
					o.SourceOffset = partInfo.Offset;
				}
				if (o.OldSize <= 0)
				{
					o.OldSize = partInfo.Size;
				}
			}
		}
	}

	private static void Exec(Ctx c, List<PartitionOperation> ops, List<string> lines = null)
	{
		Stamp(c, ops);
		List<string> list = OperationPlanner.Validate(c.Lay, ops);
		if (list.Count > 0)
		{
			throw new InvalidOperationException("Thao tác không hợp lệ: " + string.Join("; ", list));
		}
		List<PartitionOperation> list2 = OperationPlanner.OptimizeSmart(c.Lay, ops, new List<string>());
		foreach (PartitionOperation item in list2)
		{
			if (item.DiskNumber != c.A && item.DiskNumber != c.B)
			{
				throw new InvalidOperationException("Thao tác ngoài ổ ảo (ổ " + item.DiskNumber + ") - DỪNG để bảo vệ ổ thật.");
			}
			if (item.DestDisk >= 0 && item.DestDisk != c.A && item.DestDisk != c.B)
			{
				throw new InvalidOperationException("Ổ đích ngoài ổ ảo - DỪNG.");
			}
		}
		if (!TestVhdService.IsThisVhd(c.A, c.PathA) || !TestVhdService.IsThisVhd(c.B, c.PathB))
		{
			throw new InvalidOperationException("Số ổ không còn khớp tệp ổ ảo - DỪNG, không ghi gì.");
		}
		c.L("   ▸ " + string.Join(" ; ", list2.Select((PartitionOperation o) => "[Ổ " + o.DiskNumber + "] " + o.Description)));
		bool flag = DiskPartitionExecutor.Run(list2, (string l) =>
		{
			c.L("     " + l);
			lines?.Add(l);
		}, CancellationToken.None);
		Reload(c);
		if (!flag)
		{
			throw new InvalidOperationException("Bộ thực thi báo lỗi (xem nhật ký).");
		}
	}

	private static bool ExecCancelDuringFirstStep(Ctx c, List<PartitionOperation> ops, List<string> lines)
	{
		Stamp(c, ops);
		List<string> list = OperationPlanner.Validate(c.Lay, ops);
		if (list.Count > 0)
		{
			throw new InvalidOperationException("Thao tác không hợp lệ: " + string.Join("; ", list));
		}
		List<PartitionOperation> list2 = OperationPlanner.OptimizeSmart(c.Lay, ops, new List<string>());
		Require(list2.Count >= 2, "cần ≥ 2 bước để thử Hủy giữa chừng (bộ tối ưu gộp còn " + list2.Count + ")");
		foreach (PartitionOperation item in list2)
		{
			if (item.DiskNumber != c.A && item.DiskNumber != c.B)
			{
				throw new InvalidOperationException("Thao tác ngoài ổ ảo (ổ " + item.DiskNumber + ") - DỪNG để bảo vệ ổ thật.");
			}
		}
		if (!TestVhdService.IsThisVhd(c.A, c.PathA) || !TestVhdService.IsThisVhd(c.B, c.PathB))
		{
			throw new InvalidOperationException("Số ổ không còn khớp tệp ổ ảo - DỪNG, không ghi gì.");
		}
		CancellationTokenSource cts = new CancellationTokenSource();
		try
		{
			bool result = DiskPartitionExecutor.Run(list2, (string l) =>
			{
				c.L("     " + l);
				lines.Add(l);
				if (!cts.IsCancellationRequested && l.Contains("Bước 1/"))
				{
					cts.Cancel();
					c.L("     (tự kiểm tra: đã bấm Hủy lúc bước 1 đang chạy)");
				}
			}, cts.Token);
			Reload(c);
			return result;
		}
		finally
		{
			if (cts != null)
			{
				((IDisposable)cts).Dispose();
			}
		}
	}

	private static void Write(char letter, string dir, int count, int min, int max, Dictionary<string, string> hashes, int seed)
	{
		Random random = new Random(seed);
		Directory.CreateDirectory(letter + ":\\" + dir);
		for (int i = 0; i < count; i++)
		{
			byte[] array = new byte[random.Next(min, max)];
			random.NextBytes(array);
			string text = dir + "\\f" + i + ".bin";
			File.WriteAllBytes(letter + ":\\" + text, array);
			hashes[text] = Convert.ToHexString(SHA256.HashData(array));
		}
	}

	private static void Verify(char letter, Dictionary<string, string> hashes)
	{
		int num = 0;
		string text = "";
		foreach (KeyValuePair<string, string> hash in hashes)
		{
			string path = letter + ":\\" + hash.Key;
			if (!File.Exists(path) || Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) != hash.Value)
			{
				num++;
				if (text.Length == 0)
				{
					text = hash.Key;
				}
			}
		}
		if (num > 0)
		{
			throw new InvalidOperationException(num + "/" + hashes.Count + " tệp KHÔNG khớp SHA-256 (VD " + text + ")");
		}
	}
}
