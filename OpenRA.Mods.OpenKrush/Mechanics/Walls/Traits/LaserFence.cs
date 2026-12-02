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

namespace OpenRA.Mods.OpenKrush.Mechanics.Walls.Traits;

using Common.Traits;
using Common.Traits.Render;
using Graphics;
using JetBrains.Annotations;
using Laser.Graphics;
using OpenRA.Traits;
using Primitives;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("A KKnD2 force wall post (LaserWall_Tick, TickBeam, HandleBeamMessage): posts of one player in a straight line link",
	"with a beam that hurts everything in between. Units not hostile to the owner switch it off while they pass.")]
public class LaserFenceInfo : ConditionalTraitInfo, Requires<WithSpriteBodyInfo>
{
	[Desc("Farthest post to link with, in cells. Nearer posts in between or any building stop the search.")]
	public readonly int Range = 7;

	[WeaponReference]
	[FieldLoader.Require]
	[Desc("Weapon fired at each actor in the beam's cells.")]
	public readonly string Weapon = "";

	[Desc("Ticks between two hits of the beam.")]
	public readonly int DamageInterval = 18;

	[Desc("Ticks the beam stays off after the last friendly unit left.")]
	public readonly int RestartDelay = 25;

	[Desc("Body sequence while linked to another post.")]
	[SequenceReference]
	public readonly string LinkedSequence = "linked";

	[Desc("Beam ends on the posts, in pixels relative to the post: east, west, south (bottom) and north (top).")]
	public readonly int2 East = new(17, -15);

	public readonly int2 West = new(-17, -15);

	public readonly int2 South = new(0, -3);

	public readonly int2 North = new(0, -31);

	[Desc("Beam colours from the inside out: the 1 px core, then the pixel on both sides, then the outer pixel.")]
	public readonly Color[] Colors = { Color.White, Color.FromArgb(41, 222, 247), Color.FromArgb(99, 99, 156) };

	[Desc("How far the beam's nodes jump sideways on each frame, in pixels.")]
	public readonly int Jitter = 16;

	public override object Create(ActorInitializer init)
	{
		return new LaserFence(init.Self, this);
	}
}

public class LaserFence : ConditionalTrait<LaserFenceInfo>, ITick, IRender
{
	// The beam from this post to the next post east or south. The post west or north of a gap owns its beam.
	private sealed class Beam
	{
		public readonly Actor Partner;
		public readonly CPos[] Cells;
		public readonly bool Horizontal;
		public int RestartTicks;
		public int DamageTicks;

		public Beam(Actor partner, CPos[] cells, bool horizontal)
		{
			this.Partner = partner;
			this.Cells = cells;
			this.Horizontal = horizontal;
		}

		public bool On => this.RestartTicks == 0;
	}

	private static readonly CVec[] Directions = { new(1, 0), new(0, 1), new(-1, 0), new(0, -1) };

	private readonly WithSpriteBody body;
	private readonly Beam?[] beams = new Beam?[2];
	private bool linked;

	public LaserFence(Actor self, LaserFenceInfo info)
		: base(info)
	{
		this.body = self.Trait<WithSpriteBody>();
	}

	void ITick.Tick(Actor self)
	{
		var linkedNow = false;

		for (var i = 0; i < LaserFence.Directions.Length; i++)
		{
			var cells = Array.Empty<CPos>();
			var partner = this.IsTraitDisabled ? null : this.FindPartner(self, LaserFence.Directions[i], out cells);
			linkedNow |= partner != null;

			// East and south: this post owns the beam.
			if (i >= 2)
				continue;

			var beam = this.beams[i];

			if (partner == null || cells.Length == 0)
				this.beams[i] = null;
			else if (beam == null || beam.Partner != partner)
				this.beams[i] = new(partner, cells, i == 0);
		}

		if (linkedNow != this.linked)
		{
			this.linked = linkedNow;
			this.body.PlayCustomAnimationRepeating(self, linkedNow ? this.Info.LinkedSequence : this.body.Info.Sequence);
		}

		foreach (var beam in this.beams)
		{
			if (beam != null)
				this.TickBeam(self, beam);
		}
	}

