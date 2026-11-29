// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Docking;
using OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.Docking.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Repairbays.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;
using OpenRA.Network;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class VehicleServiceManager : ITick, INotifyPlayerDisconnected, IValidateOrder
{
	private sealed class AlliedRepair_003C_003Ec__DisplayClass18_0
	{
		public Player owner;

		internal bool _003CSetEnabled_003Eb__0(Actor unit)
		{
			if (Live(unit))
			{
				return unit.Owner == owner;
			}
			return true;
		}
	}

	private readonly World world;

	private readonly HashSet<Player> enabled = new HashSet<Player>();

	private readonly HashSet<Player> aiDefaults = new HashSet<Player>();

	private readonly HashSet<Player> disconnected = new HashSet<Player>();

	private readonly HashSet<Actor> manualHold = new HashSet<Actor>();

	private readonly List<VehicleServiceJob> jobs = new List<VehicleServiceJob>();

	private readonly List<ServiceCooldown> cooldowns = new List<ServiceCooldown>();

	public int JobCount => jobs.Count;

	public VehicleServiceManager(World world)
	{
		this.world = world;
	}

	public static bool Live(Actor actor)
	{
		if (actor != null && !actor.Disposed && !actor.IsDead)
		{
			return actor.IsInWorld;
		}
		return false;
	}

	public bool Active(Player owner)
	{
		if (owner != null && owner.WinState != WinState.Lost)
		{
			return !disconnected.Contains(owner);
		}
		return false;
	}

	public bool Enabled(Player owner)
	{
		if (enabled.Contains(owner))
		{
			return Active(owner);
		}
		return false;
	}

	public void InitializeAIPlayers()
	{
		Player[] players = world.Players;
		foreach (Player player in players)
		{
			if (player.IsBot && Active(player) && aiDefaults.Add(player))
			{
				SetEnabled(player, value: true);
			}
		}
	}

	public bool ProtectsFromBotOrders(Actor unit)
	{
		if (!Live(unit) || !unit.Owner.IsBot || !Active(unit.Owner))
		{
			return false;
		}
		VehicleServiceJob vehicleServiceJob = JobFor(unit);
		if (vehicleServiceJob != null)
		{
			return vehicleServiceJob.Owner == unit.Owner;
		}
		return false;
	}

	bool IValidateOrder.OrderValidation(OrderManager orderManager, World orderWorld, int clientId, Order order)
	{
		if (order != null)
		{
			return !ProtectsFromBotOrders(order.Subject);
		}
		return true;
	}

	public void SetEnabled(Player owner, bool value)
	{
		AlliedRepair_003C_003Ec__DisplayClass18_0 CS_0024_003C_003E8__locals6 = new AlliedRepair_003C_003Ec__DisplayClass18_0();
		CS_0024_003C_003E8__locals6.owner = owner;
		if (value && Active(CS_0024_003C_003E8__locals6.owner))
		{
			enabled.Add(CS_0024_003C_003E8__locals6.owner);
			manualHold.RemoveWhere((Actor unit) => !Live(unit) || unit.Owner == CS_0024_003C_003E8__locals6.owner);
			return;
		}
		enabled.Remove(CS_0024_003C_003E8__locals6.owner);
		VehicleServiceJob[] array = jobs.ToArray();
		foreach (VehicleServiceJob vehicleServiceJob in array)
		{
			if (vehicleServiceJob.RepairProvider() == CS_0024_003C_003E8__locals6.owner)
			{
				RequestStop(vehicleServiceJob, retry: false);
			}
		}
	}

	public VehicleServiceJob JobFor(Actor unit)
	{
		foreach (VehicleServiceJob job in jobs)
		{
			if (job.Unit == unit)
			{
				return job;
			}
		}
		return null;
	}

	public bool Damaged(Actor unit)
	{
		if (!Live(unit))
		{
			return false;
		}
		Health health = unit.TraitOrDefault<Health>();
		if (health != null && health.HP > 0)
		{
			return health.HP < health.MaxHP;
		}
		return false;
	}

	public void ManualOrder(Actor unit, Order order)
	{
		if (ProtectsFromBotOrders(unit))
		{
			return;
		}
		VehicleServiceJob vehicleServiceJob = JobFor(unit);
		if (vehicleServiceJob != null)
		{
			jobs.Remove(vehicleServiceJob);
			manualHold.Add(unit);
			if (!order.Queued && vehicleServiceJob.Activity != null)
			{
				vehicleServiceJob.Activity.Cancel(unit, keepQueue: true);
			}
		}
	}

	public bool SuppressRally(Actor unit)
	{
		if (JobFor(unit) == null)
		{
			return unit.CurrentActivity is AutoServiceDocking;
		}
		return true;
	}

	private bool Cooling(Actor unit, Actor bay)
	{
		foreach (ServiceCooldown cooldown in cooldowns)
		{
			if (cooldown.Unit == unit && (cooldown.Bay == null || cooldown.Bay == bay) && cooldown.Until > world.WorldTick)
			{
				return true;
			}
		}
		return false;
	}

	public int Reservations(Actor bay, VehicleServiceJob except)
	{
		int num = 0;
		foreach (VehicleServiceJob job in jobs)
		{
			if (job != except && job.Bay == bay && Live(job.Unit) && job.Unit.Owner == job.Owner)
			{
				num++;
			}
		}
		return num;
	}

	public bool ValidBay(Actor unit, Actor bay, Dock dock)
	{
		if (Live(unit) && Live(bay) && Active(unit.Owner) && Active(bay.Owner) && VehicleRepairAccess.SameSide(bay.Owner, unit.Owner) && dock != null && !dock.IsTraitDisabled)
		{
			return dock.GetDockAction(bay, unit) is RepairsVehicles;
		}
		return false;
	}

	public static CPos Entry(Actor bay, Dock dock)
	{
		return bay.World.Map.CellContaining(bay.CenterPosition + dock.Info.Position + dock.Info.DragOffset);
	}

	public static int RepairTicks(Actor unit, Actor bay)
	{
		RepairsVehiclesInfo repairsVehiclesInfo = bay.Info.TraitInfoOrDefault<RepairsVehiclesInfo>();
		Researchable researchable = bay.TraitOrDefault<Researchable>();
		Health health = unit.TraitOrDefault<Health>();
		if (repairsVehiclesInfo == null || repairsVehiclesInfo.Rates.Length == 0 || health == null)
		{
			return 0;
		}
		int num = Math.Max(0, Math.Min(repairsVehiclesInfo.Rates.Length - 1, researchable?.Level ?? 0));
		int num2 = Math.Max(1, repairsVehiclesInfo.Rates[num]);
		return (int)Math.Min(1000000L, ((long)health.MaxHP - (long)health.HP + num2 - 1) / num2 * Math.Max(1, repairsVehiclesInfo.Delay) + 70);
	}

	public Dock SelectBay(Actor unit, VehicleServiceJob except, out Actor chosen)
	{
		List<Actor> list = AvailableBays(unit, enabledOnly: false);
		if (list.Count != 0)
		{
			list.RemoveAll(OccupiedBays(except, null).Contains);
		}
		return BestBay(unit, list, allied: false, out chosen);
	}

	private bool Eligible(Actor unit)
	{
		if (!Damaged(unit) || !Active(unit.Owner) || manualHold.Contains(unit) || JobFor(unit) != null || Cooling(unit, null))
		{
			return false;
		}
		Mobile mobile = unit.TraitOrDefault<Mobile>();
		if (mobile == null || mobile.IsTraitDisabled || mobile.IsTraitPaused || mobile.IsImmovable)
		{
			return false;
		}
		Activity currentActivity = unit.CurrentActivity;
		if (currentActivity != null && (!currentActivity.IsInterruptible || currentActivity.GetType().Name.IndexOf("Deploy", StringComparison.OrdinalIgnoreCase) >= 0 || currentActivity.GetType().Name.IndexOf("Transport", StringComparison.OrdinalIgnoreCase) >= 0))
		{
			return false;
		}
		if (RepairAppointment(unit) != null)
		{
			return false;
		}
		if (currentActivity is IDockingActivity { DockingState: not DockingState.None, DockingState: not DockingState.Approaching } dockingActivity)
		{
			return dockingActivity.DockingState == DockingState.Waiting;
		}
		return true;
	}

	public bool TryDispatch(Actor unit)
	{
		if (!Eligible(unit) || !Enabled(unit.Owner))
		{
			return false;
		}
		Dock dock = SelectBay(unit, null, out var chosen);
		if (dock == null)
		{
			return false;
		}
		StartRepair(unit, chosen, dock);
		return true;
	}

	private void Dispatch(VehicleServiceJob job)
	{
		job.Done = (job.Retry = false);
		job.Activity = new AutoServiceDocking(job.Unit, job.Bay, job.Dock, this, job);
		job.StartTick = (job.LastMotionTick = (job.LastHealTick = world.WorldTick));
		job.LastCell = job.Unit.Location;
		job.LastHP = job.Unit.TraitOrDefault<Health>().HP;
		job.LastState = DockingState.None;
		job.Unit.QueueActivity(queued: false, job.Activity);
	}

	public void DockFinished(VehicleServiceJob job)
	{
		if (jobs.Contains(job))
		{
			job.Done = true;
		}
	}

	private void RequestStop(VehicleServiceJob job, bool retry)
	{
		if (jobs.Contains(job))
		{
			job.Retry = retry;
			job.Stop = !retry;
			if (job.Activity != null && !job.Activity.IsCanceling && job.Activity.State != ActivityState.Done)
			{
				job.Activity.Cancel(job.Unit, keepQueue: true);
			}
			if (job.Activity == null || job.Activity.State == ActivityState.Done)
			{
				job.Done = true;
			}
		}
	}

	public void Restore(VehicleServiceJob job)
	{
		if (!jobs.Remove(job) || !Live(job.Unit) || job.Unit.Owner != job.Owner || !Active(job.Owner))
		{
			return;
		}
		bool flag = false;
		foreach (VehiclePlan plan in job.Plans)
		{
			Activity activity = plan.Create(job.Unit);
			if (activity != null)
			{
				job.Unit.QueueActivity(activity);
				flag = true;
			}
		}
		if (!flag)
		{
			Mobile mobile = job.Unit.TraitOrDefault<Mobile>();
			if (mobile != null)
			{
				CPos cPos = mobile.NearestMoveableCell(job.Origin);
				if (cPos != job.Unit.Location)
				{
					job.Unit.QueueActivity(new Move(job.Unit, cPos, WDist.FromCells(1), null, evaluateNearestMovableCell: true, job.Owner.Color));
				}
			}
		}
		cooldowns.Add(new ServiceCooldown(job.Unit, null, world.WorldTick + 75));
	}

	private void Update(VehicleServiceJob job)
	{
		if (!Live(job.Unit) || job.Unit.Owner != job.Owner || !Active(job.Owner))
		{
			jobs.Remove(job);
			if (Live(job.Unit) && job.Activity != null)
			{
				job.Activity.Cancel(job.Unit, keepQueue: true);
			}
			return;
		}
		Player player = job.RepairProvider();
		if (!Enabled(player) && !job.Stop)
		{
			RequestStop(job, retry: false);
		}
		if (job.Done)
		{
			if (!job.Stop && player == job.Owner && Damaged(job.Unit))
			{
				Dock dock = SelectBay(job.Unit, job, out var chosen);
				if (dock != null)
				{
					job.Bay = chosen;
					job.Dock = dock;
					Dispatch(job);
					return;
				}
			}
			Restore(job);
			return;
		}
		if (!job.Stop && !job.Retry && Damaged(job.Unit) && (!ValidBay(job.Unit, job.Bay, job.Dock) || job.Bay.Owner != player))
		{
			RequestStop(job, retry: true);
			return;
		}
		if (job.Unit.Location != job.LastCell)
		{
			job.LastCell = job.Unit.Location;
			job.LastMotionTick = world.WorldTick;
		}
		int hP = job.Unit.TraitOrDefault<Health>().HP;
		if (hP > job.LastHP)
		{
			job.LastHealTick = world.WorldTick;
		}
		job.LastHP = hP;
		if (job.Stop || job.Retry || job.Activity == null)
		{
			return;
		}
		DockingState dockingState = job.Activity.DockingState;
		if (dockingState != job.LastState)
		{
			job.LastMotionTick = world.WorldTick;
			if (dockingState == DockingState.Docked)
			{
				job.LastHealTick = world.WorldTick;
			}
			job.LastState = dockingState;
		}
		bool num = (dockingState == DockingState.Approaching || dockingState == DockingState.PrepareDocking) && world.WorldTick - job.LastMotionTick > 250;
		bool flag = dockingState == DockingState.Docked && world.WorldTick - job.LastHealTick > 600;
		if (num | flag)
		{
			cooldowns.Add(new ServiceCooldown(job.Unit, job.Bay, world.WorldTick + 600));
			RequestStop(job, retry: true);
		}
	}

	public void PlayerDisconnected(Actor self, Player owner)
	{
		disconnected.Add(owner);
		enabled.Remove(owner);
		VehicleServiceJob[] array = jobs.ToArray();
		foreach (VehicleServiceJob vehicleServiceJob in array)
		{
			if (vehicleServiceJob.Owner == owner)
			{
				jobs.Remove(vehicleServiceJob);
				if (Live(vehicleServiceJob.Unit) && vehicleServiceJob.Activity != null)
				{
					vehicleServiceJob.Activity.Cancel(vehicleServiceJob.Unit, keepQueue: true);
				}
			}
			else if (vehicleServiceJob.RepairProvider() == owner)
			{
				RequestStop(vehicleServiceJob, retry: false);
			}
		}
	}

	public void Tick(Actor self)
	{
		InitializeAIPlayers();
		VehicleServiceJob[] array = jobs.ToArray();
		foreach (VehicleServiceJob job in array)
		{
			Update(job);
		}
		if (world.WorldTick % 25 != 0)
		{
			return;
		}
		for (int num = cooldowns.Count - 1; num >= 0; num--)
		{
			if (cooldowns[num].Until <= world.WorldTick || !Live(cooldowns[num].Unit))
			{
				cooldowns.RemoveAt(num);
			}
		}
		manualHold.RemoveWhere((Actor unit) => !Live(unit) || !Damaged(unit));
		List<Actor> list = AvailableBays(null, enabledOnly: true);
		if (list.Count != 0)
		{
			List<Actor> list2 = new List<Actor>();
			list.RemoveAll(OccupiedBays(null, list2).Contains);
			if (list.Count != 0 && list2.Count != 0)
			{
				list2.Sort(new VehicleServicePriority());
				int remaining = AssignPass(list2, list, allied: false, 6);
				AssignPass(list2, list, allied: true, remaining);
			}
		}
	}

	public List<Actor> PrioritizedCandidates()
	{
		List<Actor> list = new List<Actor>();
		foreach (Actor item in world.ActorsHavingTrait<RepairableVehicle>())
		{
			if (Eligible(item) && Enabled(item.Owner))
			{
				list.Add(item);
			}
		}
		list.Sort(new VehicleServicePriority());
		return list;
	}

	private static Actor RepairAppointment(Actor unit)
	{
		for (Activity activity = unit.CurrentActivity; activity != null; activity = activity.NextActivity)
		{
			if (activity.State != ActivityState.Done && activity is OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking { DockingState: not DockingState.None } docking && Live(docking.DockActor) && docking.DockActor.Info.HasTraitInfo<RepairsVehiclesInfo>())
			{
				return docking.DockActor;
			}
		}
		return null;
	}

	private HashSet<Actor> OccupiedBays(VehicleServiceJob except, List<Actor> candidates)
	{
		HashSet<Actor> hashSet = new HashSet<Actor>();
		foreach (VehicleServiceJob job in jobs)
		{
			if (job != except && Live(job.Unit) && job.Unit.Owner == job.Owner)
			{
				hashSet.Add(job.Bay);
			}
		}
		foreach (Actor item in world.ActorsHavingTrait<RepairableVehicle>())
		{
			if (Live(item) && item != except?.Unit)
			{
				Actor actor = RepairAppointment(item);
				if (actor != null)
				{
					hashSet.Add(actor);
				}
				else if (candidates != null && Eligible(item))
				{
					candidates.Add(item);
				}
			}
		}
		return hashSet;
	}

	private List<Actor> AvailableBays(Actor ownerUnit, bool enabledOnly)
	{
		List<Actor> list = new List<Actor>();
		foreach (Actor item in world.ActorsHavingTrait<RepairsVehicles>())
		{
			if (Live(item) && Active(item.Owner) && (ownerUnit == null || item.Owner == ownerUnit.Owner) && (!enabledOnly || Enabled(item.Owner)))
			{
				list.Add(item);
			}
		}
		return list;
	}

	private Dock BestBay(Actor unit, List<Actor> available, bool allied, out Actor chosen)
	{
		chosen = null;
		Dock result = null;
		long num = long.MaxValue;
		Mobile mobile = unit.TraitOrDefault<Mobile>();
		if (mobile == null || mobile.Pathfinder == null)
		{
			return null;
		}
		foreach (Actor item in available)
		{
			if (!Live(item) || item.Owner != unit.Owner != allied || Cooling(unit, item) || !VehicleRepairAccess.SameSide(item.Owner, unit.Owner))
			{
				continue;
			}
			foreach (Dock item2 in item.TraitsImplementing<Dock>())
			{
				if (!ValidBay(unit, item, item2) || item2.HasOtherLiveGuest(unit))
				{
					continue;
				}
				CPos cPos = Entry(item, item2);
				if (!world.Map.Contains(cPos))
				{
					continue;
				}
				List<CPos> list = mobile.Pathfinder.FindUnitPath(unit.Location, cPos, unit, null, BlockedByActor.Immovable);
				if (list.Count != 0 || !(unit.Location != cPos))
				{
					long num2 = (long)list.Count * 8L + RepairTicks(unit, item);
					if (num2 < num)
					{
						num = num2;
						chosen = item;
						result = item2;
					}
				}
			}
		}
		return result;
	}

	private void StartRepair(Actor unit, Actor bay, Dock dock)
	{
		VehicleServiceJob vehicleServiceJob = new VehicleServiceJob
		{
			Unit = unit,
			Owner = unit.Owner,
			Bay = bay,
			Dock = dock,
			Origin = unit.Location,
			Plans = VehiclePlan.Capture(unit),
			alliedRepairProvider = ((bay.Owner == unit.Owner) ? null : bay.Owner)
		};
		jobs.Add(vehicleServiceJob);
		try
		{
			Dispatch(vehicleServiceJob);
		}
		catch
		{
			jobs.Remove(vehicleServiceJob);
			throw;
		}
	}

	private int AssignPass(List<Actor> candidates, List<Actor> available, bool allied, int remaining)
	{
		foreach (Actor candidate in candidates)
		{
			if (remaining == 0 || available.Count == 0)
			{
				break;
			}
			if (!(allied ? (JobFor(candidate) != null) : (!Enabled(candidate.Owner))))
			{
				Dock dock = BestBay(candidate, available, allied, out var chosen);
				if (dock != null)
				{
					StartRepair(candidate, chosen, dock);
					available.Remove(chosen);
					remaining--;
				}
			}
		}
		return remaining;
	}

	private bool _003CTick_003Eb__31_0(Actor unit)
	{
		if (Live(unit))
		{
			return !Damaged(unit);
		}
		return true;
	}
}
