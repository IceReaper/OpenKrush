#region Copyright & License Information

/*
 * Copyright 2007-2022 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.Constructibles.Traits;

using Common.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Stores the factory's constructible designs, one per ConstructibleSlot actor. As in KKnD2, each factory has its own.")]
public class ConstructibleDesignsInfo : TraitInfo
{
	public override object Create(ActorInitializer init)
	{
		return new ConstructibleDesigns(init.Self);
	}
}

public class ConstructibleDesigns : IResolveOrder
{
	public const string OrderName = "SetConstructibleDesign";

	private readonly Actor self;
	private readonly Dictionary<string, ConstructibleDesign> designs = new();

	public ConstructibleDesigns(Actor self)
	{
		this.self = self;
	}

	public ConstructibleDesign? Get(string slot)
	{
		return this.designs.GetValueOrDefault(slot);
	}

	public static Order Order(Actor factory, string slot, ConstructibleDesign? design)
	{
		return new(ConstructibleDesigns.OrderName, factory, false) { TargetString = $"{slot}={design}" };
	}

	// A queued design keeps the cost it was queued with, so a slot is locked while it is in production.
	public bool IsInProduction(string slot)
	{
		return this.self.TraitsImplementing<ProductionQueue>().Any(queue => queue.AllQueued().Any(item => item.Item == slot));
	}

	void IResolveOrder.ResolveOrder(Actor self, Order order)
	{
		if (order.OrderString != ConstructibleDesigns.OrderName || order.TargetString == null)
			return;

		var separator = order.TargetString.IndexOf('=');

		if (separator < 0)
			return;

		var slot = order.TargetString[..separator];
		var value = order.TargetString[(separator + 1)..];
		var rules = self.World.Map.Rules;

		if (!rules.Actors.TryGetValue(slot, out var slotActor)
			|| slotActor.TraitInfoOrDefault<ConstructibleSlotInfo>() is not { } slotInfo
			|| this.IsInProduction(slot))
			return;

		if (value.Length == 0)
		{
			this.designs.Remove(slot);

			return;
		}

		var design = ConstructibleDesign.Parse(rules, value);

		if (design != null && slotInfo.Chassis.Contains(design.Chassis.Name))
			this.designs[slot] = design;
	}
}
