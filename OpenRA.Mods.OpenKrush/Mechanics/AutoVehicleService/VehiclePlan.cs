// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.Docking.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Oil.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.Oil.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class VehiclePlan
{
	public string Kind;

	public CPos Cell;

	public Target Target;

	public Player TargetOwner;

	public Func<Activity> Factory;

	public bool Flag;

	public int Ticks;

	public WAngle Facing;

	public WDist MinRange;

	public WDist MaxRange;

	public bool TargetValid(Actor unit)
	{
		if (Target.Type == TargetType.Invalid)
		{
			return true;
		}
		if (Target.Type == TargetType.Actor && (!VehicleServiceManager.Live(Target.Actor) || Target.Actor.Owner != TargetOwner))
		{
			return false;
		}
		return Target.IsValidFor(unit);
	}

	public Activity Create(Actor unit)
	{
		if (!TargetValid(unit))
		{
			return null;
		}
		if ((Kind == "Attack" || Kind == "Follow" || Kind == "Dock") && Target.Type == TargetType.Invalid)
		{
			return null;
		}
		if (Kind == "Move")
		{
			return new Move(unit, Cell, WDist.FromCells(1), null, evaluateNearestMovableCell: true, unit.Owner.Color);
		}
		if (Kind == "AttackMove")
		{
			return new AttackMoveActivity(unit, Factory, Flag);
		}
		if (Kind == "Attack")
		{
			return new Attack(unit, in Target, allowMovement: true, Flag, unit.Owner.Color);
		}
		if (Kind == "Follow")
		{
			return new Follow(unit, in Target, MinRange, MaxRange, null, unit.Owner.Color);
		}
		if (Kind == "Wait")
		{
			return new Wait(Math.Max(0, Ticks));
		}
		if (Kind == "Turn")
		{
			return new Turn(unit, Facing);
		}
		if (Kind == "Tanker")
		{
			Tanker tanker = unit.TraitOrDefault<Tanker>();
			if (tanker != null)
			{
				return new TankerCycle(unit, tanker);
			}
			return null;
		}
		if (Kind == "Dock" && Target.Type == TargetType.Actor)
		{
			foreach (Dock item in Target.Actor.TraitsImplementing<Dock>())
			{
				if (!item.IsTraitDisabled && item.GetDockAction(Target.Actor, unit) != null)
				{
					return new OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking(unit, Target.Actor, item);
				}
			}
		}
		return null;
	}

	private static Target IntentTarget(Activity activity, Actor unit)
	{
		if (activity is Move)
		{
			return Target.Invalid;
		}
		foreach (Target target in activity.GetTargets(unit))
		{
			if (target.Type != TargetType.Invalid)
			{
				return target;
			}
		}
		return Target.Invalid;
	}

	public static List<VehiclePlan> Capture(Actor unit)
	{
		List<VehiclePlan> list = new List<VehiclePlan>();
		HashSet<Activity> hashSet = new HashSet<Activity>();
		for (Activity activity = unit.CurrentActivity; activity != null && hashSet.Add(activity); activity = activity.NextActivity)
		{
			if (activity.IsCanceling || activity.State == ActivityState.Done)
			{
				continue;
			}
			VehiclePlan vehiclePlan = new VehiclePlan
			{
				Target = Target.Invalid
			};
			if (activity is Move)
			{
				CPos? cPos = ServiceReflection.Read(activity, "destination") as CPos?;
				if (!cPos.HasValue)
				{
					continue;
				}
				vehiclePlan.Kind = "Move";
				vehiclePlan.Cell = cPos.Value;
			}
			else if (activity is AttackMoveActivity)
			{
				vehiclePlan.Kind = "AttackMove";
				vehiclePlan.Factory = (Func<Activity>)ServiceReflection.Read(activity, "getMove");
				vehiclePlan.Flag = (bool)ServiceReflection.Read(activity, "isAssaultMove");
				Activity activity2 = ((vehiclePlan.Factory == null) ? null : vehiclePlan.Factory());
				if (activity2 == null)
				{
					continue;
				}
				vehiclePlan.Target = IntentTarget(activity2, unit);
			}
			else if (activity is Attack)
			{
				vehiclePlan.Kind = "Attack";
				vehiclePlan.Target = (Target)ServiceReflection.Read(activity, "target");
				vehiclePlan.Flag = (bool)ServiceReflection.Read(activity, "forceAttack");
			}
			else if (activity is Follow)
			{
				vehiclePlan.Kind = "Follow";
				vehiclePlan.Target = (Target)ServiceReflection.Read(activity, "target");
				vehiclePlan.MinRange = (WDist)ServiceReflection.Read(activity, "minRange");
				vehiclePlan.MaxRange = (WDist)ServiceReflection.Read(activity, "maxRange");
			}
			else if (activity is TankerCycle)
			{
				vehiclePlan.Kind = "Tanker";
			}
			else if (activity is OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking)
			{
				vehiclePlan.Kind = "Dock";
				vehiclePlan.Target = Target.FromActor(((OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking)activity).DockActor);
			}
			else if (activity is Wait)
			{
				vehiclePlan.Kind = "Wait";
				vehiclePlan.Ticks = (int)ServiceReflection.Read(activity, "remainingTicks");
			}
			else
			{
				if (!(activity is Turn))
				{
					continue;
				}
				vehiclePlan.Kind = "Turn";
				vehiclePlan.Facing = (WAngle)ServiceReflection.Read(activity, "desiredFacing");
			}
			if (vehiclePlan.Target.Type == TargetType.Actor)
			{
				vehiclePlan.TargetOwner = vehiclePlan.Target.Actor.Owner;
			}
			list.Add(vehiclePlan);
		}
		return list;
	}
}
