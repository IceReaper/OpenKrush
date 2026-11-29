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
namespace OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities;

using Common.Activities;
using Common.Traits;
using OpenRA.Activities;
using Traits;

public class Docking : Activity, IDockingActivity
{
	private readonly Actor dockableActor;

	private WPos initialPosition;

	public Actor DockActor { get; }
	public Dock Dock { get; }
	public DockingState DockingState { get; private set; }

	public Docking(Actor dockableActor, Actor dockActor, Dock dock)
	{
		this.dockableActor = dockableActor;
		this.DockActor = dockActor;
		this.Dock = dock;

		this.DockingState = DockingState.Approaching;
	}

	public override bool Tick(Actor self)
	{
		VehicleServiceHooks.CheckAlliedRepairAccess(self, this);
		if ((DockActor.IsDead || !DockActor.IsInWorld || Dock.IsTraitDisabled) && !IsCanceling)
		{
			Cancel(self, keepQueue: true);
		}

		switch (DockingState)
		{
			case DockingState.Approaching:
				if (State == ActivityState.Canceling)
				{
					return true;
				}

				if (ChildActivity == null)
				{
					WDist nearEnough = WDist.FromCells(Dock.Info.QueueDistance);
					if ((dockableActor.CenterPosition - DockActor.CenterPosition).Length > nearEnough.Length)
					{
						QueueChild(new Move(dockableActor, self.World.Map.CellContaining(DockActor.CenterPosition), nearEnough));
						break;
					}

					DockingState = DockingState.Waiting;
					Dock.Add(dockableActor);
				}

				break;
			case DockingState.Waiting:
				if (State == ActivityState.Canceling)
				{
					Dock.Remove(dockableActor);
					return true;
				}

				break;
			case DockingState.PrepareDocking:
				if (State == ActivityState.Canceling)
				{
					Dock.Remove(dockableActor);
					return true;
				}

				if (ChildActivity == null)
				{
					CPos cPos = DockActor.World.Map.CellContaining(DockActor.CenterPosition + Dock.Info.Position + Dock.Info.DragOffset);
					if (dockableActor.Location != cPos)
					{
						QueueChild(new Move(dockableActor, cPos));
						break;
					}

					DockingState = DockingState.Docking;
					QueueChild(new Turn(dockableActor, Dock.Info.Angle));
					initialPosition = dockableActor.CenterPosition;
					QueueChild(new Drag(dockableActor, dockableActor.CenterPosition, DockActor.CenterPosition + Dock.Info.Position, Dock.Info.DragLength));
				}

				break;
			case DockingState.Docking:
				if (State == ActivityState.Canceling)
				{
					StartUndocking();
					return false;
				}

				if (ChildActivity == null)
				{
					DockingState = DockingState.Docked;
					Dock.OnDock(DockActor);
				}

				break;
			case DockingState.Docked:
				if (State == ActivityState.Canceling)
				{
					StartUndocking();
					return false;
				}

				break;
			case DockingState.Undocking:
			{
				if (ChildActivity != null)
				{
					break;
				}

				DockingState = DockingState.None;
				Dock.OnUndock();
				Dock.Remove(dockableActor);
				if (DockActor.IsDead || !DockActor.IsInWorld || !VehicleServiceHooks.AllowRepairRally(self, this))
				{
					break;
				}

				RallyPoint rallyPoint = DockActor.TraitOrDefault<RallyPoint>();
				if (rallyPoint == null || !rallyPoint.Path.Any())
				{
					break;
				}

				foreach (CPos item in rallyPoint.Path)
				{
					dockableActor.QueueActivity(new Move(dockableActor, item));
				}

				break;
			}

			case DockingState.None:
				return true;
			default:
				throw new ArgumentOutOfRangeException(Enum.GetName(DockingState));
		}

		return false;
	}

	public void StartDocking()
	{
		this.DockingState = DockingState.PrepareDocking;
	}

	public void StartUndocking()
	{
		this.DockingState = DockingState.Undocking;

		this.QueueChild(new Drag(this.dockableActor, this.DockActor.CenterPosition + this.Dock.Info.Position, this.initialPosition, this.Dock.Info.DragLength));
	}

	internal bool Round16IsWaitingAtEntrance()
	{
		if (!IsCanceling && DockingState == DockingState.Waiting)
		{
			return ChildActivity == null;
		}

		return false;
	}

	internal bool Round16GiveUpEntrance(Actor self)
	{
		if (IsCanceling || DockingState != DockingState.PrepareDocking)
		{
			return false;
		}

		Activity activity = ChildActivity;
		if (activity != null)
		{
			if (!(activity is Move) || !activity.IsInterruptible)
			{
				return false;
			}

			activity.Cancel(self);
		}

		DockingState = DockingState.Waiting;
		return true;
	}
}
