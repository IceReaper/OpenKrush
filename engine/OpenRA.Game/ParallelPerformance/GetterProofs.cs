// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Reflection;

namespace OpenRA.ParallelPerformance;

internal static class GetterProofs
{
	private const string Objectives = "FgoCe+APAARvOQoACgsrFhIBKDoKAAoMBgh72A8ABCglAwArYQoSASg8CgAKLeHeDhIB/hZGAwAbbysAAArcBio=";

	private const string Facings = "AnvPBQAEb3oFAAoq";

	internal static bool MatchObjectives(MethodInfo method)
	{
		Type declaringType = method.DeclaringType;
		Type type = declaringType.Assembly.GetType("OpenRA.Mods.Common.Traits.MissionObjective");
		Type type2 = declaringType.Assembly.GetType("OpenRA.Mods.Common.Traits.ObjectiveState");
		if (type == null || type2 == null || !type2.IsEnum || method.ReturnType != typeof(int))
		{
			return false;
		}
		Type type3 = typeof(List<>).MakeGenericType(type);
		FieldInfo field = declaringType.GetField("objectives", BindingFlags.Instance | BindingFlags.NonPublic);
		FieldInfo field2 = type.GetField("State", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (field?.FieldType != type3 || field2?.FieldType != type2)
		{
			return false;
		}
		MethodInfo method2 = type3.GetMethod("GetEnumerator", Type.EmptyTypes);
		Type returnType = method2.ReturnType;
		MethodBody methodBody = method.GetMethodBody();
		if (methodBody == null || methodBody.LocalVariables.Count != 3 || methodBody.ExceptionHandlingClauses.Count != 1 || !methodBody.InitLocals)
		{
			return false;
		}
		ExceptionHandlingClause exceptionHandlingClause = methodBody.ExceptionHandlingClauses[0];
		if (exceptionHandlingClause.Flags != ExceptionHandlingClauseOptions.Finally || exceptionHandlingClause.TryOffset != 14 || exceptionHandlingClause.TryLength != 35 || exceptionHandlingClause.HandlerOffset != 49 || exceptionHandlingClause.HandlerLength != 14)
		{
			return false;
		}
		if (methodBody.LocalVariables[0].LocalType != typeof(int) || methodBody.LocalVariables[1].LocalType != returnType || methodBody.LocalVariables[2].LocalType != type)
		{
			return false;
		}
		return Match(method, methodBody, "FgoCe+APAARvOQoACgsrFhIBKDoKAAoMBgh72A8ABCglAwArYQoSASg8CgAKLeHeDhIB/hZGAwAbbysAAArcBio=", new (int, MemberInfo)[8]
		{
			(4, field),
			(9, method2),
			(19, returnType.GetProperty("Current").GetMethod),
			(27, field2),
			(32, typeof(Sync).GetMethod("HashUsingHashCode").MakeGenericMethod(type2)),
			(41, returnType.GetMethod("MoveNext", Type.EmptyTypes)),
			(53, returnType),
			(58, typeof(IDisposable).GetMethod("Dispose"))
		});
	}

	internal static bool MatchFacings(MethodInfo method, FieldInfo field)
	{
		MethodBody methodBody = method.GetMethodBody();
		if (method.ReturnType == typeof(int) && methodBody != null && methodBody.LocalVariables.Count == 0 && methodBody.ExceptionHandlingClauses.Count == 0)
		{
			return Match(method, methodBody, "AnvPBQAEb3oFAAoq", new (int, MemberInfo)[2]
			{
				(2, field),
				(7, typeof(Lazy<int>).GetProperty("Value").GetMethod)
			});
		}
		return false;
	}

	private static bool Match(MethodInfo method, MethodBody body, string reference, (int, MemberInfo)[] operands)
	{
		byte[] iLAsByteArray = body.GetILAsByteArray();
		byte[] array = Convert.FromBase64String(reference);
		if (iLAsByteArray == null || iLAsByteArray.Length != array.Length)
		{
			return false;
		}
		try
		{
			for (int i = 0; i < operands.Length; i++)
			{
				(int, MemberInfo) tuple = operands[i];
				int item = tuple.Item1;
				int metadataToken = iLAsByteArray[item] | (iLAsByteArray[item + 1] << 8) | (iLAsByteArray[item + 2] << 16) | (iLAsByteArray[item + 3] << 24);
				if (!object.Equals(method.Module.ResolveMember(metadataToken), tuple.Item2))
				{
					return false;
				}
				Array.Copy(array, item, iLAsByteArray, item, 4);
			}
		}
		catch (ArgumentException)
		{
			return false;
		}
		return iLAsByteArray.AsSpan().SequenceEqual(array);
	}
}
