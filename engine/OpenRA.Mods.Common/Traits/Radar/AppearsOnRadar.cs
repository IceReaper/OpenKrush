#region Copyright & License Information
/*
 * Copyright 2007-2021 The OpenRA Developers (see AUTHORS)
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System.Collections.Generic;
using System.Linq;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Mods.Common.Round7Performance;

namespace OpenRA.Mods.Common.Traits.Radar
{
	public class AppearsOnRadarInfo : ConditionalTraitInfo
	{
		public readonly bool UseLocation = false;

		[Desc("Player relationships who can view this actor on radar.")]
		public readonly PlayerRelationship ValidRelationships = PlayerRelationship.Ally | PlayerRelationship.Neutral | PlayerRelationship.Enemy;

		public override object Create(ActorInitializer init) { return new AppearsOnRadar(this); }
	}

	public class AppearsOnRadar : ConditionalTrait<AppearsOnRadarInfo>, IRadarSignature
	{
		IRadarColorModifier modifier;

		public AppearsOnRadar(AppearsOnRadarInfo info)
			: base(info) { }

		protected override void Created(Actor self)
		{
			base.Created(self);
			modifier = self.TraitsImplementing<IRadarColorModifier>().FirstOrDefault();
		}

		public void PopulateRadarSignatureCells(Actor self, List<(CPos Cell, Color Color)> destinationBuffer)
		{
			Player player = self.World.RenderPlayer ?? self.World.LocalPlayer;
			if (IsTraitDisabled || (player != null && !Info.ValidRelationships.HasRelationship(self.Owner.RelationshipWith(player))))
			{
				return;
			}

			Color color = (Game.Settings.Game.UsePlayerStanceColors ? self.Owner.PlayerRelationshipColor(self) : self.Owner.Color);
			if (modifier != null)
			{
				color = modifier.RadarColorOverride(self, color);
			}

			if (Info.UseLocation)
			{
				destinationBuffer.Add((self.Location, color));
				return;
			}

			IOccupySpace occupiesSpace = self.OccupiesSpace;
			if (MobileFootprint.TryRead(occupiesSpace, out var cells))
			{
				destinationBuffer.Add((cells.First, color));
				if (cells.HasSecond)
				{
					destinationBuffer.Add((cells.Second, color));
				}

				return;
			}

			(CPos, SubCell)[] array = occupiesSpace.OccupiedCells();
			for (int i = 0; i < array.Length; i++)
			{
				(CPos, SubCell) tuple = array[i];
				destinationBuffer.Add((tuple.Item1, color));
			}
		}

		public bool Round10HasStableSignature()
		{
			if (GetType() == typeof(AppearsOnRadar))
			{
				return modifier == null;
			}

			return false;
		}
	}
}
