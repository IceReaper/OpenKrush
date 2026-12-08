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
using Docking;
using Docking.Traits;
using Docking.Orders;
using Oil;
using Oil.Activities;
using Oil.Traits;
using OpenRA.Traits;
using Role = BotRoles.Role;

// Claims oil patches near the bases with derricks and keeps enough tankers running.
public class OilManager : IBotManager
{
	// Patches a derrick could not deploy on (occupied by someone we could not see), with the tick to retry after.
	private const int AssignmentTimeout = 25 * 90;

	private readonly Dictionary<Actor, int> blocked = new();
	private readonly Dictionary<Actor, Actor> assignments = new();
	private readonly Dictionary<Actor, int> assignedAt = new();

	public void Tick(BotContext context)
	{
		this.SellDepletedDrillrigs(context);

		foreach (var derrick in this.assignments.Keys.Where(actor => actor.IsDead || !actor.IsInWorld).ToArray())
			this.Unassign(derrick);

		// A derrick which does not get to its patch in time is stuck on the way: try another patch.
		foreach (var (derrick, since) in this.assignedAt.Where(pair => context.World.WorldTick - pair.Value > OilManager.AssignmentTimeout).ToArray())
		{
			this.blocked[this.assignments[derrick]] = context.World.WorldTick + 25 * 60;
			this.Unassign(derrick);
		}

		context.DerricksOnTheirWay = this.assignments.Count;

		// A derrick deploys only exactly on the patch: own units standing there make room.
		var clear = WDist.FromCells(3).LengthSquared;

		foreach (var patch in this.assignments.Values)
		{
			// Tankers are left alone: an order would end their delivery cycle.
			foreach (var unit in context.OwnWith(Role.Combat).Where(actor => actor.IsIdle && actor.Info.HasTraitInfo<MobileInfo>()))
			{
				var offset = unit.CenterPosition - patch.CenterPosition;

				if (offset.HorizontalLengthSquared > clear)
					continue;

				var away = offset.HorizontalLengthSquared == 0 ? new(1024, 0, 0) : offset;
				context.Move(unit, patch.CenterPosition + away * WDist.FromCells(5).Length / Math.Max(away.HorizontalLength, 1));
			}
		}

		var freePatches = this.FreePatches(context).ToList();
		context.FreeOilPatches = freePatches.Count;

		foreach (var derrick in context.OwnWith(Role.Derrick).Where(actor => actor.IsIdle))
		{
			if (this.assignments.TryGetValue(derrick, out var patch))
			{
				// Arrived but did not deploy: something stands on the patch.
				if ((derrick.Location - patch.Location).LengthSquared <= 2 || patch.IsDead)
				{
					this.blocked[patch] = context.World.WorldTick + 25 * 60;
					this.Unassign(derrick);
				}
				else
				{
					context.Move(derrick, patch.CenterPosition);

					continue;
				}
			}

			patch = freePatches.MinByOrDefault(candidate => (candidate.Location - derrick.Location).LengthSquared);

			if (patch == null)
			{
				// A base sees only a few cells, so the oil next to it may still be unexplored: go and look.
				if (OilManager.NearestUnexploredPatch(context, derrick) is { } unexplored)
					context.Move(derrick, unexplored.CenterPosition);

				continue;
			}

			freePatches.Remove(patch);
			this.assignments[derrick] = patch;
			this.assignedAt[derrick] = context.World.WorldTick;
			context.Move(derrick, patch.CenterPosition);
		}

		// Power stations come with one tanker; more drillrigs than tankers leaves oil unused.
		var usable = context.OwnWith(Role.Drillrig).Where(actor => OilUtils.IsUsable(actor, actor.Trait<Drillrig>())).ToArray();
		var drillrigs = usable.Length;
		var tankers = context.OwnWith(Role.Tanker).Count() + context.Production.Queued(info => context.Roles.Is(info, Role.Tanker));
		var derricks = context.OwnWith(Role.Derrick).Count() + context.Production.Queued(info => context.Roles.Is(info, Role.Derrick));

		// One drillrig at a time: the next derrick only pays off once the previous drillrig delivers oil, with a
		// power station next to it and a tanker driving. Until then its money is better spent on that chain.
		var running = usable.All(context.IsPowered) && (tankers >= context.TankersWanted || (tankers >= drillrigs && context.Production.Buildable(Role.Tanker) == null));

		// Beyond what the economy demands, more oil is claimed with spare money only.
		if (derricks == 0 && running && freePatches.Count > 0 && (context.WantsDerrick || !context.EconomyFirst))
			context.Production.TryProduce(info => context.Roles.Is(info, Role.Derrick), context.WantsDerrick ? 0 : context.Info.CashReserve);

		if (tankers < context.TankersWanted)
			context.Production.TryProduce(info => context.Roles.Is(info, Role.Tanker), 0);

		OilManager.AssignTankers(context);

		if (drillrigs == 0 && freePatches.Count == 0)
			OilManager.StealOil(context);
	}

