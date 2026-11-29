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

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Traits;

using Common.Traits;
using Construction.Traits;
using JetBrains.Annotations;
using Misc.Traits;
using Oil.Traits;
using OpenRA.Traits;
using Production.Traits;
using Repairbays.Traits;
using Researching.Traits;

[UsedImplicitly]
public class BotBaseBuilderInfo : ConditionalTraitInfo
{
	public override object Create(ActorInitializer init)
	{
		return new BotBaseBuilder(init.World, this);
	}
}

public class BotBaseBuilder : ConditionalTrait<BotBaseBuilderInfo>, IBotTick
{
	private readonly string[] bases;
	private readonly string[] powerStations;
	private readonly string[] researchers;
	private readonly string[] factories;
	private readonly string[] superWeapons;
	private readonly string[] moneyGenerators;
	private readonly string[] repairers;
	private ProductionQueue[] queues = Array.Empty<ProductionQueue>();
	private PlayerResources? resources;

	public BotBaseBuilder(World world, BotBaseBuilderInfo info)
		: base(info)
	{
		this.bases = world.Map.Rules.Actors.Where(a => a.Value.HasTraitInfo<BaseBuildingInfo>()).Select(e => e.Key).ToArray();
		this.powerStations = world.Map.Rules.Actors.Where(a => a.Value.HasTraitInfo<PowerStationInfo>()).Select(e => e.Key).ToArray();
		this.researchers = world.Map.Rules.Actors.Where(a => a.Value.HasTraitInfo<ResearchesInfo>()).Select(e => e.Key).ToArray();
		this.factories = world.Map.Rules.Actors.Where(a => a.Value.HasTraitInfo<AdvancedProductionInfo>()).Select(e => e.Key).ToArray();
		this.superWeapons = world.Map.Rules.Actors.Where(a => a.Value.HasTraitInfo<AdvancedAirstrikePowerInfo>()).Select(e => e.Key).ToArray();
		this.moneyGenerators = world.Map.Rules.Actors.Where(a => a.Value.HasTraitInfo<CashTricklerInfo>()).Select(e => e.Key).ToArray();
		this.repairers = world.Map.Rules.Actors.Where(a => a.Value.HasTraitInfo<RepairsVehiclesInfo>()).Select(e => e.Key).ToArray();
	}

	protected override void Created(Actor self)
	{
		this.queues = self.Owner.PlayerActor.TraitsImplementing<ProductionQueue>().ToArray();
		this.resources = self.Owner.PlayerActor.TraitsImplementing<PlayerResources>().FirstOrDefault();
	}

	void IBotTick.BotTick(IBot bot)
	{
		// For performance we delay some ai tasks => OpenKrush runs with 25 ticks per second (at normal speed).
		if (bot.Player.World.WorldTick % 25 != 0)
			return;

		this.HandleBuildings(bot);
		this.HandleTowers(bot);
	}

