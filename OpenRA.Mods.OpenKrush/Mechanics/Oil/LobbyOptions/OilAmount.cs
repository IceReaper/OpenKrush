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

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Selectable OilPatch oil amount in lobby.")]
public class OilAmountInfo : TraitInfo, ILobbyOptions
{
	public const string Id = "OilAmount";

	[FluentReference]
	[Desc("Descriptive label for this option in the lobby.")]
	public readonly string DropdownLabel = "dropdown-oil-amount.label";

	[FluentReference]
	[Desc("Tooltip description for this option in the lobby.")]
	public readonly string DropdownDescription = "dropdown-oil-amount.description";

	public readonly int[] OilAmounts = { 25000, 50000, 75000, 100000, -1 };

	[FluentReference]
	[Desc("Lobby labels of the OilAmounts entries, in the same order.")]
	public readonly string[] OilAmountNames =
	{
		"options-oil-amount.scarce", "options-oil-amount.normal", "options-oil-amount.abundant", "options-oil-amount.maximum",
		"options-oil-amount.infinite"
	};

	[Desc("Preselected entry of OilAmounts.")]
	public readonly int DefaultOilAmount = 50000;

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		var values = new Dictionary<string, string>();

		for (var i = 0; i < this.OilAmountNames.Length; i++)
			values.Add(this.OilAmounts[i].ToString(), this.OilAmountNames[i]);

		yield return new(
			mapPreview,
			OilAmountInfo.Id,
			this.DropdownLabel,
			this.DropdownDescription,
			true,
			0,
			new ReadOnlyDictionary<string, string>(values),
			this.DefaultOilAmount.ToString(),
			false,
			OilPatchInfo.LobbyOptionsCategory
		);
	}

	public override object Create(ActorInitializer init)
	{
		return new OilAmount(this);
	}
}

public class OilAmount : INotifyCreated
{
	private readonly OilAmountInfo info;
	public int Amount { get; private set; }

	public OilAmount(OilAmountInfo info)
	{
		this.info = info;
	}

	void INotifyCreated.Created(Actor self)
	{
		this.Amount = int.Parse(self.World.LobbyInfo.GlobalSettings.OptionOrDefault(OilAmountInfo.Id, this.info.DefaultOilAmount.ToString()));
	}
}