	// Every patch keeps the tankers it needs and only those. A tanker belongs to its patch: it drives between the
	// patch's drillrig and power station only, and waits for a rebuilt drillrig when the old one was destroyed.
	// Tankers beyond what a patch needs, and those of patches which ran dry, go to the patches lacking tankers.
	private static void AssignTankers(BotContext context)
	{
		foreach (var site in context.OilSites.All.Where(site => site.Drillrig != null))
		{
			var wanted = context.TankersFor(site.Drillrig!);

			foreach (var extra in site.Tankers.Skip(wanted).ToArray())
				site.Tankers.Remove(extra);
		}

		var free = context.OwnWith(Role.Tanker).Where(tanker => !context.OilSites.IsAssigned(tanker)).ToList();

		foreach (var site in context.OilSites.All.Where(site => site.Drillrig != null && site.PowerStation != null))
		{
			var wanted = context.TankersFor(site.Drillrig!);

			while (site.Tankers.Count < wanted && free.Count > 0)
			{
				var tanker = free.MinBy(tanker => (tanker.CenterPosition - site.Drillrig!.CenterPosition).HorizontalLengthSquared);
				free.Remove(tanker);
				site.Tankers.Add(tanker);
			}

			// Docking sets where a tanker loads and unloads from then on: the drillrig first, then, once it carries
			// oil, the power station. Both have to be ready to dock.
			var drillrigReady = OilUtils.IsUsable(site.Drillrig!, site.Drillrig!.Trait<Drillrig>());
			var stationReady = OilUtils.IsUsable(site.PowerStation!, site.PowerStation!.Trait<PowerStation>());

			// A tanker sets its power station only after loading, so an order while it is docked would end the loading.
			foreach (var tanker in site.Tankers.Where(tanker => !OilManager.IsTransferring(tanker)))
			{
				var trait = tanker.Trait<Tanker>();

				if (drillrigReady && trait.PreferedDrillrig != site.Drillrig && !trait.MustUnload)
					context.Order(DockOrderTargeter.Id, tanker, Target.FromActor(site.Drillrig));
				else if (stationReady && trait.PreferedPowerStation != site.PowerStation && trait.Current > 0)
					context.Order(DockOrderTargeter.Id, tanker, Target.FromActor(site.PowerStation));
			}
		}

		// Tankers no patch needs right now help wherever oil is waiting.
		foreach (var tanker in free.Where(actor => actor.IsIdle))
		{
			var drillrig = OilUtils.GetMostUnderutilizedDrillrig(context.Player, tanker.CenterPosition);

			if (drillrig != null)
				context.Order(DockOrderTargeter.Id, tanker, Target.FromActor(drillrig));
		}
	}

	private static bool IsTransferring(Actor tanker)
	{
		return tanker.CurrentActivity is TankerCycle { DockingState: DockingState.PrepareDocking or DockingState.Docking or DockingState.Docked or DockingState.Undocking };
	}

	// Last resort without any oil of our own: tankers pump from enemy drillrigs. Docking does not check the owner.
	private static void StealOil(BotContext context)
	{
		if (!context.OwnWith(Role.PowerStation).Any())
			return;

		var enemyDrillrigs = context.Intel.VisibleEnemies.Where(actor => context.Roles.Is(actor.Info, Role.Drillrig) && OilUtils.IsUsable(actor, actor.Trait<Drillrig>()))
			.ToArray();

		if (enemyDrillrigs.Length == 0)
			return;

		foreach (var tanker in context.OwnWith(Role.Tanker).Where(actor => actor.Trait<Tanker>() is { PreferedDrillrig: null, MustUnload: false }))
		{
			var target = enemyDrillrigs.MinBy(drillrig => (drillrig.CenterPosition - tanker.CenterPosition).LengthSquared);
			context.Order(DockOrderTargeter.Id, tanker, Target.FromActor(target));
		}
	}

	private void Unassign(Actor derrick)
	{
		this.assignments.Remove(derrick);
		this.assignedAt.Remove(derrick);
	}

	private static Actor? NearestUnexploredPatch(BotContext context, Actor derrick)
	{
		var range = context.Info.OilClaimRange * context.Info.OilClaimRange;
		var origins = context.Bases().Select(actor => actor.Location).DefaultIfEmpty(derrick.Location).ToArray();

		return context.World.ActorsHavingTrait<OilPatch>()
			.Where(patch => !patch.IsDead && !context.Player.Shroud.IsExplored(patch.CenterPosition))
			.Where(patch => origins.Any(origin => (origin - patch.Location).LengthSquared <= range))
			.MinByOrDefault(patch => (patch.Location - derrick.Location).LengthSquared);
	}

	private IEnumerable<Actor> FreePatches(BotContext context)
	{
		var range = context.Info.OilClaimRange * context.Info.OilClaimRange;
		var bases = context.Bases().ToArray();
		var drillrigs = context.OwnWith(Role.Drillrig).ToArray();

		Actor Closest(Actor patch)
		{
			return bases.MinBy(baseCenter => (baseCenter.Location - patch.Location).LengthSquared);
		}

		// A base without oil of its own, like a new or conquered one, gets its oil first: it then pays for itself.
		return context.Intel.KnownOilPatches
			.Where(patch => !this.blocked.TryGetValue(patch, out var until) || until < context.World.WorldTick)
			.Where(patch => !this.assignments.ContainsValue(patch))
			.Where(patch => bases.Any(baseCenter => (baseCenter.Location - patch.Location).LengthSquared <= range))
			.Where(patch => !context.Intel.IsBuiltOn(patch.CenterPosition, 2))
			.Where(patch => !context.Intel.HasEnemyNear(patch.CenterPosition))
			.OrderBy(patch => drillrigs.Any(drillrig => (drillrig.Location - Closest(patch).Location).LengthSquared <= range) ? 1 : 0)
			.ThenBy(patch => (Closest(patch).Location - patch.Location).LengthSquared);
	}

	private void SellDepletedDrillrigs(BotContext context)
	{
		foreach (var actor in context.OwnWith(Role.Drillrig))
		{
			var drillrig = actor.Trait<Drillrig>();
			var dock = actor.TraitOrDefault<Dock>();

			// A disabled dock means the drillrig is still under construction.
			if (drillrig.Current <= 0 && dock is { IsTraitDisabled: false })
				context.Bot.QueueOrder(new(SellOrderGenerator.Id, actor, false));
		}
	}
}
