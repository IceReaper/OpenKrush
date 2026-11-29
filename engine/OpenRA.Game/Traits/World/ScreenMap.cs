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
using OpenRA.Graphics;
using OpenRA.Primitives;
using System.Collections;

namespace OpenRA.Traits
{
	public readonly struct ActorBoundsPair
	{
		public readonly Actor Actor;
		public readonly Polygon Bounds;

		public ActorBoundsPair(Actor actor, Polygon bounds) { Actor = actor; Bounds = bounds; }

		public override int GetHashCode() { return Actor.GetHashCode() ^ Bounds.GetHashCode(); }

		public override string ToString() { return $"{Actor.Info.Name}->{Bounds.GetType().Name}"; }
	}

	[TraitLocation(SystemActors.World | SystemActors.EditorWorld)]
	public class ScreenMapInfo : TraitInfo
	{
		[Desc("Size of partition bins (world pixels)")]
		public readonly int BinSize = 250;

		public override object Create(ActorInitializer init) { return new ScreenMap(init.World, this); }
	}

	public class ScreenMap : IWorldLoaded
	{
		static readonly IEnumerable<FrozenActor> NoFrozenActors = Array.Empty<FrozenActor>();
		readonly Func<FrozenActor, bool> frozenActorIsValid = fa => fa.IsValid;
		readonly Func<Actor, bool> actorIsInWorld = a => a.IsInWorld;
		readonly Func<Actor, ActorBoundsPair> selectActorAndBounds;
		readonly Cache<Player, SpatiallyPartitioned<FrozenActor>> partitionedMouseFrozenActors;
		private readonly Round15ScreenIndex partitionedMouseActors;
		readonly Dictionary<Actor, ActorBoundsPair> partitionedMouseActorBounds = new Dictionary<Actor, ActorBoundsPair>();

		readonly Cache<Player, SpatiallyPartitioned<FrozenActor>> partitionedRenderableFrozenActors;
		private readonly Round15ScreenIndex partitionedRenderableActors;
		readonly SpatiallyPartitioned<IEffect> partitionedRenderableEffects;

		// Updates are done in one pass to ensure all bound changes have been applied
		readonly HashSet<Actor> addOrUpdateActors = new HashSet<Actor>();
		readonly HashSet<Actor> removeActors = new HashSet<Actor>();
		readonly Cache<Player, HashSet<FrozenActor>> addOrUpdateFrozenActors;
		readonly Cache<Player, HashSet<FrozenActor>> removeFrozenActors;

		WorldRenderer worldRenderer;

		public ScreenMap(World world, ScreenMapInfo info)
		{
			ScreenMap screenMap = this;
			Size tileSize = world.Map.Grid.TileSize;
			int width = world.Map.MapSize.X * tileSize.Width;
			int height = world.Map.MapSize.Y * tileSize.Height;
			partitionedMouseFrozenActors = new Cache<Player, SpatiallyPartitioned<FrozenActor>>((Player _) => new SpatiallyPartitioned<FrozenActor>(width, height, info.BinSize));
			partitionedMouseActors = new Round15ScreenIndex(width, height, info.BinSize);
			selectActorAndBounds = (Actor a) => screenMap.partitionedMouseActorBounds[a];
			partitionedRenderableFrozenActors = new Cache<Player, SpatiallyPartitioned<FrozenActor>>((Player _) => new SpatiallyPartitioned<FrozenActor>(width, height, info.BinSize));
			partitionedRenderableActors = new Round15ScreenIndex(width, height, info.BinSize);
			partitionedRenderableEffects = new SpatiallyPartitioned<IEffect>(width, height, info.BinSize);
			addOrUpdateFrozenActors = new Cache<Player, HashSet<FrozenActor>>((Player _) => new HashSet<FrozenActor>());
			removeFrozenActors = new Cache<Player, HashSet<FrozenActor>>((Player _) => new HashSet<FrozenActor>());
		}

		public void WorldLoaded(World w, WorldRenderer wr) { worldRenderer = wr; }

