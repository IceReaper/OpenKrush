// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Researching;

public static class ResearchCleanup
{
	private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

	private static readonly FieldInfo Target = typeof(Researches).GetField("researchingActor", Flags);

	private static readonly FieldInfo Payer = typeof(Researches).GetField("playerResources", Flags);

	private static readonly FieldInfo Developer = typeof(Researches).GetField("developerMode", Flags);

	private static readonly FieldInfo TotalCost = typeof(Researches).GetField("totalCost", Flags);

	private static readonly FieldInfo RemainingCost = typeof(Researches).GetField("remainingCost", Flags);

	private static readonly FieldInfo TotalTime = typeof(Researches).GetField("totalTime", Flags);

	private static readonly FieldInfo RemainingTime = typeof(Researches).GetField("remainingTime", Flags);

	public static bool Live(Actor actor)
	{
		if (actor != null && !actor.Disposed && !actor.IsDead)
		{
			return actor.IsInWorld;
		}
		return false;
	}

	public static bool Active(Player player, World world)
	{
		if (player == null || player.WinState == WinState.Lost)
		{
			return false;
		}
		ResearchLifecycle researchLifecycle = ((world.WorldActor == null) ? null : world.WorldActor.TraitOrDefault<ResearchLifecycle>());
		if (researchLifecycle != null)
		{
			return !researchLifecycle.IsDisconnected(player);
		}
		return true;
	}

	public static bool CanResearch(Actor lab, Actor target)
	{
		if (Live(lab) && Live(target) && Active(lab.Owner, lab.World) && Active(target.Owner, lab.World))
		{
			return lab.Owner.IsAlliedWith(target.Owner);
		}
		return false;
	}

	public static void Record(Actor lab, Researches researches, Actor target)
	{
		researches.researchSourceOwner = lab.Owner;
		researches.researchTargetOwner = target.Owner;
	}

	public static void Transfer(Actor lab, Researches researches, Player newOwner)
	{
		Stop(lab, researches, canceled: true);
		Actor actor = newOwner?.PlayerActor;
		Payer.SetValue(researches, actor?.TraitOrDefault<PlayerResources>());
		Developer.SetValue(researches, actor?.TraitOrDefault<DeveloperMode>());
	}

	public static bool Valid(Actor lab, Researches researches, Actor target)
	{
		if (!Live(lab) || !Live(target) || researches == null || researches.IsTraitDisabled)
		{
			return false;
		}
		if (!Active(lab.Owner, lab.World) || !Active(target.Owner, lab.World))
		{
			return false;
		}
		if (!lab.Owner.IsAlliedWith(target.Owner))
		{
			return false;
		}
		if (!ReferenceEquals(researches.researchSourceOwner, lab.Owner) || !ReferenceEquals(researches.researchTargetOwner, target.Owner))
		{
			return false;
		}
		Researchable researchable = target.TraitOrDefault<Researchable>();
		if (researchable != null && !researchable.IsTraitDisabled && researchable.ResearchedBy == lab && researchable.ResearchedByResearches == researches)
		{
			return Target.GetValue(researches) == target;
		}
		return false;
	}

	public static bool Validate(Actor lab, Researches researches)
	{
		Actor actor = (Actor)Target.GetValue(researches);
		if (actor == null)
		{
			return true;
		}
		if (Valid(lab, researches, actor))
		{
			return true;
		}
		Stop(lab, researches, canceled: true);
		return false;
	}

	public static void Prune(Actor target)
	{
		if (target == null || target.Disposed)
		{
			return;
		}
		Researchable researchable = target.TraitOrDefault<Researchable>();
		if (researchable == null || researchable.ResearchedBy == null)
		{
			return;
		}
		Actor researchedBy = researchable.ResearchedBy;
		Researches researchedByResearches = researchable.ResearchedByResearches;
		if (researchedByResearches == null || !Valid(researchedBy, researchedByResearches, target))
		{
			if (researchedByResearches != null && Target.GetValue(researchedByResearches) == target)
			{
				Stop(researchedBy, researchedByResearches, canceled: true);
			}
			if (researchable.ResearchedBy == researchedBy)
			{
				researchable.ResearchedBy = null;
				researchable.ResearchedByResearches = null;
			}
		}
	}

	public static void Stop(Actor lab, Researches researches, bool canceled)
	{
		Actor actor = (Actor)Target.GetValue(researches);
		if (actor != null && !actor.Disposed)
		{
			Researchable researchable = actor.TraitOrDefault<Researchable>();
			if (researchable != null && researchable.ResearchedBy == lab)
			{
				researchable.ResearchedBy = null;
				researchable.ResearchedByResearches = null;
			}
		}
		Target.SetValue(researches, null);
		researches.researchSourceOwner = null;
		researches.researchTargetOwner = null;
		TotalCost.SetValue(researches, 0);
		RemainingCost.SetValue(researches, 0);
		TotalTime.SetValue(researches, 0);
		RemainingTime.SetValue(researches, 0);
	}
}
