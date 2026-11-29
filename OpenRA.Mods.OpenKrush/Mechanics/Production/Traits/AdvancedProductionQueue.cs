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

using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.LatePerformance;
using OpenRA.Mods.Common.Round3Performance;
using OpenRA.Mods.OpenKrush.Mechanics.LatePerformance;
using OpenRA.Mods.OpenKrush.Mechanics.Round9Performance;
namespace OpenRA.Mods.OpenKrush.Mechanics.Production.Traits;

using Common.Traits;
using JetBrains.Annotations;
using Researching.Traits;

[UsedImplicitly]
[Desc("This version of ParallelProductionQueue references prerequisites and techlevel to itself.")]
public class AdvancedProductionQueueInfo : ParallelProductionQueueInfo
{
	public override object Create(ActorInitializer init)
	{
		return new AdvancedProductionQueue(init, init.Self.Owner.PlayerActor, this);
	}
}

public class AdvancedProductionQueue : ParallelProductionQueue
{
	private readonly Actor actor;

	public AdvancedProductionQueue(ActorInitializer init, Actor playerActor, AdvancedProductionQueueInfo info) : base(init, playerActor, info)
	{
		actor = init.Self;
		QueueCancellationPerformance.Register(AdvancedQueuePolicy.IsBuildable);
	}

	public override IEnumerable<ActorInfo> BuildableItems()
	{
		if (productionTraits.Any() && productionTraits.All((OpenRA.Mods.Common.Traits.Production p) => p.IsTraitDisabled))
		{
			return Enumerable.Empty<ActorInfo>();
		}

		if (!Enabled)
		{
			return Enumerable.Empty<ActorInfo>();
		}

		if (developerMode.AllTech)
		{
			return Producible.Keys;
		}

		return Producible.Keys.Where((ActorInfo prod) =>
		{
			BuildableInfo buildableInfo = prod.TraitInfoOrDefault<BuildableInfo>();
			if (buildableInfo == null)
			{
				return true;
			}

			return (buildableInfo.BuildLimit <= 0 || BuildLimitCounts.Count(Actor.World, Actor.Owner, prod.Name) < buildableInfo.BuildLimit) && ProducerHasRequirements(prod, buildableInfo);
		});
	}

	protected virtual bool ProducerHasRequirements(ActorInfo prod, BuildableInfo buildable)
	{
		if (!ProductionRuleFacts.For(Actor.Info).Provides(buildable))
		{
			return false;
		}

		if (!(buildable is TechLevelBuildableInfo techLevelBuildableInfo))
		{
			return true;
		}

		if (techLevelBuildableInfo.Level != -1)
		{
			return actor.TraitOrDefault<Researchable>().IsResearched(ProductionRuleFacts.For(prod).ResearchKey);
		}

		return false;
	}

	public override int GetBuildTime(ActorInfo unit, BuildableInfo bi)
	{
		return base.GetBuildTime(unit, bi) * (100 + this.actor.Owner.Handicap) / 100;
	}

	[CompilerGenerated]
	private bool _003CBuildableItems_003Eb__2_1(ActorInfo prod)
	{
		BuildableInfo buildableInfo = prod.TraitInfoOrDefault<BuildableInfo>();
		if (buildableInfo == null)
		{
			return true;
		}

		if (buildableInfo.BuildLimit > 0 && BuildLimitCounts.Count(Actor.World, Actor.Owner, prod.Name) >= buildableInfo.BuildLimit)
		{
			return false;
		}

		return ProducerHasRequirements(prod, buildableInfo);
	}

	public bool IsQueuedItemStillBuildable(ActorInfo item)
	{
		if (productionTraits.Length != 0)
		{
			bool flag = false;
			OpenRA.Mods.Common.Traits.Production[] array = productionTraits;
			for (int i = 0; i < array.Length; i++)
			{
				if (!array[i].IsTraitDisabled)
				{
					flag = true;
					break;
				}
			}

			if (!flag)
			{
				return false;
			}
		}

		if (!Enabled || !Producible.ContainsKey(item))
		{
			return false;
		}

		if (developerMode.AllTech)
		{
			return true;
		}

		return _003CBuildableItems_003Eb__2_1(item);
	}
}
