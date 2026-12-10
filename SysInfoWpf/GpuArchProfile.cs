namespace SysInfoWpf;

public sealed class GpuArchProfile
{
	public string Key = string.Empty;

	public uint Vendor;

	public string Architecture = string.Empty;

	public string Die = string.Empty;

	public string Process = string.Empty;

	public string ComputeCapability;

	public int TensorGen;

	public string TensorLabel = string.Empty;

	public int RtGen;

	public string RtLabel = string.Empty;

	public string DirectX = string.Empty;

	public string Vulkan = string.Empty;

	public string OpenGl = string.Empty;

	public string OpenCl = string.Empty;

	public string Display = string.Empty;

	public string VideoEngine = string.Empty;

	public string Codecs = string.Empty;

	public string DgpuMemory = string.Empty;

	public string DgpuPcie = string.Empty;

	public string AiFrameworks = string.Empty;

	public bool IntegratedByDefault;
}
