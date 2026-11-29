// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Round7Performance;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Round5Performance;

public static class DeltaVision
{

	private static readonly ConditionalWeakTable<AffectsShroud, VisionDeltaState> states = new ConditionalWeakTable<AffectsShroud, VisionDeltaState>();

	private static readonly ConditionalWeakTable<Map, VisionScratch> scratches = new ConditionalWeakTable<Map, VisionScratch>();

	private static VisionScratch CreateScratch(Map map)
	{
		return new VisionScratch(map);
	}

	private static VisionDeltaState Create(AffectsShroud trait)
	{
		return new VisionDeltaState();
	}

	private static bool Eligible(AffectsShroud trait, AffectsShroudInfo info)
	{
		if (trait.GetType() == typeof(RevealsShroud) && info.Type == VisibilityType.Footprint)
		{
			return info.MaxHeightDelta < 0;
		}
		return false;
	}

	public static bool IsUseful(AffectsShroud trait, Actor self, AffectsShroudInfo info, PPos[] cells)
	{
		if (cells.Length < 80 || !Eligible(trait, info))
		{
			return false;
		}
		RevealsShroudInfo revealsShroudInfo = (RevealsShroudInfo)info;
		int num = 0;
		Player[] players = self.World.Players;
		foreach (Player other in players)
		{
			if (revealsShroudInfo.ValidRelationships.HasRelationship(self.Owner.RelationshipWith(other)) && ++num == 2)
			{
				return true;
			}
		}
		return false;
	}

	public static void Record(AffectsShroud trait, Actor self, AffectsShroudInfo info, PPos[] cells)
	{
		VisionDeltaState value = states.GetValue(trait, Create);
		value.Cells = cells;
		value.Owner = self.Owner;
		value.Players = self.World.Players;
		value.Min = info.MinRange;
		value.Max = trait.Range;
		value.Height = info.MaxHeightDelta;
		value.Eligible = Eligible(trait, info);
		if (value.Relationships == null || value.Relationships.Length != value.Players.Length)
		{
			value.Relationships = new PlayerRelationship[value.Players.Length];
		}
		for (int i = 0; i < value.Players.Length; i++)
		{
			value.Relationships[i] = self.Owner.RelationshipWith(value.Players[i]);
		}
	}

	public static bool Update(AffectsShroud trait, Actor self, AffectsShroudInfo info, PPos[] cells)
	{
		if (!Eligible(trait, info) || !states.TryGetValue(trait, out var value) || !value.Eligible || value.Cells == null || value.Cells.Length == 0 || cells.Length == 0 || value.Owner != self.Owner || value.Players != self.World.Players || value.Min != info.MinRange || value.Max != trait.Range || value.Height != info.MaxHeightDelta)
		{
			return false;
		}
		Map map = self.World.Map;
		RevealsShroudInfo revealsShroudInfo = (RevealsShroudInfo)info;
		Shroud.SourceType type = (revealsShroudInfo.RevealGeneratedShroud ? Shroud.SourceType.Visibility : Shroud.SourceType.PassiveVisibility);
		int num = 0;
		for (int i = 0; i < value.Players.Length; i++)
		{
			Player player = value.Players[i];
			PlayerRelationship playerRelationship = self.Owner.RelationshipWith(player);
			if (playerRelationship != value.Relationships[i])
			{
				return false;
			}
			if (revealsShroudInfo.ValidRelationships.HasRelationship(playerRelationship))
			{
				num++;
				if (!player.Shroud.CanReplaceIndexedSource(map, trait, type, value.Cells))
				{
					return false;
				}
			}
		}
		if (num < 2)
		{
			return false;
		}
		VisionScratch value2 = scratches.GetValue(map, CreateScratch);
		if (value2.Busy)
		{
			return false;
		}
		value2.Busy = true;
		try
		{
			value2.Advance();
			IndexedVisionDelta indexedVisionDelta = value2.IndicesForUpdate();
			if (!indexedVisionDelta.Build(map, value2, value.Cells, cells))
			{
				return false;
			}
			for (int j = 0; j < value.Players.Length; j++)
			{
				if (revealsShroudInfo.ValidRelationships.HasRelationship(value.Relationships[j]))
				{
					value.Players[j].Shroud.ReplaceIndexedSource(map, trait, type, value.Cells, cells, indexedVisionDelta.Removed, indexedVisionDelta.Added, indexedVisionDelta.Covered);
				}
			}
			value.Cells = cells;
			return true;
		}
		finally
		{
			value2.Busy = false;
		}
	}

	internal static void Round14ForgetArrays(AffectsShroud trait)
	{
		states.Remove(trait);
	}

	internal static VisionScratch Round14Scratch(Map map)
	{
		return scratches.GetValue(map, CreateScratch);
	}
}
