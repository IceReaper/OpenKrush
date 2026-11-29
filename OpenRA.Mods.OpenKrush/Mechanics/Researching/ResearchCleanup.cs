// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Researching;

public static class ResearchCleanup
{
	public static bool Live([NotNullWhen(true)] Actor? actor)
	{
		if (actor != null && !actor.Disposed && !actor.IsDead)
		{
			return actor.IsInWorld;
		}
		return false;
	}

	public static bool Active([NotNullWhen(true)] Player? player, World world)
	{
		if (player == null || player.WinState == WinState.Lost)
		{
			return false;
		}
		var researchLifecycle = world.WorldActor?.TraitOrDefault<ResearchLifecycle>();
		if (researchLifecycle != null)
		{
			return !researchLifecycle.IsDisconnected(player);
		}
		return true;
	}

	public static bool CanResearch(Actor? lab, Actor? target)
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

	public static void Transfer(Actor lab, Researches researches, Player? newOwner)
	{
		Stop(lab, researches, canceled: true);
		researches.BindPayer(newOwner);
	}

	public static bool Valid(Actor? lab, Researches? researches, Actor? target)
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
			return researches.ResearchingActor == target;
		}
		return false;
	}

	public static bool Validate(Actor lab, Researches researches)
	{
		var actor = researches.ResearchingActor;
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

	public static void Prune(Actor? target)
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
		var researchedByResearches = researchable.ResearchedByResearches;
		if (researchedByResearches == null || !Valid(researchedBy, researchedByResearches, target))
		{
			if (researchedByResearches != null && researchedByResearches.ResearchingActor == target)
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
		var actor = researches.ResearchingActor;
		if (actor != null && !actor.Disposed)
		{
			Researchable researchable = actor.TraitOrDefault<Researchable>();
			if (researchable != null && researchable.ResearchedBy == lab)
			{
				researchable.ResearchedBy = null;
				researchable.ResearchedByResearches = null;
			}
		}
		researches.ClearResearch();
	}
}