		public void AddOrUpdate(Player viewer, FrozenActor fa)
		{
			if (removeFrozenActors[viewer].Contains(fa))
				removeFrozenActors[viewer].Remove(fa);

			addOrUpdateFrozenActors[viewer].Add(fa);
		}

		public void Remove(Player viewer, FrozenActor fa)
		{
			removeFrozenActors[viewer].Add(fa);
		}

		public void AddOrUpdate(Actor a)
		{
			if (removeActors.Contains(a))
				removeActors.Remove(a);

			addOrUpdateActors.Add(a);
		}

		public void Remove(Actor a)
		{
			removeActors.Add(a);
		}

		public void Add(IEffect effect, WPos position, Size size)
		{
			var screenPos = worldRenderer.ScreenPxPosition(position);
			var screenWidth = Math.Abs(size.Width);
			var screenHeight = Math.Abs(size.Height);
			var screenBounds = new Rectangle(screenPos.X - screenWidth / 2, screenPos.Y - screenHeight / 2, screenWidth, screenHeight);
			if (ValidBounds(screenBounds))
				partitionedRenderableEffects.Add(effect, screenBounds);
		}

		public void Add(IEffect effect, WPos position, Sprite sprite)
		{
			var size = new Size((int)sprite.Size.X, (int)sprite.Size.Y);
			Add(effect, position, size);
		}

		public void Update(IEffect effect, WPos position, Size size)
		{
			Remove(effect);
			Add(effect, position, size);
		}

		public void Update(IEffect effect, WPos position, Sprite sprite)
		{
			var size = new Size((int)sprite.Size.X, (int)sprite.Size.Y);
			Update(effect, position, size);
		}

		public void Remove(IEffect effect)
		{
			partitionedRenderableEffects.Remove(effect);
		}

		static bool ValidBounds(Rectangle bounds)
		{
			return bounds.Width > 0 && bounds.Height > 0;
		}

		public IEnumerable<FrozenActor> FrozenActorsAtMouse(Player viewer, int2 worldPx)
		{
			if (viewer == null)
				return NoFrozenActors;

			return partitionedMouseFrozenActors[viewer]
				.At(worldPx)
				.Where(frozenActorIsValid)
				.Where(x => x.MouseBounds.Contains(worldPx));
		}

		public IEnumerable<FrozenActor> FrozenActorsAtMouse(Player viewer, MouseInput mi)
		{
			return FrozenActorsAtMouse(viewer, worldRenderer.Viewport.ViewToWorldPx(mi.Location));
		}

		public IEnumerable<ActorBoundsPair> ActorsAtMouse(int2 worldPx)
		{
			return new Round11_003CActorsAtMouse_003Ed__4(-2)
			{
				_003C_003E4__this = this,
				_003C_003E3__worldPx = worldPx
			};
		}

		public IEnumerable<ActorBoundsPair> ActorsAtMouse(MouseInput mi)
		{
			return ActorsAtMouse(worldRenderer.Viewport.ViewToWorldPx(mi.Location));
		}

		static Rectangle RectWithCorners(int2 a, int2 b)
		{
			return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
		}

		public IEnumerable<ActorBoundsPair> ActorsInMouseBox(int2 a, int2 b)
		{
			return ActorsInMouseBox(RectWithCorners(a, b));
		}

		public IEnumerable<ActorBoundsPair> ActorsInMouseBox(Rectangle r)
		{
			return new Round11_003CActorsInMouseBox_003Ed__5(-2)
			{
				_003C_003E4__this = this,
				_003C_003E3__box = r
			};
		}

		public IEnumerable<Actor> RenderableActorsInBox(int2 a, int2 b)
		{
			return partitionedRenderableActors.InBox(RectWithCorners(a, b)).Where(actorIsInWorld);
		}

		public IEnumerable<IEffect> RenderableEffectsInBox(int2 a, int2 b)
		{
			return partitionedRenderableEffects.InBox(RectWithCorners(a, b));
		}

		public IEnumerable<FrozenActor> RenderableFrozenActorsInBox(Player p, int2 a, int2 b)
		{
			if (p == null)
				return NoFrozenActors;

			return partitionedRenderableFrozenActors[p].InBox(RectWithCorners(a, b)).Where(frozenActorIsValid);
		}

