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

using System.Reflection;
using OpenRA.Network;
namespace OpenRA.Mods.OpenKrush.Mechanics.Researching.LobbyOptions;

using JetBrains.Annotations;
using OpenRA.Traits;
using System.Collections.ObjectModel;
using Traits;

[UsedImplicitly]
[Desc("Selectable max tech level in lobby.")]
public class TechLimitInfo : TraitInfo, ILobbyOptions
{
	public const string Id = "TechLimit";

	public int MaxTechLevel;

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		foreach (ActorInfo value in RulesForTechOptions(mapPreview).Actors.Values)
		{
			TechLevelBuildableInfo techLevelBuildableInfo = value.TraitInfoOrDefault<TechLevelBuildableInfo>();
			if (techLevelBuildableInfo != null)
			{
				MaxTechLevel = Math.Max(MaxTechLevel, techLevelBuildableInfo.Level);
			}
		}

		for (int i = 1; i <= MaxTechLevel; i++)
		{
			dictionary.Add(i.ToString(), i.ToString());
		}

		yield return new LobbyOption("TechLimit", "Limit", "Maximum tech level.", visible: true, 0, new ReadOnlyDictionary<string, string>(dictionary), MaxTechLevel.ToString(), locked: false, "research");
	}

	public override object Create(ActorInitializer init)
	{
		return new TechLimit(this);
	}

	internal static Ruleset RulesForTechOptions(MapPreview preview)
	{
		FieldInfo field = typeof(Game).GetField("OrderManager", BindingFlags.Static | BindingFlags.NonPublic);
		World world = ((field == null) ? null : (field.GetValue(null) as OrderManager))?.World;
		if (world != null && world.Type != WorldType.Shellmap && world.Map.Uid == preview.Uid)
		{
			return world.Map.Rules;
		}

		return preview.LoadRuleset();
	}
}

public class TechLimit : INotifyCreated
{
	private readonly TechLimitInfo info;
	public int Limit { get; private set; }

	public TechLimit(TechLimitInfo info)
	{
		this.info = info;
	}

	void INotifyCreated.Created(Actor self)
	{
		this.Limit = int.Parse(self.World.LobbyInfo.GlobalSettings.OptionOrDefault(TechLimitInfo.Id, this.info.MaxTechLevel.ToString()));
	}
}
