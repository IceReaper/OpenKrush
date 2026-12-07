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

	public void Tick(BotContext context)
	{
		var usage = context.World.WorldActor.TraitOrDefault<TechBunkerUsage>()?.Usage ?? TechBunkerUsageInfo.Default;
		// A bunker out of sight is worth a visit until it was seen open.
		var bunkers = context.KnownNeutralBuildings.Where(actor => actor.TraitOrDefault<TechBunker>() is { } bunker && (!actor.CanBeViewedByPlayer(context.Player) || SpecialistManager.IsClosed(bunker)))
			.ToArray();

		foreach (var technician in this.technicianBunkers.Keys.Where(actor => actor.IsDead || !actor.IsInWorld).ToArray())
			this.technicianBunkers.Remove(technician);

		this.Technicians(context, usage == TechBunkerUsageType.Technician ? bunkers : Array.Empty<Actor>());
		this.Saboteurs(context);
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

		if (technicians.Length + context.Queued(info => context.Roles.Is(info, Role.Technician)) < context.Info.Technicians
			&& !context.EconomyFirst
			&& (damaged.Count > 0 || targets.Count > 0))
			context.TryProduce(info => context.Roles.Is(info, Role.Technician), context.Info.CashReserve);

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
		var income = context.KnownNeutralBuildings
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

		var targets = context.VisibleEnemies.Where(actor => actor.TraitOrDefault<SaboteurConquerable>() is { IsTraitDisabled: false } && Wanted(actor.Info, actor.CenterPosition))
			.Concat(income)
			.ToArray();

		var saboteurs = context.OwnWith(Role.Saboteur).ToArray();
		var wanted = income.Length > 0 || !context.EconomyFirst;

		if (saboteurs.Length + context.Queued(info => context.Roles.Is(info, Role.Saboteur)) < context.Info.Saboteurs && wanted)
			context.TryProduce(info => context.Roles.Is(info, Role.Saboteur), income.Length > 0 ? 0 : context.Info.CashReserve);

		this.sabotaging.RemoveAll(pair => pair.Saboteur.IsDead || !pair.Saboteur.IsInWorld || pair.Target.IsDead || !pair.Target.IsInWorld || pair.Target.Owner == context.Player);

		// Saboteurs are slow and die to anything: they only go where nothing hostile is left to stop them, and
		// otherwise wait at home until the army cleared the way.
		var dangers = context.VisibleEnemies.Where(actor => context.Roles.IsAny(actor.Info, Role.Combat | Role.Defense)).Select(actor => actor.CenterPosition).ToArray();
		var safety = WDist.FromCells(context.Info.SaboteurSafety).Length;

		bool Safe(WPos from, WPos to)
		{
			return dangers.All(danger => (danger - from.MinimumPointLineProjection(to, danger)).HorizontalLength > safety);
		}

		foreach (var saboteur in saboteurs.Where(actor => actor.IsIdle && this.sabotaging.All(pair => pair.Saboteur != actor)))
		{
			var target = targets.Where(actor => this.sabotaging.Count(pair => pair.Target == actor) < context.Info.SaboteursPerTarget)
				.Where(actor => SaboteurUtils.CanEnter(saboteur, actor, out _))
				.Where(actor => Safe(saboteur.CenterPosition, actor.CenterPosition))
				.OrderBy(actor => SpecialistManager.SabotagePriority(context, actor.Info))
				.ThenBy(actor => (actor.Location - saboteur.Location).LengthSquared)
				.FirstOrDefault();

			if (target == null)
				continue;

			this.sabotaging.Add((saboteur, target));
			context.Order(SaboteurEnterOrderTargeter.Id, saboteur, Target.FromActor(target));
		}
	}

	private void SendTo(BotContext context, Actor unit, Actor target, string order, CanEnterCheck canEnter)
	{
		if (target.CanBeViewedByPlayer(context.Player) && canEnter(unit, target, out _))
			context.Order(order, unit, Target.FromActor(target));
		else if ((unit.CenterPosition - target.CenterPosition).HorizontalLengthSquared > WDist.FromCells(3).LengthSquared)
			context.Move(unit, target.CenterPosition);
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
