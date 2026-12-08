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

using Saboteurs.LobbyOptions;
using Saboteurs.Traits;
using Role = BotRoles.Role;

// Enemy headquarters saboteurs could conquer are not shot at for a while: the units leave them to the saboteurs.
public sealed class SparedHeadquarters
{
	private readonly Dictionary<Actor, int> headquartersSpared = new();

	public Func<Actor, bool> Predicate(BotContext context)
	{
		var conquer = (context.World.WorldActor.TraitOrDefault<SaboteurUsage>()?.Usage ?? SaboteurUsageInfo.Default) == SaboteurUsageType.Conquer
			&& (context.OwnWith(Role.Saboteur).Any() || context.Production.Buildable(Role.Saboteur) != null);

		var ownHeadquarters = context.Bases().Select(actor => actor.CenterPosition).ToArray();
		var nearby = WDist.FromCells(context.Info.OilClaimRange).LengthSquared;

		foreach (var spared in this.headquartersSpared.Keys.Where(actor => actor.IsDead || !actor.IsInWorld || actor.Owner == context.Player).ToArray())
			this.headquartersSpared.Remove(spared);

		return building =>
		{
			if (!conquer || !context.Roles.Is(building.Info, Role.BaseCenter) || building.TraitOrDefault<SaboteurConquerable>() is not { IsTraitDisabled: false })
				return false;

			if (ownHeadquarters.Any(position => (position - building.CenterPosition).HorizontalLengthSquared <= nearby))
				return false;

			if (!this.headquartersSpared.TryGetValue(building, out var since))
				this.headquartersSpared[building] = since = context.World.WorldTick;

			return context.World.WorldTick - since < context.Info.ConquerTimeout;
		};
	}
}
