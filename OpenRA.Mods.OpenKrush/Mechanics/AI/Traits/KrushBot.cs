#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Traits;

using Common.Traits;
using JetBrains.Annotations;
using Managers;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[TraitLocation(SystemActors.Player)]
[Desc("Bot which plays OpenKrush by the same rules as a human player. Actor roles are derived from their traits.")]
public class KrushBotInfo : ConditionalTraitInfo
{
	[Desc("Ticks between two decisions. Defaults are tuned for 25 ticks per second.")]
	public readonly int ThinkInterval = 25;

	[Desc("Cash kept back from unit production, so construction and research do not stall.")]
	public readonly int CashReserve = 600;

	[Desc("Defensive structures per base.")]
	public readonly int DefensesPerBase = 3;

	[Desc("Cash tricklers per base once the economy runs and money piles up.")]
	public readonly int CashTricklersPerBase = 4;

	[Desc("Repair bays in the main base once the army is large.")]
	public readonly int RepairBays = 2;

	[Desc("Units queued per factory at once.")]
	public readonly int QueuedUnitsPerFactory = 2;

	[Desc("Working drillrigs per base the bot secures before it spends money on anything else.")]
	public readonly int DrillrigsPerBase = 2;

	[Desc("Value of combat units the bot builds after its first drillrig runs, before it claims more oil.")]
	public readonly int EarlyArmyValue = 1500;

	[Desc("Working drillrigs before the bot starts researching, unless no further oil is known.")]
	public readonly int ResearchDrillrigs = 2;

	[Desc("Cash tricklers per base the bot builds once no oil is left.")]
	public readonly int CashTricklersWithoutOil = 3;

	[Desc("Maximum distance in cells from a base the bot claims oil patches in.")]
	public readonly int OilClaimRange = 24;

	[Desc("Radius in cells around oil patches kept free for power stations, so tankers drive short distances.")]
	public readonly int OilReserveRadius = 6;

	[Desc("Ticks at least between two mobile bases.")]
	public readonly int ExpansionDelay = 25 * 20;

	[Desc("Ticks after losing the last base center before a new one is placed next to the remaining buildings.")]
	public readonly int BaseCenterRebuildDelay = 25 * 5;

	[Desc("Mobile bases on their way to new oil at the same time, with plenty of money. One per SurplusCash spendable.")]
	public readonly int MaximumParallelExpansions = 3;

	[Desc("Ticks the bot remembers that a factory did not fit into a base other than the main one.")]
	public readonly int FullBaseMemory = 25 * 60 * 3;

	[Desc("Total value of combat units escorting a mobile base or derrick on its way outside the bases.")]
	public readonly int EscortStrength = 1000;

	[Desc("Total value of combat units guarding a tech bunker until it stays open.")]
	public readonly int BunkerGuardStrength = 1500;

	[Desc("Maximum distance in cells from a base to tech bunkers the bot guards.")]
	public readonly int BunkerGuardRange = 48;

	[Desc("Distance in cells around a tech bunker in which hostile firepower, like neutral towers, defends it.")]
	public readonly int BunkerThreatRange = 8;

	[Desc("Percentage of the known hostile strength the bot wants to bring along, right after its last attack. "
		+ "Applies to attacks on enemies and on defended tech bunkers alike.")]
	public readonly int Confidence = 125;

	[Desc("Percentage points the wanted strength drops by every ConfidenceInterval without an attack. It keeps dropping "
		+ "below the hostile strength, so the bot does not dig in forever.")]
	public readonly int ConfidenceDecay = 1;

	[Desc("Ticks per ConfidenceDecay step.")]
	public readonly int ConfidenceInterval = 25 * 15;

	[Desc("Ticks before the attacking army arrives at which an airstrike should hit the defenses it attacks.")]
	public readonly int AirstrikeLead = 75;

	[Desc("Total value of idle combat units required for the first attack.")]
	public readonly int AttackStrength = 3000;

	[Desc("Percentage the required attack strength grows by after each attack.")]
	public readonly int AttackStrengthGrowth = 25;

	[Desc("Upper limit of the required attack strength.")]
	public readonly int MaximumAttackStrength = 12000;

	[Desc("An attack retreats when it lost this percentage of its value.")]
	public readonly int AttackRetreatLosses = 60;

	[Desc("Radius in cells around the base the bot builds in and defends. A full base grows to one and a half times this.")]
	public readonly int DefenseRadius = 14;

	[Desc("Vehicles below this health percentage retreat to a repair bay.")]
	public readonly int RepairHealthPercent = 45;

	[Desc("Irreplaceable units and veterans below this health percentage leave the fight to be repaired or to heal.")]
	public readonly int PreciousRepairHealthPercent = 75;

	[Desc("Distance in cells beyond the outermost building of a base where its army waits, towards the enemy.")]
	public readonly int RallyDistance = 5;

