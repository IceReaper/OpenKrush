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

using Bunkers.LobbyOptions;
using Bunkers.Traits;
using Role = BotRoles.Role;

// Bunker units are strong: the bot keeps a guard at every known bunker near its bases, so the bunker opens for
// the bot (by proximity, or by a technician the guard protects) and not for the enemy. Bunkers which open only
// once are released after they were seen open; others re-lock and get guarded on.
// Like a player, the bot goes for a bunker only when confident to beat what defends it, like neutral towers next to
// it, see Confidence. Once it goes for it, the guards stay until they won or are gone.
public sealed class BunkerGuards
{
	private readonly Dictionary<Actor, List<Actor>> bunkerGuards = new();
	private readonly HashSet<Actor> finishedBunkers = new();
	private readonly Dictionary<Actor, int> bunkerWaitSince = new();
	private readonly HashSet<Actor> attackedBunkers = new();

	public bool Contains(Actor actor)
	{
		return this.bunkerGuards.Values.Any(guards => guards.Contains(actor));
	}

	public void Tick(BotContext context, Actor[] available, Actor[] bases, Recovery recovery)
	{
		var uses = context.World.WorldActor.TraitOrDefault<TechBunkerUses>()?.Uses ?? TechBunkerUsesInfo.Default;
		var range = context.Info.BunkerGuardRange * context.Info.BunkerGuardRange;
		var locations = bases.Select(actor => actor.Location).ToArray();

		foreach (var bunker in context.Intel.KnownNeutralBuildings.Where(actor => actor.TraitOrDefault<TechBunker>() != null))
		{
			if (uses == TechBunkerUsesType.Once
				&& bunker.CanBeViewedByPlayer(context.Player)
				&& bunker.Trait<TechBunker>().State is TechBunkerState.Opening or TechBunkerState.Opened)
				this.finishedBunkers.Add(bunker);
		}

		var bunkers = context.Intel.KnownNeutralBuildings.Where(actor => actor.TraitOrDefault<TechBunker>() != null && !this.finishedBunkers.Contains(actor))
			.Where(actor => locations.Any(location => (location - actor.Location).LengthSquared <= range))
			.OrderBy(actor => locations.Min(location => (location - actor.Location).LengthSquared))
			.ToArray();

		foreach (var bunker in this.bunkerGuards.Keys.Where(bunker => !bunkers.Contains(bunker)).ToArray())
		{
			this.bunkerGuards.Remove(bunker);
			this.bunkerWaitSince.Remove(bunker);
			this.attackedBunkers.Remove(bunker);
		}

		context.SecuredBunkers.RemoveWhere(bunker => !bunkers.Contains(bunker));

		// Weak units are good enough to stand guard.
		var free = available.Where(actor => !this.bunkerGuards.Values.Any(guards => guards.Contains(actor)) && !context.Roles.Is(actor.Info, Role.Aircraft))
			.OrderByDescending(context.IsWeak)
			.ToList();

		var spot = WDist.FromCells(2).LengthSquared;

		foreach (var bunker in bunkers)
		{
			if (!this.bunkerGuards.TryGetValue(bunker, out var guards))
				this.bunkerGuards[bunker] = guards = new();

			guards.RemoveAll(actor => actor.IsDead || !actor.IsInWorld || recovery.Contains(actor) || actor.Owner != context.Player);

			if (guards.Count == 0)
				this.attackedBunkers.Remove(bunker);

			var threat = context.Intel.HostileStrengthNear(bunker.CenterPosition, WDist.FromCells(context.Info.BunkerThreatRange));
			var required = Math.Max(context.Info.BunkerGuardStrength, threat * context.Info.Confidence / 100);

			if (threat == 0)
			{
				context.SecuredBunkers.Add(bunker);
				this.attackedBunkers.Remove(bunker);
				this.bunkerWaitSince.Remove(bunker);
			}
			else
			{
				context.SecuredBunkers.Remove(bunker);

				// Against defenses, the strong units go first.
				free = free.OrderBy(context.IsWeak).ToList();

				if (!this.attackedBunkers.Contains(bunker))
				{
					if (!this.bunkerWaitSince.TryGetValue(bunker, out var since))
						this.bunkerWaitSince[bunker] = since = context.World.WorldTick;

					var wanted = Math.Max(context.Info.BunkerGuardStrength, threat * Confidence.Percent(context, since) / 100);

					if (guards.Concat(free).Sum(actor => context.Cost(actor.Info)) < wanted)
					{
						free.AddRange(guards);
						guards.Clear();

						continue;
					}

					this.attackedBunkers.Add(bunker);
					this.bunkerWaitSince[bunker] = context.World.WorldTick;
				}
			}

			while (guards.Sum(actor => context.Cost(actor.Info)) < required && free.Count > 0)
			{
				var guard = free[0];
				free.RemoveAt(0);
				guards.Add(guard);
			}

			foreach (var guard in guards.Where(actor => actor.IsIdle && (actor.CenterPosition - bunker.CenterPosition).HorizontalLengthSquared > spot))
				context.AttackMove(guard, bunker.CenterPosition);
		}
	}
}
