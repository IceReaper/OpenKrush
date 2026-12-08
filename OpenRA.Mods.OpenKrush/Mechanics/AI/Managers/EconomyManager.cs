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

using Common.Traits;
using Construction.Orders;
using Construction.Traits;
using Oil;
using Oil.Traits;
using OpenRA.Traits;
using Role = BotRoles.Role;

// Income comes before everything else: without oil flowing, every other plan stalls. Decides whether the economy
// still misses something, and frees the money for it by cancelling unit production or, with no income left at
// all, by selling buildings the economy does not need.
public class EconomyManager : IBotManager
{
	// Mobile bases reach new oil once the oil nearby is used up.
	private const Role Economic = Role.Derrick | Role.Tanker | Role.PowerStation | Role.OilProducer | Role.CashTrickler | Role.MobileBase;

	private readonly HashSet<Actor> sold = new();

	public void Tick(BotContext context)
	{
		this.sold.RemoveWhere(actor => actor.IsDead || !actor.IsInWorld);

		var need = EconomyManager.Need(context);

		// Income comes first while money is short. With income flowing and money to spare, everything gets paid at
		// once, and a piece which cannot be built right now (no space, research missing) must not stall the rest.
		context.EconomyFirst = need != null
			&& (!EconomyManager.HasIncome(context) || context.Cash < 2 * Math.Max(need.Value.Cost, context.Info.CashReserve));

		context.WantsDerrick = need?.Role == Role.Derrick;

		// Paused production keeps what was paid so far, but does not draw any more money.
		EconomyManager.PauseProduction(context, context.EconomyFirst);

		if (need == null || context.Cash >= need.Value.Cost)
			return;

		// Money already flows into the economy: waiting for it is enough.
		if (context.Production.AllQueued().Any(item => EconomyManager.IsEconomic(context, context.World.Map.Rules.Actors[item.Item])))
			return;

		var missing = need.Value.Cost - context.Cash - EconomyManager.CancelProduction(context, need.Value.Cost - context.Cash);

		if (missing > 0 && !EconomyManager.HasIncome(context))
			this.SellBuilding(context, need.Value.Name);
	}

	// The most urgent missing piece of the economy and the money required to start it. Construction is paid
	// while building, so half the price of a building is enough to get it going.
	private static (Role Role, string Name, int Cost)? Need(BotContext context)
	{
		var drillrigs = context.OwnWith(Role.Drillrig).Where(actor => OilUtils.IsUsable(actor, actor.Trait<Drillrig>())).ToArray();
		var powered = drillrigs.Count(context.IsPowered);
		var tankers = context.OwnWith(Role.Tanker).Count();
		// Only derricks with a patch to go to will become drillrigs.
		var derricks = context.DerricksOnTheirWay;
		var bases = context.OwnWith(Role.BaseCenter | Role.Building).Count();

		context.WorkingDrillrigs = Math.Min(powered, tankers);
		context.TankersWanted = drillrigs.Where(context.IsPowered).Sum(context.TankersFor);

		// Without anything buildable for the role yet, the base plan works towards it and no money is needed.
		(Role, string, int) Build(Role role)
		{
			var info = context.Production.Buildable(role);

			if (info == null)
				return (role, role.ToString(), 0);

			return (role, info.Name, context.Roles.Is(info, Role.Building) ? context.Cost(info) / 2 : context.Cost(info));
		}

		if (powered < drillrigs.Length)
			return Build(Role.PowerStation);

		// Tankers beyond the one each power station brings may need research first, which waits for the economy:
		// those only count once they can be built.
		if (tankers < powered || (tankers < context.TankersWanted && context.Production.Buildable(Role.Tanker) != null))
			return Build(Role.Tanker);

		// Build order: the first drillrig, then a first army to hold it, then more oil.
		var army = context.OwnWith(Role.Combat).Sum(actor => context.Cost(actor.Info));
		var target = army < context.Info.EarlyArmyValue ? 1 : Math.Max(1, context.Info.DrillrigsPerBase * bases);

		if (drillrigs.Length + derricks < target && context.FreeOilPatches > 0)
		{
			if (!context.OwnWith(Role.OilProducer).Any())
				return Build(Role.OilProducer);

			return Build(Role.Derrick);
		}

		// A derrick on its way still delivers nothing: the oil counts once it flows.
		if (derricks > 0 && context.WorkingDrillrigs < target)
			return (Role.Derrick, "derrick on its way", 0);

		// No oil left anywhere the bot knows of: alternative energy keeps the money coming.
		if (drillrigs.Length + derricks == 0 && context.FreeOilPatches == 0)
		{
			var tricklers = context.OwnWith(Role.CashTrickler).Count();

			if (tricklers < context.Info.CashTricklersWithoutOil * Math.Max(1, bases))
				return Build(Role.CashTrickler);
		}

		return null;
	}

