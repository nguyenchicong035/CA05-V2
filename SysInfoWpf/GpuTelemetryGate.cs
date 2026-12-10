namespace SysInfoWpf;

internal sealed class GpuTelemetryGate
{
	private readonly int _enterIdleMs;

	private readonly int _resumeMs;

	private long _idleSinceMs = -1L;

	private long _busySinceMs = -1L;

	public bool Decided { get; private set; }

	public bool Suspended { get; private set; }

	public GpuTelemetryGate(int enterIdleMs, int resumeMs)
	{
		_enterIdleMs = enterIdleMs;
		_resumeMs = resumeMs;
	}

	public bool Update(bool idle, long nowMs)
	{
		bool suspended = Suspended;
		if (!Decided)
		{
			Decided = true;
			Suspended = idle;
			_idleSinceMs = -1L;
			_busySinceMs = -1L;
			return Suspended != suspended;
		}
		if (!Suspended)
		{
			_busySinceMs = -1L;
			if (idle)
			{
				if (_idleSinceMs < 0)
				{
					_idleSinceMs = nowMs;
				}
				else if (nowMs - _idleSinceMs >= _enterIdleMs)
				{
					Suspended = true;
					_idleSinceMs = -1L;
				}
			}
			else
			{
				_idleSinceMs = -1L;
			}
		}
		else
		{
			_idleSinceMs = -1L;
			if (!idle)
			{
				if (_busySinceMs < 0)
				{
					_busySinceMs = nowMs;
				}
				else if (nowMs - _busySinceMs >= _resumeMs)
				{
					Suspended = false;
					_busySinceMs = -1L;
				}
			}
			else
			{
				_busySinceMs = -1L;
			}
		}
		return Suspended != suspended;
	}
}
