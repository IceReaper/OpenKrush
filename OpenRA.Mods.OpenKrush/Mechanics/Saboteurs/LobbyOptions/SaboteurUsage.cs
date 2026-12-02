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

namespace OpenRA.Mods.OpenKrush.Mechanics.Saboteurs.LobbyOptions;

using JetBrains.Annotations;
using OpenRA.Traits;
using System.Collections.ObjectModel;

public enum SaboteurUsageType
{
	Destroy,
	Conquer
}

[UsedImplicitly]
[Desc("What happens when a saboteur conquers a building.")]
public class SaboteurUsageInfo : TraitInfo, ILobbyOptions
{
	private const string LobbyOptionsCategory = "saboteur";

	public const string Id = "SaboteurUsage";
	public const SaboteurUsageType Default = SaboteurUsageType.Conquer;

	[FluentReference]
	[Desc("Descriptive label for this option in the lobby.")]
	public readonly string DropdownLabel = "dropdown-saboteur-usage.label";

	[FluentReference]
	[Desc("Tooltip description for this option in the lobby.")]
	public readonly string DropdownDescription = "dropdown-saboteur-usage.description";

	[FieldLoader.Ignore]
	[FluentReference(LintDictionaryReference.Values)]
	public readonly Dictionary<SaboteurUsageType, string> Values = new()
	{
		{ SaboteurUsageType.Destroy, "options-saboteur-usage.destroy" },
		{ SaboteurUsageType.Conquer, "options-saboteur-usage.conquer" }
	};

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		yield return new(
			mapPreview,
			SaboteurUsageInfo.Id,
			this.DropdownLabel,
			this.DropdownDescription,
			true,
			0,
			new ReadOnlyDictionary<string, string>(this.Values.ToDictionary(e => e.Key.ToString(), e => e.Value)),
			SaboteurUsageInfo.Default.ToString(),
			false,
			SaboteurUsageInfo.LobbyOptionsCategory
		);
	}

	public override object Create(ActorInitializer init)
	{
		return new SaboteurUsage();
	}
}

public class SaboteurUsage : INotifyCreated
{
	public SaboteurUsageType Usage { get; private set; }

	void INotifyCreated.Created(Actor self)
	{
		this.Usage = (SaboteurUsageType)Enum.Parse(
			typeof(SaboteurUsageType),
			self.World.LobbyInfo.GlobalSettings.OptionOrDefault(SaboteurUsageInfo.Id, SaboteurUsageInfo.Default.ToString())
		);
	}
}