	private void HandleBuildings(IBot bot)
	{
		Player player = bot.Player;
		World world = player.World;
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		bool flag = false;
		bool flag2 = false;
		bool flag3 = false;
		int num = 0;
		bool flag4 = false;
		int num2 = 0;
		int num3 = 0;
		foreach (Actor actor in world.Actors)
		{
			if (actor.Owner != player || !actor.IsInWorld || actor.IsDead || actor.Disposed)
			{
				continue;
			}

			TechLevelBuildableInfo techLevelBuildableInfo = actor.Info.TraitInfoOrDefault<TechLevelBuildableInfo>();
			if (techLevelBuildableInfo == null || !techLevelBuildableInfo.Queue.Contains("building"))
			{
				continue;
			}

			string name = actor.Info.Name;
			dictionary.TryGetValue(name, out var value);
			dictionary[name] = value + 1;
			flag |= Array.IndexOf(bases, name) >= 0;
			num3 = Math.Max(num3, actor.TraitOrDefault<Researchable>()?.Level ?? 0);
			bool flag5 = IsConstructionComplete(actor);
			flag2 |= flag5;
			flag3 |= !flag5;
			if (Array.IndexOf(powerStations, name) >= 0)
			{
				num2++;
				PowerStation powerStation = actor.TraitOrDefault<PowerStation>();
				if (flag5 && powerStation != null && !powerStation.IsTraitDisabled)
				{
					num++;
				}
			}

			AdvancedProduction advancedProduction = actor.TraitOrDefault<AdvancedProduction>();
			flag4 |= flag5 && advancedProduction != null && !advancedProduction.IsTraitDisabled;
		}

		if (num == 0 || !flag4)
		{
			refineryReadySince = 0;
			refineryClockCount = 0;
		}
		else if (refineryReadySince == 0 || refineryClockCount != num)
		{
			refineryReadySince = world.WorldTick;
			refineryClockCount = num;
		}

		if (num >= 4)
		{
			hadFourRefineries = true;
		}

		if (flag3)
		{
			extraReadySince = 0;
		}

		if (resources == null || resources.Cash == 0 || !flag2)
		{
			return;
		}

		ProductionQueue? productionQueue = null;
		ProductionQueue[] array = queues;
		foreach (ProductionQueue productionQueue2 in array)
		{
			if (productionQueue2.Info.Type == "building")
			{
				productionQueue = productionQueue2;
				break;
			}
		}

		if (productionQueue == null)
		{
			return;
		}

		List<ActorInfo> list = new List<ActorInfo>(productionQueue.BuildableItems());
		if ((!flag && TryBuildCategory(bot, productionQueue, list, bases, PlacementType.NearBase)) || flag3)
		{
			return;
		}

		int num4 = Math.Max(1, num3);
		bool flag6 = num2 > 0 && num2 < 4 && num2 == refineryClockCount && refineryReadySince > 0 && world.WorldTick - refineryReadySince >= 3750;
		if (((num2 < Math.Min(4, num4) || (hadFourRefineries && num2 < 4)) | flag6) && TryBuildCategory(bot, productionQueue, list, powerStations, PlacementType.NearOil))
		{
			return;
		}

		string[] array2 = factories;
		foreach (string text in array2)
		{
			if (dictionary.TryGetValue(text, out var value2) && value2 >= num4)
			{
				continue;
			}

			foreach (ActorInfo item in list)
			{
				if (item.Name == text && TryPlaceConstruction(bot, item, PlacementType.NearBase, productionQueue))
				{
					return;
				}
			}
		}

		if (TryBuildCategory(bot, productionQueue, list, researchers, PlacementType.NearBase) || TryBuildCategory(bot, productionQueue, list, superWeapons, PlacementType.NearBase) || TryBuildCategory(bot, productionQueue, list, moneyGenerators, PlacementType.NearBase))
		{
			return;
		}

		foreach (ActorInfo item2 in list)
		{
			if (Array.IndexOf(repairers, item2.Name) >= 0 && !dictionary.ContainsKey(item2.Name) && TryPlaceConstruction(bot, item2, PlacementType.NearOil, productionQueue))
			{
				return;
			}
		}

		int num5 = 0;
		array2 = repairers;
		foreach (string key in array2)
		{
			if (dictionary.TryGetValue(key, out var value3))
			{
				num5 += value3;
			}
		}

		if (!flag || num2 < 4 || num5 == 0 || HasPendingCorePlan(list, dictionary, num4) || HasPendingTowerPlan(player))
		{
			extraReadySince = 0;
		}
		else if (extraReadySince == 0)
		{
			extraReadySince = world.WorldTick;
		}
		else if (world.WorldTick - extraReadySince >= 3750)
		{
			if (num5 < 3 && num5 - 1 < num2 - 4 && TryBuildExtra(bot, productionQueue, list, repairers, num5, 3))
			{
				extraReadySince = 0;
			}
			else if (TryBuildExtra(bot, productionQueue, list, powerStations, num2, 8))
			{
				extraReadySince = 0;
			}
			else if (TryBuildExtra(bot, productionQueue, list, repairers, num5, 3))
			{
				extraReadySince = 0;
			}
		}
	}

	private void HandleTowers(IBot bot)
	{
		if (this.resources == null || this.resources.Cash == 0)
			return;

		var queue = this.queues.FirstOrDefault(q => q.Info.Type == "tower");

		if (queue == null)
			return;

		var towers = bot.Player.World.Actors
			.Where(a => a.Owner == bot.Player && (a.Info.TraitInfoOrDefault<TechLevelBuildableInfo>()?.Queue.Contains("tower") ?? false))
			.ToArray();

		var constructedTowers = towers.Where(
				building =>
				{
					var selfConstructing = building.TraitOrDefault<SelfConstructing>();

					return selfConstructing is not { IsConstructing: true };
				}
			)
			.ToArray();

		if (constructedTowers.Length < towers.Length)
			return;

		var tower = queue.BuildableItems().OrderBy(info => info.TraitInfoOrDefault<TechLevelBuildableInfo>()?.Level ?? 0).FirstOrDefault();

		if (tower == null)
			return;

		this.PlaceConstruction(bot, tower, PlacementType.NearEnemy, queue);
	}