		public void TickRender()
		{
			foreach (Actor addOrUpdateActor in addOrUpdateActors)
			{
				Polygon bounds = addOrUpdateActor.Round11IndexMouseBounds(worldRenderer);
				if (!bounds.IsEmpty)
				{
					if (partitionedMouseActors.Contains(addOrUpdateActor))
					{
						partitionedMouseActors.Update(addOrUpdateActor, bounds.BoundingRect);
					}
					else
					{
						partitionedMouseActors.Add(addOrUpdateActor, bounds.BoundingRect);
					}

					partitionedMouseActorBounds[addOrUpdateActor] = new ActorBoundsPair(addOrUpdateActor, bounds);
				}
				else
				{
					partitionedMouseActors.Remove(addOrUpdateActor);
				}

				Rectangle bounds2 = addOrUpdateActor.ScreenBoundsUnion(worldRenderer);
				if (!bounds2.Size.IsEmpty)
				{
					if (partitionedRenderableActors.Contains(addOrUpdateActor))
					{
						partitionedRenderableActors.Update(addOrUpdateActor, bounds2);
					}
					else
					{
						partitionedRenderableActors.Add(addOrUpdateActor, bounds2);
					}
				}
				else
				{
					partitionedRenderableActors.Remove(addOrUpdateActor);
				}
			}

			foreach (Actor removeActor in removeActors)
			{
				partitionedMouseActors.Remove(removeActor);
				partitionedMouseActorBounds.Remove(removeActor);
				partitionedRenderableActors.Remove(removeActor);
			}

			addOrUpdateActors.Clear();
			removeActors.Clear();
			foreach (KeyValuePair<Player, HashSet<FrozenActor>> addOrUpdateFrozenActor in addOrUpdateFrozenActors)
			{
				foreach (FrozenActor item in addOrUpdateFrozenActor.Value)
				{
					Polygon mouseBounds = item.MouseBounds;
					if (!mouseBounds.IsEmpty)
					{
						if (partitionedMouseFrozenActors[addOrUpdateFrozenActor.Key].Contains(item))
						{
							partitionedMouseFrozenActors[addOrUpdateFrozenActor.Key].Update(item, mouseBounds.BoundingRect);
						}
						else
						{
							partitionedMouseFrozenActors[addOrUpdateFrozenActor.Key].Add(item, mouseBounds.BoundingRect);
						}
					}
					else
					{
						partitionedMouseFrozenActors[addOrUpdateFrozenActor.Key].Remove(item);
					}

					Rectangle bounds3 = item.ScreenBounds.Union();
					if (!bounds3.Size.IsEmpty)
					{
						if (partitionedRenderableFrozenActors[addOrUpdateFrozenActor.Key].Contains(item))
						{
							partitionedRenderableFrozenActors[addOrUpdateFrozenActor.Key].Update(item, bounds3);
						}
						else
						{
							partitionedRenderableFrozenActors[addOrUpdateFrozenActor.Key].Add(item, bounds3);
						}
					}
					else
					{
						partitionedRenderableFrozenActors[addOrUpdateFrozenActor.Key].Remove(item);
					}
				}

				addOrUpdateFrozenActor.Value.Clear();
			}

			foreach (KeyValuePair<Player, HashSet<FrozenActor>> removeFrozenActor in removeFrozenActors)
			{
				foreach (FrozenActor item2 in removeFrozenActor.Value)
				{
					partitionedMouseFrozenActors[removeFrozenActor.Key].Remove(item2);
					partitionedRenderableFrozenActors[removeFrozenActor.Key].Remove(item2);
				}

				removeFrozenActor.Value.Clear();
			}
		}

		public IEnumerable<Rectangle> RenderBounds(Player viewer)
		{
			var bounds = partitionedRenderableActors.ItemBounds
				.Concat(partitionedRenderableEffects.ItemBounds);

			return viewer != null ? bounds.Concat(partitionedRenderableFrozenActors[viewer].ItemBounds) : bounds;
		}

