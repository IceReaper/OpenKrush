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

using System;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Graphics;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Traits.Render
{
	public interface IRenderActorPreviewSpritesInfo : ITraitInfoInterface
	{
		IEnumerable<IActorPreview> RenderPreviewSprites(ActorPreviewInitializer init, string image, int facings, PaletteReference p);
	}

	[Desc("Render trait fundament that won't work without additional With* render traits.")]
	public class RenderSpritesInfo : TraitInfo, IRenderActorPreviewInfo
	{
		[Desc("The sequence name that defines the actor sprites. Defaults to the actor name.")]
		public readonly string Image = null;

		[Desc("A dictionary of faction-specific image overrides.")]
		public readonly Dictionary<string, string> FactionImages = null;

		[PaletteReference]
		[Desc("Custom palette name")]
		public readonly string Palette = null;

		[PaletteReference(true)]
		[Desc("Custom PlayerColorPalette: BaseName")]
		public readonly string PlayerPalette = "player";

		public override object Create(ActorInitializer init) { return new RenderSprites(init, this); }

		public IEnumerable<IActorPreview> RenderPreview(ActorPreviewInitializer init)
		{
			var sequenceProvider = init.World.Map.Rules.Sequences;
			var faction = init.GetValue<FactionInit, string>(this);
			var ownerName = init.Get<OwnerInit>().InternalName;
			var image = GetImage(init.Actor, sequenceProvider, faction);
			var palette = init.WorldRenderer.Palette(Palette ?? PlayerPalette + ownerName);

			var facings = 0;
			var body = init.Actor.TraitInfoOrDefault<BodyOrientationInfo>();
			if (body != null)
			{
				facings = body.QuantizedFacings;

				if (facings == -1)
				{
					var qbo = init.Actor.TraitInfoOrDefault<IQuantizeBodyOrientationInfo>();
					facings = qbo?.QuantizedBodyFacings(init.Actor, sequenceProvider, faction) ?? 1;
				}
			}

			foreach (var spi in init.Actor.TraitInfos<IRenderActorPreviewSpritesInfo>())
				foreach (var preview in spi.RenderPreviewSprites(init, image, facings, palette))
					yield return preview;
		}

		public string GetImage(ActorInfo actor, SequenceProvider sequenceProvider, string faction)
		{
			if (FactionImages != null && !string.IsNullOrEmpty(faction) && FactionImages.TryGetValue(faction, out var factionImage))
				return factionImage.ToLowerInvariant();

			return (Image ?? actor.Name).ToLowerInvariant();
		}
	}

	public class RenderSprites : IRender, ITick, INotifyOwnerChanged, INotifyEffectiveOwnerChanged, IActorPreviewInitModifier, IAccumulateScreenBounds, IAppendRenderables
	{
		static readonly (DamageState DamageState, string Prefix)[] DamagePrefixes =
		{
			(DamageState.Critical, "critical-"),
			(DamageState.Heavy, "damaged-"),
			(DamageState.Medium, "scratched-"),
			(DamageState.Light, "scuffed-")
		};

		class AnimationWrapper
		{
			public readonly AnimationWithOffset Animation;
			public readonly string Palette;
			public readonly bool IsPlayerPalette;
			public PaletteReference PaletteReference { get; private set; }

			bool cachedVisible;
			WVec cachedOffset;
			ISpriteSequence cachedSequence;

			public AnimationWrapper(AnimationWithOffset animation, string palette, bool isPlayerPalette)
			{
				Animation = animation;
				Palette = palette;
				IsPlayerPalette = isPlayerPalette;
			}

			public void CachePalette(WorldRenderer wr, Player owner)
			{
				PaletteReference = wr.Palette(IsPlayerPalette ? Palette + owner.InternalName : Palette);
			}

			public void OwnerChanged()
			{
				// Update the palette reference next time we draw
				if (IsPlayerPalette)
					PaletteReference = null;
			}

			public bool IsVisible => Animation.DisableFunc == null || !Animation.DisableFunc();

			public bool Tick()
			{
				// Tick the animation
				Animation.Animation.Tick();

				// Return to the caller whether the renderable position or size has changed
				var visible = IsVisible;
				var offset = Animation.OffsetFunc?.Invoke() ?? WVec.Zero;
				var sequence = Animation.Animation.CurrentSequence;

				var updated = visible != cachedVisible || offset != cachedOffset || sequence != cachedSequence;
				cachedVisible = visible;
				cachedOffset = offset;
				cachedSequence = sequence;

				return updated;
			}

			public byte Round19Visibility;

			public bool Round19StableSequence;

			public ISpriteSequence Round19Sequence;

			public WVec Round19Offset;

			public Rectangle Round19RelativeBounds;
		}

		public readonly RenderSpritesInfo Info;
		readonly string faction;
		readonly List<AnimationWrapper> anims = new List<AnimationWrapper>();
		string cachedImage;

		public static Func<WAngle> MakeFacingFunc(Actor self)
		{
			var facing = self.TraitOrDefault<IFacing>();
			if (facing == null)
				return () => WAngle.Zero;

			return () => facing.Facing;
		}

		public RenderSprites(ActorInitializer init, RenderSpritesInfo info)
		{
			Info = info;
			faction = init.GetValue<FactionInit, string>(init.Self.Owner.Faction.InternalName);
		}

		public string GetImage(Actor self)
		{
			if (cachedImage != null)
				return cachedImage;

			return cachedImage = Info.GetImage(self.Info, self.World.Map.Rules.Sequences, faction);
		}

		public void UpdatePalette()
		{
			foreach (var anim in anims)
				anim.OwnerChanged();
		}

		public virtual void OnOwnerChanged(Actor self, Player oldOwner, Player newOwner) { UpdatePalette(); }
		public void OnEffectiveOwnerChanged(Actor self, Player oldEffectiveOwner, Player newEffectiveOwner) { UpdatePalette(); }

		public virtual IEnumerable<IRenderable> Render(Actor self, WorldRenderer wr)
		{
			foreach (var a in anims)
			{
				if (!a.IsVisible)
					continue;

				if (a.PaletteReference == null)
				{
					var owner = self.EffectiveOwner != null && self.EffectiveOwner.Disguised ? self.EffectiveOwner.Owner : self.Owner;
					a.CachePalette(wr, owner);
				}

				foreach (var r in a.Animation.Render(self, wr, a.PaletteReference))
					yield return r;
			}
		}

		public virtual IEnumerable<Rectangle> ScreenBounds(Actor self, WorldRenderer wr)
		{
			foreach (var a in anims)
				if (a.IsVisible)
					yield return a.Animation.ScreenBounds(self, wr);
		}

		void ITick.Tick(Actor self)
		{
			Tick(self);
		}

		protected virtual void Tick(Actor self)
		{
			var updated = false;
			foreach (var a in anims)
				updated |= a.Tick();

			if (updated)
				self.World.ScreenMap.AddOrUpdate(self);
		}

		public void Add(AnimationWithOffset anim, string palette = null, bool isPlayerPalette = false)
		{
			// Use defaults
			if (palette == null)
			{
				palette = Info.Palette ?? Info.PlayerPalette;
				isPlayerPalette = Info.Palette == null;
			}

			anims.Add(new AnimationWrapper(anim, palette, isPlayerPalette));
		}

		public void Remove(AnimationWithOffset anim)
		{
			anims.RemoveAll(a => a.Animation == anim);
		}

		public static string UnnormalizeSequence(string sequence)
		{
			// Remove existing damage prefix
			foreach (var s in DamagePrefixes)
			{
				if (sequence.StartsWith(s.Prefix, StringComparison.Ordinal))
				{
					sequence = sequence.Substring(s.Prefix.Length);
					break;
				}
			}

			return sequence;
		}

		public static string NormalizeSequence(Animation anim, DamageState state, string sequence)
		{
			// Remove any existing damage prefix
			sequence = UnnormalizeSequence(sequence);

			foreach (var s in DamagePrefixes)
				if (state >= s.DamageState && anim.HasSequence(s.Prefix + sequence))
					return s.Prefix + sequence;

			return sequence;
		}

		// Required by WithSpriteBody and WithInfantryBody
		public int2 AutoSelectionSize(Actor self)
		{
			return AutoRenderSize(self);
		}

		// Required by WithSpriteBody and WithInfantryBody
		public int2 AutoRenderSize(Actor self)
		{
			return anims.Where(b => b.IsVisible
				&& b.Animation.Animation.CurrentSequence != null)
					.Select(a => (a.Animation.Animation.Image.Size.XY * a.Animation.Animation.CurrentSequence.Scale).ToInt2())
					.FirstOrDefault();
		}

		void IActorPreviewInitModifier.ModifyActorPreviewInit(Actor self, TypeDictionary inits)
		{
			if (!inits.Contains<FactionInit>())
				inits.Add(new FactionInit(faction));
		}

		private const byte Round19Visible = 1;

		private const byte Round19Hidden = 2;

		private int round19BoundsLayerCount;

		private Size round19BoundsTileSize;

		private Rectangle round19CombinedBounds;

		private bool round19BoundsValid;

		public bool TryAccumulateScreenBounds(Actor self, WorldRenderer renderer, ref Rectangle bounds)
		{
			if (GetType() != typeof(RenderSprites))
				return false;
			if (self.OccupiesSpace?.GetType() != typeof(Mobile))
			{
				foreach (var layer in anims)
					if (layer.IsVisible)
						Round19Union(ref bounds, layer.Animation.ScreenBounds(self, renderer));
				return true;
			}

			var center = renderer.ScreenPxPosition(self.CenterPosition);
			var layerCount = anims.Count;
			if (layerCount <= 1)
			{
				if (layerCount == 1 && anims[0].IsVisible)
				{
					var animation = anims[0].Animation;
					var offset = animation.OffsetFunc?.Invoke() ?? WVec.Zero;
					Round19Union(ref bounds, animation.Animation.Round14BoundsAt(renderer, center, offset));
				}

				return true;
			}

			var sameTileSize = renderer.TileSize == round19BoundsTileSize;
			var changed = !round19BoundsValid || round19BoundsLayerCount != layerCount || !sameTileSize;
			foreach (var layer in anims)
			{
				if (!layer.IsVisible)
				{
					changed |= layer.Round19Visibility != Round19Hidden;
					layer.Round19Visibility = Round19Hidden;
					continue;
				}

				var animation = layer.Animation;
				var offset = animation.OffsetFunc?.Invoke() ?? WVec.Zero;
				var sequence = animation.Animation.CurrentSequence;
				var wasVisible = layer.Round19Visibility == Round19Visible;
				if (wasVisible && sameTileSize && layer.Round19StableSequence && ReferenceEquals(sequence, layer.Round19Sequence) && offset == layer.Round19Offset)
					continue;
				var relative = animation.Animation.Round19ReadLocalBounds(renderer, offset, out var stable);
				changed |= !wasVisible || relative != layer.Round19RelativeBounds;
				layer.Round19Visibility = Round19Visible;
				layer.Round19Sequence = sequence;
				layer.Round19StableSequence = stable;
				layer.Round19Offset = offset;
				layer.Round19RelativeBounds = relative;
			}

			if (changed)
			{
				var combined = Rectangle.Empty;
				round19BoundsValid = false;
				foreach (var layer in anims)
				{
					if (layer.Round19Visibility != Round19Visible)
						continue;
					var relative = layer.Round19RelativeBounds;
					// A zero-area rectangle at the screen origin can change IsEmpty after translation.
					if (relative.Width <= 0 || relative.Height <= 0)
					{
						Round19AccumulateUnusualBounds(center, ref bounds);
						return true;
					}

					Round19Union(ref combined, relative);
				}

				round19CombinedBounds = combined;
				round19BoundsLayerCount = layerCount;
				round19BoundsTileSize = renderer.TileSize;
				round19BoundsValid = true;
			}

			if (!round19CombinedBounds.IsEmpty)
				Round19Union(ref bounds, Round19Translate(round19CombinedBounds, center));
			return true;
		}

		public bool TryAppendRenderables(Actor self, WorldRenderer renderer, List<IRenderable> destination)
		{
			if (GetType() != typeof(RenderSprites))
			{
				return false;
			}

			foreach (AnimationWrapper anim in anims)
			{
				if (anim.IsVisible)
				{
					if (anim.PaletteReference == null)
					{
						IEffectiveOwner effectiveOwner = self.EffectiveOwner;
						anim.CachePalette(renderer, (effectiveOwner != null && effectiveOwner.Disguised) ? effectiveOwner.Owner : self.Owner);
					}

					anim.Animation.AppendRenderables(self, anim.PaletteReference, destination);
				}
			}

			return true;
		}

		void Round19AccumulateUnusualBounds(int2 center, ref Rectangle bounds)
		{
			foreach (var layer in anims)
				if (layer.Round19Visibility == Round19Visible)
					Round19Union(ref bounds, Round19Translate(layer.Round19RelativeBounds, center));
		}

		static Rectangle Round19Translate(Rectangle relative, int2 center) => new Rectangle(relative.X + center.X, relative.Y + center.Y, relative.Width, relative.Height);

		static void Round19Union(ref Rectangle bounds, Rectangle rectangle)
		{
			if (!rectangle.IsEmpty)
				bounds = bounds.IsEmpty ? rectangle : Rectangle.Union(rectangle, bounds);
		}
	}
}
