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
using OpenRA.Effects;
using OpenRA.Primitives;
using OpenRA.Traits;
using System.Reflection;

namespace OpenRA.Graphics
{
	public sealed class WorldRenderer : IDisposable
	{
		public static readonly Func<IRenderable, int> RenderableZPositionComparisonKey =
			r => r.Pos.Y + r.Pos.Z + r.ZOffset;

		public readonly Size TileSize;
		public readonly int TileScale;
		public readonly World World;
		public Viewport Viewport { get; private set; }
		public readonly ITerrainLighting TerrainLighting;

		public event Action PaletteInvalidated = null;

		readonly HashSet<Actor> onScreenActors = new HashSet<Actor>();
		readonly HardwarePalette palette = new HardwarePalette();
		readonly Dictionary<string, PaletteReference> palettes = new Dictionary<string, PaletteReference>();
		readonly IRenderTerrain terrainRenderer;
		readonly Lazy<DebugVisualizations> debugVis;
		readonly Func<string, PaletteReference> createPaletteReference;
		readonly bool enableDepthBuffer;

		readonly List<IFinalizedRenderable> preparedRenderables = new List<IFinalizedRenderable>();
		readonly List<IFinalizedRenderable> preparedOverlayRenderables = new List<IFinalizedRenderable>();
		readonly List<IFinalizedRenderable> preparedAnnotationRenderables = new List<IFinalizedRenderable>();

		readonly List<IRenderable> renderablesBuffer = new List<IRenderable>();

		internal WorldRenderer(ModData modData, World world)
		{
			World = world;
			TileSize = World.Map.Grid.TileSize;
			TileScale = World.Map.Grid.Type == MapGridType.RectangularIsometric ? 1448 : 1024;
			Viewport = new Viewport(this, world.Map);

			createPaletteReference = CreatePaletteReference;

			var mapGrid = modData.Manifest.Get<MapGrid>();
			enableDepthBuffer = mapGrid.EnableDepthBuffer;

			foreach (var pal in world.TraitDict.ActorsWithTrait<ILoadsPalettes>())
				pal.Trait.LoadPalettes(this);

			foreach (var p in world.Players)
				UpdatePalettesForPlayer(p.InternalName, p.Color, false);

			palette.Initialize();

			TerrainLighting = world.WorldActor.TraitOrDefault<ITerrainLighting>();
			terrainRenderer = world.WorldActor.TraitOrDefault<IRenderTerrain>();

			debugVis = Exts.Lazy(() => world.WorldActor.TraitOrDefault<DebugVisualizations>());
		}

		public void UpdatePalettesForPlayer(string internalName, Color color, bool replaceExisting)
		{
			foreach (var pal in World.WorldActor.TraitsImplementing<ILoadsPlayerPalettes>())
				pal.LoadPlayerPalettes(this, internalName, color, replaceExisting);
		}

		PaletteReference CreatePaletteReference(string name)
		{
			var pal = palette.GetPalette(name);
			return new PaletteReference(name, palette.GetPaletteIndex(name), pal, palette);
		}

		public PaletteReference Palette(string name)
		{
			// HACK: This is working around the fact that palettes are defined on traits rather than sequences
			// and can be removed once this has been fixed.
			return name == null ? null : palettes.GetOrAdd(name, createPaletteReference);
		}

		public void AddPalette(string name, ImmutablePalette pal, bool allowModifiers = false, bool allowOverwrite = false)
		{
			if (allowOverwrite && palette.Contains(name))
				ReplacePalette(name, pal);
			else
			{
				var oldHeight = palette.Height;
				palette.AddPalette(name, pal, allowModifiers);

				if (oldHeight != palette.Height)
					PaletteInvalidated?.Invoke();
			}
		}

		public void ReplacePalette(string name, IPalette pal)
		{
			palette.ReplacePalette(name, pal);

			// Update cached PlayerReference if one exists
			if (palettes.ContainsKey(name))
				palettes[name].Palette = pal;
		}

		public void SetPaletteColorShift(string name, float hueOffset, float satOffset, float minHue, float maxHue)
		{
			palette.SetColorShift(name, hueOffset, satOffset, minHue, maxHue);
		}

