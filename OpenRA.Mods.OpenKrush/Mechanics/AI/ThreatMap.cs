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

// Per cell, how much known enemy firepower reaches it, and the paths around it. Saboteurs keep out of reach, armies
// take the way of least resistance.
public sealed class ThreatMap
{
	private readonly BotContext context;
	private readonly Dictionary<int, ThreatLayer> threats = new();

	public ThreatMap(BotContext context)
	{
		this.context = context;
	}

	// Known enemy towers and the enemy units in sight, with how far they reach: their weapon range and a cell more,
	// at least margin. Keyed by what they are, so the threat layers can follow them.
	private (object Key, WPos CenterPosition, long Reach, int Cost)[] Dangers(WDist margin)
	{
		long Reach(ActorInfo info)
		{
			var range = info.TraitInfos<ArmamentInfo>().Select(armament => armament.WeaponInfo?.Range.Length ?? 0).DefaultIfEmpty(0).Max();

			return range == 0 ? 0 : Math.Max(range + 1024, margin.Length);
		}

		return this.context.Intel.RememberedEnemyBuildings.Select(frozen => ((object)frozen, frozen.CenterPosition, Reach: Reach(frozen.Info), Cost: this.context.Cost(frozen.Info)))
			.Concat(
				this.context.Intel.VisibleEnemies.Where(actor => !this.context.Roles.Is(actor.Info, BotRoles.Role.Building))
					.Select(actor => ((object)actor, actor.CenterPosition, Reach: Reach(actor.Info), Cost: this.context.Cost(actor.Info)))
			)
			.Where(danger => danger.Reach > 0)
			.ToArray();
	}

	// Per cell, the value of the known dangers reaching it. Each danger is stamped around the cell it stands in and
	// only moved when it changes cell, appears or disappears, so the layer stays current at little cost.
	private sealed class ThreatLayer
	{
		public readonly CellLayer<int> Layer;
		public int Tick = -1;

		private readonly Dictionary<object, (CPos Cell, long Reach, int Cost)> stamps = new();

		public ThreatLayer(Map map)
		{
			this.Layer = new(map);
		}

		public void Update(Map map, (object Key, WPos CenterPosition, long Reach, int Cost)[] dangers)
		{
			var current = new Dictionary<object, (CPos Cell, long Reach, int Cost)>();

			foreach (var danger in dangers)
				current[danger.Key] = (map.CellContaining(danger.CenterPosition), danger.Reach, danger.Cost);

			foreach (var (key, stamp) in this.stamps.ToArray())
			{
				if (current.TryGetValue(key, out var now) && now == stamp)
					continue;

				this.Stamp(map, stamp, -1);
				this.stamps.Remove(key);
			}

			foreach (var (key, stamp) in current)
			{
				if (this.stamps.ContainsKey(key))
					continue;

				this.Stamp(map, stamp, 1);
				this.stamps[key] = stamp;
			}
		}

		private void Stamp(Map map, (CPos Cell, long Reach, int Cost) stamp, int sign)
		{
			var center = map.CenterOfCell(stamp.Cell);

			foreach (var cell in map.FindTilesInCircle(stamp.Cell, (int)((stamp.Reach + 1023) / 1024)))
			{
				if ((map.CenterOfCell(cell) - center).HorizontalLengthSquared <= stamp.Reach * stamp.Reach)
					this.Layer[cell] += sign * stamp.Cost;
			}
		}
	}

	// Kept per margin and brought up to date at most once per tick.
	public CellLayer<int> Threat(WDist margin)
	{
		if (!this.threats.TryGetValue(margin.Length, out var threat))
			this.threats[margin.Length] = threat = new(this.context.World.Map);

		if (threat.Tick != this.context.World.WorldTick)
		{
			threat.Update(this.context.World.Map, this.Dangers(margin));
			threat.Tick = this.context.World.WorldTick;
		}

		return threat.Layer;
	}

	// The way the actor walks to the target, around known dangers wherever the map allows it, and the strongest
	// danger it still passes. Cells in reach of a danger cost the pathfinder far more than any detour.
	public (CPos[] Path, int Exposure)? SafePath(Actor actor, WPos target, WDist margin)
	{
		var threat = this.Threat(margin);
		var map = this.context.World.Map;

		int Cost(CPos cell)
		{
			return threat.Contains(cell) && threat[cell] > 0 ? 5000 + threat[cell] / 10 : 0;
		}

		// Buildings are entered from their edge: any cell around their footprint will do.
		var targets = map.FindTilesInAnnulus(map.CellContaining(target), 1, 4);
		var path = this.context.World.WorldActor.Trait<IPathFinder>().FindPathToTargetCells(actor, actor.Location, targets, BlockedByActor.Immovable, Cost);

		if (path.Count == 0)
			return null;

		path.Reverse();

		return (path.ToArray(), this.Exposure(path, margin));
	}

	// The strongest danger reaching the path.
	public int Exposure(IEnumerable<CPos> path, WDist margin)
	{
		var threat = this.Threat(margin);

		return path.Where(threat.Contains).Select(cell => threat[cell]).DefaultIfEmpty(0).Max();
	}
}
