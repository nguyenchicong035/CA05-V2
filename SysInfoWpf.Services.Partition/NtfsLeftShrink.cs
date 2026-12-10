using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class NtfsLeftShrink
{
	public sealed class Plan
	{
		public long Delta;

		public long D;

		public long OldClusters;

		public long NewClusters;

		public long UsedNew;

		public long Orphans;

		public int Cs;

		public int Bps;

		public int RecSize;

		public int BootClusters;

		public List<(long From, long To, long Count)> Copies = new List<(long, long, long)>();

		public long CopyClusters;

		public long RecordsChanged;

		public long Records;

		public string Summary = "";
	}

	private sealed class Map
	{
		public long OldStart;

		public long Len;

		public long NewOld;
	}

	public static Plan Prepare(IBlockDevice dev, long delta, long newPartStartBytes, bool setDirty, FsEditLog.Writer w, long absBase)
	{
		return Core(dev, delta, newPartStartBytes, setDirty, w, absBase, 0L);
	}

	public static Plan PrepareRight(IBlockDevice dev, long newPartBytes, bool setDirty, FsEditLog.Writer w, long absBase)
	{
		return Core(dev, 0L, 0L, setDirty, w, absBase, newPartBytes);
	}

	private static Plan Core(IBlockDevice dev, long delta, long newPartStartBytes, bool setDirty, FsEditLog.Writer w, long absBase, long rightBytes)
	{
		bool right = rightBytes > 0;
		byte[] array = Rd(dev, 0L, 512);
		if (Encoding.ASCII.GetString(array, 3, 8) != "NTFS    " || array[510] != 85 || array[511] != 170)
		{
			throw new InvalidDataException("Không phải NTFS.");
		}
		int num = BitConverter.ToUInt16(array, 11);
		int num2 = array[13];
		if (num != 512 && num != 1024 && num != 2048 && num != 4096)
		{
			throw new InvalidDataException("bps không hợp lệ.");
		}
		long num3 = ((num2 <= 128) ? num2 : (1L << 256 - num2));
		int num4 = (int)(num3 * num);
		if (num4 > 65536)
		{
			throw new InvalidOperationException("Cluster > 64 KB - không hỗ trợ.");
		}
		long num5 = BitConverter.ToInt64(array, 40);
		long clusters = num5 / num3;
		long num6;
		if (right)
		{
			num6 = rightBytes / num - 1;
			long num7 = num6 / num3;
			if (num6 <= 0 || num7 >= clusters)
			{
				throw new InvalidOperationException("Kích thước mới không nhỏ hơn volume hiện tại.");
			}
			delta = (clusters - num7) * num4;
		}
		else
		{
			if (delta <= 0 || delta % num4 != 0L)
			{
				throw new InvalidOperationException("Phần cắt phải là bội số cỡ cluster.");
			}
			num6 = num5 - delta / num4 * num3;
		}
		long num8 = BitConverter.ToInt64(array, 48);
		sbyte b = (sbyte)array[64];
		int num9 = ((b > 0) ? (b * num4) : (1 << -b));
		if (num9 != 1024 && num9 != 4096)
		{
			throw new InvalidOperationException("Cỡ bản ghi MFT " + num9 + " - không hỗ trợ.");
		}
		long D = (right ? 0 : (delta / num4));
		Plan p = new Plan
		{
			Delta = delta,
			D = D,
			OldClusters = clusters,
			NewClusters = (right ? (num6 / num3) : (clusters - D)),
			Cs = num4,
			Bps = num,
			RecSize = num9
		};
		if (p.NewClusters < 4096)
		{
			throw new InvalidOperationException("Phân vùng sau khi cắt quá nhỏ.");
		}
		byte[] array2 = Rd(dev, num8 * num4, num9);
		if (!Fix(array2, num))
		{
			throw new InvalidDataException("Bản ghi $MFT hỏng.");
		}
		if (HasAttr(array2, 32u))
		{
			throw new InvalidOperationException("$MFT có attribute list (MFT rất phân mảnh) - không hỗ trợ; dùng cách dời thường.");
		}
		int num10 = FindAttr(array2, 128u, null);
		if (num10 < 0 || array2[num10 + 8] == 0)
		{
			throw new InvalidDataException("Không thấy $DATA của $MFT.");
		}
		List<(long, long)> list = Runs(array2, num10);
		long num11 = BitConverter.ToInt64(array2, num10 + 48) / num9;
		p.Records = num11;
		byte[] rec = ReadRecord(dev, list, 6L, num9, num4, num);
		int a = FindAttr(rec, 128u, null);
		List<(long, long)> runs = Runs(rec, a);
		byte[] oldBm = ReadStream(dev, runs, (clusters + 7) / 8, num4);
		byte[] array3 = ReadRecord(dev, list, 3L, num9, num4, num);
		int num12 = FindAttr(array3, 112u, null);
		if (num12 < 0 || array3[num12 + 8] != 0)
		{
			throw new InvalidDataException("Không đọc được $VOLUME_INFORMATION.");
		}
		int num13 = num12 + BitConverter.ToUInt16(array3, num12 + 20);
		if (array3[num13 + 8] != 3)
		{
			throw new InvalidOperationException("Phiên bản NTFS " + array3[num13 + 8] + "." + array3[num13 + 9] + " - chỉ hỗ trợ 3.x.");
		}
		if ((BitConverter.ToUInt16(array3, num13 + 10) & 1) != 0)
		{
			throw new InvalidOperationException("Volume đang DIRTY - chạy chkdsk trước.");
		}
		byte[] rec2 = ReadRecord(dev, list, 7L, num9, num4, num);
		List<(long, long)> list2 = Runs(rec2, FindAttr(rec2, 128u, null));
		if (list2.Count != 1 || list2[0].Item1 != 0L)
		{
			throw new InvalidDataException("$Boot không ở cluster 0.");
		}
		int L = (int)list2[0].Item2;
		p.BootClusters = L;
		long B = D + L;
		long cursor = (right ? L : B);
		long limit = (right ? p.NewClusters : clusters);
		List<Map> maps = new List<Map>();
		byte[] newBm = new byte[(p.NewClusters + 7) / 8];
		byte[] array4 = ReadRecord(dev, list, 1L, num9, num4, num);
		int num14 = FindAttr(array4, 128u, null);
		int num15 = (int)Math.Min(num11, Math.Max(4L, BitConverter.ToInt64(array4, num14 + 48) / num9));
		byte[][] array5 = new byte[num15][];
		List<(long, long)> list3 = null;
		List<(long, long)> list4 = null;
		List<(long, long)> list5 = null;
		List<(long, long)> list6 = null;
		long num16 = 0L;
		long num17 = 0L;
		long num18 = 0L;
		byte[] array6 = null;
		for (long num19 = 0L; num19 < num11; num19++)
		{
			long num20 = PhysOf(list, num19 * num9, num4);
			if (num20 < 0)
			{
				continue;
			}
			byte[] array7 = Rd(dev, num20, num9);
			if (Encoding.ASCII.GetString(array7, 0, 4) != "FILE")
			{
				if (num19 < 16)
				{
					throw new InvalidDataException("Bản ghi hệ thống " + num19 + " hỏng.");
				}
			}
			else
			{
				if ((BitConverter.ToUInt16(array7, 22) & 1) == 0)
				{
					continue;
				}
				if (!Fix(array7, num))
				{
					throw new InvalidDataException("Bản ghi MFT " + num19 + " hỏng fixup - chạy chkdsk trước.");
				}
				bool flag = false;
				int num22;
				for (int i = BitConverter.ToUInt16(array7, 20); i + 16 <= num9; i += num22)
				{
					uint num21 = BitConverter.ToUInt32(array7, i);
					num22 = BitConverter.ToInt32(array7, i + 4);
					if (num21 == uint.MaxValue)
					{
						break;
					}
					if (num22 <= 0 || i + num22 > num9)
					{
						throw new InvalidDataException("Thuộc tính hỏng ở bản ghi " + num19 + ".");
					}
					if (array7[i + 8] != 0)
					{
						string text = AttrName(array7, i);
						List<(long, long)> list7 = Runs(array7, i);
						List<(long, long)> list8;
						if (num19 == 8 && num21 == 128 && text == "$Bad")
						{
							foreach (var item in list7)
							{
								if (item.Item1 >= 0)
								{
									throw new InvalidOperationException("Ổ có cluster hỏng ($BadClus) - không hỗ trợ.");
								}
							}
							list8 = new List<(long, long)> { (-1L, p.NewClusters) };
							BitConverter.GetBytes(p.NewClusters - 1).CopyTo(array7, i + 24);
							int[] array8 = new int[3] { 40, 48, 56 };
							foreach (int num23 in array8)
							{
								BitConverter.GetBytes(p.NewClusters * num4).CopyTo(array7, i + num23);
							}
						}
						else
						{
							list8 = Translate(list7, num19 == 7 && num21 == 128 && text == "");
						}
						if (num19 == 6 && num21 == 128 && text == "")
						{
							num17 = (p.NewClusters + 63) / 64 * 8;
							num18 = BitConverter.ToInt64(array7, i + 40);
							if (num17 > num18)
							{
								throw new InvalidDataException("$Bitmap cấp phát không đủ.");
							}
							BitConverter.GetBytes(num17).CopyTo(array7, i + 48);
							BitConverter.GetBytes(num17).CopyTo(array7, i + 56);
							list6 = list8;
						}
						if (num19 == 0L && num21 == 128 && text == "")
						{
							list3 = list8;
						}
						if (num19 == 1 && num21 == 128 && text == "")
						{
							list4 = list8;
						}
						if (num19 == 2 && num21 == 128 && text == "")
						{
							list5 = list8;
							num16 = BitConverter.ToInt64(array7, i + 48);
						}
						if (num19 == 7 && num21 == 128 && text == "")
						{
							array6 = ReadStream(dev, list7, (long)L * (long)num4, num4);
						}
						int num24 = WriteRuns(array7, i, list8, num9, num19);
						num22 += num24;
						flag = true;
					}
					else if ((num19 == 3 && num21 == 112) & setDirty)
					{
						int num25 = i + BitConverter.ToUInt16(array7, i + 20);
						BitConverter.GetBytes((ushort)(BitConverter.ToUInt16(array7, num25 + 10) | 1)).CopyTo(array7, num25 + 10);
						flag = true;
					}
				}
				if (num19 == 0L && list3 == null)
				{
					throw new InvalidDataException("Không dịch được run list $MFT.");
				}
				if (flag)
				{
					p.RecordsChanged++;
				}
				if (num19 < num15)
				{
					Unfix(array7, num);
					array5[num19] = array7;
				}
				else if (flag)
				{
					Unfix(array7, num);
					w.Add(absBase + PhysOfNew(list3, num19 * num9, num4, D), array7);
				}
			}
		}
		if (list3 == null || list4 == null || list5 == null || list6 == null || array6 == null)
		{
			throw new InvalidDataException("Thiếu tệp hệ thống $MFT/$MFTMirr/$LogFile/$Bitmap/$Boot.");
		}
		byte[] array9 = new byte[num15 * num9];
		for (int k = 0; k < num15; k++)
		{
			byte[] array10 = array5[k] ?? Rd(dev, PhysOf(list, (long)k * (long)num9, num4), num9);
			if (k < 4 && array5[k] == null)
			{
				throw new InvalidDataException("Bản ghi hệ thống " + k + " không đọc được.");
			}
			w.Add(absBase + PhysOfNew(list3, k * num9, num4, D), array10);
			Array.Copy(array10, 0, array9, k * num9, num9);
		}
		WriteStream(w, absBase, list4, array9, num4, D);
		long num26 = (num17 + num4 - 1) / num4 * num4;
		if (num26 > num18)
		{
			throw new InvalidDataException("$Bitmap cấp phát không đủ.");
		}
		byte[] array11 = new byte[num26];
		Array.Copy(newBm, array11, Math.Min(newBm.Length, array11.Length));
		for (long num27 = p.NewClusters; num27 < num26 * 8; num27++)
		{
			array11[num27 >> 3] |= (byte)(1 << (int)(num27 & 7));
		}
		WriteStream(w, absBase, list6, array11, num4, D);
		long num28 = 0L;
		byte[] array12 = newBm;
		foreach (byte value in array12)
		{
			num28 += BitOperations.PopCount(value);
		}
		p.UsedNew = num28;
		long num29 = 0L;
		for (long num30 = 0L; num30 < clusters; num30++)
		{
			if (Used(oldBm, num30))
			{
				num29++;
			}
		}
		p.Orphans = num29 - L - num28 + L;
		if (p.Orphans < 0)
		{
			p.Orphans = 0L;
		}
		if (p.Orphans * num4 > Math.Max(67108864L, num29 * num4 / 100))
		{
			throw new InvalidDataException("Bitmap có " + p.Orphans + " cluster đang dùng không thuộc tệp nào - chạy chkdsk trước.");
		}
		byte[] array13 = new byte[4194304];
		for (int l = 0; l < array13.Length; l++)
		{
			array13[l] = byte.MaxValue;
		}
		long num31 = num16;
		long num32 = 0L;
		while (num31 > 0)
		{
			int num33 = (int)Math.Min(array13.Length, num31);
			foreach (var (num34, len) in Phys(list5, num32, num33, num4, D))
			{
				w.Add(absBase + num34, array13, 0, len);
			}
			num32 += num33;
			num31 -= num33;
		}
		BitConverter.GetBytes(num6).CopyTo(array6, 40);
		BitConverter.GetBytes(list3[0].Item1).CopyTo(array6, 48);
		BitConverter.GetBytes(list4[0].Item1).CopyTo(array6, 56);
		if (!right)
		{
			long num35 = newPartStartBytes / num;
			BitConverter.GetBytes((uint)((num35 > uint.MaxValue) ? uint.MaxValue : num35)).CopyTo(array6, 28);
		}
		w.Add(absBase + D * num4, array6);
		w.Add(absBase + D * num4 + num6 * num, array6, 0, num);
		string text2 = PartFmt.Size(p.CopyClusters * num4);
		p.Summary = (right ? ("NTFS: cắt " + PartFmt.Size(delta) + " cuối volume (ngoại tuyến) · chép " + text2 + " từ phần bị cắt (kể cả tệp hệ thống) · viết lại " + p.RecordsChanged + "/" + num11 + " bản ghi MFT" + ((p.Orphans > 0) ? (" · " + p.Orphans + " cluster mồ côi (chkdsk sẽ giải phóng)") : "")) : ("NTFS: cắt " + PartFmt.Size(delta) + " đầu volume · chép " + text2 + " (thay vì dời cả " + PartFmt.Size(num28 * num4) + ") · viết lại " + p.RecordsChanged + "/" + num11 + " bản ghi MFT" + ((p.Orphans > 0) ? (" · " + p.Orphans + " cluster mồ côi (chkdsk sẽ giải phóng)") : "")));
		return p;
		(long, long) Alloc(long want)
		{
			for (; cursor < limit && Used(oldBm, cursor); cursor++)
			{
			}
			if (cursor >= limit)
			{
				throw new InvalidOperationException(right ? "Không đủ chỗ trống trong phần giữ lại để chuyển dữ liệu ở phần bị cắt." : "Không đủ chỗ trống phía sau để chuyển dữ liệu đầu ổ.");
			}
			long num36;
			for (num36 = cursor; cursor < limit && cursor - num36 < want && !Used(oldBm, cursor); cursor++)
			{
			}
			return (num36, cursor - num36);
		}
		void MarkNew(long lcn, long num37)
		{
			for (long num36 = lcn; num36 < lcn + num37; num36++)
			{
				if (num36 < 0 || num36 >= p.NewClusters)
				{
					throw new InvalidDataException("Run list trỏ ra ngoài volume mới.");
				}
				if (Used(newBm, num36))
				{
					throw new InvalidDataException("Hai tệp dùng chung cluster (liên kết chéo) - chạy chkdsk trước.");
				}
				newBm[num36 >> 3] |= (byte)(1 << (int)(num36 & 7));
			}
		}
		List<(long Lcn, long Len)> Translate(List<(long Lcn, long Len)> list9, bool isBoot)
		{
			List<(long Lcn, long Len)> o = new List<(long, long)>();
			if (isBoot)
			{
				Push(0L, L);
				MarkNew(0L, L);
				return o;
			}
			foreach (var (num36, num37) in list9)
			{
				if (num36 < 0)
				{
					Push(-1L, num37);
				}
				else
				{
					if (num36 + num37 > clusters)
					{
						throw new InvalidDataException("Run list vượt cuối volume.");
					}
					long num38 = num36;
					long num39 = num37;
					while (num39 > 0)
					{
						if (right ? (num38 >= p.NewClusters) : (num38 < B))
						{
							long num40 = (right ? num39 : Math.Min(num39, B - num38));
							while (num40 > 0)
							{
								var (num41, num42) = Alloc(num40);
								maps.Add(new Map
								{
									OldStart = num38,
									Len = num42,
									NewOld = num41
								});
								p.Copies.Add((num38, num41, num42));
								p.CopyClusters += num42;
								Push(num41 - D, num42);
								MarkNew(num41 - D, num42);
								num38 += num42;
								num39 -= num42;
								num40 -= num42;
							}
						}
						else
						{
							long num43 = (right ? Math.Min(num39, p.NewClusters - num38) : num39);
							Push(num38 - D, num43);
							MarkNew(num38 - D, num43);
							num38 += num43;
							num39 -= num43;
						}
					}
				}
			}
			return o;
			void Push(long lcn, long num44)
			{
				if (o.Count > 0 && lcn >= 0 && o[o.Count - 1].Lcn >= 0 && o[o.Count - 1].Lcn + o[o.Count - 1].Len == lcn)
				{
					o[o.Count - 1] = (o[o.Count - 1].Lcn, o[o.Count - 1].Len + num44);
				}
				else if (o.Count > 0 && lcn < 0 && o[o.Count - 1].Lcn < 0)
				{
					o[o.Count - 1] = (-1L, o[o.Count - 1].Len + num44);
				}
				else
				{
					o.Add((lcn, num44));
				}
			}
		}
	}

	public static Plan PrepareExtendLeft(IBlockDevice devNew, long delta, long newPartStartBytes, bool setDirty, FsEditLog.Writer w, long absBase)
	{
		PartitionView dev = new PartitionView(devNew, delta, devNew.Length - delta);
		byte[] array = Rd(dev, 0L, 512);
		if (Encoding.ASCII.GetString(array, 3, 8) != "NTFS    " || array[510] != 85 || array[511] != 170)
		{
			throw new InvalidDataException("Không phải NTFS.");
		}
		int num = BitConverter.ToUInt16(array, 11);
		int num2 = array[13];
		if (num != 512 && num != 1024 && num != 2048 && num != 4096)
		{
			throw new InvalidDataException("bps không hợp lệ.");
		}
		long num3 = ((num2 <= 128) ? num2 : (1L << 256 - num2));
		int num4 = (int)(num3 * num);
		if (num4 > 65536)
		{
			throw new InvalidOperationException("Cluster > 64 KB - không hỗ trợ.");
		}
		if (delta <= 0 || delta % num4 != 0L)
		{
			throw new InvalidOperationException("Phần nới phải là bội số cỡ cluster.");
		}
		long num5 = BitConverter.ToInt64(array, 40);
		long clusters = num5 / num3;
		long D = delta / num4;
		long num6 = num5 + delta / num;
		long num7 = BitConverter.ToInt64(array, 48);
		sbyte b = (sbyte)array[64];
		int num8 = ((b > 0) ? (b * num4) : (1 << -b));
		if (num8 != 1024 && num8 != 4096)
		{
			throw new InvalidOperationException("Cỡ bản ghi MFT " + num8 + " - không hỗ trợ.");
		}
		Plan p = new Plan
		{
			Delta = delta,
			D = D,
			OldClusters = clusters,
			NewClusters = num6 / num3,
			Cs = num4,
			Bps = num,
			RecSize = num8
		};
		byte[] array2 = Rd(dev, num7 * num4, num8);
		if (!Fix(array2, num))
		{
			throw new InvalidDataException("Bản ghi $MFT hỏng.");
		}
		if (HasAttr(array2, 32u))
		{
			throw new InvalidOperationException("$MFT có attribute list (MFT rất phân mảnh) - không hỗ trợ; dùng cách dời thường.");
		}
		int num9 = FindAttr(array2, 128u, null);
		if (num9 < 0 || array2[num9 + 8] == 0)
		{
			throw new InvalidDataException("Không thấy $DATA của $MFT.");
		}
		List<(long, long)> list = Runs(array2, num9);
		long num10 = BitConverter.ToInt64(array2, num9 + 48) / num8;
		p.Records = num10;
		byte[] array3 = ReadRecord(dev, list, 3L, num8, num4, num);
		int num11 = FindAttr(array3, 112u, null);
		if (num11 < 0 || array3[num11 + 8] != 0)
		{
			throw new InvalidDataException("Không đọc được $VOLUME_INFORMATION.");
		}
		int num12 = num11 + BitConverter.ToUInt16(array3, num11 + 20);
		if (array3[num12 + 8] != 3)
		{
			throw new InvalidOperationException("Phiên bản NTFS " + array3[num12 + 8] + "." + array3[num12 + 9] + " - chỉ hỗ trợ 3.x.");
		}
		if ((BitConverter.ToUInt16(array3, num12 + 10) & 1) != 0)
		{
			throw new InvalidOperationException("Volume đang DIRTY - chạy chkdsk trước.");
		}
		byte[] rec = ReadRecord(dev, list, 7L, num8, num4, num);
		List<(long, long)> list2 = Runs(rec, FindAttr(rec, 128u, null));
		if (list2.Count != 1 || list2[0].Item1 != 0L)
		{
			throw new InvalidDataException("$Boot không ở cluster 0.");
		}
		int num13 = (int)list2[0].Item2;
		p.BootClusters = num13;
		byte[] array4 = ReadRecord(dev, list, 6L, num8, num4, num);
		int num14 = FindAttr(array4, 128u, null);
		long num15 = BitConverter.ToInt64(array4, num14 + 40);
		long num16 = (p.NewClusters + 63) / 64 * 8;
		long num17 = (num16 + num4 - 1) / num4 * num4;
		long num18 = ((num17 > num15) ? ((num17 - num15 + num4 - 1) / num4) : 0);
		if (D < num13 + num18)
		{
			throw new InvalidOperationException("Phần nới quá nhỏ (cần ≥ " + (num13 + num18) + " cluster).");
		}
		byte[] newBm = new byte[(p.NewClusters + 7) / 8];
		byte[] array5 = ReadRecord(dev, list, 1L, num8, num4, num);
		int num19 = FindAttr(array5, 128u, null);
		int num20 = (int)Math.Min(num10, Math.Max(4L, BitConverter.ToInt64(array5, num19 + 48) / num8));
		byte[][] array6 = new byte[num20][];
		List<(long, long)> list3 = null;
		List<(long, long)> list4 = null;
		List<(long, long)> list5 = null;
		List<(long, long)> list6 = null;
		long num21 = 0L;
		long num22 = 0L;
		byte[] array7 = null;
		for (long num23 = 0L; num23 < num10; num23++)
		{
			long num24 = PhysOf(list, num23 * num8, num4);
			if (num24 < 0)
			{
				continue;
			}
			byte[] array8 = Rd(dev, num24, num8);
			if (Encoding.ASCII.GetString(array8, 0, 4) != "FILE")
			{
				if (num23 < 16)
				{
					throw new InvalidDataException("Bản ghi hệ thống " + num23 + " hỏng.");
				}
			}
			else
			{
				if ((BitConverter.ToUInt16(array8, 22) & 1) == 0)
				{
					continue;
				}
				if (!Fix(array8, num))
				{
					throw new InvalidDataException("Bản ghi MFT " + num23 + " hỏng fixup - chạy chkdsk trước.");
				}
				bool flag = false;
				int num26;
				for (int i = BitConverter.ToUInt16(array8, 20); i + 16 <= num8; i += num26)
				{
					uint num25 = BitConverter.ToUInt32(array8, i);
					num26 = BitConverter.ToInt32(array8, i + 4);
					if (num25 == uint.MaxValue)
					{
						break;
					}
					if (num26 <= 0 || i + num26 > num8)
					{
						throw new InvalidDataException("Thuộc tính hỏng ở bản ghi " + num23 + ".");
					}
					if (array8[i + 8] != 0)
					{
						string text = AttrName(array8, i);
						List<(long, long)> list7 = Runs(array8, i);
						List<(long, long)> list8;
						if (num23 == 8 && num25 == 128 && text == "$Bad")
						{
							foreach (var item in list7)
							{
								if (item.Item1 >= 0)
								{
									throw new InvalidOperationException("Ổ có cluster hỏng ($BadClus) - không hỗ trợ.");
								}
							}
							list8 = new List<(long, long)> { (-1L, p.NewClusters) };
							BitConverter.GetBytes(p.NewClusters - 1).CopyTo(array8, i + 24);
							int[] array9 = new int[3] { 40, 48, 56 };
							foreach (int num27 in array9)
							{
								BitConverter.GetBytes(p.NewClusters * num4).CopyTo(array8, i + num27);
							}
						}
						else if (num23 == 7 && num25 == 128 && text == "")
						{
							array7 = ReadStream(dev, list7, (long)num13 * (long)num4, num4);
							list8 = new List<(long, long)> { (0L, num13) };
							MarkNew(0L, num13);
						}
						else
						{
							list8 = Shift(list7);
						}
						if (num23 == 6 && num25 == 128 && text == "")
						{
							if (num18 > 0)
							{
								list8.Add((num13, num18));
								MarkNew(num13, num18);
								BitConverter.GetBytes(list8.Sum(((long Lcn, long Len) x) => x.Len) - 1).CopyTo(array8, i + 24);
								BitConverter.GetBytes(num15 + num18 * num4).CopyTo(array8, i + 40);
							}
							num22 = BitConverter.ToInt64(array8, i + 40);
							BitConverter.GetBytes(num16).CopyTo(array8, i + 48);
							BitConverter.GetBytes(num16).CopyTo(array8, i + 56);
							list6 = list8;
						}
						if (num23 == 0L && num25 == 128 && text == "")
						{
							list3 = list8;
						}
						if (num23 == 1 && num25 == 128 && text == "")
						{
							list4 = list8;
						}
						if (num23 == 2 && num25 == 128 && text == "")
						{
							list5 = list8;
							num21 = BitConverter.ToInt64(array8, i + 48);
						}
						int num28 = WriteRuns(array8, i, list8, num8, num23);
						num26 += num28;
						flag = true;
					}
					else if ((num23 == 3 && num25 == 112) & setDirty)
					{
						int num29 = i + BitConverter.ToUInt16(array8, i + 20);
						BitConverter.GetBytes((ushort)(BitConverter.ToUInt16(array8, num29 + 10) | 1)).CopyTo(array8, num29 + 10);
						flag = true;
					}
				}
				if (num23 == 0L && list3 == null)
				{
					throw new InvalidDataException("Không dịch được run list $MFT.");
				}
				if (flag)
				{
					p.RecordsChanged++;
				}
				if (num23 < num20)
				{
					Unfix(array8, num);
					array6[num23] = array8;
				}
				else if (flag)
				{
					Unfix(array8, num);
					w.Add(absBase + PhysOfNew(list3, num23 * num8, num4, 0L), array8);
				}
			}
		}
		if (list3 == null || list4 == null || list5 == null || list6 == null || array7 == null)
		{
			throw new InvalidDataException("Thiếu tệp hệ thống $MFT/$MFTMirr/$LogFile/$Bitmap/$Boot.");
		}
		byte[] array10 = new byte[num20 * num8];
		for (int num30 = 0; num30 < num20; num30++)
		{
			byte[] array11 = array6[num30] ?? Rd(dev, PhysOf(list, (long)num30 * (long)num8, num4), num8);
			if (num30 < 4 && array6[num30] == null)
			{
				throw new InvalidDataException("Bản ghi hệ thống " + num30 + " không đọc được.");
			}
			w.Add(absBase + PhysOfNew(list3, num30 * num8, num4, 0L), array11);
			Array.Copy(array11, 0, array10, num30 * num8, num8);
		}
		WriteStream(w, absBase, list4, array10, num4, 0L);
		if (num17 > num22)
		{
			throw new InvalidDataException("$Bitmap cấp phát không đủ.");
		}
		byte[] array12 = new byte[num17];
		Array.Copy(newBm, array12, Math.Min(newBm.Length, array12.Length));
		for (long num31 = p.NewClusters; num31 < num17 * 8; num31++)
		{
			array12[num31 >> 3] |= (byte)(1 << (int)(num31 & 7));
		}
		WriteStream(w, absBase, list6, array12, num4, 0L);
		long num32 = 0L;
		byte[] array13 = newBm;
		foreach (byte value in array13)
		{
			num32 += BitOperations.PopCount(value);
		}
		p.UsedNew = num32;
		byte[] b2 = ReadStream(dev, Runs(array4, num14), (clusters + 7) / 8, num4);
		long num33 = 0L;
		for (long num34 = 0L; num34 < clusters; num34++)
		{
			if (Used(b2, num34))
			{
				num33++;
			}
		}
		p.Orphans = Math.Max(0L, num33 - (num32 - num18));
		if (p.Orphans * num4 > Math.Max(67108864L, num33 * num4 / 100))
		{
			throw new InvalidDataException("Bitmap có " + p.Orphans + " cluster đang dùng không thuộc tệp nào - chạy chkdsk trước.");
		}
		byte[] array14 = new byte[4194304];
		for (int num35 = 0; num35 < array14.Length; num35++)
		{
			array14[num35] = byte.MaxValue;
		}
		long num36 = num21;
		long num37 = 0L;
		while (num36 > 0)
		{
			int num38 = (int)Math.Min(array14.Length, num36);
			foreach (var (num39, len) in Phys(list5, num37, num38, num4, 0L))
			{
				w.Add(absBase + num39, array14, 0, len);
			}
			num37 += num38;
			num36 -= num38;
		}
		BitConverter.GetBytes(num6).CopyTo(array7, 40);
		BitConverter.GetBytes(list3[0].Item1).CopyTo(array7, 48);
		BitConverter.GetBytes(list4[0].Item1).CopyTo(array7, 56);
		long num40 = newPartStartBytes / num;
		BitConverter.GetBytes((uint)((num40 > uint.MaxValue) ? uint.MaxValue : num40)).CopyTo(array7, 28);
		w.Add(absBase, array7);
		w.Add(absBase + num6 * num, array7, 0, num);
		p.Summary = "NTFS: nới " + PartFmt.Size(delta) + " sang trái - CHỈ sửa metadata, không chép dữ liệu · viết lại " + p.RecordsChanged + "/" + num10 + " bản ghi MFT" + ((p.Orphans > 0) ? (" · " + p.Orphans + " cluster mồ côi (chkdsk sẽ giải phóng)") : "");
		return p;
		void MarkNew(long lcn, long num42)
		{
			for (long num41 = lcn; num41 < lcn + num42; num41++)
			{
				if (num41 < 0 || num41 >= p.NewClusters)
				{
					throw new InvalidDataException("Run list trỏ ra ngoài volume mới.");
				}
				if (Used(newBm, num41))
				{
					throw new InvalidDataException("Hai tệp dùng chung cluster (liên kết chéo) - chạy chkdsk trước.");
				}
				newBm[num41 >> 3] |= (byte)(1 << (int)(num41 & 7));
			}
		}
		List<(long Lcn, long Len)> Shift(List<(long Lcn, long Len)> runs)
		{
			List<(long, long)> list9 = new List<(long, long)>();
			foreach (var (num41, num42) in runs)
			{
				if (num41 < 0)
				{
					list9.Add((-1L, num42));
				}
				else
				{
					if (num41 + num42 > clusters)
					{
						throw new InvalidDataException("Run list vượt cuối volume.");
					}
					list9.Add((num41 + D, num42));
					MarkNew(num41 + D, num42);
				}
			}
			return list9;
		}
	}

	public static void CopyMoved(IBlockDevice dev, Plan p, Action<double> progress = null)
	{
		byte[] array = new byte[8388608];
		byte[] array2 = new byte[8388608];
		long num = 0L;
		foreach (var copy in p.Copies)
		{
			long item = copy.From;
			long item2 = copy.To;
			long item3 = copy.Count;
			long num2 = 0L;
			while (num2 < item3)
			{
				int num3 = (int)Math.Min(array.Length / p.Cs, item3 - num2);
				int num4 = num3 * p.Cs;
				dev.Read((item + num2) * p.Cs, array, num4);
				dev.Write((item2 + num2) * p.Cs, array, num4);
				dev.Read((item2 + num2) * p.Cs, array2, num4);
				if (!((ReadOnlySpan<byte>)array2.AsSpan(0, num4)).SequenceEqual((ReadOnlySpan<byte>)array.AsSpan(0, num4)))
				{
					throw new IOException("Đọc lại không khớp khi chuyển cluster " + (item + num2) + ". Chưa sửa metadata - ổ nguyên vẹn.");
				}
				num2 += num3;
				num += num3;
				progress?.Invoke((double)num / (double)Math.Max(1L, p.CopyClusters));
			}
		}
		dev.Flush();
	}

	private static bool Used(byte[] b, long c)
	{
		return (b[c >> 3] & (1 << (int)(c & 7))) != 0;
	}

	private static bool Fix(byte[] rec, int bps)
	{
		if (Encoding.ASCII.GetString(rec, 0, 4) != "FILE")
		{
			return false;
		}
		int num = BitConverter.ToUInt16(rec, 4);
		int num2 = BitConverter.ToUInt16(rec, 6);
		bps = 512;
		if (num2 < 2 || num + num2 * 2 > rec.Length || (num2 - 1) * bps != rec.Length)
		{
			return false;
		}
		ushort num3 = BitConverter.ToUInt16(rec, num);
		for (int i = 1; i < num2; i++)
		{
			int num4 = i * bps - 2;
			if (BitConverter.ToUInt16(rec, num4) != num3)
			{
				return false;
			}
			rec[num4] = rec[num + i * 2];
			rec[num4 + 1] = rec[num + i * 2 + 1];
		}
		return true;
	}

	private static void Unfix(byte[] rec, int bps)
	{
		int num = BitConverter.ToUInt16(rec, 4);
		int num2 = BitConverter.ToUInt16(rec, 6);
		ushort value = BitConverter.ToUInt16(rec, num);
		bps = 512;
		for (int i = 1; i < num2; i++)
		{
			int num3 = i * bps - 2;
			rec[num + i * 2] = rec[num3];
			rec[num + i * 2 + 1] = rec[num3 + 1];
			BitConverter.GetBytes(value).CopyTo(rec, num3);
		}
	}

	private static bool HasAttr(byte[] rec, uint t)
	{
		return FindAttr(rec, t, null) >= 0;
	}

	private static int FindAttr(byte[] rec, uint t, string name)
	{
		int num2;
		for (int i = BitConverter.ToUInt16(rec, 20); i + 16 <= rec.Length; i += num2)
		{
			uint num = BitConverter.ToUInt32(rec, i);
			num2 = BitConverter.ToInt32(rec, i + 4);
			if (num == uint.MaxValue || num2 <= 0 || i + num2 > rec.Length)
			{
				break;
			}
			if (num == t && ((name == null) ? (rec[i + 9] == 0) : (AttrName(rec, i) == name)))
			{
				return i;
			}
		}
		return -1;
	}

	private static string AttrName(byte[] rec, int a)
	{
		int num = rec[a + 9];
		if (num != 0)
		{
			return Encoding.Unicode.GetString(rec, a + BitConverter.ToUInt16(rec, a + 10), num * 2);
		}
		return "";
	}

	private static List<(long Lcn, long Len)> Runs(byte[] rec, int a)
	{
		List<(long, long)> list = new List<(long, long)>();
		int num = a + BitConverter.ToUInt16(rec, a + 32);
		int num2 = a + BitConverter.ToInt32(rec, a + 4);
		long num3 = 0L;
		while (num < num2 && rec[num] != 0)
		{
			byte b = rec[num++];
			int num4 = b & 0xF;
			int num5 = b >> 4;
			if (num4 == 0 || num4 > 8 || num5 > 8 || num + num4 + num5 > num2)
			{
				throw new InvalidDataException("Run list hỏng.");
			}
			long num6 = 0L;
			for (int i = 0; i < num4; i++)
			{
				num6 |= (long)((ulong)rec[num + i] << 8 * i);
			}
			num += num4;
			if (num5 == 0)
			{
				list.Add((-1L, num6));
				continue;
			}
			long num7 = 0L;
			for (int j = 0; j < num5; j++)
			{
				num7 |= (long)((ulong)rec[num + j] << 8 * j);
			}
			if ((rec[num + num5 - 1] & 0x80) != 0 && num5 < 8)
			{
				num7 -= 1L << 8 * num5;
			}
			num += num5;
			num3 += num7;
			list.Add((num3, num6));
		}
		return list;
	}

	private static int SBytes(long v)
	{
		int i;
		for (i = 1; i < 8 && (v < -(1L << 8 * i - 1) || v >= 1L << 8 * i - 1); i++)
		{
		}
		return i;
	}

	private static byte[] Encode(List<(long Lcn, long Len)> runs)
	{
		List<byte> list = new List<byte>();
		long num = 0L;
		foreach (var run in runs)
		{
			long item = run.Lcn;
			long item2 = run.Len;
			int num2 = SBytes(item2);
			if (item < 0)
			{
				list.Add((byte)num2);
				for (int i = 0; i < num2; i++)
				{
					list.Add((byte)(item2 >> 8 * i));
				}
				continue;
			}
			long num3 = item - num;
			num = item;
			int num4 = SBytes(num3);
			list.Add((byte)((num4 << 4) | num2));
			for (int j = 0; j < num2; j++)
			{
				list.Add((byte)(item2 >> 8 * j));
			}
			for (int k = 0; k < num4; k++)
			{
				list.Add((byte)(num3 >> 8 * k));
			}
		}
		list.Add(0);
		return list.ToArray();
	}

	private static int WriteRuns(byte[] rec, int a, List<(long Lcn, long Len)> runs, int rs, long r)
	{
		int num = BitConverter.ToUInt16(rec, a + 32);
		int num2 = BitConverter.ToInt32(rec, a + 4);
		byte[] array = Encode(runs);
		int num3 = (num + array.Length + 7) & -8;
		int num4 = num3 - num2;
		int num5 = BitConverter.ToInt32(rec, 24);
		int num6 = BitConverter.ToInt32(rec, 28);
		if (num5 + num4 > num6 || num5 + num4 > rs)
		{
			throw new InvalidOperationException("Run list mới không vừa bản ghi MFT " + r + " - không hỗ trợ tệp này (dùng cách dời thường).");
		}
		if (num4 != 0)
		{
			int num7 = a + num2;
			Buffer.BlockCopy(rec, num7, rec, num7 + num4, num5 - num7);
			if (num4 < 0)
			{
				Array.Clear(rec, num5 + num4, -num4);
			}
			BitConverter.GetBytes(num5 + num4).CopyTo(rec, 24);
			BitConverter.GetBytes(num3).CopyTo(rec, a + 4);
		}
		Array.Clear(rec, a + num, num3 - num);
		Array.Copy(array, 0, rec, a + num, array.Length);
		return num4;
	}

	private static long PhysOf(List<(long Lcn, long Len)> runs, long vbyte, int cs)
	{
		long num = vbyte / cs;
		long num2 = vbyte % cs;
		long num3 = 0L;
		foreach (var (num4, num5) in runs)
		{
			if (num < num3 + num5)
			{
				return (num4 < 0) ? (-1) : ((num4 + num - num3) * cs + num2);
			}
			num3 += num5;
		}
		return -1L;
	}

	private static long PhysOfNew(List<(long Lcn, long Len)> runs, long vbyte, int cs, long D)
	{
		long num = PhysOf(runs, vbyte, cs);
		if (num < 0)
		{
			throw new InvalidDataException("Vị trí bản ghi nằm ngoài run list mới.");
		}
		return num + D * cs;
	}

	private static IEnumerable<(long Off, int Len)> Phys(List<(long Lcn, long Len)> runs, long vbyte, int n, int cs, long D)
	{
		while (n > 0)
		{
			long num = vbyte / cs;
			long num2 = vbyte % cs;
			long num3 = 0L;
			long num4 = -1L;
			long val = 0L;
			foreach (var (num5, num6) in runs)
			{
				if (num < num3 + num6)
				{
					if (num5 < 0)
					{
						throw new InvalidDataException("Vùng thưa trong tệp hệ thống.");
					}
					num4 = (num5 + D + num - num3) * cs + num2;
					val = (num3 + num6 - num) * cs - num2;
					break;
				}
				num3 += num6;
			}
			if (num4 < 0)
			{
				throw new InvalidDataException("Ghi ngoài run list.");
			}
			int k = (int)Math.Min(n, val);
			yield return (Off: num4, Len: k);
			vbyte += k;
			n -= k;
		}
	}

	private static void WriteStream(FsEditLog.Writer w, long absBase, List<(long Lcn, long Len)> runs, byte[] data, int cs, long D)
	{
		long num = 0L;
		foreach (var (num2, num3) in Phys(runs, 0L, data.Length, cs, D))
		{
			w.Add(absBase + num2, data, (int)num, num3);
			num += num3;
		}
	}

	private static byte[] ReadStream(IBlockDevice dev, List<(long Lcn, long Len)> runs, long bytes, int cs)
	{
		byte[] array = new byte[bytes];
		long num = 0L;
		foreach (var (num2, num3) in runs)
		{
			if (num >= bytes)
			{
				break;
			}
			long num4 = Math.Min(num3 * cs, bytes - num);
			if (num2 >= 0)
			{
				Array.Copy(Rd(dev, num2 * cs, (int)num4), 0L, array, num, num4);
			}
			num += num4;
		}
		return array;
	}

	private static byte[] ReadRecord(IBlockDevice dev, List<(long Lcn, long Len)> mftRuns, long r, int rs, int cs, int bps)
	{
		long num = PhysOf(mftRuns, r * rs, cs);
		if (num < 0)
		{
			throw new InvalidDataException("Không định vị được bản ghi " + r + ".");
		}
		byte[] array = Rd(dev, num, rs);
		if (!Fix(array, bps))
		{
			throw new InvalidDataException("Bản ghi " + r + " hỏng.");
		}
		return array;
	}

	private static byte[] Rd(IBlockDevice dev, long off, int len)
	{
		long num = off / 4096 * 4096;
		int num2 = (int)(off - num);
		int num3 = (num2 + len + 4096 - 1) / 4096 * 4096;
		byte[] array = new byte[num3];
		dev.Read(num, array, num3);
		if (num2 == 0 && num3 == len)
		{
			return array;
		}
		byte[] array2 = new byte[len];
		Array.Copy(array, num2, array2, 0, len);
		return array2;
	}
}
