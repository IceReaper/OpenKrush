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

using Construction.Orders;
using Oil.Traits;
using OpenRA.Traits;

// The bot's oil chains, one per oil patch: the power station built for the patch and the tankers driving between
// it and the patch's drillrig. A power station belongs to its patch however far from it it ended up. Keyed by the
// patch, not the drillrig: a drillrig destroyed and rebuilt on the same patch gets its power station and tankers
// back. Once the patch runs dry, its power station is sold and its tankers are free for other patches.
public class OilSites
{
	public class Site
	{
		public Actor? Drillrig;
		public Actor? PowerStation;
		public readonly HashSet<Actor> Tankers = new();

		// A power station ordered to be placed for this patch, until it shows up in the world.
		public (CPos Cell, int Tick)? Pending;
	}

	// Placement turns into the building within a few ticks: one which never shows up was not placed after all.
	private const int PendingTimeout = 25 * 10;

	private readonly Dictionary<Actor, Site> sites = new();

	public IEnumerable<Site> All => this.sites.Values;

	public void Update(BotContext context)
	{
		foreach (var site in this.sites.Values)
			site.Drillrig = null;

		foreach (var drillrig in context.OwnWith(BotRoles.Role.Drillrig))
		{
			if (drillrig.Trait<Drillrig>().OilPatchActor is not { IsDead: false } patch)
				continue;

			if (!this.sites.TryGetValue(patch, out var site))
				this.sites[patch] = site = new();

			site.Drillrig = drillrig;
		}

		var stations = context.OwnWith(BotRoles.Role.PowerStation).ToArray();

		foreach (var (patch, site) in this.sites.ToArray())
		{
			if (site.PowerStation != null && (site.PowerStation.IsDead || site.PowerStation.Owner != context.Player))
				site.PowerStation = null;

			site.Tankers.RemoveWhere(tanker => tanker.IsDead || tanker.Owner != context.Player);

			if (patch.IsDead)
			{
				if (site.PowerStation != null)
					context.Order(SellOrderGenerator.Id, site.PowerStation, Target.FromActor(site.PowerStation));

				this.sites.Remove(patch);

				continue;
			}

			if (site.PowerStation != null || site.Pending is not { } pending)
				continue;

			site.PowerStation = stations.FirstOrDefault(station => station.Location == pending.Cell);

			if (site.PowerStation != null || context.World.WorldTick - pending.Tick > OilSites.PendingTimeout)
				site.Pending = null;
		}

		// Power stations no patch claimed, like those built before the patch was taken or left from a patch that
		// ran dry before it was sold, serve the closest patch still lacking one.
		foreach (var station in stations.Where(station => this.sites.Values.All(site => site.PowerStation != station)))
		{
			var site = this.sites.Where(pair => pair.Value.PowerStation == null && pair.Value.Pending == null)
				.MinByOrDefault(pair => (pair.Key.Location - station.Location).LengthSquared)
				.Value;

			if (site != null)
				site.PowerStation = station;
		}
	}

	public Site? Of(Actor drillrig)
	{
		return this.sites.Values.FirstOrDefault(site => site.Drillrig == drillrig);
	}

	public bool IsPowered(Actor drillrig)
	{
		return this.Of(drillrig)?.PowerStation != null;
	}

	// Placing a power station takes a few ticks: until it shows up, the patch is not planned for again.
	public bool NeedsPowerStation(Actor drillrig)
	{
		return this.Of(drillrig) is { PowerStation: null, Pending: null };
	}

	public void Placed(Actor drillrig, CPos cell, int tick)
	{
		if (this.Of(drillrig) is { } site)
			site.Pending = (cell, tick);
	}

	public bool IsAssigned(Actor tanker)
	{
		return this.sites.Values.Any(site => site.Tankers.Contains(tanker));
	}
}
