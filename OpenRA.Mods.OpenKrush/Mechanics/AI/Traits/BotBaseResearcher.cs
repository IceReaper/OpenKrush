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
using JetBrains.Annotations;
using OpenRA.Traits;
using Researching;
using Researching.Orders;
using Researching.Traits;

[UsedImplicitly]
public class BotBaseResearcherInfo : ConditionalTraitInfo
{
	public override object Create(ActorInitializer init)
	{
		return new BotBaseResearcher(this);
	}
}

public class BotBaseResearcher : ConditionalTrait<BotBaseResearcherInfo>, IBotTick
{
	public BotBaseResearcher(BotBaseResearcherInfo info)
		: base(info)
	{
	}

	void IBotTick.BotTick(IBot bot)
	{
		ResearchAutomation.BotTick(bot);
	}
}
