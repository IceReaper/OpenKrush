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

namespace OpenRA.Mods.OpenKrush.Mechanics.Oil.LobbyOptions;

using JetBrains.Annotations;
using OpenRA.Traits;
using System.Collections.ObjectModel;
using Traits;

[UsedImplicitly]
[Desc("Selectable oil burn behavior in lobby.")]
public class OilBurnInfo : TraitInfo, ILobbyOptions
{
	public const string Id = "OilBurn";

	[FluentReference]
	[Desc("Descriptive label for this option in the lobby.")]
	public readonly string DropdownLabel = "dropdown-oil-burn.label";

	[FluentReference]
	[Desc("Tooltip description for this option in the lobby.")]
	public readonly string DropdownDescription = "dropdown-oil-burn.description";

	[Desc("Default percentage of a full oil patch that burns once it is set on fire.")]
	public readonly int Default;

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		var values = new Dictionary<string, string>();

		for (var i = 0; i <= 100; i += 20)
			values.Add(i.ToString(), $"{i}%");

		yield return new(
			mapPreview,
			OilBurnInfo.Id,
			this.DropdownLabel,
			this.DropdownDescription,
			true,
			0,
			new ReadOnlyDictionary<string, string>(values),
			this.Default.ToString(),
			false,
			OilPatchInfo.LobbyOptionsCategory
		);
	}

	public override object Create(ActorInitializer init)
	{
		return new OilBurn(this);
	}
}

public class OilBurn : INotifyCreated
{
	private readonly OilBurnInfo info;

	public int Amount { get; private set; }

	public OilBurn(OilBurnInfo info)
	{
		this.info = info;
	}

	void INotifyCreated.Created(Actor self)
	{
		this.Amount = int.Parse(self.World.LobbyInfo.GlobalSettings.OptionOrDefault(OilBurnInfo.Id, this.info.Default.ToString()));
	}
}
