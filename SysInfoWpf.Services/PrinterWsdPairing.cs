using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;

namespace SysInfoWpf.Services;

public static class PrinterWsdPairing
{
	public sealed class Endpoint
	{
		public string Id = "";

		public string Name = "";

		public string ContainerId = "";

		public bool IsPaired;

		public bool CanPair;
	}

	public sealed class Result
	{
		public bool Ok;

		public bool EndpointFound;

		public bool AlreadyInstalled;

		public bool NoDriver;

		public bool TimedOut;

		public bool Canceled;

		public string EndpointName = "";

		public string PairStatus = "";

		public string QueueName = "";

		public string DriverName = "";

		public string PortName = "";

		public double PairSeconds;

		public double TotalSeconds;

		public string Message = "";
	}

	public sealed class QueueState
	{
		public string NodeId;

		public string NodeInf = "";

		public string NodeDesc = "";

		public string PortName = "";

		public string QueueName;

		public string QueueDriver = "";

		public bool IsPlaceholder
		{
			get
			{
				if (NodeId != null)
				{
					return PrinterNetScanLogic.IsGenericPlaceholderDriver(NodeInf, NodeDesc);
				}
				return false;
			}
		}

		public bool HasRealQueue
		{
			get
			{
				if (QueueName != null)
				{
					return PrinterNetScanLogic.IsAcceptableQueueDriver(QueueDriver);
				}
				return false;
			}
		}
	}

	private const string PIpAddress = "System.Devices.IpAddress";

	private const string PDeviceAddress = "System.Devices.Aep.DeviceAddress";

	private const string PContainer = "System.Devices.Aep.ContainerId";

	private const string PIsPaired = "System.Devices.Aep.IsPaired";

	private const string PCanPair = "System.Devices.Aep.CanPair";

	private const string PDriverDesc = "{a8b865dd-2e3d-4094-ad97-e593a70c75d6} 4";

	private const string PDriverInf = "{a8b865dd-2e3d-4094-ad97-e593a70c75d6} 5";

	private static readonly string[] AepProps = new string[5] { "System.Devices.IpAddress", "System.Devices.Aep.DeviceAddress", "System.Devices.Aep.ContainerId", "System.Devices.Aep.IsPaired", "System.Devices.Aep.CanPair" };

	public const double PlaceholderGraceSec = 90.0;

	public static async Task<Endpoint> FindEndpointAsync(string ip, TimeSpan maxWait, CancellationToken ct)
	{
		if (!PrinterNetScanLogic.IsValidIPv4(ip))
		{
			return null;
		}
		TaskCompletionSource<Endpoint> tcs = new TaskCompletionSource<Endpoint>(TaskCreationOptions.RunContinuationsAsynchronously);
		DeviceWatcher w = DeviceInformation.CreateWatcher(PrinterNetScanLogic.WsdAepSelector(), AepProps, DeviceInformationKind.AssociationEndpoint);
		w.Added += (DeviceWatcher s, DeviceInformation d) =>
		{
			try
			{
				if (Matches(d, ip))
				{
					tcs.TrySetResult(ToEndpoint(d));
				}
			}
			catch
			{
			}
		};
		w.EnumerationCompleted += (DeviceWatcher s, object o) =>
		{
			Task.Delay(8000).ContinueWith((Task _) => tcs.TrySetResult(null));
		};
		w.Stopped += (DeviceWatcher s, object o) =>
		{
			tcs.TrySetResult(null);
		};
		try
		{
			w.Start();
			using (ct.Register(() =>
			{
				tcs.TrySetCanceled();
			}))
			{
				Task task = await Task.WhenAny(tcs.Task, Task.Delay(maxWait)).ConfigureAwait(continueOnCapturedContext: false);
				ct.ThrowIfCancellationRequested();
				return (task == tcs.Task && tcs.Task.Status == TaskStatus.RanToCompletion) ? tcs.Task.Result : null;
			}
		}
		finally
		{
			try
			{
				if (w.Status == DeviceWatcherStatus.Started || w.Status == DeviceWatcherStatus.EnumerationCompleted)
				{
					w.Stop();
				}
			}
			catch
			{
			}
		}
	}

