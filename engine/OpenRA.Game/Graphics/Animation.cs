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
using System.Linq;
using OpenRA.Primitives;
using OpenRA.Support;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace OpenRA.Graphics
{
	public class Animation
	{
		public ISpriteSequence CurrentSequence { get; private set; }
		public string Name { get; private set; }
		public bool IsDecoration { get; set; }

		readonly SequenceProvider sequenceProvider;
		readonly Func<WAngle> facingFunc;
		readonly Func<bool> paused;

		int frame;
		bool backwards;
		bool tickAlways;
		int timeUntilNextFrame;
		Action tickFunc = () => { };

		public Animation(World world, string name)
			: this(world, name, () => WAngle.Zero) { }

		public Animation(World world, string name, Func<WAngle> facingFunc)
			: this(world, name, facingFunc, null) { }

		public Animation(World world, string name, Func<bool> paused)
			: this(world, name, () => WAngle.Zero, paused) { }

		public Animation(World world, string name, Func<WAngle> facingFunc, Func<bool> paused)
		{
			sequenceProvider = world.Map.Rules.Sequences;
			Name = name.ToLowerInvariant();
			this.facingFunc = facingFunc;
			this.paused = paused;
		}

		public int CurrentFrame => backwards ? CurrentSequence.Length - frame - 1 : frame;
		public Sprite Image => CurrentSequence.GetSprite(CurrentFrame, facingFunc());

		public IRenderable[] Render(WPos pos, in WVec offset, int zOffset, PaletteReference palette)
		{
			var tintModifiers = CurrentSequence.IgnoreWorldTint ? TintModifiers.IgnoreWorldTint : TintModifiers.None;
			var alpha = CurrentSequence.GetAlpha(CurrentFrame);
			var imageRenderable = new SpriteRenderable(Image, pos, offset, CurrentSequence.ZOffset + zOffset, palette, CurrentSequence.Scale, alpha, float3.Ones, tintModifiers, IsDecoration);

			if (CurrentSequence.ShadowStart >= 0)
			{
				var shadow = CurrentSequence.GetShadow(CurrentFrame, facingFunc());
				var shadowRenderable = new SpriteRenderable(shadow, pos, offset, CurrentSequence.ShadowZOffset + zOffset, palette, CurrentSequence.Scale, 1f, float3.Ones, tintModifiers, true);
				return new IRenderable[] { shadowRenderable, imageRenderable };
			}

			return new IRenderable[] { imageRenderable };
		}

		public IRenderable[] RenderUI(WorldRenderer wr, int2 pos, in WVec offset, int zOffset, PaletteReference palette, float scale = 1f)
		{
			scale *= CurrentSequence.Scale;
			var screenOffset = (scale * wr.ScreenVectorComponents(offset)).XY.ToInt2();
			var imagePos = pos + screenOffset - new int2((int)(scale * Image.Size.X / 2), (int)(scale * Image.Size.Y / 2));
			var alpha = CurrentSequence.GetAlpha(CurrentFrame);
			var imageRenderable = new UISpriteRenderable(Image, WPos.Zero + offset, imagePos, CurrentSequence.ZOffset + zOffset, palette, scale, alpha);

			if (CurrentSequence.ShadowStart >= 0)
			{
				var shadow = CurrentSequence.GetShadow(CurrentFrame, facingFunc());
				var shadowPos = pos - new int2((int)(scale * shadow.Size.X / 2), (int)(scale * shadow.Size.Y / 2));
				var shadowRenderable = new UISpriteRenderable(shadow, WPos.Zero + offset, shadowPos, CurrentSequence.ShadowZOffset + zOffset, palette, scale);
				return new IRenderable[] { shadowRenderable, imageRenderable };
			}

			return new IRenderable[] { imageRenderable };
		}

		public Rectangle ScreenBounds(WorldRenderer wr, WPos pos, in WVec offset)
		{
			return Round14BoundsAt(wr, wr.ScreenPxPosition(pos), offset);
		}

		public IRenderable[] Render(WPos pos, PaletteReference palette)
		{
			return Render(pos, WVec.Zero, 0, palette);
		}

		public void Play(string sequenceName)
		{
			PlayThen(sequenceName, null);
		}

		int CurrentSequenceTickOrDefault()
		{
			const int DefaultTick = 40; // 25 fps == 40 ms
			return CurrentSequence?.Tick ?? DefaultTick;
		}

		void PlaySequence(string sequenceName)
		{
			CurrentSequence = GetSequence(sequenceName);
			timeUntilNextFrame = CurrentSequenceTickOrDefault();
		}

		public void PlayRepeating(string sequenceName)
		{
			backwards = false;
			tickAlways = false;
			PlaySequence(sequenceName);

			frame = 0;
			tickFunc = () =>
			{
				++frame;
				if (frame >= CurrentSequence.Length)
					frame = 0;
			};
		}

		public bool ReplaceAnim(string sequenceName)
		{
			if (!HasSequence(sequenceName))
				return false;

			CurrentSequence = GetSequence(sequenceName);
			timeUntilNextFrame = Math.Min(CurrentSequenceTickOrDefault(), timeUntilNextFrame);
			frame %= CurrentSequence.Length;
			return true;
		}

		public void PlayThen(string sequenceName, Action after)
		{
			backwards = false;
			tickAlways = false;
			PlaySequence(sequenceName);

			frame = 0;
			tickFunc = () =>
			{
				++frame;
				if (frame >= CurrentSequence.Length)
				{
					frame = CurrentSequence.Length - 1;
					tickFunc = () => { };
					after?.Invoke();
				}
			};
		}

		public void PlayBackwardsThen(string sequenceName, Action after)
		{
			PlayThen(sequenceName, after);
			backwards = true;
		}

		public void PlayFetchIndex(string sequenceName, Func<int> func)
		{
			backwards = false;
			tickAlways = true;
			PlaySequence(sequenceName);

			frame = func();
			tickFunc = () => frame = func();
		}

		public void PlayFetchDirection(string sequenceName, Func<int> direction)
		{
			tickAlways = false;
			PlaySequence(sequenceName);

			frame = 0;
			tickFunc = () =>
			{
				var d = direction();
				if (d > 0 && ++frame >= CurrentSequence.Length)
					frame = 0;

				if (d < 0 && --frame < 0)
					frame = CurrentSequence.Length - 1;
			};
		}

		public void Tick()
		{
			if (paused == null || !paused())
				Tick(40); // tick one frame
		}

		public void Tick(int t)
		{
			if (tickAlways)
				tickFunc();
			else
			{
				timeUntilNextFrame -= t;
				while (timeUntilNextFrame <= 0)
				{
					tickFunc();
					timeUntilNextFrame += CurrentSequenceTickOrDefault();
				}
			}
		}

		public void ChangeImage(string newImage, string newAnimIfMissing)
		{
			newImage = newImage.ToLowerInvariant();

			if (Name != newImage)
			{
				Name = newImage;
				if (!ReplaceAnim(CurrentSequence.Name))
					ReplaceAnim(newAnimIfMissing);
			}
		}

		public bool HasSequence(string seq) { return sequenceProvider.HasSequence(Name, seq); }

		public ISpriteSequence GetSequence(string sequenceName)
		{
			return sequenceProvider.GetSequence(Name, sequenceName);
		}

		public string GetRandomExistingSequence(string[] sequences, MersenneTwister random)
		{
			return sequences.Where(s => HasSequence(s)).RandomOrDefault(random);
		}

		private SpriteRenderable round12NativeSprite;

		private SpriteRenderable round12Shadow;

		private ISpriteSequence round14BoundsSequence;

		private WVec round14BoundsOffset;

		private Size round14BoundsTileSize;

		private Rectangle round14RelativeBounds;

		private bool round14StableSequence;

		private Type round14SequenceType;

		private int round19FixedFrame;

		private Action round19FixedFrameTick;

		internal void AppendRenderables(WPos pos, [In] ref WVec offset, int zOffset, PaletteReference palette, List<IRenderable> destination)
		{
			TintModifiers tint = (CurrentSequence.IgnoreWorldTint ? TintModifiers.IgnoreWorldTint : TintModifiers.None);
			float alpha = CurrentSequence.GetAlpha(CurrentFrame);
			SpriteRenderable item = Round12Reuse(ref round12NativeSprite, Image, pos, ref offset, CurrentSequence.ZOffset + zOffset, palette, CurrentSequence.Scale, alpha, tint, IsDecoration);
			if (CurrentSequence.ShadowStart >= 0)
			{
				Sprite shadow = CurrentSequence.GetShadow(CurrentFrame, facingFunc());
				destination.Add(Round12Reuse(ref round12Shadow, shadow, pos, ref offset, CurrentSequence.ShadowZOffset + zOffset, palette, CurrentSequence.Scale, 1f, tint, decoration: true));
			}
			else
			{
				round12Shadow = null;
			}

			destination.Add(item);
		}

		private static SpriteRenderable Round12Reuse(ref SpriteRenderable last, Sprite image, WPos pos, [In] ref WVec offset, int z, PaletteReference palette, float scale, float alpha, TintModifiers tint, bool decoration)
		{
			if (last == null || !last.Round12Matches(image, pos, ref offset, z, palette, scale, alpha, tint, decoration))
			{
				last = new SpriteRenderable(image, pos, offset, z, palette, scale, alpha, float3.Ones, tint, decoration);
			}

			return last;
		}

		public Rectangle Round14BoundsAt(WorldRenderer renderer, int2 center, WVec offset)
		{
			ISpriteSequence currentSequence = CurrentSequence;
			if (currentSequence != round14BoundsSequence || !round14StableSequence || offset != round14BoundsOffset || renderer.TileSize != round14BoundsTileSize)
			{
				if (currentSequence != round14BoundsSequence)
				{
					Type type = currentSequence.GetType();
					if (type != round14SequenceType)
					{
						string fullName = type.FullName;
						string name = type.Assembly.GetName().Name;
						round14StableSequence = (fullName == "OpenRA.Mods.Common.Graphics.DefaultSpriteSequence" && name == "OpenRA.Mods.Common") || (fullName == "OpenRA.Mods.OpenKrush.Mechanics.DataFromAssets.Graphics.OffsetsSpriteSequence" && name == "OpenRA.Mods.OpenKrush");
						round14SequenceType = type;
					}
				}

				float scale = currentSequence.Scale;
				Rectangle bounds = currentSequence.Bounds;
				int2 int3 = renderer.ScreenPxOffset(in offset);
				round14RelativeBounds = Rectangle.FromLTRB(int3.X + (int)((float)bounds.Left * scale), int3.Y + (int)((float)bounds.Top * scale), int3.X + (int)((float)bounds.Right * scale), int3.Y + (int)((float)bounds.Bottom * scale));
				round14BoundsSequence = currentSequence;
				round14BoundsOffset = offset;
				round14BoundsTileSize = renderer.TileSize;
			}

			Rectangle rectangle = round14RelativeBounds;
			return Rectangle.FromLTRB(center.X + rectangle.Left, center.Y + rectangle.Top, center.X + rectangle.Right, center.Y + rectangle.Bottom);
		}

		public void Round15AppendProjectile(WPos pos, PaletteReference palette, List<IRenderable> destination)
		{
			var offset = WVec.Zero;
			AppendRenderables(pos, ref offset, 0, palette, destination);
		}

		public void Round15AppendProjectileShadow(WPos pos, PaletteReference palette, float3 tint, float alpha, List<IRenderable> destination)
		{
			ISpriteSequence currentSequence = CurrentSequence;
			TintModifiers tintModifiers = TintModifiers.ReplaceColor;
			if (currentSequence.IgnoreWorldTint)
			{
				tintModifiers |= TintModifiers.IgnoreWorldTint;
			}

			currentSequence.GetAlpha(CurrentFrame);
			SpriteRenderable item = new SpriteRenderable(Image, pos, WVec.Zero, currentSequence.ZOffset, palette, currentSequence.Scale, alpha, tint, tintModifiers, IsDecoration);
			if (currentSequence.ShadowStart >= 0)
			{
				Sprite shadow = currentSequence.GetShadow(CurrentFrame, facingFunc());
				destination.Add(new SpriteRenderable(shadow, pos, WVec.Zero, currentSequence.ShadowZOffset, palette, currentSequence.Scale, alpha, tint, tintModifiers, isDecoration: true));
			}

			destination.Add(item);
		}

		public void Round19PlayFrame(string sequenceName, int index)
		{
			backwards = false;
			tickAlways = true;
			PlaySequence(sequenceName);
			frame = (round19FixedFrame = index);
			tickFunc = round19FixedFrameTick ??= Round19RestoreFrame;
		}

		private void Round19RestoreFrame()
		{
			frame = round19FixedFrame;
		}

		public Rectangle Round19ReadLocalBounds(WorldRenderer renderer, WVec offset, out bool stable)
		{
			Round14BoundsAt(renderer, default, offset);
			stable = round14StableSequence;
			return round14RelativeBounds;
		}
	}
}
