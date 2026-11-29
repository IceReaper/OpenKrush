// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using OpenRA.Traits;

namespace OpenRA.ParallelPerformance;

public static class ParallelSyncHash
{
	public static int MinimumActors = 1024;

	public static int MaximumConcurrency = 0;

	public static int ParallelCalls;

	public static int SerialCalls;

	public static int CachedSerialCalls;

	public static int CacheBuilds;

	private static readonly ConditionalWeakTable<World, SyncBatch> batches = new ConditionalWeakTable<World, SyncBatch>();

	private static readonly ConditionalWeakTable<World, SyncBatch>.CreateValueCallback create = Create;

	private static readonly Dictionary<Type, bool> safeTypes = new Dictionary<Type, bool>();

	private static readonly ConditionalWeakTable<Actor.SyncHash[], SyncAudit> audits = new ConditionalWeakTable<Actor.SyncHash[], SyncAudit>();

	private static readonly ConditionalWeakTable<Actor.SyncHash[], SyncAudit>.CreateValueCallback createAudit = CreateAudit;

	private static Type bodyType;

	private static Func<object, bool> bodyReady;

	public static int round14RosterUpdates;

	public static int round14BaseRefreshes;

	public static int round14ColdGroups;

	public static int round14UnsupportedFallbacks;

	private static SyncBatch Create(World world)
	{
		return new SyncBatch();
	}

	private static SyncAudit CreateAudit(Actor.SyncHash[] hashes)
	{
		return new SyncAudit();
	}

	private static int GroupStatus(Actor.SyncHash[] hashes)
	{
		SyncAudit value = audits.GetValue(hashes, createAudit);
		if (value.State != 0)
		{
			return value.State;
		}
		for (int i = 0; i < hashes.Length; i++)
		{
			Actor.SyncHash syncHash = hashes[i];
			Type type = syncHash.Trait.GetType();
			if (!IsSafe(type))
			{
				value.State = -1;
				return -1;
			}
			if (type == bodyType && !bodyReady(syncHash.Trait))
			{
				return 0;
			}
		}
		value.State = 1;
		return 1;
	}

	private static bool IsValue(Type t)
	{
		if (!(t == typeof(int)) && !(t == typeof(bool)) && !(t == typeof(int2)) && !(t == typeof(CPos)) && !(t == typeof(CVec)) && !(t == typeof(WDist)) && !(t == typeof(WPos)) && !(t == typeof(WVec)) && !(t == typeof(WAngle)) && !(t == typeof(WRot)) && !(t == typeof(Actor)))
		{
			return t == typeof(Player);
		}
		return true;
	}

	private static bool DirectGetter(MethodInfo method)
	{
		if (method == null || (method.IsVirtual && !method.IsFinal))
		{
			return false;
		}
		MethodBody methodBody = method.GetMethodBody();
		if (methodBody == null || methodBody.ExceptionHandlingClauses.Count != 0)
		{
			return false;
		}
		byte[] iLAsByteArray = methodBody.GetILAsByteArray();
		for (int i = 0; i < iLAsByteArray.Length; i++)
		{
			switch (iLAsByteArray[i])
			{
			case 113:
			case 123:
			case 124:
				i += 4;
				break;
			default:
				return false;
			case 0:
			case 2:
			case 42:
				break;
			}
		}
		return true;
	}

	private static bool AuditedGetter(MethodInfo method)
	{
		if (method == null || (method.IsVirtual && !method.IsFinal))
		{
			return false;
		}
		Type declaringType = method.DeclaringType;
		if (declaringType?.Assembly.GetName().Name != "OpenRA.Mods.Common")
		{
			return false;
		}
		if (declaringType.FullName == "OpenRA.Mods.Common.Traits.MissionObjectives" && method.Name == "get_ObjectivesHash")
		{
			return GetterProofs.MatchObjectives(method);
		}
		if (declaringType.FullName != "OpenRA.Mods.Common.Traits.BodyOrientation" || method.Name != "get_QuantizedFacings")
		{
			return false;
		}
		FieldInfo field = declaringType.GetField("quantizedFacings", BindingFlags.Instance | BindingFlags.NonPublic);
		if (field == null || field.FieldType != typeof(Lazy<int>) || !field.IsInitOnly || !GetterProofs.MatchFacings(method, field))
		{
			return false;
		}
		DynamicMethod dynamicMethod = new DynamicMethod("ReadBodyOrientationReady", typeof(bool), new Type[1] { typeof(object) }, declaringType, skipVisibility: true);
		ILGenerator iLGenerator = dynamicMethod.GetILGenerator();
		iLGenerator.Emit(OpCodes.Ldarg_0);
		iLGenerator.Emit(OpCodes.Castclass, declaringType);
		iLGenerator.Emit(OpCodes.Ldfld, field);
		iLGenerator.Emit(OpCodes.Callvirt, typeof(Lazy<int>).GetProperty("IsValueCreated").GetMethod);
		iLGenerator.Emit(OpCodes.Ret);
		bodyReady = (Func<object, bool>)dynamicMethod.CreateDelegate(typeof(Func<object, bool>));
		bodyType = declaringType;
		return true;
	}

	private static bool IsSafe(Type type)
	{
		if (safeTypes.TryGetValue(type, out var value))
		{
			return value;
		}
		value = true;
		FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (FieldInfo fieldInfo in fields)
		{
			if (fieldInfo.IsDefined(typeof(SyncAttribute), inherit: true) && !IsValue(fieldInfo.FieldType) && !Round12IsAuditedGroundTarget(type, fieldInfo))
			{
				value = false;
			}
		}
		PropertyInfo[] properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (PropertyInfo propertyInfo in properties)
		{
			if (propertyInfo.IsDefined(typeof(SyncAttribute), inherit: true) && (!IsValue(propertyInfo.PropertyType) || (!DirectGetter(propertyInfo.GetGetMethod(nonPublic: true)) && !AuditedGetter(propertyInfo.GetGetMethod(nonPublic: true)))))
			{
				value = false;
			}
		}
		safeTypes.Add(type, value);
		return value;
	}