	private static bool Matches(DeviceInformation d, string ip)
	{
		d.Properties.TryGetValue("System.Devices.IpAddress", out var value);
		d.Properties.TryGetValue("System.Devices.Aep.DeviceAddress", out var value2);
		IEnumerable<string> ipAddresses;
		if (value is string[] array)
		{
			ipAddresses = array;
		}
		else
		{
			ipAddresses = ((!(value is string text)) ? null : new string[1] { text });
		}
		return PrinterNetScanLogic.AepMatchesIp(ipAddresses, value2 as string, ip);
	}

	private static Endpoint ToEndpoint(DeviceInformation d)
	{
		d.Properties.TryGetValue("System.Devices.Aep.ContainerId", out var value);
		Endpoint endpoint = new Endpoint();
		endpoint.Id = d.Id;
		endpoint.Name = d.Name ?? "";
		endpoint.ContainerId = ((value is Guid guid) ? guid.ToString("D") : (value?.ToString() ?? "").Trim(new char[2] { '{', '}' }));
		endpoint.IsPaired = d.Pairing.IsPaired;
		endpoint.CanPair = d.Pairing.CanPair;
		return endpoint;
	}

	public static async Task<QueueState> ReadQueueStateAsync(string containerId)
	{
		QueueState st = new QueueState();
		if (!Guid.TryParse(containerId ?? "", out var result))
		{
			return st;
		}
		foreach (DeviceInformation item in await DeviceInformation.FindAllAsync("System.Devices.ContainerId:=\"{" + result.ToString("D") + "}\"", new string[2] { "{a8b865dd-2e3d-4094-ad97-e593a70c75d6} 4", "{a8b865dd-2e3d-4094-ad97-e593a70c75d6} 5" }, DeviceInformationKind.Device).AsTask().ConfigureAwait(continueOnCapturedContext: false))
		{
			string text = PrinterNetScanLogic.WsdPortFromInstanceId(item.Id);
			if (text.Length != 0)
			{
				st.NodeId = item.Id;
				st.PortName = text;
				item.Properties.TryGetValue("{a8b865dd-2e3d-4094-ad97-e593a70c75d6} 5", out var value);
				item.Properties.TryGetValue("{a8b865dd-2e3d-4094-ad97-e593a70c75d6} 4", out var value2);
				st.NodeInf = (value as string) ?? "";
				st.NodeDesc = (value2 as string) ?? "";
				break;
			}
		}
		if (st.PortName.Length > 0)
		{
			try
			{
				using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name, DriverName, PortName FROM Win32_Printer");
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementObject item2 in managementObjectCollection)
				{
					using (item2)
					{
						if (!string.Equals(((item2["PortName"] as string) ?? "").Trim(), st.PortName, StringComparison.OrdinalIgnoreCase))
						{
							continue;
						}
						st.QueueName = (item2["Name"] as string) ?? "";
						st.QueueDriver = (item2["DriverName"] as string) ?? "";
						break;
					}
				}
			}
			catch
			{
			}
		}
		return st;
	}

	public static async Task<Result> PairAndWaitAsync(string ip, TimeSpan timeout, IProgress<string> progress, Action<string> log, CancellationToken ct)
	{
		Result res = new Result();
		Stopwatch total = Stopwatch.StartNew();
		Endpoint ep = null;
		bool paired = false;
		Result result;
		try
		{
			_ = 9;
			try
			{
				Say("Tìm máy in WSD " + ip + " qua Windows…");
				ep = await FindEndpointAsync(ip, TimeSpan.FromSeconds(25L), ct).ConfigureAwait(continueOnCapturedContext: false);
				DeviceInformation di;
				if (ep == null)
				{
					res.Message = "Windows không thấy máy in WSD ở " + ip + " (máy in tắt WSD / khác mạng / tường lửa chặn WSD 3702).";
					Log(res.Message);
					result = res;
				}
				else
				{
					res.EndpointFound = true;
					res.EndpointName = ep.Name;
					Log("Endpoint WSD " + ip + ": “" + ep.Name + "” id=" + ep.Id + " container=" + ep.ContainerId + " paired=" + ep.IsPaired + " canPair=" + ep.CanPair);
					di = await DeviceInformation.CreateFromIdAsync(ep.Id, AepProps, DeviceInformationKind.AssociationEndpoint).AsTask(ct).ConfigureAwait(continueOnCapturedContext: false);
					if (!di.Pairing.IsPaired)
					{
						goto IL_0541;
					}
					QueueState queueState = await ReadQueueStateAsync(ep.ContainerId).ConfigureAwait(continueOnCapturedContext: false);
					if (!queueState.HasRealQueue)
					{
						Log("Endpoint đã ghép nhưng chưa có hàng đợi → gỡ ghép rồi ghép lại.");
						try
						{
							await di.Pairing.UnpairAsync().AsTask(ct).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (OperationCanceledException)
						{
							throw;
						}
						catch
						{
						}
						di = await DeviceInformation.CreateFromIdAsync(ep.Id, AepProps, DeviceInformationKind.AssociationEndpoint).AsTask(ct).ConfigureAwait(continueOnCapturedContext: false);
						goto IL_0541;
					}
					res.Ok = true;
					res.AlreadyInstalled = true;
					res.QueueName = queueState.QueueName;
					res.DriverName = queueState.QueueDriver;
					res.PortName = queueState.PortName;
					res.Message = "Máy in đã được ghép sẵn: “" + queueState.QueueName + "” (driver “" + queueState.QueueDriver + "”).";
					result = res;
				}
				goto end_IL_009f;
				IL_0541:
				if (!di.Pairing.CanPair)
				{
					res.Message = "Windows báo không ghép được máy in WSD này (CanPair = false).";
					Log(res.Message);
					result = res;
				}
				else
				{
					Say("Đang ghép máy in qua Windows (WSD)…");
					Stopwatch sw = Stopwatch.StartNew();
					DeviceInformationCustomPairing custom = di.Pairing.Custom;
					custom.PairingRequested += (DeviceInformationCustomPairing s, DevicePairingRequestedEventArgs e) =>
					{
						if (e.PairingKind == DevicePairingKinds.ConfirmOnly)
						{
							e.Accept();
						}
					};
					DevicePairingResultStatus status = (await custom.PairAsync(DevicePairingKinds.ConfirmOnly, DevicePairingProtectionLevel.None).AsTask(ct).ConfigureAwait(continueOnCapturedContext: false)).Status;
					if (status != DevicePairingResultStatus.Paired && status != DevicePairingResultStatus.AlreadyPaired)
					{
						Log("Custom PairAsync(ConfirmOnly) = " + status.ToString() + " → thử PairAsync thường.");
						status = (await (await DeviceInformation.CreateFromIdAsync(ep.Id, AepProps, DeviceInformationKind.AssociationEndpoint).AsTask(ct).ConfigureAwait(continueOnCapturedContext: false)).Pairing.PairAsync(DevicePairingProtectionLevel.None).AsTask(ct).ConfigureAwait(continueOnCapturedContext: false)).Status;
					}
					res.PairStatus = status.ToString();
					res.PairSeconds = sw.Elapsed.TotalSeconds;
					Log("Ghép WSD " + ip + ": " + status.ToString() + " sau " + res.PairSeconds.ToString("0.0") + " s.");
					if (status != DevicePairingResultStatus.Paired && status != DevicePairingResultStatus.AlreadyPaired)
					{
						res.Message = "Windows không ghép được máy in (" + status.ToString() + ").";
						result = res;
					}
					else
					{
						paired = true;
						Stopwatch wait = Stopwatch.StartNew();
						double placeholderSince = -1.0;
						while (true)
						{
							await Task.Delay(3000, ct).ConfigureAwait(continueOnCapturedContext: false);
							QueueState queueState2;
							try
							{
								queueState2 = await ReadQueueStateAsync(ep.ContainerId).ConfigureAwait(continueOnCapturedContext: false);
							}
							catch (Exception ex2)
							{
								Log("Đọc trạng thái hàng đợi lỗi: " + ex2.Message);
								queueState2 = new QueueState();
							}
							double totalSeconds = wait.Elapsed.TotalSeconds;
							if (queueState2.IsPlaceholder && !queueState2.HasRealQueue)
							{
								if (placeholderSince < 0.0)
								{
									placeholderSince = totalSeconds;
								}
							}
							else
							{
								placeholderSince = -1.0;
							}
							switch (PrinterNetScanLogic.WsdWaitStep(totalSeconds, queueState2.HasRealQueue, (placeholderSince < 0.0) ? (-1.0) : (totalSeconds - placeholderSince), 90.0, timeout.TotalSeconds))
							{
							case PrinterNetScanLogic.WsdWaitOutcome.QueueReady:
								res.Ok = true;
								res.QueueName = queueState2.QueueName;
								res.DriverName = queueState2.QueueDriver;
								res.PortName = queueState2.PortName;
								res.Message = "Windows đã cài máy in qua WSD: “" + queueState2.QueueName + "”, driver “" + queueState2.QueueDriver + "” (cổng " + queueState2.PortName + ", " + totalSeconds.ToString("0") + " s sau khi ghép).";
								Log(res.Message);
								result = res;
								goto end_IL_0887;
							case PrinterNetScanLogic.WsdWaitOutcome.NoDriver:
								res.NoDriver = true;
								res.Message = "Windows Update không có driver cho máy in này — Windows chỉ gán “Generic printer device” (" + queueState2.NodeInf + "), không tạo máy in.";
								Log(res.Message + " Nút " + queueState2.NodeId);
								result = res;
								goto end_IL_0887;
							case PrinterNetScanLogic.WsdWaitOutcome.Timeout:
								res.TimedOut = true;
								res.Message = "Đã ghép nhưng sau " + timeout.TotalMinutes.ToString("0.#") + " phút Windows vẫn chưa tạo máy in (chưa tải được driver từ Windows Update).";
								Log(res.Message + " Nút=" + (queueState2.NodeId ?? "(chưa có)") + " inf=" + queueState2.NodeInf + " hàng đợi=" + (queueState2.QueueName ?? "(không)") + " driver=" + queueState2.QueueDriver);
								result = res;
								goto end_IL_0887;
							default:
							{
								string m;
								if (queueState2.NodeId == null)
								{
									m = "Đã ghép WSD — Windows đang tạo thiết bị máy in… " + totalSeconds.ToString("0") + " s";
								}
								else
								{
									m = (queueState2.IsPlaceholder ? ("Đã ghép WSD — Windows đang tìm driver trên Windows Update… " + totalSeconds.ToString("0") + " s") : ("Đã ghép WSD — Windows đang cài driver… " + totalSeconds.ToString("0") + " s"));
								}
								Say(m);
								break;
							}
							}
							continue;
							end_IL_0887:
							break;
						}
					}
				}
				end_IL_009f:;
			}
			catch (OperationCanceledException)
			{
				res.Canceled = true;
				res.Message = "Đã hủy ghép WSD.";
				result = res;
			}
			catch (Exception ex4)
			{
				res.Message = "Ghép WSD lỗi: " + ex4.Message;
				Log(res.Message + " (" + ex4.GetType().Name + " 0x" + ex4.HResult.ToString("X8") + ")");
				result = res;
			}
		}
		finally
		{
			res.TotalSeconds = total.Elapsed.TotalSeconds;
			if (paired && !res.Ok && ep != null)
			{
				try
				{
					Log("Gỡ ghép WSD " + ip + " (không có hàng đợi): " + (await (await DeviceInformation.CreateFromIdAsync(ep.Id, AepProps, DeviceInformationKind.AssociationEndpoint).AsTask().ConfigureAwait(continueOnCapturedContext: false)).Pairing.UnpairAsync().AsTask().ConfigureAwait(continueOnCapturedContext: false)).Status);
				}
				catch (Exception ex5)
				{
					Log("Gỡ ghép WSD " + ip + " lỗi: " + ex5.Message);
				}
			}
		}
		return result;
		void Log(string obj2)
		{
			try
			{
				log?.Invoke(obj2);
			}
			catch
			{
			}
		}
		void Say(string value)
		{
			try
			{
				progress?.Report(value);
			}
			catch
			{
			}
		}
	}
}
