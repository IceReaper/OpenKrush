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

using System.Linq;
using OpenRA.GameRules;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;
using System;

namespace OpenRA.Mods.Common.Warheads
{
	public enum DamageCalculationType { HitShape, ClosestTargetablePosition, CenterPosition }

	public class SpreadDamageWarhead : DamageWarhead, IRulesetLoaded<WeaponInfo>
	{
		[Desc("Range between falloff steps.")]
		public readonly WDist Spread = new WDist(43);

		[Desc("Damage percentage at each range step")]
		public readonly int[] Falloff = { 100, 37, 14, 5, 0 };

		[Desc("Ranges at which each Falloff step is defined. Overrides Spread.")]
		public WDist[] Range = null;

		[Desc("Controls the way damage is calculated. Possible values are 'HitShape', 'ClosestTargetablePosition' and 'CenterPosition'.")]
		public readonly DamageCalculationType DamageCalculationType = DamageCalculationType.HitShape;

		void IRulesetLoaded<WeaponInfo>.RulesetLoaded(Ruleset rules, WeaponInfo info)
		{
			if (Range != null)
			{
				if (Range.Length != 1 && Range.Length != Falloff.Length)
					throw new YamlException("Number of range values must be 1 or equal to the number of Falloff values.");

				for (var i = 0; i < Range.Length - 1; i++)
					if (Range[i] > Range[i + 1])
						throw new YamlException("Range values must be specified in an increasing order.");
			}
			else
				Range = Exts.MakeArray(Falloff.Length, i => i * Spread);
		}

		protected override void DoImpact(WPos pos, Actor firedBy, WarheadArgs args)
		{
			World world = firedBy.World;
			DebugVisualizations debugVisualizations = world.WorldActor.TraitOrDefault<DebugVisualizations>();
			if (debugVisualizations != null && debugVisualizations.CombatGeometry)
			{
				world.WorldActor.Trait<WarheadDebugOverlay>().AddImpact(pos, Range, DebugOverlayColor);
			}

			foreach (Actor item in WorldExtensions.FindActorsOnCircle(world, pos, Range[Range.Length - 1]))
			{
				if (!IsValidAgainst(item, firedBy))
				{
					continue;
				}

				HitShape hitShape = null;
				WDist wDist = default;
				foreach (HitShape item2 in item.TraitsImplementing<HitShape>())
				{
					if (item2.IsTraitEnabled())
					{
						WDist wDist2 = item2.DistanceFromEdge(item, pos);
						if (hitShape == null || wDist2 < wDist)
						{
							hitShape = item2;
							wDist = wDist2;
						}
					}
				}

				if (hitShape == null)
				{
					continue;
				}

				int num = DamageCalculationType switch
				{
					DamageCalculationType.HitShape => wDist.Length,
					DamageCalculationType.ClosestTargetablePosition => item.Round18ClosestTargetDistance(pos),
					DamageCalculationType.CenterPosition => (item.CenterPosition - pos).Length,
					_ => 0,
				};
				if (num <= Range[Range.Length - 1].Length)
				{
					int[] array = args.DamageModifiers ?? throw new ArgumentNullException("source");
					int[] array2 = new int[array.Length + 1];
					Array.Copy(array, array2, array.Length);
					array2[array.Length] = GetDamageFalloff(num);
					WRot impactOrientation = args.ImpactOrientation;
					if (num > 0)
					{
						WAngle yaw = (item.CenterPosition - args.ImpactPosition).Yaw;
						WAngle verticalAngle = Util.GetVerticalAngle(args.ImpactPosition, item.CenterPosition);
						impactOrientation = new WRot(WAngle.Zero, verticalAngle, yaw);
					}

					InflictDamage(item, firedBy, hitShape, new WarheadArgs(args) { DamageModifiers = array2, ImpactOrientation = impactOrientation });
				}
			}
		}

		int GetDamageFalloff(int distance)
		{
			var inner = Range[0].Length;
			for (var i = 1; i < Range.Length; i++)
			{
				var outer = Range[i].Length;
				if (outer > distance)
					return int2.Lerp(Falloff[i - 1], Falloff[i], distance - inner, outer - inner);

				inner = outer;
			}

			return 0;
		}
	}
}
