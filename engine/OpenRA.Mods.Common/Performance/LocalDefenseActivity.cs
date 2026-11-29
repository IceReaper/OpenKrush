// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Pathfinder;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Performance;

public sealed class LocalDefenseActivity : Activity
{
	private readonly Actor unit;

	private readonly Actor attacker;

	private readonly Player owner;

	private readonly AutoTarget auto;

	private readonly Mobile mobile;

	private readonly DefenseTiming timing;

	private readonly CPos origin;

	private readonly WPos startingPosition;

	private readonly int deadline;

	private readonly Func<BlockedByActor, List<CPos>> path;

	private readonly Func<CPos, bool> firingCell;

	private readonly Func<CPos, int> leashCost;

	private bool moving;

	private bool ending;

	private bool returning;

	private int movementAttempts;

	private WPos movementStart;

	public LocalDefenseActivity(Actor unit, Actor attacker, AutoTarget auto, Mobile mobile, DefenseTiming timing)
	{
		this.unit = unit;
		this.attacker = attacker;
		this.auto = auto;
		this.mobile = mobile;
		this.timing = timing;
		owner = unit.Owner;
		origin = unit.Location;
		startingPosition = unit.CenterPosition;
		deadline = unit.World.WorldTick + 175;
		path = FindPath;
		firingCell = IsFiringCell;
		leashCost = LeashCost;
		ChildHasPriority = false;
	}

	private int LeashCost(CPos cell)
	{
		if (cell.Layer != origin.Layer || (cell - origin).LengthSquared > 9)
		{
			return int.MaxValue;
		}
		return 0;
	}

	private bool IsFiringCell(CPos cell)
	{
		if (!mobile.CanStayInCell(cell))
		{
			return false;
		}
		WPos wPos = unit.World.Map.CenterOfCell(cell);
		return LocalDefense.FindWeapon(unit, auto, Target.FromActor(attacker), wPos, -384, requireClear: true) != null;
	}

	private List<CPos> FindPath(BlockedByActor check)
	{
		using PathSearch search = PathSearch.ToTargetCellByPredicate(unit.World, mobile.Locomotor, unit, new CPos[1] { mobile.ToCell }, firingCell, check, leashCost);
		return mobile.Pathfinder.FindPath(search);
	}

	private bool EndResponse(Actor self)
	{
		ending = true;
		if (ChildActivity != null)
		{
			if (!ChildActivity.IsCanceling)
			{
				ChildActivity.Cancel(self);
			}
			if (!TickChild(self))
			{
				return false;
			}
		}
		if (self.Location == origin || NextActivity != null)
		{
			return true;
		}
		returning = true;
		QueueChild(new Move(self, origin, WDist.Zero, null, evaluateNearestMovableCell: true));
		return false;
	}

	public override bool Tick(Actor self)
	{
		if (IsCanceling)
		{
			return TickChild(self);
		}
		if (self.Owner != owner)
		{
			ChildActivity?.Cancel(self);
			return TickChild(self);
		}
		if (returning)
		{
			return TickChild(self);
		}
		if (ending)
		{
			return EndResponse(self);
		}
		if (!LocalDefense.Active(self, auto) || !LocalDefense.HostileVisible(self, attacker) || self.World.WorldTick >= deadline)
		{
			return EndResponse(self);
		}
		Target newTarget = Target.FromActor(attacker);
		if (LocalDefense.FindWeapon(self, auto, newTarget, startingPosition, WDist.FromCells(3).Length, requireClear: false) == null)
		{
			return EndResponse(self);
		}
		bool flag = moving;
		if (ChildActivity != null && !TickChild(self))
		{
			return false;
		}
		AttackBase attackBase = LocalDefense.FindWeapon(self, auto, newTarget, self.CenterPosition, 0, requireClear: true);
		moving = attackBase == null;
		if (moving)
		{
			if (movementAttempts >= 3 || (flag && self.CenterPosition == movementStart))
			{
				return EndResponse(self);
			}
			movementAttempts++;
			movementStart = self.CenterPosition;
			QueueChild(new Move(self, path));
		}
		else
		{
			QueueChild(attackBase.GetAttackActivity(self, AttackSource.AutoTarget, in newTarget, allowMove: false, forceAttack: false));
		}
		return false;
	}

	protected override void OnLastRun(Actor self)
	{
		timing.RespondAfter = self.World.WorldTick + 50;
	}
}