		// PERF: Avoid LINQ.
		private void GenerateRenderables()
		{
			foreach (Actor onScreenActor in onScreenActors)
			{
				Actor.AppendPreparedRenderables(renderablesBuffer, onScreenActor, this);
			}

			renderablesBuffer.AddRange(World.WorldActor.Render(this));
			if (World.RenderPlayer != null)
			{
				renderablesBuffer.AddRange(World.RenderPlayer.PlayerActor.Render(this));
			}

			if (World.OrderGenerator != null)
			{
				renderablesBuffer.AddRange(World.OrderGenerator.Render(this, World));
			}

			foreach (IEffect unpartitionedEffect in World.UnpartitionedEffects)
			{
				Round15AppendEffect(renderablesBuffer, unpartitionedEffect, this);
			}

			foreach (IEffect item in World.ScreenMap.RenderableEffectsInBox(Viewport.TopLeft, Viewport.BottomRight))
			{
				Round15AppendEffect(renderablesBuffer, item, this);
			}

			Round13FinalizeRenderables();
		}

		// PERF: Avoid LINQ.
		void GenerateOverlayRenderables()
		{
			foreach (var a in World.ActorsWithTrait<IRenderAboveShroud>())
			{
				if (!a.Actor.IsInWorld || a.Actor.Disposed || (a.Trait.SpatiallyPartitionable && !onScreenActors.Contains(a.Actor)))
					continue;

				foreach (var renderable in a.Trait.RenderAboveShroud(a.Actor, this))
					preparedOverlayRenderables.Add(renderable.PrepareRender(this));
			}

			foreach (var a in World.Selection.Actors)
			{
				if (!a.IsInWorld || a.Disposed)
					continue;

				foreach (var t in a.TraitsImplementing<IRenderAboveShroudWhenSelected>())
				{
					if (t.SpatiallyPartitionable && !onScreenActors.Contains(a))
						continue;

					foreach (var renderable in t.RenderAboveShroud(a, this))
						preparedOverlayRenderables.Add(renderable.PrepareRender(this));
				}
			}

			foreach (var e in World.Effects)
			{
				var ea = e as IEffectAboveShroud;
				if (ea == null)
					continue;

				foreach (var renderable in ea.RenderAboveShroud(this))
					preparedOverlayRenderables.Add(renderable.PrepareRender(this));
			}

			if (World.OrderGenerator != null)
				foreach (var renderable in World.OrderGenerator.RenderAboveShroud(this, World))
					preparedOverlayRenderables.Add(renderable.PrepareRender(this));
		}

		// PERF: Avoid LINQ.
		private void GenerateAnnotationRenderables()
		{
			WorldRenderer worldRenderer = this;
			Round18AnnotationPlan round18AnnotationPlan = round18Annotations ?? (round18Annotations = new Round18AnnotationPlan());
			round18AnnotationPlan.Refresh(World);
			if (onScreenActors.Count < round18AnnotationPlan.Ranges.Count)
			{
				round18AnnotationPlan.Query(onScreenActors);
				int num = 0;
				foreach (Round18AnnotationPlan.Entry item in round18AnnotationPlan.Visible)
				{
					while (num < round18AnnotationPlan.Global.Count && round18AnnotationPlan.Global[num].Order < item.Order)
					{
						Round18AnnotationPlan.Entry entry = round18AnnotationPlan.Global[num++];
						Round18AppendAnnotation(entry.Actor, entry.Trait, worldRenderer, testViewport: true);
					}

					Round18AppendAnnotation(item.Actor, item.Trait, worldRenderer, testViewport: false);
				}

				while (num < round18AnnotationPlan.Global.Count)
				{
					Round18AnnotationPlan.Entry entry2 = round18AnnotationPlan.Global[num++];
					Round18AppendAnnotation(entry2.Actor, entry2.Trait, worldRenderer, testViewport: true);
				}

				round18AnnotationPlan.Visible.Clear();
			}
			else
			{
				foreach (TraitPair<IRenderAnnotations> item2 in World.ActorsWithTrait<IRenderAnnotations>())
				{
					Round18AppendAnnotation(item2.Actor, item2.Trait, worldRenderer, testViewport: true);
				}
			}

			foreach (Actor actor in World.Selection.Actors)
			{
				if (!actor.IsInWorld || actor.Disposed)
				{
					continue;
				}

				foreach (IRenderAnnotationsWhenSelected item3 in actor.TraitsImplementing<IRenderAnnotationsWhenSelected>())
				{
					if (item3.SpatiallyPartitionable && !onScreenActors.Contains(actor))
					{
						continue;
					}

					foreach (IRenderable item4 in item3.RenderAnnotations(actor, worldRenderer))
					{
						preparedAnnotationRenderables.Add(item4.PrepareRender(worldRenderer));
					}
				}
			}

			foreach (IEffect effect in World.Effects)
			{
				if (!(effect is IEffectAnnotation effectAnnotation))
				{
					continue;
				}

				foreach (IRenderable item5 in effectAnnotation.RenderAnnotation(worldRenderer))
				{
					preparedAnnotationRenderables.Add(item5.PrepareRender(worldRenderer));
				}
			}

			if (World.OrderGenerator == null)
			{
				return;
			}

			foreach (IRenderable item6 in World.OrderGenerator.RenderAnnotations(worldRenderer, World))
			{
				preparedAnnotationRenderables.Add(item6.PrepareRender(worldRenderer));
			}
		}

