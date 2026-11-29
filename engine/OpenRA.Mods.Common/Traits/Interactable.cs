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
using OpenRA.Graphics;
using OpenRA.Primitives;
using OpenRA.Traits;
using System;

namespace OpenRA.Mods.Common.Traits
{
	[Desc("Used to enable mouse interaction on actors that are not Selectable.")]
	public class InteractableInfo : TraitInfo, IMouseBoundsInfo
	{
		[Desc("Defines a custom rectangle for mouse interaction with the actor.",
			"If null, the engine will guess an appropriate size based on the With*Body trait.",
			"The first two numbers define the width and height of the rectangle as a world distance.",
			"The (optional) second two numbers define an x and y offset from the actor center.")]
		public readonly WDist[] Bounds = null;

		[Desc("Defines a custom rectangle for Decorations (e.g. the selection box).",
			"If null, Bounds will be used instead")]
		public readonly WDist[] DecorationBounds = null;

		public override object Create(ActorInitializer init) { return new Interactable(this); }
	}

	public class Interactable : INotifyCreated, IMouseBounds, IRectangleMouseBounds
	{
		readonly InteractableInfo info;
		IAutoMouseBounds[] autoBounds;

		public Interactable(InteractableInfo info)
		{
			this.info = info;
		}

		void INotifyCreated.Created(Actor self)
		{
			autoBounds = self.TraitsImplementing<IAutoMouseBounds>().ToArray();
		}

		private Rectangle AutoBounds(Actor self, WorldRenderer wr)
		{
			IAutoMouseBounds[] array = autoBounds;
			for (int i = 0; i < array.Length; i++)
			{
				Rectangle result = array[i].AutoMouseoverBounds(self, wr);
				if (!result.IsEmpty)
				{
					return result;
				}
			}

			return Rectangle.Empty;
		}

		private Polygon Bounds(Actor self, WorldRenderer wr, WDist[] bounds)
		{
			return new Polygon(Round11Rectangle(self, wr, bounds));
		}

		Polygon IMouseBounds.MouseoverBounds(Actor self, WorldRenderer wr)
		{
			return Bounds(self, wr, info.Bounds);
		}

		public Rectangle DecorationBounds(Actor self, WorldRenderer wr)
		{
			return Round11Rectangle(self, wr, info.DecorationBounds ?? info.Bounds);
		}

		private Rectangle Round11Rectangle(Actor self, WorldRenderer renderer, WDist[] bounds)
		{
			if (bounds == null)
			{
				return AutoBounds(self, renderer);
			}

			int2 int3 = new int2(bounds[0].Length * renderer.TileSize.Width / renderer.TileScale, bounds[1].Length * renderer.TileSize.Height / renderer.TileScale);
			int2 int4 = -int3 / 2;
			if (bounds.Length > 2)
			{
				int4 += new int2(bounds[2].Length * renderer.TileSize.Width / renderer.TileScale, bounds[3].Length * renderer.TileSize.Height / renderer.TileScale);
			}

			int2 int5 = renderer.ScreenPxPosition(self.CenterPosition) + int4;
			return new Rectangle(int5.X, int5.Y, int3.X, int3.Y);
		}

		public bool TryMouseoverRectangle(Actor self, WorldRenderer renderer, out Rectangle rectangle)
		{
			Type type = GetType();
			if (type != typeof(Interactable) && type != typeof(Selectable))
			{
				rectangle = default;
				return false;
			}

			rectangle = Round11Rectangle(self, renderer, info.Bounds);
			return true;
		}
	}
}
