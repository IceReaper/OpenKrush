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

namespace OpenRA.Mods.OpenKrush.Mechanics.Misc.Traits;

using Common.Traits.Render;
using Graphics;
using JetBrains.Annotations;
using OpenRA.Traits;
using Primitives;
using System.Numerics;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"KKnD2's plane shadow (SyncShadowSprite): the plane's frame darkened on the ground, shifted down by Offset.",
	"While the body plays one of GroundSequences, it shows the first frame of Sequence for the facing instead,",
	"as the Airlifter's parked, takeoff and landing frames would cast shadows of its feet."
)]
public class WithAircraftShadowInfo : TraitInfo, Requires<WithSpriteBodyInfo>, Requires<RenderSpritesInfo>, Requires<IFacingInfo>
{
	public readonly Color ShadowColor = Color.FromArgb(140, 0, 0, 0);

	[Desc("Shadow position relative to the plane's ground position.")]
	public readonly WVec Offset = WVec.Zero;

	[Desc("Z offset relative to the plane sprite.")]
	public readonly int ZOffset = -5;

	[SequenceReference]
	public readonly string? Sequence;

	[SequenceReference]
	public readonly string[] GroundSequences = [];

	public override object Create(ActorInitializer init)
	{
		return new WithAircraftShadow(init, this);
	}
}

public class WithAircraftShadow : IRenderModifier
{
	private readonly WithAircraftShadowInfo info;
	private readonly WithSpriteBody body;
	private readonly Animation? replacement;
	private readonly Vector3 color;
	private readonly float alpha;

	public WithAircraftShadow(ActorInitializer init, WithAircraftShadowInfo info)
	{
		this.info = info;
		this.body = init.Self.Trait<WithSpriteBody>();

		var shadowColor = info.ShadowColor.ToVector4();
		this.color = new(shadowColor.X, shadowColor.Y, shadowColor.Z);
		this.alpha = shadowColor.W;

		if (info.Sequence == null)
			return;

		var facing = init.Self.Trait<IFacing>();
		this.replacement = new(init.World, init.Self.Trait<RenderSprites>().GetImage(init.Self), () => facing.Facing);
		this.replacement.Play(info.Sequence);
	}

	IEnumerable<IRenderable> IRenderModifier.ModifyRender(Actor self, WorldRenderer wr, IEnumerable<IRenderable> r)
	{
		var renderables = r.ToList();
		var height = self.World.Map.DistanceAboveTerrain(self.CenterPosition).Length;
		var offset = this.info.Offset - new WVec(0, 0, height);
		var sources = renderables.Where(renderable => !renderable.IsDecoration).OfType<IModifyableRenderable>();

		if (this.replacement != null && this.info.GroundSequences.Contains(this.body.DefaultAnimation.CurrentSequence.Name)
			&& renderables.OfType<IPalettedRenderable>().FirstOrDefault() is { } paletted)
			sources = this.replacement.Render(self.CenterPosition, paletted.Palette).OfType<IModifyableRenderable>();

		var shadows = sources.Select(
				source => source.WithTint(this.color, source.TintModifiers | TintModifiers.ReplaceColor)
					.WithAlpha(this.alpha)
					.OffsetBy(offset)
					.WithZOffset(source.ZOffset + height + this.info.ZOffset)
					.AsDecoration()
			)
			.ToList();

		return shadows.Concat(renderables);
	}

	IEnumerable<Rectangle> IRenderModifier.ModifyScreenBounds(Actor self, WorldRenderer wr, IEnumerable<Rectangle> bounds)
	{
		var list = bounds.ToList();
		var height = self.World.Map.DistanceAboveTerrain(self.CenterPosition).Length;
		var offset = wr.ScreenPxOffset(this.info.Offset - new WVec(0, 0, height));

		return list.Concat(list.Select(b => new Rectangle(b.X + offset.X, b.Y + offset.Y, b.Width, b.Height)));
	}
}
