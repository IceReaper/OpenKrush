#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.LineOfFire;

using Common;
using Common.Projectiles;
using Common.Traits;
using Flames.Projectiles;
using GameRules;
using Laser.Projectiles;
using Terrain.Traits;
using Traits;
using OpenRA.Traits;

// In KKnD, units never shoot into buildings or walls on purpose: they move until the way is clear. Walls also stop
// shots fired anyway, buildings let them pass, see BlocksLineOfFire. Enemy walls are the exception, they exist to be
// shot at. Weapons with non-blockable projectiles fire over buildings and walls, but not up cliffs, see
// TerrainAttributes.
public static class LineOfFire
{
	public static bool FiresOver(WeaponInfo weapon)
	{
		return LineOfFire.Width(weapon) == null;
	}

	private static WDist? Width(WeaponInfo weapon)
	{
		return weapon.Projectile switch
		{
			BulletInfo { Blockable: true } bullet => bullet.Width,
			MissileInfo { Blockable: true } missile => missile.Width,
			InstantHitInfo { Blockable: true } instantHit => instantHit.Width,
			LaserInfo { Blockable: true } => new WDist(1),
			FlameInfo { Blockable: true } => new WDist(1),
			_ => null
		};
	}

	public static bool IsObstructed(Actor self, WPos from, in Target target, WeaponInfo weapon)
	{
		var width = LineOfFire.Width(weapon);

		// Cliffs stop every weapon fired uphill, blocking tiles only direct fire.
		if (target.Type != TargetType.Invalid
			&& self.World.WorldActor.TraitOrDefault<TerrainAttributes>() is { } terrain
			&& terrain.IsBlocked(from, target.CenterPosition, width != null))
			return true;

		if (width == null || target.Type == TargetType.Invalid)
			return false;

		var to = target.CenterPosition;
		var targetActor = target.Type == TargetType.Actor ? target.Actor : null;

		foreach (var blocker in self.World.FindBlockingActorsOnLine(from, to, width.Value))
		{
			if (blocker == self || blocker == targetActor)
				continue;

			// Walls are the buildings placed as lines.
			if (blocker.Owner.RelationshipWith(self.Owner) == PlayerRelationship.Enemy && blocker.Info.HasTraitInfo<LineBuildNodeInfo>())
				continue;

			if (BlocksProjectiles.BlocksLine(blocker, self.Owner, from, to, out _))
				return true;
		}

		foreach (var actor in self.World.FindActorsOnLine(from, to, width.Value))
		{
			if (actor == self || actor == targetActor)
				continue;

			if (actor.TraitsImplementing<BlocksLineOfFire>().Any(blocker => !blocker.IsTraitDisabled && blocker.BlocksLine(actor, from, to)))
				return true;
		}

		return false;
	}
}
