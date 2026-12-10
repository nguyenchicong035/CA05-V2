using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace SysInfoWpf.Services;

public static class DelegateDescriber
{
	private sealed class RefEq : IEqualityComparer<object>
	{
		public static readonly RefEq I = new RefEq();

		public new bool Equals(object a, object b)
		{
			return a == b;
		}

		public int GetHashCode(object o)
		{
			return RuntimeHelpers.GetHashCode(o);
		}
	}

	private const int MaxDepth = 8;

	public static string Describe(Delegate d)
	{
		if ((object)d == null)
		{
			return "?";
		}
		HashSet<object> hashSet = new HashSet<object>(RefEq.I);
		Delegate obj = d;
		for (int i = 0; i < 8; i++)
		{
			if ((object)obj == null)
			{
				break;
			}
			if (!hashSet.Add(obj))
			{
				break;
			}
			object target = obj.Target;
			if (target == null)
			{
				return Name(obj.Method);
			}
			Type type = target.GetType();
			object obj2 = null;
			try
			{
				obj2 = type.GetField("StateMachine", BindingFlags.Instance | BindingFlags.Public)?.GetValue(target) ?? type.GetField("m_stateMachine", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(target);
			}
			catch (Exception)
			{
			}
			if (obj2 != null)
			{
				return "đoạn sau await trong " + obj2.GetType().FullName;
			}
			Delegate obj3 = null;
			FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			foreach (FieldInfo fieldInfo in fields)
			{
				if (typeof(Delegate).IsAssignableFrom(fieldInfo.FieldType))
				{
					object value;
					try
					{
						value = fieldInfo.GetValue(target);
					}
					catch (Exception)
					{
						continue;
					}
					if (value is Delegate obj4 && !hashSet.Contains(obj4))
					{
						obj3 = obj4;
						break;
					}
				}
			}
			if ((object)obj3 == null)
			{
				return Name(obj.Method);
			}
			obj = obj3;
		}
		return Name((obj ?? d).Method);
	}

	public static string Name(MethodInfo m)
	{
		if (m == null)
		{
			return "?";
		}
		Type declaringType = m.DeclaringType;
		if (declaringType != null && declaringType.IsGenericType && declaringType.Name.StartsWith("AsyncStateMachineBox", StringComparison.Ordinal))
		{
			return "đoạn sau await trong " + declaringType.GetGenericArguments()[^1].FullName;
		}
		return (declaringType?.FullName ?? "?") + "." + m.Name;
	}
}