		public void PrepareRenderables()
		{
			if (!World.WorldActor.Disposed)
			{
				RefreshPalette();
				World.ScreenMap.Round12AppendRenderableActors(Viewport.TopLeft, Viewport.BottomRight, onScreenActors);
				GenerateRenderables();
				GenerateOverlayRenderables();
				GenerateAnnotationRenderables();
				onScreenActors.Clear();
			}
		}

		public void Draw()
		{
			if (World.WorldActor.Disposed)
				return;

			debugVis.Value?.UpdateDepthBuffer();

			var bounds = Viewport.GetScissorBounds(World.Type != WorldType.Editor);
			Game.Renderer.EnableScissor(bounds);

			if (enableDepthBuffer)
				Game.Renderer.Context.EnableDepthBuffer();

			terrainRenderer?.RenderTerrain(this, Viewport);

			Game.Renderer.Flush();

			for (var i = 0; i < preparedRenderables.Count; i++)
				preparedRenderables[i].Render(this);

			if (enableDepthBuffer)
				Game.Renderer.ClearDepthBuffer();

			foreach (var a in World.ActorsWithTrait<IRenderAboveWorld>())
				if (a.Actor.IsInWorld && !a.Actor.Disposed)
					a.Trait.RenderAboveWorld(a.Actor, this);

			if (enableDepthBuffer)
				Game.Renderer.ClearDepthBuffer();

			foreach (var a in World.ActorsWithTrait<IRenderShroud>())
				a.Trait.RenderShroud(this);

			if (enableDepthBuffer)
				Game.Renderer.Context.DisableDepthBuffer();

			Game.Renderer.DisableScissor();

			// HACK: Keep old grouping behaviour
			var groupedOverlayRenderables = preparedOverlayRenderables.GroupBy(prs => prs.GetType());
			foreach (var g in groupedOverlayRenderables)
				foreach (var r in g)
					r.Render(this);

			Game.Renderer.Flush();
		}

		public void DrawAnnotations()
		{
			Game.Renderer.EnableAntialiasingFilter();
			for (var i = 0; i < preparedAnnotationRenderables.Count; i++)
				preparedAnnotationRenderables[i].Render(this);
			Game.Renderer.DisableAntialiasingFilter();

			// Engine debugging overlays
			if (debugVis.Value != null && debugVis.Value.RenderGeometry)
			{
				for (var i = 0; i < preparedRenderables.Count; i++)
					preparedRenderables[i].RenderDebugGeometry(this);

				for (var i = 0; i < preparedOverlayRenderables.Count; i++)
					preparedOverlayRenderables[i].RenderDebugGeometry(this);

				for (var i = 0; i < preparedAnnotationRenderables.Count; i++)
					preparedAnnotationRenderables[i].RenderDebugGeometry(this);
			}

			if (debugVis.Value != null && debugVis.Value.ScreenMap)
			{
				foreach (var r in World.ScreenMap.RenderBounds(World.RenderPlayer))
				{
					var tl = Viewport.WorldToViewPx(new float2(r.Left, r.Top));
					var br = Viewport.WorldToViewPx(new float2(r.Right, r.Bottom));
					Game.Renderer.RgbaColorRenderer.DrawRect(tl, br, 1, Color.MediumSpringGreen);
				}

				foreach (var b in World.ScreenMap.MouseBounds(World.RenderPlayer))
				{
					var points = new float2[b.Vertices.Length];
					for (var index = 0; index < b.Vertices.Length; index++)
					{
						var vertex = b.Vertices[index];
						points[index] = Viewport.WorldToViewPx(vertex).ToFloat2();
					}

					Game.Renderer.RgbaColorRenderer.DrawPolygon(points, 1, Color.OrangeRed);
				}
			}

			Game.Renderer.Flush();

			preparedRenderables.Clear();
			preparedOverlayRenderables.Clear();
			preparedAnnotationRenderables.Clear();
		}

