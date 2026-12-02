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

namespace OpenRA.Mods.OpenKrush.Mechanics.Bunkers.LobbyOptions;

using JetBrains.Annotations;
using OpenRA.Traits;
using System.Collections.ObjectModel;
using Traits;

public enum TechBunkerUsageType
{
	Proximity,
	Technician
}

[UsedImplicitly]
[Desc("How a TechBunker can be opened.")]
public class TechBunkerUsageInfo : TraitInfo, ILobbyOptions
{
	public const string Id = "TechBunkerUsage";
	public const TechBunkerUsageType Default = TechBunkerUsageType.Proximity;

	[FluentReference]
	[Desc("Descriptive label for this option in the lobby.")]
	public readonly string DropdownLabel = "dropdown-tech-bunker-usage.label";

	[FluentReference]
	[Desc("Tooltip description for this option in the lobby.")]
	public readonly string DropdownDescription = "dropdown-tech-bunker-usage.description";

	[FieldLoader.Ignore]
	[FluentReference(LintDictionaryReference.Values)]
	public readonly Dictionary<TechBunkerUsageType, string> Values = new()
	{
		{ TechBunkerUsageType.Proximity, "options-tech-bunker-usage.proximity" },
		{ TechBunkerUsageType.Technician, "options-tech-bunker-usage.technician" }
	};

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		yield return new(
			mapPreview,
			TechBunkerUsageInfo.Id,
			this.DropdownLabel,
			this.DropdownDescription,
			true,
			0,
			new ReadOnlyDictionary<string, string>(this.Values.ToDictionary(e => e.Key.ToString(), e => e.Value)),
			TechBunkerUsageInfo.Default.ToString(),
			false,
			TechBunkerInfo.LobbyOptionsCategory
		);
	}

	public override object Create(ActorInitializer init)
	{
		return new TechBunkerUsage();
	}
}

public class TechBunkerUsage : INotifyCreated
{
	public TechBunkerUsageType Usage { get; private set; }

	void INotifyCreated.Created(Actor self)
	{
		this.Usage = (TechBunkerUsageType)Enum.Parse(
			typeof(TechBunkerUsageType),
			self.World.LobbyInfo.GlobalSettings.OptionOrDefault(TechBunkerUsageInfo.Id, TechBunkerUsageInfo.Default.ToString())
		);
	}
}
