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

using Bunkers.LobbyOptions;
using Bunkers.Traits;
using Common;
using OpenRA.Traits;
using Saboteurs;
using Saboteurs.Orders;
using Saboteurs.Traits;
using Technicians;
using Technicians.Orders;
using Technicians.Traits;
using Role = BotRoles.Role;

// Technicians repair buildings and open tech bunkers, saboteurs take over or destroy enemy buildings.
// Guarding the bunkers is up to the army.
public class SpecialistManager : IBotManager
{
	private readonly Dictionary<Actor, Actor> technicianBunkers = new();
	private readonly List<(Actor Saboteur, Actor Target)> sabotaging = new();

	// Specialists on their way, checked now and then: enemies showing up on the way send them around or home.
	private readonly Dictionary<Actor, (Actor Target, string Order, CPos[] Path, int NextCheck)> routes = new();
	private readonly Dictionary<Actor, int> nextSearch = new();

	private const int RouteCheckInterval = 25 * 2;
	private const int SearchInterval = 25 * 5;

	public void Tick(BotContext context)
	{
		var usage = context.World.WorldActor.TraitOrDefault<TechBunkerUsage>()?.Usage ?? TechBunkerUsageInfo.Default;
		// A bunker out of sight is worth a visit until it was seen open.
		var bunkers = context.Intel.KnownNeutralBuildings.Where(actor => actor.TraitOrDefault<TechBunker>() is { } bunker && (!actor.CanBeViewedByPlayer(context.Player) || SpecialistManager.IsClosed(bunker)))
			.ToArray();

		foreach (var technician in this.technicianBunkers.Keys.Where(actor => actor.IsDead || !actor.IsInWorld).ToArray())
			this.technicianBunkers.Remove(technician);

		this.Technicians(context, usage == TechBunkerUsageType.Technician ? bunkers : Array.Empty<Actor>());
		this.Saboteurs(context);
		this.CheckRoutes(context);
	}

	private void Send(BotContext context, Actor unit, Actor target, string order, CPos[] path)
	{
		var moved = context.MoveAlong(unit, path);
		context.Order(order, unit, Target.FromActor(target), moved);
		this.routes[unit] = (target, order, path, context.World.WorldTick + SpecialistManager.RouteCheckInterval);
	}

	// A path searched once in a while per specialist: the search covers the whole map.
	private bool MaySearch(BotContext context, Actor unit)
	{
		if (this.nextSearch.TryGetValue(unit, out var tick) && context.World.WorldTick < tick)
			return false;

		this.nextSearch[unit] = context.World.WorldTick + SpecialistManager.SearchInterval;

		return true;
	}

	private void CheckRoutes(BotContext context)
	{
		var safety = WDist.FromCells(context.Info.SaboteurSafety);

		foreach (var unit in this.nextSearch.Keys.Where(actor => actor.IsDead || !actor.IsInWorld).ToArray())
			this.nextSearch.Remove(unit);

		foreach (var (unit, route) in this.routes.ToArray())
		{
			if (unit.IsDead || !unit.IsInWorld || unit.IsIdle || route.Target.IsDead || !route.Target.IsInWorld)
			{
				this.routes.Remove(unit);

				continue;
			}

			if (context.World.WorldTick < route.NextCheck)
				continue;

			this.routes[unit] = route with { NextCheck = context.World.WorldTick + SpecialistManager.RouteCheckInterval };

			var at = Array.IndexOf(route.Path, route.Path.MinBy(cell => (cell - unit.Location).LengthSquared));

			if (context.Threats.Exposure(route.Path.Skip(at), safety) == 0)
				continue;

			if (context.Threats.SafePath(unit, route.Target.CenterPosition, safety) is { Exposure: 0 } way)
			{
				this.Send(context, unit, route.Target, route.Order, way.Path);

				continue;
			}

			// No safe way left: back home, the next try waits for the army to clear the way.
			this.routes.Remove(unit);
			this.sabotaging.RemoveAll(pair => pair.Saboteur == unit);
			this.technicianBunkers.Remove(unit);

			if (context.BaseCenter is { } home)
				context.Move(unit, context.World.Map.CenterOfCell(home));
			else
				context.Order("Stop", unit, Target.Invalid);
		}
	}

	private void Technicians(BotContext context, Actor[] bunkers)
	{
		var damaged = context.OwnWith(Role.Building)
			.Where(actor => actor.TraitOrDefault<TechnicianRepairable>() != null && BotContext.HealthPercent(actor) < context.Info.TechnicianRepairHealthPercent)
			.ToList();

		// A technician walking into towers dies for nothing: it waits until the army secured the bunker.
		bunkers = bunkers.Where(context.SecuredBunkers.Contains).ToArray();
		var targets = bunkers.Where(bunker => !this.technicianBunkers.ContainsValue(bunker)).ToList();
		var technicians = context.OwnWith(Role.Technician).ToArray();

		if (technicians.Length + context.Production.Queued(info => context.Roles.Is(info, Role.Technician)) < context.Info.Technicians
			&& !context.EconomyFirst
			&& (damaged.Count > 0 || targets.Count > 0))
			context.Production.TryProduce(info => context.Roles.Is(info, Role.Technician), context.Info.CashReserve);

		foreach (var technician in technicians.Where(actor => actor.IsIdle))
		{
			// A technician waits at its bunker until it unlocks, then enters.
			if (this.technicianBunkers.TryGetValue(technician, out var assigned))
			{
				if (bunkers.Contains(assigned))
				{
					this.SendTo(context, technician, assigned, TechnicianEnterOrderTargeter.Id, TechnicianUtils.CanEnter);

					continue;
				}

				this.technicianBunkers.Remove(technician);
			}

			var building = damaged.Where(target => TechnicianUtils.CanEnter(technician, target, out _))
				.MinByOrDefault(target => (target.Location - technician.Location).LengthSquared);

			if (building != null)
			{
				damaged.Remove(building);
				context.Order(TechnicianEnterOrderTargeter.Id, technician, Target.FromActor(building));

				continue;
			}

			var bunker = targets.MinByOrDefault(target => (target.Location - technician.Location).LengthSquared);

			if (bunker == null)
				continue;

			targets.Remove(bunker);
			this.technicianBunkers[technician] = bunker;
			this.SendTo(context, technician, bunker, TechnicianEnterOrderTargeter.Id, TechnicianUtils.CanEnter);
		}
	}