		public void RefreshPalette()
		{
			palette.ApplyModifiers(World.WorldActor.TraitsImplementing<IPaletteModifier>());
			Game.Renderer.SetPalette(palette);
		}

		// Conversion between world and screen coordinates
		public float2 ScreenPosition(WPos pos)
		{
			return new float2((float)TileSize.Width * pos.X / TileScale, (float)TileSize.Height * (pos.Y - pos.Z) / TileScale);
		}

		public float3 Screen3DPosition(WPos pos)
		{
			// The projection from world coordinates to screen coordinates has
			// a non-obvious relationship between the y and z coordinates:
			// * A flat surface with constant y (e.g. a vertical wall) in world coordinates
			//   transforms into a flat surface with constant z (depth) in screen coordinates.
			// * Increasing the world y coordinate increases screen y and z coordinates equally.
			// * Increases the world z coordinate decreases screen y but doesn't change screen z.
			var z = pos.Y * (float)TileSize.Height / TileScale;
			return new float3((float)TileSize.Width * pos.X / TileScale, (float)TileSize.Height * (pos.Y - pos.Z) / TileScale, z);
		}

		public int2 ScreenPxPosition(WPos pos)
		{
			// Round to nearest pixel
			var px = ScreenPosition(pos);
			return new int2((int)Math.Round(px.X), (int)Math.Round(px.Y));
		}

		public float3 Screen3DPxPosition(WPos pos)
		{
			// Round to nearest pixel
			var px = Screen3DPosition(pos);
			return new float3((float)Math.Round(px.X), (float)Math.Round(px.Y), px.Z);
		}

		// For scaling vectors to pixel sizes in the model renderer
		public float3 ScreenVectorComponents(in WVec vec)
		{
			return new float3(
				(float)TileSize.Width * vec.X / TileScale,
				(float)TileSize.Height * (vec.Y - vec.Z) / TileScale,
				(float)TileSize.Height * vec.Z / TileScale);
		}

		// For scaling vectors to pixel sizes in the model renderer
		public float[] ScreenVector(in WVec vec)
		{
			var xyz = ScreenVectorComponents(vec);
			return new[] { xyz.X, xyz.Y, xyz.Z, 1f };
		}

		public int2 ScreenPxOffset(in WVec vec)
		{
			// Round to nearest pixel
			var xyz = ScreenVectorComponents(vec);
			return new int2((int)Math.Round(xyz.X), (int)Math.Round(xyz.Y));
		}

		/// <summary>
		/// Returns a position in the world that is projected to the given screen position.
		/// There are many possible world positions, and the returned value chooses the value with no elevation.
		/// </summary>
		public WPos ProjectedPosition(int2 screenPx)
		{
			return new WPos(TileScale * screenPx.X / TileSize.Width, TileScale * screenPx.Y / TileSize.Height, 0);
		}

		public void Dispose()
		{
			// HACK: Disposing the world from here violates ownership
			// but the WorldRenderer lifetime matches the disposal
			// behavior we want for the world, and the root object setup
			// is so horrible that doing it properly would be a giant mess.
			World.Dispose();

			palette.Dispose();
		}

		readonly struct RankedRenderable : IComparable<RankedRenderable>
		{
			public readonly IRenderable Renderable;
			readonly int depth;
			readonly int order;

			public RankedRenderable(IRenderable renderable, int depth, int order)
			{
				Renderable = renderable;
				this.depth = depth;
				this.order = order;
			}

			public int CompareTo(RankedRenderable other)
			{
				var comparison = depth.CompareTo(other.depth);
				return comparison != 0 ? comparison : order.CompareTo(other.order);
			}
		}

		sealed class Round18AnnotationPlan
		{
			internal readonly struct Entry
			{
				public readonly Actor Actor;
				public readonly IRenderAnnotations Trait;
				public readonly int Order;

				public Entry(TraitPair<IRenderAnnotations> pair, int order)
				{
					Actor = pair.Actor;
					Trait = pair.Trait;
					Order = order;
				}
			}

