#region Copyright & License Information

/*
 * Copyright 2007-2022 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.Constructibles.Traits;

using Common;
using Common.Traits;
using JetBrains.Annotations;
using Primitives;
using Production.Traits;

[UsedImplicitly]
[Desc(
	"Builds the designs stored in ConstructibleSlot actors: a slot costs what its design costs and spawns its chassis.",
	"Requires ConstructibleDesigns on the same actor."
)]
public class ConstructibleProductionQueueInfo : AdvancedProductionQueueInfo
{
	public override object Create(ActorInitializer init)
	{
		return new ConstructibleProductionQueue(init, this);
	}
}

public class ConstructibleProductionQueue : AdvancedProductionQueue
{
	public ConstructibleProductionQueue(ActorInitializer init, ConstructibleProductionQueueInfo info)
		: base(init, info)
	{
	}

	public ConstructibleDesigns Designs => this.Actor.Trait<ConstructibleDesigns>();

	public ConstructibleDesign? Design(ActorInfo slot)
	{
		return slot.HasTraitInfo<ConstructibleSlotInfo>() ? this.Designs.Get(slot.Name) : null;
	}

	// All slots the player may design, with or without a design: the sidebar shows them to open the designer.
	public IEnumerable<ActorInfo> Slots()
	{
		return base.BuildableItems().Where(item => item.HasTraitInfo<ConstructibleSlotInfo>());
	}

	// As in KKnD2, designing needs a researched chassis and a researched turret.
	public bool CanDesign()
	{
		var player = this.Actor.Owner;
		var rules = this.Actor.World.Map.Rules;

		var chassis = this.Slots()
			.SelectMany(slot => slot.TraitInfo<ConstructibleSlotInfo>().Chassis)
			.Distinct()
			.Select(name => rules.Actors[name])
			.ToArray();

		return chassis.Any(info => ResearchesConstructiblesInfo.IsUnlocked(player, ResearchesConstructiblesInfo.ChassisId(info)))
			&& chassis.SelectMany(info => info.TraitInfos<ConstructiblePartInfo>())
				.Any(
					part => part.Kind == ConstructiblePartKind.Turret
						&& ResearchesConstructiblesInfo.IsUnlocked(player, ResearchesConstructiblesInfo.PartId(part))
				);
	}

	public override IEnumerable<ActorInfo> BuildableItems()
	{
		return base.BuildableItems()
			.Where(
				item => !item.HasTraitInfo<ConstructibleSlotInfo>()
					|| (this.Design(item) is { } design && ResearchesConstructiblesInfo.IsUnlocked(this.Actor.Owner, design))
			);
	}

	public override int GetProductionCost(ActorInfo unit)
	{
		return this.Design(unit)?.Cost ?? base.GetProductionCost(unit);
	}

	public override int GetBuildTime(ActorInfo unit, BuildableInfo bi)
	{
		if (this.Design(unit) is not { } design)
			return base.GetBuildTime(unit, bi);

		return this.developerMode.FastBuild ? 0 : design.BuildDuration * (100 + this.Actor.Owner.Handicap) / 100;
	}

	protected override bool BuildUnit(ActorInfo unit)
	{
		if (this.Design(unit) is not { } design)
			return base.BuildUnit(unit);

		var producer = this.MostLikelyProducer().Trait;

		if (!this.Actor.IsInWorld || this.Actor.IsDead || producer == null)
		{
			this.CancelProduction(unit.Name, 1);

			return false;
		}

		var inits = new TypeDictionary
		{
			new OwnerInit(this.Actor.Owner),
			new FactionInit(BuildableInfo.GetInitialFaction(design.Chassis, this.Faction)),
			new ConstructibleInit(design.Parts.Select(part => part.Id).ToArray())
		};

		var item = this.Queue.First(i => i.Done && i.Item == unit.Name);

		if (producer.IsTraitPaused || !producer.Produce(this.Actor, design.Chassis, this.Info.Type, inits, item.TotalCost))
			return false;

		this.EndProduction(item);

		return true;
	}
}
