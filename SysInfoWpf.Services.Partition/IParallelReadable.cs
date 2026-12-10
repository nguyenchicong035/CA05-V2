namespace SysInfoWpf.Services.Partition;

public interface IParallelReadable
{
	IBlockDevice CloneReadOnly();
}
