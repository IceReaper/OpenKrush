#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Managers;

using OpenRA.Traits;
using Researching;
using Researching.Orders;
using Researching.Traits;
using Role = BotRoles.Role;

// Keeps every research lab busy. First the factory gets researched until it builds tankers: a power station comes
// with a single one, and more tankers are the cheapest way to more income. Next until it builds mobile bases, as more
// bases claim more oil. Then the headquarters and the unit factories advance together, as the headquarters level
// gates what the factories can unlock. The oil economy comes next.
public class ResearchManager : IBotManager
{
	private const Role Core = Role.BaseCenter | Role.UnitProducer;

	private static readonly Role[] Priorities = { Role.PowerStation, Role.ResearchLab, Role.RepairBay };

	public void Tick(BotContext context)
	{
		HashSet<string> Ids(Role role)
		{
			return context.World.Map.Rules.Actors.Values.Where(info => context.Roles.Is(info, role))
				.Select(info => TechLevelBuildableInfo.Prefix + info.Name)
				.ToHashSet();
		}

		var tankers = Ids(Role.Tanker);
		var mobileBases = Ids(Role.MobileBase);

		bool Unlocks(Actor actor, HashSet<string> ids)
		{
			var researchable = actor.Trait<Researchable>();

			return actor.TraitsImplementing<ResearchableProduction>()
				.Any(production => production.GetResearchables(actor).Keys.Any(id => ids.Contains(id) && !researchable.IsResearched(id)));
		}

		int Economy(Actor actor)
		{
			return Unlocks(actor, tankers) ? 0 : Unlocks(actor, mobileBases) ? 1 : 2;
		}

		// Labs never idle: only a money problem stops research. It is paid while it runs and stalls without money.
		// Tankers and mobile bases are part of the economy, they are researched while the economy comes first too.
		if (context.Cash < context.Info.CashReserve)
			return;

		// Once a first army stands, research gets its share before more units: higher tech levels are worth more
		// than a few more units of the current one.
		if (context.OwnWith(Role.Combat).Sum(actor => context.Cost(actor.Info)) >= context.Info.EarlyArmyValue)
			context.Savings += context.Info.CashReserve * context.OwnWith(Role.ResearchLab).Count();

		// Levels are per building: a copy, like the headquarters of a second base, starts over at level 0 and unlocks
		// nothing the original does not. Researching it would hold back the original, so only the most advanced
		// building of each kind is researched, a copy only once the original reached its highest level.
		var candidates = context.OwnWith(Role.Building)
			.Where(actor => actor.TraitOrDefault<Researchable>() is { IsTraitDisabled: false } researchable && researchable.Level < researchable.MaxLevel)
			.GroupBy(actor => actor.Info)
			.Select(kind => kind.OrderByDescending(actor => actor.Trait<Researchable>().Level).ThenBy(actor => actor.ActorID).First())
			.Where(actor => actor.Trait<Researchable>().ResearchedBy == null)
			.Where(actor => !context.EconomyFirst || Economy(actor) < 2)
			.OrderBy(Economy)
			.ThenBy(actor => context.Roles.IsAny(actor.Info, ResearchManager.Core) ? 0 : 1)
			.ThenBy(actor => actor.Trait<Researchable>().Level)
			.ThenBy(actor => ResearchManager.Priority(context, actor))
			.ToList();

		foreach (var lab in context.OwnWith(Role.ResearchLab))
		{
			var target = candidates.FirstOrDefault(candidate => ResearchUtils.GetAction(lab, candidate) == ResearchAction.Start);

			if (target == null)
				continue;

			candidates.Remove(target);
			context.Order(ResearchOrderTargeter.Id, lab, Target.FromActor(target));
		}
	}

	private static int Priority(BotContext context, Actor actor)
	{
		var index = Array.FindIndex(ResearchManager.Priorities, role => context.Roles.Is(actor.Info, role));

		return index == -1 ? ResearchManager.Priorities.Length : index;
	}
}