	public static SyncBatch LastBatch(World world)
	{
		return batches.GetValue(world, create);
	}

	public static void Invalidate(World world)
	{
		if (batches.TryGetValue(world, out var value))
		{
			value.Dirty = true;
			value.round14BaseDirty = true;
		}
	}

	public static int Compute(World world)
	{
		if (world.Actors.Count() < MinimumActors)
		{
			SerialCalls++;
			return world.SerialSyncHash();
		}
		SyncBatch value = batches.GetValue(world, create);
		if (Interlocked.CompareExchange(ref value.InUse, 1, 0) != 0)
		{
			SerialCalls++;
			return world.SerialSyncHash();
		}
		try
		{
			if (!Round14RefreshRoster(world, value) || !value.Supported)
			{
				round14UnsupportedFallbacks++;
				SerialCalls++;
				return world.SerialSyncHash();
			}
			int num = Math.Max(1, Environment.ProcessorCount);
			if (MaximumConcurrency > 0)
			{
				num = Math.Min(num, MaximumConcurrency);
			}
			bool ranParallel = false;
			int num2 = value.BaseHash;
			int start = 0;
			if (value.round14Cold != 0)
			{
				for (int i = 0; i < value.Count; i++)
				{
					if (value.Groups[i].round14Audit == 0)
					{
						num2 += value.Round14RunRange(start, i, num, ref ranParallel);
						num2 += value.Round14HashRange(i, i + 1);
						value.Round14SetStatus(i, GroupStatus(value.Groups[i].Hashes));
						round14ColdGroups++;
						start = i + 1;
					}
				}
			}
			num2 += value.Round14RunRange(start, value.Count, num, ref ranParallel);
			int nextIndex = value.NextIndex;
			foreach (ISync syncedEffect in world.SyncedEffects)
			{
				num2 += nextIndex++ * Sync.Hash(syncedEffect);
			}
			num2 += world.SharedRandom.Last;
			Player[] players = world.Players;
			foreach (Player player in players)
			{
				if (player.UnlockedRenderPlayer)
				{
					num2 += Sync.HashPlayer(player);
				}
			}
			if (ranParallel)
			{
				ParallelCalls++;
			}
			else
			{
				value.SizeChunks(1);
				CachedSerialCalls++;
			}
			return num2;
		}
		finally
		{
			Volatile.Write(ref value.InUse, 0);
		}
	}

	private static bool Round12IsAuditedGroundTarget(Type type, FieldInfo field)
	{
		if (type.FullName == "OpenRA.Mods.Common.Traits.AttackBomber" && type.Assembly.GetName().Name == "OpenRA.Mods.Common" && field.DeclaringType == type && field.IsPrivate && field.FieldType == typeof(Target))
		{
			return field.Name == "target";
		}
		return false;
	}

	internal static void Round14WorldChanged(World world)
	{
		if (batches.TryGetValue(world, out var value))
		{
			value.round14BaseDirty = true;
		}
	}

	internal static void Round14TraitAdded(Actor actor, object trait)
	{
		if (trait is ISync)
		{
			Round14QueueTraitChange(actor, present: true);
		}
	}

	internal static void Round14TraitRemoved(Actor actor)
	{
		Round14QueueTraitChange(actor, present: false);
	}

	private static void Round14QueueTraitChange(Actor actor, bool present)
	{
		if (batches.TryGetValue(actor.World, out var value) && !value.Dirty)
		{
			SyncBatch syncBatch = value;
			if (syncBatch.round14Changes == null)
			{
				syncBatch.round14Changes = new Dictionary<uint, (Actor, bool)>();
			}
			value.round14Changes[actor.ActorID] = (actor, present);
		}
	}

	private static bool Round14RefreshRoster(World world, SyncBatch batch)
	{
		int num = batch.Count;
		if (batch.Dirty)
		{
			CacheBuilds++;
			batch.Round14ResetRoster();
			foreach (Actor item in world.ActorsHavingTrait<ISync>())
			{
				Actor.SyncHash[] syncHashes = item.SyncHashes;
				if (syncHashes == null)
				{
					return false;
				}
				batch.Round14SetGroup(item.ActorID, syncHashes, GroupStatus(syncHashes));
			}
			batch.round14Changes?.Clear();
			batch.Dirty = false;
			batch.round14BaseDirty = true;
			num = 0;
		}
		else
		{
			Dictionary<uint, (Actor, bool)> round14Changes = batch.round14Changes;
			if (round14Changes != null && round14Changes.Count > 0)
			{
				foreach (var value in round14Changes.Values)
				{
					Actor.SyncHash[] array = (value.Item2 ? value.Item1.SyncHashes : null);
					if (value.Item2 && array == null)
					{
						batch.Dirty = true;
						return false;
					}
					int val = batch.Round14SetGroup(value.Item1.ActorID, array, (array != null) ? GroupStatus(array) : 0);
					num = Math.Min(num, val);
					round14RosterUpdates++;
				}
				round14Changes.Clear();
			}
		}
		if (batch.round14BaseDirty)
		{
			batch.Round14RefreshBase(world);
			round14BaseRefreshes++;
		}
		batch.Round14Reindex(num);
		batch.Supported = batch.round14Unsafe == 0;
		return true;
	}
}
