// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Reflection;
using OpenRA.Mods.OpenKrush.Mechanics.ExtraInfrastructure;
using OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;
using OpenRA.Support;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Researching;

public static class ResearchAutomation
{
	private static readonly MethodInfo Start = typeof(Researches).GetMethod("StartResearch", BindingFlags.Instance | BindingFlags.NonPublic);

	private static World playerWorld;

	private static readonly Dictionary<Actor, int> playerIssued = new Dictionary<Actor, int>();

	public static Actor SelectTarget(Actor lab, IEnumerable<Actor> candidates, MersenneTwister random, bool preferLowOwn)
	{
		return ExtraInfrastructurePolicy.SelectTarget(lab, candidates, random, preferLowOwn);
	}

	public static bool ResolveAutomatic(Actor lab, Researches researches, Order order)
	{
		if (!ExtraInfrastructurePolicy.AllowsAutomatic(lab, order))
		{
			return true;
		}
		if (order.OrderString != "ResearchAuto")
		{
			return false;
		}
		if (order.Target.Type == TargetType.Actor && ResearchUtils.GetAction(lab, order.Target.Actor) == ResearchAction.Start)
		{
			Start.Invoke(researches, new object[2]
			{
				lab,
				order.Target.Actor
			});
		}
		return true;
	}

	public static void BotTick(IBot bot)
	{
		World world = bot.Player.World;
		if (world.WorldTick % 25 != 0)
		{
			return;
		}
		foreach (Actor item in world.ActorsHavingTrait<Researches>())
		{
			if (item.Owner == bot.Player && ResearchCleanup.Live(item) && item.TraitOrDefault<Researches>().GetState() == ResarchState.Available)
			{
				Actor actor = SelectTarget(item, world.Actors, world.LocalRandom, preferLowOwn: true);
				if (actor != null)
				{
					bot.QueueOrder(new Order("ResearchAuto", item, Target.FromActor(actor), queued: false));
					break;
				}
			}
		}
	}

	public static void PlayerTick(World world, Actor lab)
	{
		if (playerWorld != world)
		{
			playerWorld = world;
			playerIssued.Clear();
		}
		if (!playerIssued.TryGetValue(lab, out var value) || value != world.WorldTick)
		{
			Actor actor = SelectTarget(lab, world.Actors, world.LocalRandom, preferLowOwn: false);
			if (actor != null)
			{
				playerIssued[lab] = world.WorldTick;
				world.IssueOrder(new Order("ResearchAuto", lab, Target.FromActor(actor), queued: false));
			}
		}
	}
}