	private static bool IsEconomic(BotContext context, ActorInfo info)
	{
		return context.Roles.IsAny(info, EconomyManager.Economic);
	}

	private static bool HasIncome(BotContext context)
	{
		var oil = context.OwnWith(Role.Tanker).Any()
			&& context.OwnWith(Role.Drillrig).Any(actor => OilUtils.IsUsable(actor, actor.Trait<Drillrig>()) && context.IsPowered(actor));

		return oil || context.OwnWith(Role.CashTrickler).Any();
	}

	private static void PauseProduction(BotContext context, bool pause)
	{
		foreach (var queue in context.Production.UnitQueues())
		{
			foreach (var item in queue.AllQueued())
			{
				if (item.Paused == pause || item.Done || EconomyManager.IsEconomic(context, context.World.Map.Rules.Actors[item.Item]))
					continue;

				context.Bot.QueueOrder(Order.PauseProduction(queue.Actor, item.Item, pause));
			}
		}
	}

	// Cancels units in production until the refunds cover the missing money. Returns the refunded amount.
	private static int CancelProduction(BotContext context, int missing)
	{
		var refunded = 0;

		foreach (var queue in context.Production.UnitQueues())
		{
			foreach (var item in queue.AllQueued().Where(item => !EconomyManager.IsEconomic(context, context.World.Map.Rules.Actors[item.Item])).ToArray())
			{
				if (refunded >= missing)
					return refunded;

				refunded += item.TotalCost - item.RemainingCost;
				context.Bot.QueueOrder(Order.CancelProduction(queue.Actor, item.Item, 1));
			}
		}

		return refunded;
	}

	// Sells the least useful building which neither earns money nor is needed to build what does.
	private void SellBuilding(BotContext context, string need)
	{
		var keep = EconomyManager.RequiredPrerequisites(context);

		var building = context.OwnWith(Role.Building)
			.Where(actor => !this.sold.Contains(actor) && actor.TraitOrDefault<DeconstructSellable>() is { IsTraitDisabled: false })
			.Where(actor => !context.Roles.IsAny(actor.Info, Role.BaseCenter | Role.Defense | EconomyManager.Economic))
			.Where(
				actor => actor.TraitsImplementing<ProvidesPrerequisite>()
					.SelectMany(provides => provides.ProvidesPrerequisites)
					.All(prerequisite => !keep.Contains(prerequisite) || EconomyManager.ProvidedElsewhere(context, actor, prerequisite))
			)
			.OrderBy(actor => EconomyManager.Usefulness(context, actor))
			.ThenByDescending(actor => context.Cost(actor.Info))
			.FirstOrDefault();

		if (building == null)
			return;

		this.sold.Add(building);
		context.Order(SellOrderGenerator.Id, building, Target.FromActor(building));
	}

	// Duplicates and luxury go first, unit factories last.
	private static int Usefulness(BotContext context, Actor actor)
	{
		if (context.OwnWith(Role.Building).Count(other => other.Info == actor.Info) > 1)
			return 0;

		if (context.Roles.IsAny(actor.Info, Role.Superweapon))
			return 1;

		if (context.Roles.IsAny(actor.Info, Role.RepairBay))
			return 2;

		if (context.Roles.IsAny(actor.Info, Role.ResearchLab))
			return 3;

		return 4;
	}

	// Prerequisites of everything the economy consists of, including the factory producing derricks.
	private static HashSet<string> RequiredPrerequisites(BotContext context)
	{
		return context.World.Map.Rules.Actors.Values.Where(info => EconomyManager.IsEconomic(context, info))
			.SelectMany(info => info.TraitInfos<BuildableInfo>())
			.SelectMany(buildable => buildable.Prerequisites)
			.Select(prerequisite => prerequisite.TrimStart('~', '!'))
			.ToHashSet();
	}

	private static bool ProvidedElsewhere(BotContext context, Actor actor, string prerequisite)
	{
		return context.OwnWith(Role.Building)
			.Any(other => other != actor && other.TraitsImplementing<ProvidesPrerequisite>().Any(provides => provides.ProvidesPrerequisites.Contains(prerequisite)));
	}
}
