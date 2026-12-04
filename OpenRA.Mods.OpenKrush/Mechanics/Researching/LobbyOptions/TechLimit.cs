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
public class TechLimitInfo : TraitInfo, ILobbyOptions, IRulesetLoaded
{
	public const string Id = "TechLimit";

	[FluentReference]
	[Desc("Descriptive label for this option in the lobby.")]
	public readonly string DropdownLabel = "dropdown-tech-limit.label";

	[FluentReference]
	[Desc("Tooltip description for this option in the lobby.")]
	public readonly string DropdownDescription = "dropdown-tech-limit.description";

	public int MaxTechLevel { get; private set; }

	// The lobby queries its options on every settings change, so they must not load a ruleset themselves.
	void IRulesetLoaded<ActorInfo>.RulesetLoaded(Ruleset rules, ActorInfo info)
	{
		this.MaxTechLevel = rules.Actors.Values.Select(actorInfo => actorInfo.TraitInfoOrDefault<TechLevelBuildableInfo>()?.Level ?? 0).Max();
	}

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		// Maps with custom rules get a player actor from a minimal loader that never runs RulesetLoaded.
		var maxTechLevel = this.MaxTechLevel > 0
			? this.MaxTechLevel
			: Game.ModData.DefaultRules.Actors[SystemActors.Player].TraitInfo<TechLimitInfo>().MaxTechLevel;

		var values = new Dictionary<string, string>();

		// We start at 1, otherwise building a research building makes no sense!
		for (var i = 1; i <= maxTechLevel; i++)
			values.Add(i.ToString(), i.ToString());

		yield return new(
			mapPreview,
			TechLimitInfo.Id,
			this.DropdownLabel,
			this.DropdownDescription,
			true,
			0,
			new ReadOnlyDictionary<string, string>(values),
			maxTechLevel.ToString(),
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