		public IEnumerable<Polygon> MouseBounds(Player viewer)
		{
			return new Round11_003CMouseBounds_003Ed__6(-2)
			{
				_003C_003E4__this = this,
				_003C_003E3__viewer = viewer
			};
		}

		private sealed class Round11_003CActorsAtMouse_003Ed__4 : IEnumerable<ActorBoundsPair>, IEnumerable, IEnumerator<ActorBoundsPair>, IDisposable, IEnumerator
		{
			private int _003C_003E1__state;
			private ActorBoundsPair _003C_003E2__current;
			private int _003C_003El__initialThreadId;
			public ScreenMap _003C_003E4__this;
			private int2 worldPx;
			public int2 _003C_003E3__worldPx;
			private IEnumerator<Actor> _003C_003E7__wrap1;
			ActorBoundsPair IEnumerator<ActorBoundsPair>.Current => _003C_003E2__current;

			object IEnumerator.Current => _003C_003E2__current;

			public Round11_003CActorsAtMouse_003Ed__4(int _003C_003E1__state)
			{
				this._003C_003E1__state = _003C_003E1__state;
				_003C_003El__initialThreadId = Environment.CurrentManagedThreadId;
			}

			void IDisposable.Dispose()
			{
				int num = _003C_003E1__state;
				if (num == -3 || num == 1)
				{
					try
					{
					}
					finally
					{
						_003C_003Em__Finally1();
					}
				}

				_003C_003E7__wrap1 = null;
				_003C_003E1__state = -2;
			}

			private bool MoveNext()
			{
				try
				{
					int num = _003C_003E1__state;
					ScreenMap screenMap = _003C_003E4__this;
					switch (num)
					{
						default:
							return false;
						case 0:
							_003C_003E1__state = -1;
							_003C_003E7__wrap1 = screenMap.partitionedMouseActors.At(worldPx).GetEnumerator();
							_003C_003E1__state = -3;
							break;
						case 1:
							_003C_003E1__state = -3;
							break;
					}

					while (_003C_003E7__wrap1.MoveNext())
					{
						Actor current = _003C_003E7__wrap1.Current;
						if (current.IsInWorld)
						{
							Polygon bounds = screenMap.partitionedMouseActorBounds[current].Bounds;
							if (bounds.Contains(worldPx))
							{
								_003C_003E2__current = new ActorBoundsPair(current, Round11ForQuery(bounds));
								_003C_003E1__state = 1;
								return true;
							}
						}
					}

					_003C_003Em__Finally1();
					_003C_003E7__wrap1 = null;
					return false;
				}
				catch
				{
					//try-fault
					((IDisposable)this).Dispose();
					throw;
				}
			}

			bool IEnumerator.MoveNext()
			{
				//ILSpy generated this explicit interface implementation from .override directive in MoveNext
				return this.MoveNext();
			}

			private void _003C_003Em__Finally1()
			{
				_003C_003E1__state = -1;
				if (_003C_003E7__wrap1 != null)
				{
					_003C_003E7__wrap1.Dispose();
				}
			}

			void IEnumerator.Reset()
			{
				throw new NotSupportedException();
			}

			IEnumerator<ActorBoundsPair> IEnumerable<ActorBoundsPair>.GetEnumerator()
			{
				Round11_003CActorsAtMouse_003Ed__4 obj;
				if (_003C_003E1__state == -2 && _003C_003El__initialThreadId == Environment.CurrentManagedThreadId)
				{
					_003C_003E1__state = 0;
					obj = this;
				}
				else
				{
					obj = new Round11_003CActorsAtMouse_003Ed__4(0);
					obj._003C_003E4__this = _003C_003E4__this;
				}

				obj.worldPx = _003C_003E3__worldPx;
				return obj;
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return ((IEnumerable<ActorBoundsPair>)this).GetEnumerator();
			}
		}

