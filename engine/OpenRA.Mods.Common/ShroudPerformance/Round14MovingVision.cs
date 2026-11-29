// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Round5Performance;
using OpenRA.Mods.Common.Round7Performance;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.ShroudPerformance;

internal static class Round14MovingVision
{
	private sealed class ActiveSource
	{
		public Player Owner;

		public Player[] Players;

		public PlayerRelationship[] Relationships;

		public Round14Coverage Coverage;
	}

	private static readonly ConditionalWeakTable<AffectsShroud, ActiveSource> sources = new ConditionalWeakTable<AffectsShroud, ActiveSource>();

	internal static void Forget(AffectsShroud trait)
	{
		sources.Remove(trait);
	}

	internal static bool TryApply(AffectsShroud trait, Actor self, AffectsShroudInfo info)
	{
		Map map = self.World.Map;
		if (trait.GetType() != typeof(RevealsShroud) || info.Type != VisibilityType.Footprint || info.MaxHeightDelta >= 0 || map.Grid.Type != MapGridType.Rectangular || !((RevealsShroud)trait).Round14FixedRange() || !MobileFootprint.TryRead(self.OccupiesSpace, out var cells))
		{
			return false;
		}
		WDist range = trait.Range;
		if (range <= info.MinRange || !ProjectionGeometry.Round14TryGetCoverage(map, cells, info.MinRange, range, out var next))
		{
			Forget(trait);
			return false;
		}
		RevealsShroudInfo revealsShroudInfo = (RevealsShroudInfo)info;
		Shroud.SourceType type = (revealsShroudInfo.RevealGeneratedShroud ? Shroud.SourceType.Visibility : Shroud.SourceType.PassiveVisibility);
		Player[] players = self.World.Players;
		if (sources.TryGetValue(trait, out var value) && CanReplace(value, trait, self, revealsShroudInfo, type, players))
		{
			if (value.Coverage.SameAs(next))
			{
				return true;
			}
			VisionScratch visionScratch = DeltaVision.Round14Scratch(map);
			if (!visionScratch.Busy)
			{
				visionScratch.Busy = true;
				try
				{
					visionScratch.Advance();
					IndexedVisionDelta indexedVisionDelta = visionScratch.IndicesForUpdate();
					indexedVisionDelta.Round14Build(map, visionScratch, ref value.Coverage, ref next);
					for (int i = 0; i < players.Length; i++)
					{
						if (revealsShroudInfo.ValidRelationships.HasRelationship(value.Relationships[i]))
						{
							players[i].Shroud.Round14ReplaceMovingSource(trait, type, value.Coverage, next, indexedVisionDelta.Removed, indexedVisionDelta.Added, indexedVisionDelta.Covered);
						}
					}
					value.Coverage = next;
					return true;
				}
				finally
				{
					visionScratch.Busy = false;
				}
			}
		}
		ShroudProjectionPerformance.Round14ForgetArrays(trait);
		DeltaVision.Round14ForgetArrays(trait);
		if (value == null)
		{
			value = new ActiveSource();
			sources.Add(trait, value);
		}
		value.Owner = self.Owner;
		value.Players = players;
		value.Coverage = next;
		if (value.Relationships == null || value.Relationships.Length != players.Length)
		{
			value.Relationships = new PlayerRelationship[players.Length];
		}
		for (int j = 0; j < players.Length; j++)
		{
			Player player = players[j];
			player.Shroud.RemoveSource(trait);
			value.Relationships[j] = self.Owner.RelationshipWith(player);
			if (revealsShroudInfo.ValidRelationships.HasRelationship(value.Relationships[j]))
			{
				player.Shroud.Round14AddMovingSource(trait, type, next);
			}
		}
		return true;
	}

	private static bool CanReplace(ActiveSource active, AffectsShroud trait, Actor self, RevealsShroudInfo info, Shroud.SourceType type, Player[] players)
	{
		if (active.Owner != self.Owner || active.Players != players)
		{
			return false;
		}
		for (int i = 0; i < players.Length; i++)
		{
			PlayerRelationship playerRelationship = self.Owner.RelationshipWith(players[i]);
			if (playerRelationship != active.Relationships[i] || (info.ValidRelationships.HasRelationship(playerRelationship) && !players[i].Shroud.Round14MatchesMovingSource(trait, type, active.Coverage)))
			{
				return false;
			}
		}
		return true;
	}
}
