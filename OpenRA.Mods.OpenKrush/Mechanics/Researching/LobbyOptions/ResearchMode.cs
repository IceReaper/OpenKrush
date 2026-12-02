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

public enum ResearchModeType
{
	FullLevel,
	SingleTech
}

[UsedImplicitly]
[Desc("How the research system should work.")]
public class ResearchModeInfo : TraitInfo, ILobbyOptions
{
	public const string Id = "ResearchMode";
	public const ResearchModeType Default = ResearchModeType.FullLevel;

	[FluentReference]
	[Desc("Descriptive label for this option in the lobby.")]
	public readonly string DropdownLabel = "dropdown-research-mode.label";

	[FluentReference]
	[Desc("Tooltip description for this option in the lobby.")]
	public readonly string DropdownDescription = "dropdown-research-mode.description";

	[FieldLoader.Ignore]
	[FluentReference(LintDictionaryReference.Values)]
	public readonly Dictionary<ResearchModeType, string> Values = new()
	{
		{ ResearchModeType.FullLevel, "options-research-mode.full-level" },
		{ ResearchModeType.SingleTech, "options-research-mode.single-tech" }
	};

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		yield return new(
			mapPreview,
			ResearchModeInfo.Id,
			this.DropdownLabel,
			this.DropdownDescription,
			true,
			0,
			new ReadOnlyDictionary<string, string>(this.Values.ToDictionary(e => e.Key.ToString(), e => e.Value)),
			ResearchModeInfo.Default.ToString(),
			false,
			ResearchUtils.LobbyOptionsCategory
		);
	}

	public override object Create(ActorInitializer init)
	{
		return new ResearchMode();
	}
}

public class ResearchMode : INotifyCreated
{
	public ResearchModeType Mode { get; private set; }

	void INotifyCreated.Created(Actor self)
	{
		this.Mode = (ResearchModeType)Enum.Parse(
			typeof(ResearchModeType),
			self.World.LobbyInfo.GlobalSettings.OptionOrDefault(ResearchModeInfo.Id, ResearchModeInfo.Default.ToString())
		);
	}
}