	private void PlaceConstruction(IBot bot, ActorInfo actorInfo, PlacementType type, ProductionQueue queue)
	{
		TryPlaceConstruction(bot, actorInfo, type, queue);
	}

	private CPos? ChooseBuildTarget(World world, Player player, int maxRange, ActorInfo actorInfo, PlacementType type)
	{
		RequiresBuildableAreaInfo requiresBuildableAreaInfo = actorInfo.TraitInfoOrDefault<RequiresBuildableAreaInfo>();
		BuildingInfo buildingInfo = actorInfo.TraitInfoOrDefault<BuildingInfo>();
		if (requiresBuildableAreaInfo == null || buildingInfo == null || requiresBuildableAreaInfo.AreaTypes.Count == 0)
		{
			return null;
		}

		List<CPos> list = new List<CPos>();
		HashSet<CPos> hashSet = new HashSet<CPos>();
		HashSet<CPos> hashSet2 = new HashSet<CPos>();
		foreach (TraitPair<GivesBuildableArea> item in world.ActorsWithTrait<GivesBuildableArea>())
		{
			Actor actor = item.Actor;
			if (actor.Owner != player || !actor.IsInWorld || actor.IsDead || actor.Disposed || !requiresBuildableAreaInfo.AreaTypes.Overlaps(item.Trait.AreaTypes))
			{
				continue;
			}

			list.Add(actor.Location);
			CVec cVec = actor.Info.TraitInfoOrDefault<BuildingInfo>()?.Dimensions ?? new CVec(1, 1);
			int num = actor.Location.X - maxRange - buildingInfo.Dimensions.X + 1;
			int num2 = actor.Location.Y - maxRange - buildingInfo.Dimensions.Y + 1;
			int num3 = actor.Location.X + maxRange + cVec.X - 1;
			int num4 = actor.Location.Y + maxRange + cVec.Y - 1;
			for (int i = num2; i <= num4; i++)
			{
				for (int j = num; j <= num3; j++)
				{
					CPos cPos = new CPos(j, i);
					if (hashSet.Add(cPos) && world.Map.Contains(cPos) && world.CanPlaceBuilding(cPos, actorInfo, buildingInfo, null))
					{
						hashSet2.Add(cPos);
					}
				}
			}
		}

		if (hashSet2.Count == 0)
		{
			return null;
		}

		List<CPos> list2 = new List<CPos>();
		if (type != PlacementType.NearOil)
		{
			foreach (Actor actor2 in world.Actors)
			{
				if (Array.IndexOf(bases, actor2.Info.Name) >= 0 && actor2.IsInWorld && !actor2.IsDead && ((type == PlacementType.NearBase) ? (actor2.Owner == player) : (actor2.Owner.RelationshipWith(player) == PlayerRelationship.Enemy)))
				{
					list2.Add(actor2.Location);
				}
			}
		}

		if (list2.Count == 0)
		{
			list2 = list;
		}

		CPos cPos2 = list2[world.LocalRandom.Next(list2.Count)];
		CPos? result = null;
		int num5 = int.MaxValue;
		bool flag = false;
		List<CPos> list3 = new List<CPos>();
		if (Array.IndexOf(repairers, actorInfo.Name) >= 0)
		{
			foreach (Actor actor3 in world.Actors)
			{
				if (actor3.Owner == player && actor3.IsInWorld && !actor3.IsDead && !actor3.Disposed && Array.IndexOf(repairers, actor3.Info.Name) >= 0)
				{
					list3.Add(actor3.Location);
				}
			}
		}

		int num6 = -1;
		foreach (CPos item2 in hashSet2)
		{
			bool flag2 = HasSurroundingSpace(hashSet2, item2);
			int lengthSquared = (item2 - cPos2).LengthSquared;
			int num7 = int.MaxValue;
			foreach (CPos item3 in list3)
			{
				num7 = Math.Min(num7, (item2 - item3).LengthSquared);
			}

			if (flag && !flag2)
			{
				continue;
			}

			if (flag2 == flag)
			{
				bool num8;
				if (list3.Count != 0)
				{
					if (num7 < num6)
					{
						continue;
					}

					if (num7 != num6)
					{
						goto IL_041b;
					}

					num8 = lengthSquared >= num5;
				}
				else
				{
					num8 = lengthSquared >= num5;
				}

				if (num8)
				{
					continue;
				}
			}

			goto IL_041b;
			IL_041b:
				if (buildingInfo.IsCloseEnoughToBase(world, player, actorInfo, item2))
				{
					result = item2;
					num5 = lengthSquared;
					flag = flag2;
					num6 = num7;
				}
		}

		return result;
	}

