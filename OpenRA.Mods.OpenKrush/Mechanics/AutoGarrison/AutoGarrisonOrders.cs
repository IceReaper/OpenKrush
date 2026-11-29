// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public sealed class AutoGarrisonOrders : IResolveOrder
{
	public void ResolveOrder(Actor self, Order order)
	{
		if (order.OrderString != "AutoGarrisonToggle" && order.OrderString != "AutoRepairToggle")
		{
			return;
		}
		AutoGarrisonManager autoGarrisonManager = self.World.WorldActor.TraitOrDefault<AutoGarrisonManager>();
		if (autoGarrisonManager == null || self.Owner.PlayerActor != self || order.Target.Type != TargetType.Actor)
		{
			return;
		}
		Actor actor = order.Target.Actor;
		if (AutoGarrisonManager.Live(actor) && actor.Owner == self.Owner && actor.TraitOrDefault<AutoGarrisonQueue>() != null)
		{
			if (order.OrderString == "AutoRepairToggle")
			{
				autoGarrisonManager.SetRepairEnabled(actor, !autoGarrisonManager.RepairEnabled(actor));
			}
			else
			{
				autoGarrisonManager.Toggle(actor);
			}
		}
	}
}
