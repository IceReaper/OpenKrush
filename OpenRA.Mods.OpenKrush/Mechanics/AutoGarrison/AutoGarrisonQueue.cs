// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Production.Traits;
using OpenRA.Primitives;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public sealed class AutoGarrisonQueue : AdvancedProductionQueue
{
	private readonly Actor factory;

	public AutoGarrisonQueue(ActorInitializer init, AdvancedProductionQueueInfo info)
		: base(init, init.Self, info)
	{
		factory = init.Self;
	}

	protected override bool BuildUnit(ActorInfo unit)
	{
		AutoGarrisonManager autoGarrisonManager = factory.World.WorldActor.TraitOrDefault<AutoGarrisonManager>();
		ProductionItem productionItem = null;
		foreach (ProductionItem item in AllQueued())
		{
			if (item.Done && item.Item == unit.Name)
			{
				productionItem = item;
				break;
			}
		}
		GarrisonJob garrisonJob = ((productionItem == null || autoGarrisonManager == null) ? null : autoGarrisonManager.JobFor(productionItem));
		if (garrisonJob == null)
		{
			return base.BuildUnit(unit);
		}
		if (!autoGarrisonManager.CanProduce(garrisonJob))
		{
			autoGarrisonManager.Release(garrisonJob, stopUnit: false);
			return false;
		}
		OpenRA.Mods.Common.Traits.Production trait = MostLikelyProducer().Trait;
		if (!AutoGarrisonManager.Live(factory) || trait == null || trait.IsTraitDisabled || trait.IsTraitPaused)
		{
			return false;
		}
		BuildableInfo buildableInfo = unit.TraitInfo<BuildableInfo>();
		DeveloperMode developerMode = factory.Owner.PlayerActor.TraitOrDefault<DeveloperMode>();
		string productionType = ((developerMode != null && developerMode.AllTech) ? Info.Type : (buildableInfo.BuildAtProductionType ?? Info.Type));
		TypeDictionary inits = new TypeDictionary
		{
			new OwnerInit(factory.Owner),
			new FactionInit(BuildableInfo.GetInitialFaction(unit, Faction)),
			new GarrisonTicket(garrisonJob)
		};
		if (!trait.Produce(factory, unit, productionType, inits, productionItem.TotalCost))
		{
			return false;
		}
		EndProduction(productionItem);
		garrisonJob.Item = null;
		garrisonJob.SpawnPending = true;
		garrisonJob.SpawnTick = factory.World.WorldTick;
		return true;
	}
}
