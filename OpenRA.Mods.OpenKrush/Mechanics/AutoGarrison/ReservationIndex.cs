// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

internal sealed class ReservationIndex
{
	private readonly HashSet<GarrisonJob> tracked = new HashSet<GarrisonJob>();

	private readonly Dictionary<Actor, int> units = new Dictionary<Actor, int>();

	private readonly Dictionary<Actor, List<GarrisonJob>> targets = new Dictionary<Actor, List<GarrisonJob>>();

	public bool ContainsUnit(Actor unit)
	{
		return units.ContainsKey(unit);
	}

	public List<GarrisonJob>? ForTarget(Actor target)
	{
		if (!targets.TryGetValue(target, out var value))
		{
			return null;
		}
		return value;
	}

	public void Add(GarrisonJob job)
	{
		tracked.Add(job);
		AddTarget(job.Target, job);
		AdjustUnit(job.Unit, 1);
	}

	public void Remove(GarrisonJob job)
	{
		if (tracked.Remove(job))
		{
			RemoveTarget(job.Target, job);
			AdjustUnit(job.Unit, -1);
		}
	}

	public void ChangeTarget(GarrisonJob job, Actor? target)
	{
		if (job.Target != target && tracked.Contains(job))
		{
			RemoveTarget(job.Target, job);
			AddTarget(target, job);
		}
	}

	public void ChangeUnit(GarrisonJob job, Actor? unit)
	{
		if (job.Unit != unit && tracked.Contains(job))
		{
			AdjustUnit(job.Unit, -1);
			AdjustUnit(unit, 1);
		}
	}

	private void AdjustUnit(Actor? unit, int change)
	{
		if (unit != null)
		{
			units.TryGetValue(unit, out var value);
			if (value + change == 0)
			{
				units.Remove(unit);
			}
			else
			{
				units[unit] = value + change;
			}
		}
	}

	private void AddTarget(Actor? target, GarrisonJob job)
	{
		if (target != null)
		{
			if (!targets.TryGetValue(target, out var value))
			{
				targets.Add(target, value = new List<GarrisonJob>());
			}
			value.Add(job);
		}
	}

	private void RemoveTarget(Actor? target, GarrisonJob job)
	{
		if (target != null && targets.TryGetValue(target, out var value))
		{
			value.Remove(job);
			if (value.Count == 0)
			{
				targets.Remove(target);
			}
		}
	}
}
