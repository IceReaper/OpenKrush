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

using OpenRA.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;
using OpenRA.Mods.OpenKrush.Mechanics.Oil.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.Oil.Traits;
namespace OpenRA.Mods.OpenKrush.Mechanics.Docking.Traits;

using Activities;
using Common.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public class DockInfo : ConditionalTraitInfo, Requires<DockActionInfo>
{
	[Desc("Actual actor facing when docking.")]
	public readonly WAngle Angle = new(384);

	[Desc("Docking relative to the Actor center.")]
	public readonly WVec Position = WVec.Zero;

	[Desc("Vector by which the actor will be dragged when docking.")]
	public readonly WVec DragOffset = new(-1048, 1048, 0);

	[Desc("In how many steps to perform the dragging?")]
	public readonly int DragLength = 32;

	[Desc("Distance a dockable has to reach to get queued.")]
	public readonly int QueueDistance = 3;

	[Desc("Name of this dock to assign dock actions to..")]
	public readonly string Name = "Dock";

	public override object Create(ActorInitializer init)
	{
		return new Dock(init, this);
	}
}

public class Dock : ConditionalTrait<DockInfo>, ITick
{
	private readonly IEnumerable<DockAction> dockActions;
	private readonly List<Actor> queue = new();

	public int QueueLength => this.queue.Count;

	public Dock(ActorInitializer init, DockInfo info)
		: base(info)
	{
		this.dockActions = init.Self.TraitsImplementing<DockAction>().Where(dockAction => dockAction.Info.Name == info.Name);
	}

	public DockAction? GetDockAction(Actor self, Actor target)
	{
		return this.dockActions.FirstOrDefault(dockAction => !dockAction.IsTraitDisabled && dockAction.CanDock(self, target));
	}

	public void Add(Actor target)
	{
		this.queue.Add(target);
	}

	public void Remove(Actor target)
	{
		this.queue.Remove(target);
	}

	public void OnDock(Actor self)
	{
		foreach (var action in this.dockActions.Where(dockAction => !dockAction.IsTraitDisabled))
			action.OnDock(self);
	}

	public void OnUndock()
	{
		foreach (var action in this.dockActions.Where(dockAction => !dockAction.IsTraitDisabled))
			action.OnUndock();
	}

	void ITick.Tick(Actor self)
	{
		if (queue.Count == 0)
		{
			return;
		}

		if (round17DockSweep == null)
		{
			round17DockOwner = self;
			round17DockSweep = Round17RemoveFromOwnedQueue;
		}

		queue.RemoveAll((round17DockOwner == self) ? round17DockSweep : Round17MakeSweep(self));
		Round16ResolveOilQueue(self);
		Actor actor = ((queue.Count == 0) ? null : queue[0]);
		if (!(actor?.CurrentActivity is IDockingActivity dockingActivity))
		{
			return;
		}

		switch (dockingActivity.DockingState)
		{
			case DockingState.Waiting:
				dockingActivity.StartDocking();
				break;
			case DockingState.Docked:
			{
				DockAction[] array = dockActions.Where((DockAction action) => !action.IsTraitDisabled).ToArray();
				bool flag = true;
				DockAction[] array2 = array;
				foreach (DockAction dockAction in array2)
				{
					flag &= dockAction.Process(self, actor);
				}

				if (flag)
				{
					OnUndock();
					dockingActivity.StartUndocking();
				}

				break;
			}

			default:
				throw new ArgumentOutOfRangeException(Enum.GetName(dockingActivity.DockingState));
			case DockingState.None:
			case DockingState.Approaching:
			case DockingState.PrepareDocking:
			case DockingState.Docking:
			case DockingState.Undocking:
				break;
		}
	}

	private sealed class Round17_003C_003Ec__DisplayClass10_0
	{
		public Dock _003C_003E4__this;
		public Actor self;
		internal bool _003CRound17MakeSweep_003Eb__0(Actor actor)
		{
			return _003C_003E4__this.Round17RemoveFromQueue(self, actor);
		}
	}

	private Actor round17DockOwner;

	private Predicate<Actor> round17DockSweep;

	internal bool HasOtherLiveGuest(Actor unit)
	{
		foreach (Actor item in queue)
		{
			if (item != unit && VehicleServiceManager.Live(item))
			{
				return true;
			}
		}

		return false;
	}

	private static OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking Round16DockingOf(Actor actor)
	{
		Activity currentActivity = actor.CurrentActivity;
		if (currentActivity is TankerCycle tankerCycle)
		{
			return tankerCycle.Round16CurrentDocking();
		}

		return currentActivity as OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking;
	}

	private void Round16ResolveOilQueue(Actor self)
	{
		if (queue.Count < 2)
		{
			return;
		}

		Actor actor = queue[0];
		if (!(actor.CurrentActivity is IDockingActivity { DockingState: DockingState.PrepareDocking }))
		{
			return;
		}

		OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking docking = Round16DockingOf(actor);
		Dock dock = this;
		if (docking == null || docking.Dock != dock)
		{
			return;
		}

		CPos cPos = self.World.Map.CellContaining(self.CenterPosition + Info.Position + Info.DragOffset);
		if (actor.Location == cPos)
		{
			return;
		}

		for (int i = 1; i < queue.Count; i++)
		{
			Actor actor2 = queue[i];
			if (!(actor2.OccupiesSpace is Mobile mobile) || mobile.FromCell != cPos || mobile.ToCell != cPos)
			{
				continue;
			}

			OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking docking2 = Round16DockingOf(actor2);
			if (docking2 != null && docking2.Dock == dock && docking2.Round16IsWaitingAtEntrance())
			{
				DockAction dockAction = GetDockAction(self, actor);
				if ((dockAction is PowerStation || dockAction is Drillrig) && docking.Round16GiveUpEntrance(actor))
				{
					queue.RemoveAt(i);
					queue.Insert(0, actor2);
				}

				break;
			}
		}
	}

	private bool Round17RemoveFromOwnedQueue(Actor actor)
	{
		return Round17RemoveFromQueue(round17DockOwner, actor);
	}

	private Predicate<Actor> Round17MakeSweep(Actor self)
	{
		return new Round17_003C_003Ec__DisplayClass10_0
		{
			_003C_003E4__this = this,
			self = self
		}._003CRound17MakeSweep_003Eb__0;
	}

	private bool Round17RemoveFromQueue(Actor self, Actor actor)
	{
		if (actor.IsDead || !actor.IsInWorld || !(actor.CurrentActivity is IDockingActivity dockingActivity) || dockingActivity.Dock != this)
		{
			return true;
		}

		if (!IsTraitDisabled && GetDockAction(self, actor) != null)
		{
			return false;
		}

		actor.CurrentActivity.Cancel(actor, keepQueue: true);
		return true;
	}
}
