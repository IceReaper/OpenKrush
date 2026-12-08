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

namespace OpenRA.Mods.OpenKrush.Mechanics.AI;

using Common.Traits;
using Oil.Traits;
using OpenRA.Traits;

// What the bot knows about the world beyond its own actors, as a human player in the same seat could know it:
// enemies in sight, buildings remembered under fog, explored oil patches and neutral buildings.
public sealed class Intel
{
	private readonly BotContext context;

	public Actor[] VisibleEnemies = Array.Empty<Actor>();
	public FrozenActor[] RememberedEnemyBuildings = Array.Empty<FrozenActor>();
	public Actor[] KnownOilPatches = Array.Empty<Actor>();
	public Actor[] KnownNeutralBuildings = Array.Empty<Actor>();

	// Where any player's buildings are known to stand: visible ones, and the last seen state under the fog.
	public WPos[] KnownBuildings = Array.Empty<WPos>();

	public Intel(BotContext context)
	{
		this.context = context;
	}

	public void Update()
	{
		// Player and world actors have no position and are no targets.
		this.VisibleEnemies = this.context.World.Actors.Where(
				actor => actor.IsInWorld
					&& !actor.IsDead
					&& actor.OccupiesSpace != null
					&& actor.Owner.RelationshipWith(this.context.Player) == PlayerRelationship.Enemy
					&& !actor.Owner.NonCombatant
					&& actor.CanBeViewedByPlayer(this.context.Player)
			)
			.ToArray();

		this.RememberedEnemyBuildings = this.context.Player.FrozenActorLayer?.FrozenActorsInRegion(this.context.World.Map.AllCells)
				.Where(
					frozen => frozen.Owner.RelationshipWith(this.context.Player) == PlayerRelationship.Enemy
						&& !frozen.Owner.NonCombatant
						&& this.context.Roles.Is(frozen.Info, BotRoles.Role.Building)
				)
				.ToArray()
			?? Array.Empty<FrozenActor>();

		// Oil patches and neutral buildings are part of the map: once their location is explored, they are known.
		this.KnownOilPatches = this.context.World.ActorsHavingTrait<OilPatch>()
			.Where(actor => !actor.IsDead && this.context.Player.Shroud.IsExplored(actor.CenterPosition))
			.ToArray();

		this.KnownNeutralBuildings = this.context.World.Actors.Where(
				actor => actor.IsInWorld
					&& !actor.IsDead
					&& actor.Owner.NonCombatant
					&& this.context.Roles.Is(actor.Info, BotRoles.Role.Building)
					&& this.context.Player.Shroud.IsExplored(actor.CenterPosition)
			)
			.ToArray();

		// Oil patches are buildings too, but they are what gets built on.
		this.KnownBuildings = this.context.World.Actors.Where(
				actor => actor.IsInWorld
					&& !actor.IsDead
					&& this.context.Roles.Is(actor.Info, BotRoles.Role.Building)
					&& !actor.Info.HasTraitInfo<OilPatchInfo>()
					&& actor.CanBeViewedByPlayer(this.context.Player)
			)
			.Select(actor => actor.CenterPosition)
			.Concat(
				this.context.Player.FrozenActorLayer?.FrozenActorsInRegion(this.context.World.Map.AllCells)
					.Where(frozen => frozen.Visible && this.context.Roles.Is(frozen.Info, BotRoles.Role.Building) && !frozen.Info.HasTraitInfo<OilPatchInfo>())
					.Select(frozen => frozen.CenterPosition)
				?? Enumerable.Empty<WPos>()
			)
			.ToArray();
	}

	// Drillrigs, also neutral ones, are buildings standing on their oil patch.
	public bool IsBuiltOn(WPos position, int cells)
	{
		var range = WDist.FromCells(cells).LengthSquared;

		return this.context.Intel.KnownBuildings.Any(building => (building - position).HorizontalLengthSquared <= range);
	}

