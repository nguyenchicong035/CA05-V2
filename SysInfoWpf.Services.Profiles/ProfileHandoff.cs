using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Profiles;

public static class ProfileHandoff
{
	public const string Command = "profile ";

	private const int MaxMessageBytes = 4096;

	private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(2L);

	public static string PipeName()
	{
		string text = Environment.UserDomainName + "\\" + Environment.UserName;
		string value = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToLowerInvariant()))).Substring(0, 16);
		return $"CA05.HNQA.LapCheck.Profile.{Process.GetCurrentProcess().SessionId}.{value}";
	}

	public static string Format(string path)
	{
		return "profile " + path;
	}

	public static bool TryParse(string message, out string path)
	{
		path = null;
		if (message == null || !message.StartsWith("profile ", StringComparison.Ordinal))
		{
			return false;
		}
		string text = message.Substring("profile ".Length).Trim();
		if (text.Length == 0 || text.Length > 1024 || text.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || text.Contains('"'))
		{
			return false;
		}
		try
		{
			if (!Path.IsPathFullyQualified(text))
			{
				return false;
			}
			text = Path.GetFullPath(text);
			string extension = Path.GetExtension(text);
			if (!extension.Equals(".json", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".qa98profile", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			if (!File.Exists(text))
			{
				return false;
			}
		}
		catch (Exception)
		{
			return false;
		}
		path = text;
		return true;
	}

	public static bool TrySend(string path, int timeoutMs = 1500, string pipeName = null)
	{
		try
		{
			using NamedPipeClientStream namedPipeClientStream = new NamedPipeClientStream(".", pipeName ?? PipeName(), PipeDirection.Out, PipeOptions.CurrentUserOnly);
			namedPipeClientStream.Connect(timeoutMs);
			byte[] bytes = Encoding.UTF8.GetBytes(Format(path));
			if (bytes.Length > 4096)
			{
				return false;
			}
			namedPipeClientStream.Write(bytes, 0, bytes.Length);
			namedPipeClientStream.Flush();
			namedPipeClientStream.WaitForPipeDrain();
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static Task Listen(Action<string> onProfile, CancellationToken ct, string pipeName = null)
	{
		string name = pipeName ?? PipeName();
		return Task.Run(async () =>
		{
			int r = default;
			while (!ct.IsCancellationRequested)
			{
				try
				{
					using NamedPipeServerStream s = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
					await s.WaitForConnectionAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
					using CancellationTokenSource rt = CancellationTokenSource.CreateLinkedTokenSource(ct);
					rt.CancelAfter(ReadTimeout);
					byte[] buf = new byte[4097];
					int n = 0;
					while (true)
					{
						bool flag = n < buf.Length;
						if (flag)
						{
							int num;
							r = (num = await s.ReadAsync(buf.AsMemory(n), rt.Token).ConfigureAwait(continueOnCapturedContext: false));
							flag = num > 0;
						}
						if (!flag)
						{
							break;
						}
						n += r;
					}
					if (n <= 4096 && TryParse(Encoding.UTF8.GetString(buf, 0, n), out var path))
					{
						onProfile(path);
					}
				}
				catch (OperationCanceledException) when (ct.IsCancellationRequested)
				{
					break;
				}
				catch (Exception)
				{
					try
					{
						await Task.Delay(500, ct).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (OperationCanceledException)
					{
						break;
					}
				}
			}
		}, CancellationToken.None);
	}
}