	private int refineryReadySince;

	private int refineryClockCount;

	private bool hadFourRefineries;

	private int extraReadySince;

	private static bool IsConstructionComplete(Actor actor)
	{
		return !(actor.TraitOrDefault<SelfConstructing>()?.IsConstructing ?? false);
	}

	private bool TryBuildCategory(IBot bot, ProductionQueue queue, List<ActorInfo> buildables, string[] types, PlacementType placement)
	{
		foreach (ActorInfo buildable in buildables)
		{
			if (Array.IndexOf(types, buildable.Name) >= 0 && TryPlaceConstruction(bot, buildable, placement, queue))
			{
				return true;
			}
		}

		return false;
	}

	private bool TryPlaceConstruction(IBot bot, ActorInfo actorInfo, PlacementType placement, ProductionQueue queue)
	{
		World world = bot.Player.World;
		CPos? cPos = ChooseBuildTarget(world, bot.Player, actorInfo.TraitInfoOrDefault<RequiresBuildableAreaInfo>()?.Adjacent ?? 0, actorInfo, placement);
		if (!cPos.HasValue)
		{
			return false;
		}

		bot.QueueOrder(new Order("PlaceBuilding", bot.Player.PlayerActor, Target.FromCell(world, cPos.Value), queued: false) { TargetString = actorInfo.Name, ExtraData = queue.Actor.ActorID, SuppressVisualFeedback = true });
		return true;
	}

	private static bool HasSurroundingSpace(HashSet<CPos> open, CPos cell)
	{
		for (int i = -1; i <= 1; i++)
		{
			for (int j = -1; j <= 1; j++)
			{
				if (!open.Contains(cell + new CVec(j, i)))
				{
					return false;
				}
			}
		}

		return true;
	}

	private bool HasPendingCorePlan(List<ActorInfo> buildables, Dictionary<string, int> counts, int techQuota)
	{
		foreach (ActorInfo buildable in buildables)
		{
			counts.TryGetValue(buildable.Name, out var value);
			int num = 0;
			if (Array.IndexOf(factories, buildable.Name) >= 0)
			{
				num = techQuota;
			}
			else if (Array.IndexOf(repairers, buildable.Name) >= 0 || Array.IndexOf(bases, buildable.Name) >= 0)
			{
				num = 1;
			}
			else if (Array.IndexOf(researchers, buildable.Name) >= 0 || Array.IndexOf(superWeapons, buildable.Name) >= 0 || Array.IndexOf(moneyGenerators, buildable.Name) >= 0)
			{
				num = Math.Max(1, buildable.TraitInfoOrDefault<TechLevelBuildableInfo>()?.BuildLimit ?? 1);
			}

			int num2 = buildable.TraitInfoOrDefault<TechLevelBuildableInfo>()?.BuildLimit ?? 0;
			if (num2 > 0)
			{
				num = Math.Min(num, num2);
			}

			if (value < num)
			{
				return true;
			}
		}

		return false;
	}

	private bool TryBuildExtra(IBot bot, ProductionQueue queue, List<ActorInfo> buildables, string[] names, int count, int limit)
	{
		if (count < limit)
		{
			return TryBuildCategory(bot, queue, buildables, names, PlacementType.NearBase);
		}

		return false;
	}

	private bool HasPendingTowerPlan(Player player)
	{
		ProductionQueue[] array = queues;
		foreach (ProductionQueue productionQueue in array)
		{
			if (productionQueue.Info.Type == "tower" && productionQueue.BuildableItems().Any())
			{
				return true;
			}
		}

		foreach (Actor actor in player.World.Actors)
		{
			if (actor.Owner == player && actor.IsInWorld && !actor.IsDead && !actor.Disposed)
			{
				TechLevelBuildableInfo techLevelBuildableInfo = actor.Info.TraitInfoOrDefault<TechLevelBuildableInfo>();
				if (techLevelBuildableInfo != null && techLevelBuildableInfo.Queue.Contains("tower") && !IsConstructionComplete(actor))
				{
					return true;
				}
			}
		}

		return false;
	}
}
