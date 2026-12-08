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

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Managers.Army;

using Bunkers.Traits;
using Common.Traits;
using Oil.Traits;
using OpenRA.Traits;

// Explores the map with a single unit until nothing worth finding is left.
public sealed class Scouting
{
	private CPos? scoutTarget;
	private bool scoutingDone;

	// Scout targets which turned out unreachable, like cells at the map edge or across water.
	private readonly HashSet<CPos> unreachable = new();

	public Actor? Scout { get; private set; }

	// One fast, cheap unit explores the map: once seen, tech bunkers, oil and neutral buildings stay known. With
	// everything explored, it becomes part of the army again.
	public void Tick(BotContext context, Actor[] units)
	{
		if (this.scoutingDone)
			return;

		// Once every enemy, tech bunker and oil patch is found, there is nothing left worth scouting for. How many
		// there are is part of the game setup.
		var shroud = context.Player.Shroud;
		var enemiesFound = context.World.Players
			.Where(player => !player.NonCombatant && player.WinState == WinState.Undefined && player.RelationshipWith(context.Player) == PlayerRelationship.Enemy)
			.All(player => context.Intel.RememberedEnemyBuildings.Any(frozen => frozen.Owner == player));

		if (enemiesFound
			&& context.World.ActorsHavingTrait<OilPatch>().All(actor => actor.IsDead || shroud.IsExplored(actor.CenterPosition))
			&& context.World.ActorsHavingTrait<TechBunker>().All(actor => actor.IsDead || shroud.IsExplored(actor.CenterPosition)))
		{
			this.scoutingDone = true;
			this.Scout = null;

			return;
		}

		if (this.Scout is { IsDead: false, IsInWorld: true } && this.Scout.Owner == context.Player)
		{
			if (this.scoutTarget != null && !shroud.IsExplored(this.scoutTarget.Value))
			{
				if (!this.Scout.IsIdle)
					return;

				// Standing idle short of the target: the way there does not exist.
				this.unreachable.Add(this.scoutTarget.Value);
			}
		}
		else
		{
			this.Scout = units.Where(actor => actor.IsIdle && !context.IsPrecious(actor) && actor.Info.HasTraitInfo<MobileInfo>())
				.OrderByDescending(actor => actor.Info.TraitInfo<MobileInfo>().Speed)
				.ThenBy(actor => context.Cost(actor.Info))
				.FirstOrDefault();

			if (this.Scout == null)
				return;
		}

		var map = context.World.Map;
		var enemies = context.Intel.RememberedEnemyBuildings.Select(frozen => map.CellContaining(frozen.CenterPosition)).ToArray();
		var avoid = context.Info.DefenseRadius * context.Info.DefenseRadius;
		var from = this.Scout.Location;

		// A coarse grid is enough: the scout reveals everything around its way.
		this.scoutTarget = map.AllCells.Where(cell => cell.X % 8 == 4 && cell.Y % 8 == 4)
			.Where(cell => map.Contains(cell) && !shroud.IsExplored(cell) && !this.unreachable.Contains(cell))
			.Where(cell => enemies.All(enemy => (enemy - cell).LengthSquared > avoid))
			.Select(cell => (CPos?)cell)
			.MinByOrDefault(cell => (cell!.Value - from).LengthSquared);

		if (this.scoutTarget == null)
		{
			this.Scout = null;

			return;
		}

		context.Move(this.Scout, map.CenterOfCell(this.scoutTarget.Value));
	}
}