	private Actor? FindPartner(Actor self, CVec direction, out CPos[] cells)
	{
		var map = self.World.Map;
		var gap = new List<CPos>();
		cells = Array.Empty<CPos>();

		for (var distance = 1; distance <= this.Info.Range; distance++)
		{
			var cell = self.Location + direction * distance;

			if (!map.Contains(cell))
				return null;

			foreach (var actor in self.World.ActorMap.GetActorsAt(cell))
			{
				if (!actor.Info.HasTraitInfo<BuildingInfo>())
					continue;

				var fence = actor.TraitOrDefault<LaserFence>();

				if (fence == null || fence.IsTraitDisabled || actor.Owner != self.Owner)
					return null;

				cells = gap.ToArray();

				return actor;
			}

			gap.Add(cell);
		}

		return null;
	}

	private void TickBeam(Actor self, Beam beam)
	{
		var units = beam.Cells.SelectMany(cell => self.World.ActorMap.GetActorsAt(cell))
			.Where(actor => !actor.IsDead && actor.IsInWorld && self.World.Map.DistanceAboveTerrain(actor.CenterPosition) == WDist.Zero)
			.Distinct()
			.ToArray();

		// Friendly units switch the beam off at once, it comes back a moment after the last one left.
		if (units.Any(actor => actor.Owner.RelationshipWith(self.Owner) != PlayerRelationship.Enemy))
		{
			beam.RestartTicks = this.Info.RestartDelay;

			return;
		}

		if (beam.RestartTicks > 0)
		{
			beam.RestartTicks--;

			return;
		}

		if (++beam.DamageTicks < this.Info.DamageInterval)
			return;

		beam.DamageTicks = 0;

		var weapon = self.World.Map.Rules.Weapons[this.Info.Weapon.ToLowerInvariant()];

		foreach (var actor in units)
			weapon.Impact(Target.FromActor(actor), self);
	}

	IEnumerable<IRenderable> IRender.Render(Actor self, WorldRenderer wr)
	{
		foreach (var beam in this.beams)
		{
			if (beam == null || !beam.On || beam.Partner.IsDead)
				continue;

			var from = self.CenterPosition + LaserFence.Pixels(beam.Horizontal ? this.Info.East : this.Info.South);
			var to = beam.Partner.CenterPosition + LaserFence.Pixels(beam.Horizontal ? this.Info.West : this.Info.North);
			var line = this.Crackle(from, to);

			// Drawn as three lines from the widest: together they give the 5 px beam with its coloured edges.
			for (var i = this.Info.Colors.Length - 1; i >= 0; i--)
				yield return new LaserRenderable(line, 0, new(32 * (2 * i + 1)), this.Info.Colors[i]);
		}
	}

	IEnumerable<Rectangle> IRender.ScreenBounds(Actor self, WorldRenderer wr)
	{
		yield break;
	}

	// The beam runs to the far post and back through nodes that jump sideways on every frame, like lightning
	// (BuildBeamLine): 4 nodes each way, 10 from 64 px on.
	private WPos[] Crackle(WPos from, WPos to)
	{
		var vector = to - from;
		var nodes = vector.HorizontalLength >= 64 * 32 ? 10 : 4;
		var side = new WVec(-vector.Y, vector.X, 0);
		var sideLength = Math.Max(1, side.HorizontalLength);
		var points = new List<WPos> { from };

		for (var pass = 0; pass < 2; pass++)
		{
			for (var i = 1; i < nodes; i++)
			{
				var along = pass == 0 ? i : nodes - i;
				var jitter = Game.CosmeticRandom.Next(-this.Info.Jitter, this.Info.Jitter + 1) * 32;
				points.Add(from + vector * along / nodes + side * jitter / sideLength);
			}

			points.Add(pass == 0 ? to : from);
		}

		return points.ToArray();
	}

	private static WVec Pixels(int2 pixels)
	{
		return new(pixels.X * 32, pixels.Y * 32, 0);
	}
}