			static readonly Comparison<Entry> ByOrder = (a, b) => a.Order.CompareTo(b.Order);
			readonly Dictionary<Type, bool> spatialTypes = new Dictionary<Type, bool>();
			internal readonly Dictionary<Actor, (int Start, int Count)> Ranges = new Dictionary<Actor, (int, int)>();
			internal readonly List<Entry> Spatial = new List<Entry>();
			internal readonly List<Entry> Global = new List<Entry>();
			internal readonly List<Entry> Visible = new List<Entry>();
			long version = long.MinValue;

			static bool IsAlwaysSpatial(Type type)
			{
				try
				{
					var contract = type.GetInterfaceMap(typeof(IRenderAnnotations));
					for (var i = 0; i < contract.InterfaceMethods.Length; i++)
					{
						if (contract.InterfaceMethods[i].Name != "get_SpatiallyPartitionable")
							continue;

						// Only an unconditional, side-effect-free getter can be skipped off screen.
						var code = contract.TargetMethods[i].GetMethodBody()?.GetILAsByteArray();
						return code?.Length == 2 && code[0] == 0x17 && code[1] == 0x2a;
					}
				}
				catch (NotSupportedException) { }
				catch (InvalidOperationException) { }

				return false;
			}

			internal void Refresh(World world)
			{
				if (version == world.ActorQueryVersion)
					return;

				Ranges.Clear();
				Spatial.Clear();
				Global.Clear();
				var order = 0;
				foreach (var pair in world.ActorsWithTrait<IRenderAnnotations>())
				{
					var entry = new Entry(pair, order++);
					var type = pair.Trait.GetType();
					if (!spatialTypes.TryGetValue(type, out var spatial))
						spatialTypes.Add(type, spatial = IsAlwaysSpatial(type));

					if (!spatial)
					{
						Global.Add(entry);
						continue;
					}

					if (Ranges.TryGetValue(pair.Actor, out var range))
						Ranges[pair.Actor] = (range.Start, range.Count + 1);
					else
						Ranges.Add(pair.Actor, (Spatial.Count, 1));
					Spatial.Add(entry);
				}

				version = world.ActorQueryVersion;
			}

			internal void Query(HashSet<Actor> onScreen)
			{
				Visible.Clear();
				foreach (var actor in onScreen)
					if (Ranges.TryGetValue(actor, out var range))
						for (var i = range.Start; i < range.Start + range.Count; i++)
							Visible.Add(Spatial[i]);

				Visible.Sort(ByOrder);
			}
		}

		private List<RankedRenderable> round13Sort;

		private Round18AnnotationPlan round18Annotations;

		private void Round13FinalizeRenderables()
		{
			if (renderablesBuffer.Count == 0)
			{
				return;
			}

			List<RankedRenderable> list = round13Sort ?? (round13Sort = new List<RankedRenderable>(renderablesBuffer.Count));
			try
			{
				list.EnsureCapacity(renderablesBuffer.Count);
				for (int i = 0; i < renderablesBuffer.Count; i++)
				{
					IRenderable renderable = renderablesBuffer[i];
					list.Add(new RankedRenderable(renderable, RenderableZPositionComparisonKey(renderable), i));
				}

				list.Sort();
				foreach (RankedRenderable item in list)
				{
					preparedRenderables.Add(item.Renderable.PrepareRender(this));
				}
			}
			finally
			{
				list.Clear();
				renderablesBuffer.Clear();
			}
		}

		private static void Round15AppendEffect(List<IRenderable> destination, IEffect effect, WorldRenderer renderer)
		{
			if (!(effect is IRound15AppendEffectRenderables round15AppendEffectRenderables) || !round15AppendEffectRenderables.TryAppendRenderables(renderer, destination))
			{
				destination.AddRange(effect.Render(renderer));
			}
		}

		private void Round18AppendAnnotation(Actor actor, IRenderAnnotations trait, WorldRenderer renderer, bool testViewport)
		{
			if (!actor.IsInWorld || actor.Disposed || (testViewport && trait.SpatiallyPartitionable && !onScreenActors.Contains(actor)))
			{
				return;
			}

			foreach (IRenderable item in trait.RenderAnnotations(actor, renderer))
			{
				preparedAnnotationRenderables.Add(item.PrepareRender(renderer));
			}
		}
	}
}
