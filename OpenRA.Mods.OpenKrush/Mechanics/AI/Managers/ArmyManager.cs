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

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Managers;

using Army;
using OpenRA.Traits;
using Role = BotRoles.Role;

// Every base keeps its own garrison waiting in front of it. Garrisons defend their base, guard tech bunkers and
// only join up for an attack, which is made of the strong unit types. Irreplaceable units and veterans are pulled
// out before they die.
public class ArmyManager : IBotManager
{
	private readonly Recovery recovery = new();
	private readonly Scouting scouting = new();
	private readonly SparedHeadquarters spared = new();
	private readonly Defense defense = new();
	private readonly BunkerGuards bunkerGuards = new();
	private readonly Escorts escorts = new();
	private readonly Garrisons garrisons = new();
	private readonly AttackSquad attack;

	public ArmyManager()
	{
		this.attack = new(this.spared);
	}

	// What allied bots see of this one's attack: where it goes and what it brings.
	public WPos? AttackGoal => this.attack.AttackGoal;

	public int AttackValue => this.attack.AttackValue;

	public void RespondToAttack(BotContext context, Actor self, AttackInfo e)
	{
		this.defense.RespondToAttack(context, self, e);
	}

	// Every task claims its units, the next one only gets what is left.
	public void Tick(BotContext context)
	{
		this.attack.Prune(context);

		var bases = context.Bases().ToArray();
		var units = context.OwnWith(Role.Combat).Where(actor => !context.Reserved.Contains(actor)).ToArray();

		this.recovery.Tick(context, units, bases);
		this.attack.Release(this.recovery.Contains);
		units = units.Where(actor => !this.recovery.Contains(actor)).ToArray();

		this.scouting.Tick(context, units);
		units = units.Where(actor => actor != this.scouting.Scout).ToArray();

		Habits.Crush(context, units);
		Habits.ShootBuildings(context, units, this.spared);

		var garrisons = units.Where(actor => !this.attack.Contains(actor)).ToArray();

		this.defense.Tick(context, garrisons, bases);
		garrisons = garrisons.Where(actor => !this.defense.Contains(actor)).ToArray();

		this.bunkerGuards.Tick(context, garrisons, bases, this.recovery);
		garrisons = garrisons.Where(actor => !this.bunkerGuards.Contains(actor)).ToArray();

		this.escorts.Tick(context, garrisons, bases);
		garrisons = garrisons.Where(actor => !this.escorts.Contains(actor)).ToArray();

		this.garrisons.Tick(context, garrisons, bases);
		this.attack.Tick(context, garrisons, bases);
	}
}