	// Enemy strength is regional, like a heat map: what defends a spot is what stands near it, so a weak outpost is a
	// better target than a fortified main base. Every known enemy building is a candidate, rated by the known firepower
	// around it. Superweapons are points of interest.
	public IEnumerable<(WPos Target, int Strength, bool Important)> KnownEnemyTargets()
	{
		var important = this.context.Intel.VisibleEnemies.Where(actor => this.context.Roles.Is(actor.Info, BotRoles.Role.Superweapon))
			.Select(actor => actor.CenterPosition)
			.Concat(this.context.Intel.RememberedEnemyBuildings.Where(frozen => this.context.Roles.Is(frozen.Info, BotRoles.Role.Superweapon)).Select(frozen => frozen.CenterPosition))
			.ToHashSet();

		return this.KnownEnemyBuildings()
			.Select(building => building.Position)
			.Distinct()
			.Select(position => (position, this.EnemyStrengthAt(position), important.Contains(position)));
	}

	// The visible armed enemy units and the remembered enemy defenses within DefenseRadius of a position.
	public int EnemyStrengthAt(WPos position)
	{
		var range = WDist.FromCells(this.context.Info.DefenseRadius).LengthSquared;

		var army = this.context.Intel.VisibleEnemies.Where(
				actor => !this.context.Roles.Is(actor.Info, BotRoles.Role.Building)
					&& actor.Info.HasTraitInfo<AttackBaseInfo>()
					&& (actor.CenterPosition - position).HorizontalLengthSquared <= range
			)
			.Sum(actor => this.context.Cost(actor.Info));

		var defenses = this.context.Intel.RememberedEnemyBuildings.Where(
				frozen => frozen.Info.HasTraitInfo<AttackBaseInfo>() && (frozen.CenterPosition - position).HorizontalLengthSquared <= range
			)
			.Sum(frozen => this.context.Cost(frozen.Info));

		return army + defenses;
	}

	private IEnumerable<(Player Owner, WPos Position)> KnownEnemyBuildings()
	{
		return this.context.Intel.VisibleEnemies.Where(actor => this.context.Roles.Is(actor.Info, BotRoles.Role.Building))
			.Select(actor => (actor.Owner, actor.CenterPosition))
			.Concat(this.context.Intel.RememberedEnemyBuildings.Select(frozen => (frozen.Owner, frozen.CenterPosition)));
	}

	// Positions where enemies are known or expected to be, nearest first.
	public IEnumerable<WPos> EnemyTargets(WPos from)
	{
		var known = this.KnownEnemyBuildings().Select(building => building.Position).ToArray();

		if (known.Length > 0)
			return known.OrderBy(position => (position - from).LengthSquared);

		// Nothing seen yet: scout the spawn points nobody of us is known to occupy.
		return this.context.SpawnPoints.Where(spawn => !this.context.Player.Shroud.IsVisible(spawn) || this.HasEnemyNear(this.context.World.Map.CenterOfCell(spawn)))
			.Where(spawn => (spawn - this.context.Player.HomeLocation).LengthSquared > 16)
			.Select(spawn => this.context.World.Map.CenterOfCell(spawn))
			.OrderBy(position => (position - from).LengthSquared);
	}

	public bool HasEnemyNear(WPos position, int cells = 8)
	{
		var range = WDist.FromCells(cells).LengthSquared;

		return this.context.Intel.VisibleEnemies.Any(actor => (actor.CenterPosition - position).HorizontalLengthSquared <= range);
	}

	public int HostileStrengthNear(WPos position, WDist range)
	{
		return this.context.World.FindActorsInCircle(position, range)
			.Where(
				actor => !actor.IsDead
					&& actor.Owner != this.context.Player
					&& !actor.Owner.IsAlliedWith(this.context.Player)
					&& actor.TraitOrDefault<AttackBase>() != null
					&& (actor.Owner.NonCombatant ? this.context.Player.Shroud.IsExplored(actor.CenterPosition) : actor.CanBeViewedByPlayer(this.context.Player))
			)
			.Sum(actor => this.context.Cost(actor.Info));
	}
}