	private void Saboteurs(BotContext context)
	{
		// Neutral buildings producing money are free income, conquering them helps the economy.
		var income = context.Intel.KnownNeutralBuildings
			.Where(actor => context.Roles.Is(actor.Info, Role.CashTrickler) && actor.TraitOrDefault<SaboteurConquerable>() is { IsTraitDisabled: false })
			.ToArray();

		// Of enemy bases, the headquarters is worth taking: it lets the bot rebuild there. Next to a headquarters the bot
		// already holds, another one is destroyed instead. Superweapons are always worth taking.
		var ownHeadquarters = context.OwnWith(Role.BaseCenter | Role.Building).Select(actor => actor.CenterPosition).ToArray();
		var nearby = WDist.FromCells(context.Info.OilClaimRange).LengthSquared;

		bool Wanted(ActorInfo info, WPos position)
		{
			return info.HasTraitInfo<SaboteurConquerableInfo>()
				&& (context.Roles.Is(info, Role.Superweapon)
					|| (context.Roles.Is(info, Role.BaseCenter) && ownHeadquarters.All(own => (own - position).HorizontalLengthSquared > nearby)));
		}

		var targets = context.Intel.VisibleEnemies.Where(actor => actor.TraitOrDefault<SaboteurConquerable>() is { IsTraitDisabled: false } && Wanted(actor.Info, actor.CenterPosition))
			.Concat(income)
			.ToArray();

		var saboteurs = context.OwnWith(Role.Saboteur).ToArray();
		var wanted = income.Length > 0 || !context.EconomyFirst;

		if (saboteurs.Length + context.Production.Queued(info => context.Roles.Is(info, Role.Saboteur)) < context.Info.Saboteurs && wanted)
			context.Production.TryProduce(info => context.Roles.Is(info, Role.Saboteur), income.Length > 0 ? 0 : context.Info.CashReserve);

		this.sabotaging.RemoveAll(pair => pair.Saboteur.IsDead || !pair.Saboteur.IsInWorld || pair.Target.IsDead || !pair.Target.IsInWorld || pair.Target.Owner == context.Player);

		// Saboteurs are slow and die to anything: they only go where a way leads that no known tower or enemy unit
		// reaches, around the base if need be, and otherwise wait at home until the army cleared the way.
		var safety = WDist.FromCells(context.Info.SaboteurSafety);

		foreach (var saboteur in saboteurs.Where(actor => actor.IsIdle && this.sabotaging.All(pair => pair.Saboteur != actor)))
		{
			if (!this.MaySearch(context, saboteur))
				continue;

			var pick = targets.Where(actor => this.sabotaging.Count(pair => pair.Target == actor) < context.Info.SaboteursPerTarget)
				.Where(actor => SaboteurUtils.CanEnter(saboteur, actor, out _))
				.OrderBy(actor => SpecialistManager.SabotagePriority(context, actor.Info))
				.ThenBy(actor => (actor.Location - saboteur.Location).LengthSquared)
				.Select(actor => (Target: actor, Way: context.Threats.SafePath(saboteur, actor.CenterPosition, safety)))
				.FirstOrDefault(candidate => candidate.Way is { Exposure: 0 });

			if (pick.Way is not { } way)
				continue;

			this.sabotaging.Add((saboteur, pick.Target));
			this.Send(context, saboteur, pick.Target, SaboteurEnterOrderTargeter.Id, way.Path);
		}
	}

	// Far away, the way leads around enemies, or the unit waits until there is one.
	private void SendTo(BotContext context, Actor unit, Actor target, string order, CanEnterCheck canEnter)
	{
		var far = (unit.CenterPosition - target.CenterPosition).HorizontalLengthSquared > WDist.FromCells(3).LengthSquared;
		var enter = target.CanBeViewedByPlayer(context.Player) && canEnter(unit, target, out _);

		if (!far)
		{
			if (enter)
				context.Order(order, unit, Target.FromActor(target));

			return;
		}

		if (!this.MaySearch(context, unit) || context.Threats.SafePath(unit, target.CenterPosition, WDist.FromCells(context.Info.SaboteurSafety)) is not { Exposure: 0 } way)
			return;

		if (enter)
			this.Send(context, unit, target, order, way.Path);
		else
			context.MoveAlong(unit, way.Path);
	}

	private delegate bool CanEnterCheck(Actor source, Actor target, out bool blocked);

	private static bool IsClosed(TechBunker bunker)
	{
		return bunker.State is TechBunkerState.ClosedLocked or TechBunkerState.ClosedUnlocked;
	}

	// Free income first, then enemy headquarters.
	private static int SabotagePriority(BotContext context, ActorInfo info)
	{
		return context.Roles.Is(info, Role.CashTrickler) ? 0 : 1;
	}
}