	[Desc("Free cells kept between buildings, so units and tankers get through.")]
	public readonly int BuildingSpacing = 2;

	[Desc("Research labs the bot builds once it can afford them, to research several buildings at once.")]
	public readonly int ResearchLabs = 2;

	[Desc("Ticks after which the approach routes of a base towards the enemies are searched again.")]
	public readonly int ApproachInterval = 25 * 60;

	[Desc("Units which are not irreplaceable queued at one repair bay at most.")]
	public readonly int RepairQueuePerBay = 5;

	[Desc("Ticks an attack spares an enemy headquarters for saboteurs before shooting it down anyway.")]
	public readonly int ConquerTimeout = 25 * 90;

	[Desc("Ticks an airstrike's target stays reserved: allied bots join it until AirstrikesPerTarget struck there,",
		"then strike elsewhere.")]
	public readonly int AirstrikeReservation = 25 * 30;

	[Desc("Airstrikes allied bots send at the same target. Two are needed to destroy a tower.")]
	public readonly int AirstrikesPerTarget = 2;

	[Desc("Value of visible enemy units close together worth an airstrike flying alone, before towers and other buildings.")]
	public readonly int AirstrikeArmyValue = 1500;

	[Desc("Ticks a charged airstrike waits for an attack to support before it is fired like any other support power.")]
	public readonly int AirstrikePatience = 25 * 60 * 3;

	[Desc("Cells around a vehicle in which it runs over enemy infantry it can crush.")]
	public readonly int CrushRange = 5;

	[Desc("Money piling up beyond this means production is too slow: more units are queued per factory, more ",
		"factories are built without waiting for research, the superweapon comes before the defenses and ordinary ",
		"units fight on instead of queueing for repairs.")]
	public readonly int SurplusCash = 5000;

	[Desc("Combat units the bot keeps at most. Below this, money piling up goes into more factories.")]
	public readonly int MaximumUnits = 150;

	[Desc("Buildings below this health percentage get repaired by technicians.")]
	public readonly int TechnicianRepairHealthPercent = 60;

	[Desc("Technicians kept alive.")]
	public readonly int Technicians = 2;

	[Desc("Saboteurs kept in stock.")]
	public readonly int Saboteurs = 5;

	[Desc("Cells a saboteur's way keeps away from enemy units and defenses, further where their weapons reach further.")]
	public readonly int SaboteurSafety = 7;

	[Desc("Saboteurs sent to the same building at once.")]
	public readonly int SaboteursPerTarget = 2;

	public override object Create(ActorInitializer init)
	{
		return new KrushBot(init.World, this);
	}
}

public class KrushBot : ConditionalTrait<KrushBotInfo>, IBotEnabled, IBotTick, IBotRespondToAttack
{
	private readonly World world;
	private BotContext? context;
	private IBotManager[] managers = Array.Empty<IBotManager>();
	private ArmyManager? army;
	private SuperweaponManager? superweapons;

	public ArmyManager? Army => this.IsTraitDisabled || this.context == null ? null : this.army;

	public SuperweaponManager? Superweapons => this.IsTraitDisabled || this.context == null ? null : this.superweapons;
	private int ticks;

	public KrushBot(World world, KrushBotInfo info)
		: base(info)
	{
		this.world = world;
	}

	void IBotEnabled.BotEnabled(IBot bot)
	{
		this.context = new(this.world, bot.Player, bot, this.Info);
		this.army = new();
		this.superweapons = new();

		// Order matters: earlier managers spend the money first.
		this.managers = new IBotManager[] { new EconomyManager(), new OilManager(), new ExpansionManager(), new BaseManager(), new ResearchManager(), new SpecialistManager(), new ProductionManager(), this.superweapons, this.army };
	}

	void IBotTick.BotTick(IBot bot)
	{
		if (this.IsTraitDisabled || this.context == null)
			return;

		// Each bot thinks for a few milliseconds. All of them in the same tick would add up to a visible stutter,
		// so the bots are spread evenly over the think interval. Worked out on the first tick: while bots are
		// enabled, the other players may not be set up yet.
		if (this.ticks == 0)
		{
			var bots = this.world.Players.Where(player => player.PlayerActor.TraitsImplementing<KrushBot>().Any(other => other.context != null)).ToList();
			this.ticks = bots.IndexOf(bot.Player) * this.Info.ThinkInterval / Math.Max(1, bots.Count);
		}

		if (++this.ticks % this.Info.ThinkInterval != 0)
			return;

		this.context.Update();

		foreach (var manager in this.managers)
			manager.Tick(this.context);
	}

	void IBotRespondToAttack.RespondToAttack(IBot bot, Actor self, AttackInfo e)
	{
		if (this.IsTraitDisabled || this.context == null)
			return;

		this.army?.RespondToAttack(this.context, self, e);
	}
}
