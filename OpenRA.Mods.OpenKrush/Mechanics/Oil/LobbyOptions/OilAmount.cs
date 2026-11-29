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

namespace OpenRA.Mods.OpenKrush.Mechanics.Oil.LobbyOptions;

using JetBrains.Annotations;
using OpenRA.Traits;
using System.Collections.ObjectModel;
using Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Selectable oilpatch oil amount in lobby.")]
public class OilAmountInfo : TraitInfo, ILobbyOptions
{
	public const string Id = "OilAmount";

	public readonly int[] OilAmounts = { 25000, 50000, 75000, 100000, -1 };
	public readonly string[] OilAmountNames = { "Scarce", "Normal", "Abundant", "Maximum", "Infinite" };

	IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview mapPreview)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		for (int i = 0; i < OilAmountNames.Length; i++)
		{
			dictionary.Add(OilAmounts[i].ToString(), OilAmountNames[i]);
		}

		int num = OilAmounts[OilAmountNames.IndexOf("Infinite")];
		yield return new LobbyOption("OilAmount", "Amount", "Amount of oil every oilpatch contains.", visible: true, 0, new ReadOnlyDictionary<string, string>(dictionary), num.ToString(), locked: false, "oilpatch");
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
		int num = info.OilAmounts[info.OilAmountNames.IndexOf("Infinite")];
		Amount = int.Parse(self.World.LobbyInfo.GlobalSettings.OptionOrDefault("OilAmount", num.ToString()));
	}
}
