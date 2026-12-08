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

using Role = BotRoles.Role;

// Every base keeps its own garrison waiting in front of it, see Rally.
public sealed class Garrisons
{
	private readonly Dictionary<Actor, Actor> posts = new();

	public static Actor ClosestBase(Actor[] bases, Actor unit)
	{
		return bases.MinBy(actor => (actor.Location - unit.Location).LengthSquared);
	}

	// In front of a base towards the enemy, beyond its outermost building and away from oil, so tankers and
	// construction are never blocked by waiting units.
	public static WPos Rally(BotContext context, Actor baseCenter)
	{
		var center = baseCenter.CenterPosition;
		var enemy = context.Intel.EnemyTargets(center).FirstOrDefault();

		if (enemy == WPos.Zero)
			return center;

		var direction = enemy - center;
		var radius = WDist.FromCells(context.Info.DefenseRadius).LengthSquared;
		var buildings = context.OwnWith(Role.Building).Select(actor => actor.CenterPosition).ToArray();
		var patches = context.Intel.KnownOilPatches.Select(patch => patch.CenterPosition).ToArray();
		var extent = buildings.Where(building => (building - center).HorizontalLengthSquared <= radius)
			.Select(building => (building - center).HorizontalLength)
			.DefaultIfEmpty(0)
			.Max() / 1024;

		var clearance = WDist.FromCells(4).LengthSquared;
		var oilClearance = WDist.FromCells(context.Info.OilReserveRadius).LengthSquared;
		var map = context.World.Map;

		for (var distance = extent + context.Info.RallyDistance; distance < extent + context.Info.RallyDistance * 3; distance++)
		{
			var rally = center + direction * distance * 1024 / Math.Max(direction.Length, 1);

			if (map.Contains(map.CellContaining(rally))
				&& buildings.All(building => (building - rally).HorizontalLengthSquared > clearance)
				&& patches.All(patch => (patch - rally).HorizontalLengthSquared > oilClearance))
				return rally;
		}

		return center + direction * (extent + context.Info.RallyDistance) * 1024 / Math.Max(direction.Length, 1);
	}

	// Where a unit leaving its task waits: in front of the base closest to it.
	public static WPos Home(BotContext context, Actor[] bases, Actor unit)
	{
		return Garrisons.Rally(context, Garrisons.ClosestBase(bases, unit));
	}

	public void Tick(BotContext context, Actor[] garrisons, Actor[] bases)
	{
		if (bases.Length == 0)
			return;

		var range = WDist.FromCells(4).LengthSquared;
		var rallies = bases.ToDictionary(actor => actor, actor => Garrisons.Rally(context, actor));

		// Every base gets its share of the garrison, also one far away like a conquered headquarters: otherwise
		// all units would stay at the base they came from. A unit keeps its post until it is needed elsewhere.
		foreach (var unit in this.posts.Keys.Where(unit => !garrisons.Contains(unit) || !bases.Contains(this.posts[unit])).ToArray())
			this.posts.Remove(unit);

		foreach (var unit in garrisons.Where(unit => !this.posts.ContainsKey(unit)))
			this.posts[unit] = Garrisons.ClosestBase(bases, unit);

		var manned = bases.ToDictionary(actor => actor, actor => this.posts.Values.Count(post => post == actor));

		foreach (var unit in garrisons.Where(actor => actor.IsIdle))
		{
			var post = this.posts[unit];
			var emptiest = bases.MinBy(actor => manned[actor]);

			if (manned[post] > manned[emptiest] + 1)
			{
				manned[post]--;
				manned[emptiest]++;
				this.posts[unit] = post = emptiest;
			}

			var rally = rallies[post];

			if ((unit.CenterPosition - rally).HorizontalLengthSquared > range)
				context.AttackMove(unit, rally);
		}
	}
}
