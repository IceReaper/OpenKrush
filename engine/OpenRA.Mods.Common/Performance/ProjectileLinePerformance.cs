// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.HitShapes;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Performance;

public static class ProjectileLinePerformance
{
	private static readonly ConditionalWeakTable<Actor, ProjectileLineTraits> cache = new ConditionalWeakTable<Actor, ProjectileLineTraits>();

	private static readonly ConditionalWeakTable<Actor, ProjectileLineTraits>.CreateValueCallback create = Create;

	private static ProjectileLineTraits Create(Actor actor)
	{
		return new ProjectileLineTraits(actor);
	}

	public static ProjectileLineTraits Traits(Actor actor)
	{
		return cache.GetValue(actor, create);
	}

	public static bool AnyBlockingActorsBetween(World world, Player owner, WPos start, WPos end, WDist width, out WPos hit)
	{
		return AnyBlockingActorsBetweenIgnoring(world, owner, start, end, width, out hit, null);
	}

	public static bool InstantHitBlocking(World world, Player owner, WPos start, WPos end, WDist width, out WPos hit, Actor source)
	{
		Actor ignored = ((source != null && (source.Info.Name == "survivors_tower_guardtower" || source.Info.Name == "evolved_tower_machinegunnest")) ? source : null);
		return AnyBlockingActorsBetweenIgnoring(world, owner, start, end, width, out hit, ignored);
	}

	public static bool AnyBlockingActorsBetweenIgnoring(World world, Player owner, WPos start, WPos end, WDist width, out WPos hit, Actor ignored)
	{
		int x = ((end.X - start.X >= 0) ? 1 : (-1));
		int y = ((end.Y - start.Y >= 0) ? 1 : (-1));
		WVec b = new WVec(x, y, 0) * (1024 + width.Length + world.ActorMap.LargestBlockingActorRadius.Length);
		WPos a = end + b;
		WPos b2 = start - b;
		int length = (end - start).Length;
		if (world.ActorMap is ActorMap actorMap && actorMap.GetType() == typeof(ActorMap))
		{
			int num = Math.Min(a.X, b2.X);
			int num2 = Math.Min(a.Y, b2.Y);
			int num3 = Math.Max(a.X, b2.X);
			int num4 = Math.Max(a.Y, b2.Y);
			Rectangle rectangle = actorMap.Round11QueryBins(num, num2, num3, num4);
			for (int i = rectangle.Top; i <= rectangle.Bottom; i++)
			{
				for (int j = rectangle.Left; j <= rectangle.Right; j++)
				{
					List<Actor> list = actorMap.Round11BlockersInBin(i, j);
					if (list == null)
					{
						continue;
					}
					foreach (Actor item in list)
					{
						if (item != ignored && item.IsInWorld)
						{
							WPos centerPosition = item.CenterPosition;
							if (num <= centerPosition.X && centerPosition.X <= num3 && num2 <= centerPosition.Y && centerPosition.Y <= num4 && Round11Hit(item, world, owner, start, end, width, length, out hit))
							{
								return true;
							}
						}
					}
				}
			}
		}
		else
		{
			foreach (Actor item2 in world.ActorMap.ActorsInBox(a, b2))
			{
				if (item2 != ignored && Round11Hit(item2, world, owner, start, end, width, length, out hit))
				{
					return true;
				}
			}
		}
		hit = WPos.Zero;
		return false;
	}

	private static bool IsVehicleFactory(Actor actor)
	{
		string name = actor.Info.Name;
		if (!(name == "survivors_building_machineshop") && !(name == "evolved_building_blacksmith"))
		{
			return name == "evolved_building_beastforge";
		}
		return true;
	}

	private static bool IntersectsFactoryShape(Actor actor, HitShape[] shapes, WPos start, WPos end, WDist width)
	{
		bool flag = false;
		foreach (HitShape hitShape in shapes)
		{
			if (!hitShape.IsTraitDisabled)
			{
				if (!(hitShape.Info.Type is RectangleShape rectangleShape) || !string.IsNullOrEmpty(hitShape.Info.Turret))
				{
					return true;
				}
				flag = true;
				WRot a = actor.Orientation + WRot.FromYaw(rectangleShape.LocalYaw);
				WVec wVec = (start - actor.CenterPosition).Rotate(-a);
				WVec to = (end - actor.CenterPosition).Rotate(-a);
				if (IntersectsRectangle(wVec, to, rectangleShape, Math.Max(0, width.Length)))
				{
					return true;
				}
			}
		}
		return !flag;
	}

	private static bool IntersectsRectangle(WVec from, WVec to, RectangleShape rectangle, int padding)
	{
		long num = (long)to.X - (long)from.X;
		long num2 = (long)to.Y - (long)from.Y;
		long num3 = (long)from.X + (long)to.X - rectangle.TopLeft.X - rectangle.BottomRight.X;
		long num4 = (long)from.Y + (long)to.Y - rectangle.TopLeft.Y - rectangle.BottomRight.Y;
		long num5 = (long)rectangle.BottomRight.X - (long)rectangle.TopLeft.X + 2L * (long)padding;
		long num6 = (long)rectangle.BottomRight.Y - (long)rectangle.TopLeft.Y + 2L * (long)padding;
		if (Math.Abs(num3) <= num5 + Math.Abs(num) && Math.Abs(num4) <= num6 + Math.Abs(num2))
		{
			return Math.Abs(num3 * num2 - num4 * num) <= num5 * Math.Abs(num2) + num6 * Math.Abs(num);
		}
		return false;
	}

	private static bool Round11Hit(Actor actor, World world, Player owner, WPos start, WPos end, WDist width, int length, out WPos hit)
	{
		hit = WPos.Zero;
		ProjectileLineTraits projectileLineTraits = Traits(actor);
		if (projectileLineTraits.Blockers.Length == 0)
		{
			return false;
		}
		bool flag = false;
		int num = int.MinValue;
		PlayerRelationship relationship = actor.Owner.RelationshipWith(owner);
		IBlocksProjectiles[] blockers = projectileLineTraits.Blockers;
		foreach (IBlocksProjectiles blocksProjectiles in blockers)
		{
			if (blocksProjectiles.IsTraitEnabled() && blocksProjectiles.ValidRelationships.HasRelationship(relationship))
			{
				flag = true;
				num = Math.Max(num, blocksProjectiles.BlockingHeight.Length);
			}
		}
		if (!flag)
		{
			return false;
		}
		int num2 = 0;
		HitShape[] shapes = projectileLineTraits.Shapes;
		foreach (HitShape hitShape in shapes)
		{
			if (hitShape.IsTraitEnabled())
			{
				num2 = Math.Max(num2, hitShape.Info.Type.OuterRadius.Length);
			}
		}
		WPos a = actor.CenterPosition;
		WPos b = WorldExtensions.MinimumPointLineProjection(start, end, a);
		if ((a - b).HorizontalLength <= num2 + width.Length && (!IsVehicleFactory(actor) || IntersectsFactoryShape(actor, projectileLineTraits.Shapes, start, end, width)) && (b - start).Length < length && num > world.Map.DistanceAboveTerrain(b).Length)
		{
			hit = b;
			return true;
		}
		return false;
	}
}
