using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

internal static class DmlMatMulCore
{
	internal struct DmlTensorDesc
	{
		public int Type;

		public nint Desc;
	}

	internal struct DmlBufferTensorDesc
	{
		public int DataType;

		public int Flags;

		public uint DimensionCount;

		public nint Sizes;

		public nint Strides;

		public ulong TotalTensorSizeInBytes;

		public uint GuaranteedBaseOffsetAlignment;
	}

	internal struct DmlOperatorDesc
	{
		public int Type;

		public nint Desc;
	}

	internal struct DmlGemmOperatorDesc
	{
		public nint ATensor;

		public nint BTensor;

		public nint CTensor;

		public nint OutputTensor;

		public int TransA;

		public int TransB;

		public float Alpha;

		public float Beta;

		public nint FusedActivation;
	}

	internal struct DmlBindingTableDesc
	{
		public nint Dispatchable;

		public ulong CpuHandle;

		public ulong GpuHandle;

		public uint SizeInDescriptors;
	}

	internal struct DmlBufferBinding
	{
		public nint Buffer;

		public ulong Offset;

		public ulong SizeInBytes;
	}

	internal struct DmlBindingDesc
	{
		public int Type;

		public nint Desc;
	}

	internal struct DmlBindingProperties
	{
		public uint RequiredDescriptorCount;

		public ulong TemporaryResourceSize;

		public ulong PersistentResourceSize;
	}

	internal struct D3D12DescriptorHeapDesc
	{
		public int Type;

		public uint NumDescriptors;

		public int Flags;

		public uint NodeMask;
	}

	internal struct D3D12Range
	{
		public ulong Begin;

		public ulong End;
	}

	internal struct D3D12ResourceBarrier
	{
		public int Type;

		public int Flags;

		public nint Resource;

		public uint Subresource;

		public int StateBefore;

		public int StateAfter;
	}

	internal const string MatMulCheckTitle = "Nhân ma trận DirectML (GEMM) đối chiếu CPU";

	internal static readonly Guid IID_IDMLOperator = new Guid("26caae7a-3081-4633-9581-226fbe57695d");

	internal static readonly Guid IID_IDMLCompiledOperator = new Guid("6b15e56a-bf5c-4902-92d8-da3a650afea4");

	internal static readonly Guid IID_IDMLOperatorInitializer = new Guid("427c1113-435c-469c-8676-4d5dd072f813");

	internal static readonly Guid IID_IDMLCommandRecorder = new Guid("e6857a76-2e3e-4fdd-bff4-5d2ba10fb453");

	internal static readonly Guid IID_IDMLBindingTable = new Guid("29c687dc-de74-4e3b-ab00-1168f2fc3cfc");

	internal static readonly Guid IID_ID3D12DescriptorHeap = new Guid("8efb471d-616c-4f49-90f7-127bb763fa51");

	internal const int DML_OPERATOR_GEMM = 54;

	internal const int DML_TENSOR_DATA_TYPE_FLOAT32 = 1;

	internal const int DML_TENSOR_TYPE_BUFFER = 1;

	internal const int DML_BINDING_TYPE_NONE = 0;

	internal const int DML_BINDING_TYPE_BUFFER = 1;

	internal const int DML_EXECUTION_FLAG_NONE = 0;

	internal const int DML_EXECUTION_FLAG_ALLOW_HALF_PRECISION = 1;

	internal const int DML_EXECUTION_FLAG_DISABLE_META_COMMANDS = 2;

	internal const int DML_EXECUTION_FLAG_DESCRIPTORS_VOLATILE = 4;

	internal const int DML_TENSOR_FLAG_NONE = 0;

	internal const int DML_MATRIX_TRANSFORM_NONE = 0;

	internal const int DML_MATRIX_TRANSFORM_TRANSPOSE = 1;

	internal const int SLOT_IDMLDEVICE_CHECK_FEATURE_SUPPORT = 7;

	internal const int SLOT_IDMLDEVICE_CREATE_OPERATOR = 8;

	internal const int SLOT_IDMLDEVICE_COMPILE_OPERATOR = 9;

	internal const int SLOT_IDMLDEVICE_CREATE_OPERATOR_INITIALIZER = 10;

	internal const int SLOT_IDMLDEVICE_CREATE_COMMAND_RECORDER = 11;

	internal const int SLOT_IDMLDEVICE_CREATE_BINDING_TABLE = 12;