		private sealed class Round11_003CActorsInMouseBox_003Ed__5 : IEnumerable<ActorBoundsPair>, IEnumerable, IEnumerator<ActorBoundsPair>, IDisposable, IEnumerator
		{
			private int _003C_003E1__state;
			private ActorBoundsPair _003C_003E2__current;
			private int _003C_003El__initialThreadId;
			public ScreenMap _003C_003E4__this;
			private Rectangle box;
			public Rectangle _003C_003E3__box;
			private IEnumerator<Actor> _003C_003E7__wrap1;
			ActorBoundsPair IEnumerator<ActorBoundsPair>.Current => _003C_003E2__current;

			object IEnumerator.Current => _003C_003E2__current;

			public Round11_003CActorsInMouseBox_003Ed__5(int _003C_003E1__state)
			{
				this._003C_003E1__state = _003C_003E1__state;
				_003C_003El__initialThreadId = Environment.CurrentManagedThreadId;
			}

			void IDisposable.Dispose()
			{
				int num = _003C_003E1__state;
				if (num == -3 || num == 1)
				{
					try
					{
					}
					finally
					{
						_003C_003Em__Finally1();
					}
				}

				_003C_003E7__wrap1 = null;
				_003C_003E1__state = -2;
			}

			private bool MoveNext()
			{
				try
				{
					int num = _003C_003E1__state;
					ScreenMap screenMap = _003C_003E4__this;
					switch (num)
					{
						default:
							return false;
						case 0:
							_003C_003E1__state = -1;
							_003C_003E7__wrap1 = screenMap.partitionedMouseActors.InBox(box).GetEnumerator();
							_003C_003E1__state = -3;
							break;
						case 1:
							_003C_003E1__state = -3;
							break;
					}

					while (_003C_003E7__wrap1.MoveNext())
					{
						Actor current = _003C_003E7__wrap1.Current;
						if (current.IsInWorld)
						{
							Polygon bounds = screenMap.partitionedMouseActorBounds[current].Bounds;
							if (bounds.IntersectsWith(box))
							{
								_003C_003E2__current = new ActorBoundsPair(current, Round11ForQuery(bounds));
								_003C_003E1__state = 1;
								return true;
							}
						}
					}

					_003C_003Em__Finally1();
					_003C_003E7__wrap1 = null;
					return false;
				}
				catch
				{
					//try-fault
					((IDisposable)this).Dispose();
					throw;
				}
			}

			bool IEnumerator.MoveNext()
			{
				//ILSpy generated this explicit interface implementation from .override directive in MoveNext
				return this.MoveNext();
			}

			private void _003C_003Em__Finally1()
			{
				_003C_003E1__state = -1;
				if (_003C_003E7__wrap1 != null)
				{
					_003C_003E7__wrap1.Dispose();
				}
			}

			void IEnumerator.Reset()
			{
				throw new NotSupportedException();
			}

			IEnumerator<ActorBoundsPair> IEnumerable<ActorBoundsPair>.GetEnumerator()
			{
				Round11_003CActorsInMouseBox_003Ed__5 obj;
				if (_003C_003E1__state == -2 && _003C_003El__initialThreadId == Environment.CurrentManagedThreadId)
				{
					_003C_003E1__state = 0;
					obj = this;
				}
				else
				{
					obj = new Round11_003CActorsInMouseBox_003Ed__5(0);
					obj._003C_003E4__this = _003C_003E4__this;
				}

				obj.box = _003C_003E3__box;
				return obj;
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return ((IEnumerable<ActorBoundsPair>)this).GetEnumerator();
			}
		}

		private sealed class Round11_003CMouseBounds_003Ed__6 : IEnumerable<Polygon>, IEnumerable, IEnumerator<Polygon>, IDisposable, IEnumerator
		{
			private int _003C_003E1__state;
			private Polygon _003C_003E2__current;
			private int _003C_003El__initialThreadId;
			public ScreenMap _003C_003E4__this;
			private Player viewer;
			public Player _003C_003E3__viewer;
			private Dictionary<Actor, ActorBoundsPair>.ValueCollection.Enumerator _003C_003E7__wrap1;
			private IEnumerator<FrozenActor> _003C_003E7__wrap2;
			Polygon IEnumerator<Polygon>.Current => _003C_003E2__current;

			object IEnumerator.Current => _003C_003E2__current;

