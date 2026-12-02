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

public enum TechBunkerUsesType
{
	Once,
	Infinitely
}

[UsedImplicitly]
[Desc("How many times a TechBunker can be used.")]
public class TechBunkerUsesInfo : TraitInfo, ILobbyOptions
{
	public const string Id = "TechBunkerUses";
	public const TechBunkerUsesType Default = TechBunkerUsesType.Infinitely;

	[FluentReference]
	[Desc("Descriptive label for this option in the lobby.")]
	public readonly string DropdownLabel = "dropdown-tech-bunker-uses.label";

	[FluentReference]
	[Desc("Tooltip description for this option in the lobby.")]
	public readonly string DropdownDescription = "dropdown-tech-bunker-uses.description";

	[FieldLoader.Ignore]
	[FluentReference(LintDictionaryReference.Values)]
	public readonly Dictionary<TechBunkerUsesType, string> Values = new()
	{
		{ TechBunkerUsesType.Once, "options-tech-bunker-uses.once" },
		{ TechBunkerUsesType.Infinitely, "options-tech-bunker-uses.infinitely" }
	};

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		yield return new(
			mapPreview,
			TechBunkerUsesInfo.Id,
			this.DropdownLabel,
			this.DropdownDescription,
			true,
			0,
			new ReadOnlyDictionary<string, string>(this.Values.ToDictionary(e => e.Key.ToString(), e => e.Value)),
			TechBunkerUsesInfo.Default.ToString(),
			false,
			TechBunkerInfo.LobbyOptionsCategory
		);
	}

	public override object Create(ActorInitializer init)
	{
		return new TechBunkerUses();
	}
}

public class TechBunkerUses : INotifyCreated
{
	public TechBunkerUsesType Uses { get; private set; }

	void INotifyCreated.Created(Actor self)
	{
		this.Uses = (TechBunkerUsesType)Enum.Parse(
			typeof(TechBunkerUsesType),
			self.World.LobbyInfo.GlobalSettings.OptionOrDefault(TechBunkerUsesInfo.Id, TechBunkerUsesInfo.Default.ToString())
		);
	}
}