	internal const int SLOT_IDMLDISPATCHABLE_GET_BINDING_PROPERTIES = 8;

	internal const int SLOT_IDMLBINDINGTABLE_BIND_INPUTS = 8;

	internal const int SLOT_IDMLBINDINGTABLE_BIND_OUTPUTS = 9;

	internal const int SLOT_IDMLBINDINGTABLE_BIND_TEMPORARY_RESOURCE = 10;

	internal const int SLOT_IDMLBINDINGTABLE_BIND_PERSISTENT_RESOURCE = 11;

	internal const int SLOT_IDMLCOMMANDRECORDER_RECORD_DISPATCH = 8;

	internal const int D3D12_HEAP_TYPE_DEFAULT = 1;

	internal const int D3D12_HEAP_TYPE_UPLOAD = 2;

	internal const int D3D12_HEAP_TYPE_READBACK = 3;

	internal const int D3D12_RESOURCE_STATE_COMMON = 0;

	internal const int D3D12_RESOURCE_STATE_UNORDERED_ACCESS = 8;

	internal const int D3D12_RESOURCE_STATE_COPY_DEST = 1024;

	internal const int D3D12_RESOURCE_STATE_COPY_SOURCE = 2048;

	internal const int D3D12_RESOURCE_STATE_GENERIC_READ = 2755;

	internal const int D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV = 0;

	internal const int D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE = 1;

	internal const int D3D12_RESOURCE_BARRIER_TYPE_TRANSITION = 0;

	internal const uint D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES = uint.MaxValue;

	internal static bool DmlMatMulIidsReady
	{
		get
		{
			if (IID_IDMLOperator != Guid.Empty && IID_IDMLCompiledOperator != Guid.Empty && IID_IDMLOperatorInitializer != Guid.Empty && IID_IDMLCommandRecorder != Guid.Empty && IID_IDMLBindingTable != Guid.Empty)
			{
				return IID_ID3D12DescriptorHeap != Guid.Empty;
			}
			return false;
		}
	}

	internal static void MatMulFillInputs(float[] a, float[] b, float[] c, int m, int n, int k)
	{
		for (int i = 0; i < m; i++)
		{
			for (int j = 0; j < k; j++)
			{
				a[i * k + j] = (float)Math.Sin((double)i * 0.7 + (double)j * 0.3);
			}
		}
		for (int l = 0; l < k; l++)
		{
			for (int num = 0; num < n; num++)
			{
				b[l * n + num] = (float)Math.Cos((double)l * 0.5 + (double)num * 0.9);
			}
		}
		for (int num2 = 0; num2 < m; num2++)
		{
			for (int num3 = 0; num3 < n; num3++)
			{
				c[num2 * n + num3] = (float)(0.1 * Math.Sin(num2 + num3));
			}
		}
	}

	internal static void CpuGemm(float[] a, float[] b, float[] c, float[] output, int m, int n, int k, float alpha, float beta)
	{
		for (int i = 0; i < m; i++)
		{
			for (int j = 0; j < n; j++)
			{
				double num = 0.0;
				for (int l = 0; l < k; l++)
				{
					num += (double)a[i * k + l] * (double)b[l * n + j];
				}
				output[i * n + j] = (float)((double)alpha * num + (double)(beta * c[i * n + j]));
			}
		}
	}

	internal static bool MatMulWithinTolerance(float[] gpu, float[] cpu, out double maxAbsError)
	{
		maxAbsError = 0.0;
		bool result = true;
		for (int i = 0; i < gpu.Length; i++)
		{
			double num = Math.Abs((double)gpu[i] - (double)cpu[i]);
			if (double.IsNaN(num))
			{
				result = false;
				maxAbsError = double.PositiveInfinity;
				continue;
			}
			if (num > maxAbsError)
			{
				maxAbsError = num;
			}
			if (num > 0.01 + 0.01 * Math.Abs((double)cpu[i]))
			{
				result = false;
			}
		}
		return result;
	}

	internal static void AddDmlSkipText(List<NpuCheck> checks, string detail)
	{
		checks.Add(new NpuCheck("Nhân ma trận DirectML (GEMM) đối chiếu CPU", NpuCheckState.Skip, detail));
	}

	internal static void AddDmlSkip(List<NpuCheck> checks, string step, int hr)
	{
		AddDmlSkipText(checks, "Bỏ qua - bước " + step + " thất bại (HRESULT 0x" + hr.ToString("X8", CultureInfo.InvariantCulture) + ")");
	}
}
