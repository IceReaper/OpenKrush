// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Saboteurs.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.Saboteurs.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Technicians.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.Technicians.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public sealed class AutoGarrisonManager : ITick, INotifyOtherProduction, INotifyPlayerDisconnected
{

	private readonly World world;

	private readonly Dictionary<Actor, Player> enabled = new Dictionary<Actor, Player>();

	private readonly Dictionary<Actor, Player> repairEnabled = new Dictionary<Actor, Player>();

	private readonly Dictionary<Actor, Player> aiDefaults = new Dictionary<Actor, Player>();

	private readonly HashSet<Player> disconnected = new HashSet<Player>();

	private readonly List<GarrisonJob> jobs = new List<GarrisonJob>();

	private readonly List<GarrisonCooldown> cooldowns = new List<GarrisonCooldown>();

	private static readonly FieldInfo EnterTarget = typeof(SaboteurEnter).GetField("target", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly FieldInfo RepairTarget = typeof(TechnicianEnter).GetField("target", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly FieldInfo RepairTasks = typeof(TechnicianRepairable).GetField("repairTasks", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly PropertyInfo Child = typeof(Activity).GetProperty("ChildActivity", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

	private ReservationIndex round6Reservations;

	public int JobCount => jobs.Count;

	public AutoGarrisonManager(World world)
	{
		this.world = world;
	}

	public bool Enabled(Actor factory)
	{
		if (Live(factory) && enabled.TryGetValue(factory, out var value) && factory.Owner == value)
		{
			return Active(value);
		}
		return false;
	}

	public bool RepairEnabled(Actor factory)
	{
		if (Live(factory) && repairEnabled.TryGetValue(factory, out var value) && factory.Owner == value)
		{
			return Active(value);
		}
		return false;
	}

	private bool EnabledFor(GarrisonJob job)
	{
		if (Live(job.Factory) && job.Factory.Owner == job.Owner)
		{
			if (!job.Repair)
			{
				return Enabled(job.Factory);
			}
			return RepairEnabled(job.Factory);
		}
		return false;
	}

	public void Toggle(Actor factory)
	{
		SetEnabled(factory, !Enabled(factory));
	}

	public void SetEnabled(Actor factory, bool value)
	{
		if (factory == null)
		{
			return;
		}
		if (value && Live(factory) && Active(factory.Owner) && factory.TraitOrDefault<AutoGarrisonQueue>() != null)
		{
			enabled[factory] = factory.Owner;
			return;
		}
		enabled.Remove(factory);
		GarrisonJob[] array = jobs.ToArray();
		foreach (GarrisonJob garrisonJob in array)
		{
			if (garrisonJob.Factory == factory && !garrisonJob.Repair)
			{
				Release(garrisonJob, stopUnit: true);
			}
		}
	}

	public void SetRepairEnabled(Actor factory, bool value)
	{
		if (factory == null)
		{
			return;
		}
		if (value && Live(factory) && Active(factory.Owner) && factory.TraitOrDefault<AutoGarrisonQueue>() != null)
		{
			repairEnabled[factory] = factory.Owner;
			return;
		}
		repairEnabled.Remove(factory);
		GarrisonJob[] array = jobs.ToArray();
		foreach (GarrisonJob garrisonJob in array)
		{
			if (garrisonJob.Factory == factory && garrisonJob.Repair)
			{
				Release(garrisonJob, stopUnit: true);
			}
		}
	}

	public bool Active(Player p)
	{
		if (p != null && p.WinState != WinState.Lost)
		{
			return !disconnected.Contains(p);
		}
		return false;
	}

	public static bool Live(Actor actor)
	{
		if (actor != null && !actor.Disposed && !actor.IsDead)
		{
			return actor.IsInWorld;
		}
		return false;
	}

	public static bool IsRepairUnit(string name)
	{
		if (!(name == "survivors_infantry_technician"))
		{
			return name == "evolved_infantry_mekanik";
		}
		return true;
	}

	public static bool IsUnit(string name)
	{
		if (!(name == "survivors_infantry_saboteur") && !(name == "evolved_infantry_vandal"))
		{
			return IsRepairUnit(name);
		}
		return true;
	}

	public bool ValidTarget(Player owner, Actor target)
	{
		if (!Live(target) || !Active(owner) || !Active(target.Owner) || !owner.IsAlliedWith(target.Owner))
		{
			return false;
		}
		SaboteurConquerable saboteurConquerable = target.TraitOrDefault<SaboteurConquerable>();
		if (saboteurConquerable != null && !saboteurConquerable.IsTraitDisabled)
		{
			return saboteurConquerable.Population < saboteurConquerable.Info.MaxPopulation;
		}
		return false;
	}

	public bool Repairing(Actor target)
	{
		if (!Live(target))
		{
			return false;
		}
		TechnicianRepairable technicianRepairable = target.TraitOrDefault<TechnicianRepairable>();
		ICollection collection = ((technicianRepairable == null) ? null : (RepairTasks.GetValue(technicianRepairable) as ICollection));
		if (collection != null)
		{
			return collection.Count > 0;
		}
		return false;
	}

	public bool ValidRepairTarget(Player owner, Actor target)
	{
		if (!Live(target) || !Active(owner) || !Active(target.Owner) || !owner.IsAlliedWith(target.Owner))
		{
			return false;
		}
		TechnicianRepairable technicianRepairable = target.TraitOrDefault<TechnicianRepairable>();
		Health health = target.TraitOrDefault<Health>();
		if (technicianRepairable != null && !technicianRepairable.IsTraitDisabled && target.TraitOrDefault<Building>() != null && health != null && health.HP > 0 && health.HP < health.MaxHP)
		{
			return !Repairing(target);
		}
		return false;
	}

	private static bool ContainsActivity(Activity root, Activity wanted)
	{
		if (root == null)
		{
			return false;
		}
		if (root == wanted)
		{
			return !root.IsCanceling;
		}
		if (!ContainsActivity((Activity)Child.GetValue(root), wanted))
		{
			return ContainsActivity(root.NextActivity, wanted);
		}
		return true;
	}

	private static Actor ManualTarget(Activity root, bool repair)
	{
		if (root == null)
		{
			return null;
		}
		FieldInfo fieldInfo = (repair ? RepairTarget : EnterTarget);
		if ((repair ? (root is TechnicianEnter) : (root is SaboteurEnter)) && !root.IsCanceling && fieldInfo != null)
		{
			return (Actor)fieldInfo.GetValue(root);
		}
		return ManualTarget((Activity)Child.GetValue(root), repair) ?? ManualTarget(root.NextActivity, repair);
	}

	private bool ManagedUnit(Actor actor)
	{
		if (actor != null)
		{
			return Reservations().ContainsUnit(actor);
		}
		return jobs.Exists((GarrisonJob job) => job.Unit == null);
	}

	public int Reserved(Actor target, GarrisonJob except)
	{
		return CountAutomatic(target, except, repair: false) + CountManual(target, repair: false);
	}

	public int RepairReserved(Actor target, GarrisonJob except)
	{
		return CountAutomatic(target, except, repair: true) + CountManual(target, repair: true);
	}

	public int RepairSlots(Player owner, Actor target, GarrisonJob except)
	{
		if (!ValidRepairTarget(owner, target) || RepairReserved(target, except) != 0)
		{
			return 0;
		}
		return 1;
	}

	private int Vacancy(GarrisonJob job)
	{
		if (!job.Repair)
		{
			return FreeSlots(job.Owner, job.Target, job);
		}
		return RepairSlots(job.Owner, job.Target, job);
	}

	public int FreeSlots(Player owner, Actor target, GarrisonJob except)
	{
		if (!ValidTarget(owner, target))
		{
			return 0;
		}
		SaboteurConquerable saboteurConquerable = target.TraitOrDefault<SaboteurConquerable>();
		return Math.Max(0, saboteurConquerable.Info.MaxPopulation - saboteurConquerable.Population - Reserved(target, except));
	}

	private bool Cooling(Actor source, Actor target)
	{
		foreach (GarrisonCooldown cooldown in cooldowns)
		{
			if (cooldown.Source == source && cooldown.Target == target && cooldown.Until > world.WorldTick)
			{
				return true;
			}
		}
		return false;
	}

	private void Cool(Actor source, Actor target)
	{
		if (source != null && target != null)
		{
			cooldowns.Add(new GarrisonCooldown(source, target, world.WorldTick + 600));
		}
	}

	public bool FactoryCanReach(Actor factory, string unitType, Actor target)
	{
		MobileInfo mobileInfo = world.Map.Rules.Actors[unitType].TraitInfoOrDefault<MobileInfo>();
		Exit exit = factory.TraitOrDefault<Exit>();
		if (mobileInfo == null || exit == null)
		{
			return false;
		}
		Locomotor locomotor = null;
		foreach (Locomotor item in world.WorldActor.TraitsImplementing<Locomotor>())
		{
			if (item.Info.Name == mobileInfo.Locomotor)
			{
				locomotor = item;
				break;
			}
		}
		DomainIndex domainIndex = world.WorldActor.TraitOrDefault<DomainIndex>();
		if (locomotor == null || domainIndex == null)
		{
			return false;
		}
		CPos cPos = world.Map.CellContaining(factory.CenterPosition + exit.Info.SpawnOffset);
		CPos p = cPos;
		bool flag = false;
		for (int i = 1; i <= 3; i++)
		{
			if (flag)
			{
				break;
			}
			for (int j = -i; j <= i; j++)
			{
				CPos cPos2 = cPos + new CVec(j, i);
				if (world.Map.Contains(cPos2) && mobileInfo.CanEnterCell(world, factory, cPos2))
				{
					p = cPos2;
					flag = true;
					break;
				}
			}
		}
		if (!flag)
		{
			return false;
		}
		Building building = target.TraitOrDefault<Building>();
		if (building == null)
		{
			return false;
		}
		(CPos, SubCell)[] array = building.OccupiedCells();
		for (int k = 0; k < array.Length; k++)
		{
			(CPos, SubCell) tuple = array[k];
			CVec[] directions = CVec.Directions;
			foreach (CVec cVec in directions)
			{
				CPos cPos3 = tuple.Item1 + cVec;
				if (world.Map.Contains(cPos3) && mobileInfo.CanEnterCell(world, factory, cPos3) && domainIndex.IsPassable(p, cPos3, locomotor))
				{
					return true;
				}
			}
		}
		return false;
	}

	public bool UnitCanReach(Actor unit, Actor target)
	{
		Mobile mobile = unit.TraitOrDefault<Mobile>();
		if (mobile == null || mobile.Pathfinder == null)
		{
			return false;
		}
		if (unit.Location == target.Location)
		{
			return true;
		}
		return mobile.Pathfinder.FindUnitPath(unit.Location, target.Location, unit, target, BlockedByActor.Immovable).Count > 0;
	}

	public Actor SelectTarget(Player owner, Actor source, string unitType, GarrisonJob except, bool produced)
	{
		bool flag = IsRepairUnit(unitType);
		List<Actor> list = new List<Actor>();
		List<Actor> list2 = new List<Actor>();
		Dictionary<Actor, List<Player>> dictionary = null;
		foreach (Actor item in flag ? world.ActorsHavingTrait<TechnicianRepairable>() : world.ActorsHavingTrait<SaboteurConquerable>())
		{
			if (!(flag ? ValidRepairTarget(owner, item) : ValidTarget(owner, item)))
			{
				continue;
			}
			int num = 1;
			if (!flag)
			{
				SaboteurConquerable saboteurConquerable = item.TraitOrDefault<SaboteurConquerable>();
				num = saboteurConquerable.Info.MaxPopulation - saboteurConquerable.Population;
			}
			int num2 = CountAutomatic(item, except, flag);
			if (num2 >= num)
			{
				continue;
			}
			dictionary = dictionary ?? SnapshotManualTargets(flag);
			if (dictionary.TryGetValue(item, out var value))
			{
				foreach (Player item2 in value)
				{
					if (item2.IsAlliedWith(item.Owner))
					{
						num2++;
					}
				}
			}
			if (num2 < num && !Cooling(source, item) && (produced ? UnitCanReach(source, item) : FactoryCanReach(source, unitType, item)))
			{
				((item.Owner == owner) ? list : list2).Add(item);
			}
		}
		List<Actor> list3 = ((list.Count != 0) ? list : list2);
		if (list3.Count != 0)
		{
			return list3[world.SharedRandom.Next(list3.Count)];
		}
		return null;
	}

	public GarrisonJob JobFor(ProductionItem item)
	{
		foreach (GarrisonJob job in jobs)
		{
			if (job.Item == item)
			{
				return job;
			}
		}
		return null;
	}

	public void TakeManualControl(Actor unit)
	{
		GarrisonJob[] array = jobs.ToArray();
		foreach (GarrisonJob garrisonJob in array)
		{
			if (garrisonJob.Unit == unit)
			{
				Release(garrisonJob, stopUnit: false);
			}
		}
	}

	public bool CanProduce(GarrisonJob job)
	{
		if (EnabledFor(job) && Active(job.Owner) && Live(job.Factory) && job.Factory.Owner == job.Owner)
		{
			return Vacancy(job) > 0;
		}
		return false;
	}

	public void Release(GarrisonJob job, bool stopUnit)
	{
		if (RemoveReservedJob(jobs, job, this))
		{
			if (job.Item != null && job.Queue != null && job.Queue.AllQueued().Contains(job.Item))
			{
				((job.Owner.PlayerActor == null) ? null : job.Owner.PlayerActor.TraitOrDefault<PlayerResources>())?.GiveCash(Math.Max(0, job.Item.TotalCost - job.Item.RemainingCost));
				job.Item.Infinite = false;
				job.Queue.EndProduction(job.Item);
			}
			if (stopUnit && Live(job.Unit) && job.Unit.Owner == job.Owner && job.Activity != null && ContainsActivity(job.Unit.CurrentActivity, job.Activity))
			{
				job.Unit.CancelActivity();
			}
			SetReservedTarget(job, null, this);
			job.Item = null;
		}
	}

	private void Dispatch(GarrisonJob job)
	{
		if (job.Target != null)
		{
			job.Activity = (job.Repair ? ((Enter)new TechnicianEnter(job.Unit, Target.FromActor(job.Target), job.Owner.Color)) : ((Enter)new SaboteurEnter(job.Unit, Target.FromActor(job.Target), job.Owner.Color)));
			job.Unit.QueueActivity(queued: false, job.Activity);
			job.LastCell = job.Unit.Location;
			job.LastMoveTick = (job.DispatchTick = world.WorldTick);
		}
	}

	public void UnitProducedByOther(Actor self, Actor producer, Actor unit, string productionType, TypeDictionary inits)
	{
		GarrisonTicket orDefault = inits.GetOrDefault<GarrisonTicket>();
		if (orDefault == null)
		{
			return;
		}
		GarrisonJob job = orDefault.Job;
		if (!jobs.Contains(job))
		{
			return;
		}
		if (!EnabledFor(job) || !Active(job.Owner) || !Live(unit) || unit.Owner != job.Owner)
		{
			Release(job, stopUnit: false);
			return;
		}
		SetReservedUnit(job, unit, this);
		job.Item = null;
		job.SpawnPending = false;
		if (Vacancy(job) == 0 || !UnitCanReach(unit, job.Target))
		{
			SetReservedTarget(job, SelectTarget(job.Owner, unit, job.UnitType, job, produced: true), this);
		}
		Dispatch(job);
	}

	public void PlayerDisconnected(Actor self, Player player)
	{
		disconnected.Add(player);
		GarrisonJob[] array = jobs.ToArray();
		foreach (GarrisonJob garrisonJob in array)
		{
			if (garrisonJob.Owner == player)
			{
				Release(garrisonJob, stopUnit: true);
			}
		}
		PruneModes();
	}

	private void UpdateJob(GarrisonJob job)
	{
		if (!EnabledFor(job) || !Active(job.Owner))
		{
			Release(job, stopUnit: true);
			return;
		}
		if (job.Unit == null)
		{
			if (!Live(job.Factory) || job.Factory.Owner != job.Owner)
			{
				Release(job, stopUnit: false);
			}
			else if (job.SpawnPending)
			{
				if (world.WorldTick - job.SpawnTick > 5)
				{
					Release(job, stopUnit: false);
				}
			}
			else if (job.Item == null || !job.Queue.AllQueued().Contains(job.Item))
			{
				Release(job, stopUnit: false);
			}
			else if (Vacancy(job) == 0)
			{
				SetReservedTarget(job, SelectTarget(job.Owner, job.Factory, job.UnitType, job, produced: false), this);
				if (job.Target == null)
				{
					Release(job, stopUnit: false);
				}
			}
			return;
		}
		if (!Live(job.Unit) || job.Unit.Owner != job.Owner)
		{
			Release(job, stopUnit: false);
			return;
		}
		if (job.Activity != null && world.WorldTick - job.DispatchTick > 3 && !ContainsActivity(job.Unit.CurrentActivity, job.Activity))
		{
			Cool(job.Unit, job.Target);
			Cool(job.Factory, job.Target);
			job.Activity = null;
			SetReservedTarget(job, null, this);
		}
		if (job.Target == null && world.WorldTick % 25 != 0)
		{
			return;
		}
		bool flag = Vacancy(job) == 0;
		if (job.Unit.Location != job.LastCell)
		{
			job.LastCell = job.Unit.Location;
			job.LastMoveTick = world.WorldTick;
		}
		bool flag2 = job.Activity != null && world.WorldTick - job.LastMoveTick > 200;
		if (flag2)
		{
			Cool(job.Unit, job.Target);
			Cool(job.Factory, job.Target);
		}
		if ((flag | flag2) || job.Target == null)
		{
			if (job.Activity != null && ContainsActivity(job.Unit.CurrentActivity, job.Activity))
			{
				job.Unit.CancelActivity();
			}
			job.Activity = null;
			SetReservedTarget(job, SelectTarget(job.Owner, job.Unit, job.UnitType, job, produced: true), this);
			Dispatch(job);
		}
	}

	private void QueueNext(Actor factory)
	{
		if (Enabled(factory))
		{
			QueueKind(factory, repair: false);
		}
		if (RepairEnabled(factory))
		{
			QueueKind(factory, repair: true);
		}
	}

	private void QueueKind(Actor factory, bool repair)
	{
		if (!Live(factory) || !Active(factory.Owner))
		{
			SetEnabled(factory, value: false);
			SetRepairEnabled(factory, value: false);
			return;
		}
		Player owner = factory.Owner;
		int num = 0;
		foreach (GarrisonJob job in jobs)
		{
			if (job.Factory == factory && job.Owner == owner && job.Repair == repair)
			{
				if (job.Unit == null || job.Target == null)
				{
					return;
				}
				num++;
			}
		}
		if (num >= 4)
		{
			return;
		}
		foreach (AutoGarrisonQueue item in factory.TraitsImplementing<AutoGarrisonQueue>())
		{
			if (!item.Enabled)
			{
				continue;
			}
			OpenRA.Mods.Common.Traits.Production trait = item.MostLikelyProducer().Trait;
			if (trait == null || trait.IsTraitDisabled || trait.IsTraitPaused)
			{
				continue;
			}
			foreach (ActorInfo item2 in item.BuildableItems())
			{
				if (!IsUnit(item2.Name) || IsRepairUnit(item2.Name) != repair || (factory.Info.Name.StartsWith("survivors_", StringComparison.Ordinal) && item2.Name != (repair ? "survivors_infantry_technician" : "survivors_infantry_saboteur")) || (factory.Info.Name.StartsWith("evolved_", StringComparison.Ordinal) && item2.Name != (repair ? "evolved_infantry_mekanik" : "evolved_infantry_vandal")))
				{
					continue;
				}
				bool flag = false;
				foreach (ProductionItem item3 in item.AllQueued())
				{
					if (IsUnit(item3.Item) && IsRepairUnit(item3.Item) == repair)
					{
						flag = true;
						break;
					}
				}
				if (flag)
				{
					continue;
				}
				Actor actor = SelectTarget(owner, factory, item2.Name, null, produced: false);
				if (actor == null)
				{
					continue;
				}
				HashSet<ProductionItem> hashSet = new HashSet<ProductionItem>(item.AllQueued());
				item.ResolveOrder(factory, Order.StartProduction(factory, item2.Name, 1));
				foreach (ProductionItem item4 in item.AllQueued())
				{
					if (!hashSet.Contains(item4) && item4.Item == item2.Name)
					{
						List<GarrisonJob> list = jobs;
						GarrisonJob garrisonJob = new GarrisonJob
						{
							Owner = owner,
							Factory = factory,
							Queue = item,
							Item = item4,
							UnitType = item2.Name
						};
						SetReservedTarget(garrisonJob, actor, this);
						garrisonJob.Repair = repair;
						AddReservedJob(list, garrisonJob, this);
						return;
					}
				}
			}
		}
	}

	public void Tick(Actor self)
	{
		PruneModes();
		InitializeAIFactories();
		GarrisonJob[] array = jobs.ToArray();
		foreach (GarrisonJob job in array)
		{
			UpdateJob(job);
		}
		if (world.WorldTick % 25 != 0)
		{
			return;
		}
		for (int num = cooldowns.Count - 1; num >= 0; num--)
		{
			if (cooldowns[num].Until <= world.WorldTick || !Live(cooldowns[num].Source) || !Live(cooldowns[num].Target))
			{
				cooldowns.RemoveAt(num);
			}
		}
		foreach (Actor actor in world.Actors)
		{
			if (Enabled(actor) || RepairEnabled(actor))
			{
				QueueNext(actor);
			}
		}
	}

	private void PruneModes()
	{
		Actor[] array = enabled.Keys.ToArray();
		foreach (Actor actor in array)
		{
			if (!Enabled(actor))
			{
				enabled.Remove(actor);
			}
		}
		array = repairEnabled.Keys.ToArray();
		foreach (Actor actor2 in array)
		{
			if (!RepairEnabled(actor2))
			{
				repairEnabled.Remove(actor2);
			}
		}
	}

	public void InitializeAIFactories()
	{
		Actor[] array = aiDefaults.Keys.ToArray();
		foreach (Actor actor in array)
		{
			if (!Live(actor) || actor.Owner != aiDefaults[actor] || !actor.Owner.IsBot || !Active(actor.Owner))
			{
				aiDefaults.Remove(actor);
			}
		}
		foreach (Actor item in world.ActorsHavingTrait<AutoGarrisonQueue>())
		{
			if (Live(item) && item.Owner.IsBot && Active(item.Owner) && !aiDefaults.ContainsKey(item))
			{
				aiDefaults.Add(item, item.Owner);
				SetEnabled(item, value: true);
				SetRepairEnabled(item, value: true);
			}
		}
	}

	private ReservationIndex Reservations()
	{
		if (round6Reservations != null)
		{
			return round6Reservations;
		}
		round6Reservations = new ReservationIndex();
		foreach (GarrisonJob job in jobs)
		{
			round6Reservations.Add(job);
		}
		return round6Reservations;
	}

	private static void AddReservedJob(List<GarrisonJob> jobs, GarrisonJob job, AutoGarrisonManager manager)
	{
		jobs.Add(job);
		manager.round6Reservations?.Add(job);
	}

	private static bool RemoveReservedJob(List<GarrisonJob> jobs, GarrisonJob job, AutoGarrisonManager manager)
	{
		if (!jobs.Remove(job))
		{
			return false;
		}
		manager.round6Reservations?.Remove(job);
		return true;
	}

	private static void SetReservedTarget(GarrisonJob job, Actor target, AutoGarrisonManager manager)
	{
		manager.round6Reservations?.ChangeTarget(job, target);
		job.Target = target;
	}

	private static void SetReservedUnit(GarrisonJob job, Actor unit, AutoGarrisonManager manager)
	{
		manager.round6Reservations?.ChangeUnit(job, unit);
		job.Unit = unit;
	}

	private int CountAutomatic(Actor target, GarrisonJob except, bool repair)
	{
		List<GarrisonJob> list = ((target == null) ? jobs : Reservations().ForTarget(target));
		int num = 0;
		if (list != null)
		{
			foreach (GarrisonJob item in list)
			{
				if (item != except && item.Repair == repair && item.Target == target && Active(item.Owner) && EnabledFor(item))
				{
					num++;
				}
			}
		}
		return num;
	}

	private IEnumerable<Actor> Workers(bool repair)
	{
		if (!repair)
		{
			return world.ActorsHavingTrait<Saboteur>();
		}
		return world.ActorsHavingTrait<Technician>();
	}

	private int CountManual(Actor target, bool repair)
	{
		int num = 0;
		foreach (Actor item in Workers(repair))
		{
			if (Live(item) && !ManagedUnit(item) && item.Owner.IsAlliedWith(target.Owner) && ManualTarget(item.CurrentActivity, repair) == target)
			{
				num++;
			}
		}
		return num;
	}

	private Dictionary<Actor, List<Player>> SnapshotManualTargets(bool repair)
	{
		Dictionary<Actor, List<Player>> dictionary = new Dictionary<Actor, List<Player>>();
		foreach (Actor item in Workers(repair))
		{
			if (!Live(item) || ManagedUnit(item))
			{
				continue;
			}
			Actor actor = ManualTarget(item.CurrentActivity, repair);
			if (actor != null)
			{
				if (!dictionary.TryGetValue(actor, out var value))
				{
					dictionary.Add(actor, value = new List<Player>());
				}
				value.Add(item.Owner);
			}
		}
		return dictionary;
	}
}