			public Round11_003CMouseBounds_003Ed__6(int _003C_003E1__state)
			{
				this._003C_003E1__state = _003C_003E1__state;
				_003C_003El__initialThreadId = Environment.CurrentManagedThreadId;
			}

			void IDisposable.Dispose()
			{
				switch (_003C_003E1__state)
				{
					case -3:
					case 1:
						try
						{
						}
						finally
						{
							_003C_003Em__Finally1();
						}

						break;
					case -4:
					case 2:
						try
						{
						}
						finally
						{
							_003C_003Em__Finally2();
						}

						break;
				}

				_003C_003E7__wrap1 = default;
				_003C_003E7__wrap2 = null;
				_003C_003E1__state = -2;
			}

			private bool MoveNext()
			{
				try
				{
					int num = _003C_003E1__state;
					ScreenMap screenMap = _003C_003E4__this;
					switch (num)
					{
						default:
							return false;
						case 0:
							_003C_003E1__state = -1;
							_003C_003E7__wrap1 = screenMap.partitionedMouseActorBounds.Values.GetEnumerator();
							_003C_003E1__state = -3;
							goto IL_0081;
						case 1:
							_003C_003E1__state = -3;
							goto IL_0081;
						case 2:
						{
							_003C_003E1__state = -4;
							goto IL_0100;
						}

							IL_0081:
								if (_003C_003E7__wrap1.MoveNext())
								{
									_003C_003E2__current = Round11ForQuery(_003C_003E7__wrap1.Current.Bounds);
									_003C_003E1__state = 1;
									return true;
								}

							_003C_003Em__Finally1();
							_003C_003E7__wrap1 = default;
							if (viewer == null)
							{
								break;
							}

							_003C_003E7__wrap2 = screenMap.partitionedMouseFrozenActors[viewer].Items.GetEnumerator();
							_003C_003E1__state = -4;
							goto IL_0100;
							IL_0100:
								if (_003C_003E7__wrap2.MoveNext())
								{
									FrozenActor current = _003C_003E7__wrap2.Current;
									_003C_003E2__current = current.MouseBounds;
									_003C_003E1__state = 2;
									return true;
								}

							_003C_003Em__Finally2();
							_003C_003E7__wrap2 = null;
							break;
					}

					return false;
				}
				catch
				{
					//try-fault
					((IDisposable)this).Dispose();
					throw;
				}
			}

			bool IEnumerator.MoveNext()
			{
				//ILSpy generated this explicit interface implementation from .override directive in MoveNext
				return this.MoveNext();
			}

			private void _003C_003Em__Finally1()
			{
				_003C_003E1__state = -1;
				((IDisposable)_003C_003E7__wrap1 /*cast due to constrained. prefix*/).Dispose();
			}

			private void _003C_003Em__Finally2()
			{
				_003C_003E1__state = -1;
				if (_003C_003E7__wrap2 != null)
				{
					_003C_003E7__wrap2.Dispose();
				}
			}

			void IEnumerator.Reset()
			{
				throw new NotSupportedException();
			}

			IEnumerator<Polygon> IEnumerable<Polygon>.GetEnumerator()
			{
				Round11_003CMouseBounds_003Ed__6 obj;
				if (_003C_003E1__state == -2 && _003C_003El__initialThreadId == Environment.CurrentManagedThreadId)
				{
					_003C_003E1__state = 0;
					obj = this;
				}
				else
				{
					obj = new Round11_003CMouseBounds_003Ed__6(0);
					obj._003C_003E4__this = _003C_003E4__this;
				}

				obj.viewer = _003C_003E3__viewer;
				return obj;
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return ((IEnumerable<Polygon>)this).GetEnumerator();
			}
		}

		private static Polygon Round11ForQuery(Polygon bounds)
		{
			if (bounds.Vertices != null)
			{
				return bounds;
			}

			return new Polygon(bounds.BoundingRect);
		}

		internal void Round12AppendRenderableActors(int2 a, int2 b, HashSet<Actor> destination)
		{
			partitionedRenderableActors.Round12AppendIntersecting(RectWithCorners(a, b), destination, actorIsInWorld);
		}
	}
}
