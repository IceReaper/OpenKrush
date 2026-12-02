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

	[FluentReference]
	[Desc("Descriptive label for this option in the lobby.")]
	public readonly string DropdownLabel = "dropdown-tech-limit.label";

	[FluentReference]
	[Desc("Tooltip description for this option in the lobby.")]
	public readonly string DropdownDescription = "dropdown-tech-limit.description";

	public int MaxTechLevel;

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		var values = new Dictionary<string, string>();

		foreach (var actorInfo in mapPreview.LoadRuleset().Actors.Values)
		{
			var techLevelBuildableInfo = actorInfo.TraitInfoOrDefault<TechLevelBuildableInfo>();

			if (techLevelBuildableInfo == null)
				continue;

			this.MaxTechLevel = Math.Max(this.MaxTechLevel, techLevelBuildableInfo.Level);
		}

		// We start at 1, otherwise building a research building makes no sense!
		for (var i = 1; i <= this.MaxTechLevel; i++)
			values.Add(i.ToString(), i.ToString());

		yield return new(
			mapPreview,
			TechLimitInfo.Id,
			this.DropdownLabel,
			this.DropdownDescription,
			true,
			0,
			new ReadOnlyDictionary<string, string>(values),
			this.MaxTechLevel.ToString(),
			false,
			ResearchUtils.LobbyOptionsCategory
		);
	}

	public override object Create(ActorInitializer init)
	{
		return new TechLimit(this);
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
