#region Copyright & License Information

/*
 * Copyright 2007-2021 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

using OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;
namespace OpenRA.Mods.OpenKrush.Mechanics.Docking.Traits;

using Activities;
using Common.Traits;
using JetBrains.Annotations;
using OpenRA.Activities;
using OpenRA.Traits;
using Orders;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public class DockableInfo : TraitInfo
{
	[Desc("Voice to use when ordering to dock.")]
	[VoiceReference]
	public readonly string Voice = "Action";

	public override object Create(ActorInitializer init)
	{
		return new Dockable(this);
	}
}

public class Dockable : IIssueOrder, IResolveOrder, IOrderVoice
{
	private readonly DockableInfo info;

	public Dockable(DockableInfo info)
	{
		this.info = info;
	}

	IEnumerable<IOrderTargeter> IIssueOrder.Orders
	{
		get
		{
			yield return new DockOrderTargeter();
		}
	}

	public Order? IssueOrder(Actor self, IOrderTargeter order, in Target target, bool queued)
	{
		return order.OrderID == DockOrderTargeter.Id ? new Order(order.OrderID, self, target, queued) : null;
	}

	public void ResolveOrder(Actor self, Order order)
	{
		VehicleServiceHooks.ManualOrder(self, order);
		Order order2 = order;
		Actor self2 = self;
		if (!(order2.OrderString != "Dock") && order2.Target.Type == TargetType.Actor && order2.Target.Actor != null)
		{
			Dock dock = (
				from d in order2.Target.Actor.TraitsImplementing<Dock>()
				where d.GetDockAction(order2.Target.Actor, self2) != null
				orderby d.QueueLength
				select d).FirstOrDefault();
			if (dock != null)
			{
				self2.QueueActivity(queued: false, GetDockingActivity(self2, order2.Target.Actor, dock));
			}
		}
	}

	protected virtual Activity GetDockingActivity(Actor self, Actor target, Dock dock)
	{
		return new Docking(self, target, dock);
	}

	string? IOrderVoice.VoicePhraseForOrder(Actor self, Order order)
	{
		return order.OrderString == DockOrderTargeter.Id ? this.info.Voice : null;
	}
}
