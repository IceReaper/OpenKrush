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
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Eluant;
using Eluant.ObjectBinding;
using OpenRA.Activities;
using OpenRA.Graphics;
using OpenRA.Primitives;
using OpenRA.Scripting;
using OpenRA.Traits;
using System.Runtime.CompilerServices;
using OpenRA.Round9Performance;

namespace OpenRA
{
	[Flags]
	public enum SystemActors
	{
		Player = 0,
		EditorPlayer = 1,
		World = 2,
		EditorWorld = 4
	}

	public sealed class Actor : IScriptBindable, IScriptNotifyBind, ILuaTableBinding, ILuaEqualityBinding, ILuaToStringBinding, IEquatable<Actor>, IDisposable
	{
		internal readonly struct SyncHash
		{
			public readonly ISync Trait;
			readonly Func<object, int> hashFunction;
			public SyncHash(ISync trait) { Trait = trait; hashFunction = Sync.GetHashFunction(trait); }
			public int Hash() { return hashFunction(Trait); }
		}

		public readonly ActorInfo Info;

		public readonly World World;

		public readonly uint ActorID;

		Player owner;
		public Player Owner
		{
			get => owner;
			internal set
			{
				owner = value;
				World.ActorQueryVersion++;
			}
		}

		public bool IsInWorld { get; internal set; }
		public bool WillDispose { get; private set; }
		public bool Disposed { get; private set; }

		Activity currentActivity;
		public Activity CurrentActivity
		{
			get => Activity.SkipDoneActivities(currentActivity);
			private set => currentActivity = value;
		}

		public int Generation;
		public Actor ReplacedByActor;

		public IEffectiveOwner EffectiveOwner { get; private set; }
		public IOccupySpace OccupiesSpace { get; private set; }
		public ITargetable[] Targetables { get; private set; }

		public bool IsIdle => CurrentActivity == null;
		public bool IsDead => Disposed || (health != null && health.IsDead);

		public CPos Location => OccupiesSpace.TopLeft;
		public WPos CenterPosition => OccupiesSpace.CenterPosition;

		public WRot Orientation => facing?.Orientation ?? WRot.None;

		/// <summary>Value used to represent an invalid token.</summary>
		public static readonly int InvalidConditionToken = -1;

		class ConditionState
		{
			/// <summary>Delegates that have registered to be notified when this condition changes.</summary>
			public readonly List<VariableObserverNotifier> Notifiers = new List<VariableObserverNotifier>();

			/// <summary>Unique integers identifying granted instances of the condition.</summary>
			public readonly HashSet<int> Tokens = new HashSet<int>();
		}

		readonly Dictionary<string, ConditionState> conditionStates = new Dictionary<string, ConditionState>();

		/// <summary>Each granted condition receives a unique token that is used when revoking.</summary>
		readonly Dictionary<int, string> conditionTokens = new Dictionary<int, string>();

		int nextConditionToken = 1;

		/// <summary>Cache of condition -> enabled state for quick evaluation of token counter conditions.</summary>
		readonly Dictionary<string, int> conditionCache = new Dictionary<string, int>();

		/// <summary>Read-only version of conditionCache that is passed to IConditionConsumers.</summary>
		readonly IReadOnlyDictionary<string, int> readOnlyConditionCache;

		internal SyncHash[] SyncHashes { get; private set; }

		readonly IFacing facing;
		readonly IHealth health;
		readonly IResolveOrder[] resolveOrders;
		readonly IRenderModifier[] renderModifiers;
		readonly IRender[] renders;
		readonly IMouseBounds[] mouseBounds;
		readonly IVisibilityModifier[] visibilityModifiers;
		readonly IDefaultVisibility defaultVisibility;
		readonly INotifyBecomingIdle[] becomingIdles;
		readonly INotifyIdle[] tickIdles;
		readonly IEnumerable<ITargetablePositions> enabledTargetablePositions;
		readonly IEnumerable<WPos> enabledTargetableWorldPositions;
		bool created;

		internal Actor(World world, string name, TypeDictionary initDict)
		{
			IGrouping<Type, ISingleInstanceInit> grouping = (
				from i in initDict.WithInterface<ISingleInstanceInit>()group i by i.GetType()).FirstOrDefault((IGrouping<Type, ISingleInstanceInit> i) => i.Count() > 1);
			if (grouping != null)
			{
				throw new InvalidDataException("Duplicate initializer '" + grouping.Key.Name + "'");
			}

			ActorInitializer actorInitializer = new ActorInitializer(this, initDict);
			readOnlyConditionCache = new ReadOnlyDictionary<string, int>(conditionCache);
			World = world;
			ActorID = world.NextAID();
			OwnerInit orDefault = actorInitializer.GetOrDefault<OwnerInit>();
			if (orDefault != null)
			{
				Owner = orDefault.Value(world);
			}

			if (name == null)
			{
				return;
			}

			name = name.ToLowerInvariant();
			if (!world.Map.Rules.Actors.ContainsKey(name))
			{
				throw new NotImplementedException("No rules definition for unit " + name);
			}

			Info = world.Map.Rules.Actors[name];
			List<IResolveOrder> list = new List<IResolveOrder>();
			List<IRenderModifier> list2 = new List<IRenderModifier>();
			List<IRender> list3 = new List<IRender>();
			List<IMouseBounds> list4 = new List<IMouseBounds>();
			List<IVisibilityModifier> list5 = new List<IVisibilityModifier>();
			List<INotifyBecomingIdle> list6 = new List<INotifyBecomingIdle>();
			List<INotifyIdle> list7 = new List<INotifyIdle>();
			List<ITargetable> list8 = new List<ITargetable>();
			List<ITargetablePositions> list9 = new List<ITargetablePositions>();
			List<SyncHash> list10 = new List<SyncHash>();
			foreach (TraitInfo item10 in Info.TraitsInConstructOrder())
			{
				object obj = item10.Create(actorInitializer);
				AddTrait(obj);
				if (obj is IOccupySpace occupiesSpace)
				{
					OccupiesSpace = occupiesSpace;
				}

				if (obj is IEffectiveOwner effectiveOwner)
				{
					EffectiveOwner = effectiveOwner;
				}

				if (obj is IFacing facing)
				{
					this.facing = facing;
				}

				if (obj is IHealth health)
				{
					this.health = health;
				}

				if (obj is IResolveOrder item)
				{
					list.Add(item);
				}

				if (obj is IRenderModifier item2)
				{
					list2.Add(item2);
				}

				if (obj is IRender item3)
				{
					list3.Add(item3);
				}

				if (obj is IMouseBounds item4)
				{
					list4.Add(item4);
				}

				if (obj is IVisibilityModifier item5)
				{
					list5.Add(item5);
				}

				if (obj is IDefaultVisibility defaultVisibility)
				{
					this.defaultVisibility = defaultVisibility;
				}

				if (obj is INotifyBecomingIdle item6)
				{
					list6.Add(item6);
				}

				if (obj is INotifyIdle item7)
				{
					list7.Add(item7);
				}

				if (obj is ITargetable item8)
				{
					list8.Add(item8);
				}

				if (obj is ITargetablePositions item9)
				{
					list9.Add(item9);
				}

				if (obj is ISync trait)
				{
					list10.Add(new SyncHash(trait));
				}
			}

			resolveOrders = list.ToArray();
			renderModifiers = list2.ToArray();
			renders = list3.ToArray();
			mouseBounds = list4.ToArray();
			visibilityModifiers = list5.ToArray();
			round16VisibilityVersion = TraitQueryVersion;
			becomingIdles = list6.ToArray();
			tickIdles = list7.ToArray();
			Targetables = list8.ToArray();
			ITargetablePositions[] array2;
			ITargetablePositions[] array = (array2 = list9.ToArray());
			round6PositionTraits = array2;
			ITargetablePositions[] source = array;
			enabledTargetablePositions = source.Where(Exts.IsTraitEnabled);
			enabledTargetableWorldPositions = enabledTargetablePositions.SelectMany((ITargetablePositions tp) => tp.TargetablePositions(this));
			SyncHashes = list10.ToArray();
		}

		internal void Initialize(bool addToWorld = true)
		{
			created = true;

			// Make sure traits are usable for condition notifiers
			foreach (var t in TraitsImplementing<INotifyCreated>())
				t.Created(this);

			var allObserverNotifiers = new HashSet<VariableObserverNotifier>();
			foreach (var provider in TraitsImplementing<IObservesVariables>())
			{
				foreach (var variableUser in provider.GetVariableObservers())
				{
					allObserverNotifiers.Add(variableUser.Notifier);
					foreach (var variable in variableUser.Variables)
					{
						var cs = conditionStates.GetOrAdd(variable);
						cs.Notifiers.Add(variableUser.Notifier);

						// Initialize conditions that have not yet been granted to 0
						// NOTE: Some conditions may have already been granted by INotifyCreated calling GrantCondition,
						// and we choose to assign the token count to safely cover both cases instead of adding an if branch.
						conditionCache[variable] = cs.Tokens.Count;
					}
				}
			}

			// Update all traits with their initial condition state
			foreach (var notify in allObserverNotifiers)
				notify(this, readOnlyConditionCache);

			// TODO: Other traits may need initialization after being notified of initial condition state.

			// TODO: A post condition initialization notification phase may allow queueing activities instead.
			// The initial activity should run before any activities queued by INotifyCreated.Created
			// However, we need to know which traits are enabled (via conditions), so wait for after the calls and insert the activity as the first
			ICreationActivity creationActivity = null;
			foreach (var ica in TraitsImplementing<ICreationActivity>())
			{
				if (!ica.IsTraitEnabled())
					continue;

				if (creationActivity != null)
					throw new InvalidOperationException($"More than one enabled ICreationActivity trait: {creationActivity.GetType().Name} and {ica.GetType().Name}");

				var activity = ica.GetCreationActivity();
				if (activity == null)
					continue;

				creationActivity = ica;

				activity.Queue(CurrentActivity);
				CurrentActivity = activity;
			}

			if (addToWorld)
				World.Add(this);
		}

		public void Tick()
		{
			var wasIdle = IsIdle;
			CurrentActivity = ActivityUtils.RunActivity(this, CurrentActivity);

			if (!wasIdle && IsIdle)
			{
				foreach (var n in becomingIdles)
					n.OnBecomingIdle(this);

				// If IsIdle is true, it means the last CurrentActivity.Tick returned null.
				// If a next activity has been queued via OnBecomingIdle, we need to start running it now,
				// to avoid an 'empty' null tick where the actor will (visibly, if moving) do nothing.
				CurrentActivity = ActivityUtils.RunActivity(this, CurrentActivity);
			}
			else if (wasIdle)
				foreach (var tickIdle in tickIdles)
					tickIdle.TickIdle(this);
		}

		public IEnumerable<IRenderable> Render(WorldRenderer wr)
		{
			// PERF: Avoid LINQ.
			var renderables = Renderables(wr);
			foreach (var modifier in renderModifiers)
				renderables = modifier.ModifyRender(this, wr, renderables);
			return renderables;
		}

		IEnumerable<IRenderable> Renderables(WorldRenderer wr)
		{
			// PERF: Avoid LINQ.
			// Implementations of Render are permitted to return both an eagerly materialized collection or a lazily
			// generated sequence.
			// For large amounts of renderables, a lazily generated sequence (e.g. as returned by LINQ, or by using
			// `yield`) will avoid the need to allocate a large collection.
			// For small amounts of renderables, allocating a small collection can often be faster and require less
			// memory than creating the objects needed to represent a sequence.
			foreach (var render in renders)
				foreach (var renderable in render.Render(this, wr))
					yield return renderable;
		}

		public IEnumerable<Rectangle> ScreenBounds(WorldRenderer wr)
		{
			var bounds = Bounds(wr);
			foreach (var modifier in renderModifiers)
				bounds = modifier.ModifyScreenBounds(this, wr, bounds);
			return bounds;
		}

		IEnumerable<Rectangle> Bounds(WorldRenderer wr)
		{
			// PERF: Avoid LINQ. See comments for Renderables
			foreach (var render in renders)
				foreach (var r in render.ScreenBounds(this, wr))
					if (!r.IsEmpty)
						yield return r;
		}

		public Polygon MouseBounds(WorldRenderer wr)
		{
			foreach (var mb in mouseBounds)
			{
				var bounds = mb.MouseoverBounds(this, wr);
				if (!bounds.IsEmpty)
					return bounds;
			}

			return Polygon.Empty;
		}

		public void QueueActivity(bool queued, Activity nextActivity)
		{
			if (!queued)
				CancelActivity();

			QueueActivity(nextActivity);
		}

		public void QueueActivity(Activity nextActivity)
		{
			if (!created)
				throw new InvalidOperationException("An activity was queued before the actor was created. Queue it inside the INotifyCreated.Created callback instead.");

			if (CurrentActivity == null)
				CurrentActivity = nextActivity;
			else
				CurrentActivity.Queue(nextActivity);
		}

		public void CancelActivity()
		{
			CurrentActivity?.Cancel(this);
		}

		public override int GetHashCode()
		{
			return (int)ActorID;
		}

		public override bool Equals(object obj)
		{
			return obj is Actor o && Equals(o);
		}

		public bool Equals(Actor other)
		{
			return ActorID == other.ActorID;
		}

		public override string ToString()
		{
			// PERF: Avoid format strings.
			var name = Info.Name + " " + ActorID;
			if (!IsInWorld)
				name += " (not in world)";
			return name;
		}

		public T Trait<T>()
		{
			return World.TraitDict.Get<T>(this);
		}

		public T TraitOrDefault<T>()
		{
			return World.TraitDict.GetOrDefault<T>(this);
		}

		public IEnumerable<T> TraitsImplementing<T>()
		{
			return World.TraitDict.WithInterface<T>(this);
		}

		public void AddTrait(object trait)
		{
			World.TraitDict.AddTrait(this, trait);
		}

		public void Dispose()
		{
			// If CurrentActivity isn't null, run OnActorDisposeOuter in case some cleanups are needed.
			// This should be done before the FrameEndTask to avoid dependency issues.
			CurrentActivity?.OnActorDisposeOuter(this);

			// Allow traits/activities to prevent a race condition when they depend on disposing the actor (e.g. Transforms)
			WillDispose = true;

			World.AddFrameEndTask(w =>
			{
				if (Disposed)
					return;

				if (IsInWorld)
					World.Remove(this);

				foreach (var t in TraitsImplementing<INotifyActorDisposing>())
					t.Disposing(this);

				World.TraitDict.RemoveActor(this);
				Disposed = true;

				luaInterface?.Value.OnActorDestroyed();
			});
		}

		public void ResolveOrder(Order order)
		{
			foreach (var r in resolveOrders)
				r.ResolveOrder(this, order);
		}

		// TODO: move elsewhere.
		public void ChangeOwner(Player newOwner)
		{
			World.AddFrameEndTask(_ => ChangeOwnerSync(newOwner));
		}

		/// <summary>
		/// Change the actors owner without queuing a FrameEndTask.
		/// This must only be called from inside an existing FrameEndTask.
		/// </summary>
		public void ChangeOwnerSync(Player newOwner)
		{
			if (Disposed)
				return;

			var oldOwner = Owner;
			var wasInWorld = IsInWorld;

			// momentarily remove from world so the ownership queries don't get confused
			if (wasInWorld)
				World.Remove(this);

			Owner = newOwner;
			Generation++;

			foreach (var t in TraitsImplementing<INotifyOwnerChanged>())
				t.OnOwnerChanged(this, oldOwner, newOwner);

			foreach (var t in World.WorldActor.TraitsImplementing<INotifyOwnerChanged>())
				t.OnOwnerChanged(this, oldOwner, newOwner);

			if (wasInWorld)
				World.Add(this);
		}

		public DamageState GetDamageState()
		{
			if (Disposed)
				return DamageState.Dead;

			return (health == null) ? DamageState.Undamaged : health.DamageState;
		}

		public void InflictDamage(Actor attacker, Damage damage)
		{
			if (Disposed || health == null)
				return;

			health.InflictDamage(this, attacker, damage, false);
		}

		public void Kill(Actor attacker, BitSet<DamageType> damageTypes = default(BitSet<DamageType>))
		{
			if (Disposed || health == null)
				return;

			health.Kill(this, attacker, damageTypes);
		}

		public bool CanBeViewedByPlayer(Player player)
		{
			// PERF: Avoid LINQ.
			foreach (var visibilityModifier in visibilityModifiers)
				if (!visibilityModifier.IsVisible(this, player))
					return false;

			return defaultVisibility.IsVisible(this, player);
		}

		public BitSet<TargetableType> GetAllTargetTypes()
		{
			// PERF: Avoid LINQ.
			var targetTypes = default(BitSet<TargetableType>);
			foreach (var targetable in Targetables)
				targetTypes = targetTypes.Union(targetable.TargetTypes);
			return targetTypes;
		}

		public BitSet<TargetableType> GetEnabledTargetTypes()
		{
			// PERF: Avoid LINQ.
			var targetTypes = default(BitSet<TargetableType>);
			foreach (var targetable in Targetables)
				if (targetable.IsTraitEnabled())
					targetTypes = targetTypes.Union(targetable.TargetTypes);
			return targetTypes;
		}

		public bool IsTargetableBy(Actor byActor)
		{
			// PERF: Avoid LINQ.
			foreach (var targetable in Targetables)
				if (targetable.TargetableBy(this, byActor))
					return true;

			return false;
		}

		public IEnumerable<WPos> GetTargetablePositions()
		{
			if (enabledTargetablePositions.Any())
				return enabledTargetableWorldPositions;

			return new[] { CenterPosition };
		}

		#region Conditions

		void UpdateConditionState(string condition, int token, bool isRevoke)
		{
			var conditionState = conditionStates.GetOrAdd(condition);

			if (isRevoke)
				conditionState.Tokens.Remove(token);
			else
				conditionState.Tokens.Add(token);

			conditionCache[condition] = conditionState.Tokens.Count;

			// Conditions may be granted or revoked before the state is initialized.
			// These notifications will be processed after INotifyCreated.Created.
			if (created)
				foreach (var notify in conditionState.Notifiers)
					notify(this, readOnlyConditionCache);
		}

		/// <summary>
		/// Grants a specified condition if it is valid.
		/// Otherwise, just returns InvalidConditionToken.
		/// </summary>
		/// <returns>The token that is used to revoke this condition.</returns>
		public int GrantCondition(string condition)
		{
			if (string.IsNullOrEmpty(condition))
				return InvalidConditionToken;

			var token = nextConditionToken++;
			conditionTokens.Add(token, condition);
			UpdateConditionState(condition, token, false);
			return token;
		}

		/// <summary>
		/// Revokes a previously granted condition.
		/// </summary>
		/// <param name="token">The token ID returned by GrantCondition.</param>
		/// <returns>The invalid token ID.</returns>
		public int RevokeCondition(int token)
		{
			if (!conditionTokens.TryGetValue(token, out var condition))
				throw new InvalidOperationException($"Attempting to revoke condition with invalid token {token} for {this}.");

			conditionTokens.Remove(token);
			UpdateConditionState(condition, token, true);
			return InvalidConditionToken;
		}

		/// <summary>Returns whether the specified token is valid for RevokeCondition</summary>
		public bool TokenValid(int token)
		{
			return conditionTokens.ContainsKey(token);
		}

		#endregion

		#region Scripting interface

		Lazy<ScriptActorInterface> luaInterface;
		public void OnScriptBind(ScriptContext context)
		{
			if (luaInterface == null)
				luaInterface = Exts.Lazy(() => new ScriptActorInterface(context, this));
		}

		public LuaValue this[LuaRuntime runtime, LuaValue keyValue]
		{
			get => luaInterface.Value[runtime, keyValue];
			set => luaInterface.Value[runtime, keyValue] = value;
		}

		public LuaValue Equals(LuaRuntime runtime, LuaValue left, LuaValue right)
		{
			if (!left.TryGetClrValue(out Actor a) || !right.TryGetClrValue(out Actor b))
				return false;

			return a == b;
		}

		public LuaValue ToString(LuaRuntime runtime)
		{
			return $"Actor ({this})";
		}

		public bool HasScriptProperty(string name)
		{
			return luaInterface.Value.ContainsKey(name);
		}

		#endregion

		public int TraitQueryVersion;

		public object Round5BlockingMetadata;

		private readonly ITargetablePositions[] round6PositionTraits;

		public int Round11ActorMapBin;

		public bool Round11BlockerKnown;

		public bool Round11CanBlockProjectiles;

		private int round16VisibilityVersion;

		private WPos round18PositionCenter;

		private WPos[] round18PositionSource;

		private ReadOnlyCollection<WPos> round18SharedPositions;

		internal static void AppendTargetablePositions(List<WPos> positions, Actor actor)
		{
			ITargetablePositions[] array = actor.round6PositionTraits;
			bool flag = false;
			ITargetablePositions[] array2 = array;
			for (int i = 0; i < array2.Length; i++)
			{
				if (array2[i].IsTraitEnabled())
				{
					flag = true;
					break;
				}
			}

			if (!flag)
			{
				positions.Add(actor.CenterPosition);
				return;
			}

			array2 = array;
			foreach (ITargetablePositions targetablePositions in array2)
			{
				if (!targetablePositions.IsTraitEnabled())
				{
					continue;
				}

				IEnumerable<WPos> enumerable = targetablePositions.TargetablePositions(actor);
				if (enumerable is WPos[] collection)
				{
					positions.AddRange(collection);
					continue;
				}

				foreach (WPos item in enumerable)
				{
					positions.Add(item);
				}
			}
		}

		internal Rectangle ScreenBoundsUnion(WorldRenderer renderer)
		{
			IRenderModifier[] array = renderModifiers;
			for (int i = 0; i < array.Length; i++)
			{
				if (!(array[i] is IUnmodifiedScreenBounds { ScreenBoundsUnmodified: not false }))
				{
					return ScreenBounds(renderer).Union();
				}
			}

			Rectangle bounds = Rectangle.Empty;
			IRender[] array2 = renders;
			foreach (IRender render in array2)
			{
				if (render is IAccumulateScreenBounds accumulateScreenBounds && accumulateScreenBounds.TryAccumulateScreenBounds(this, renderer, ref bounds))
				{
					continue;
				}

				foreach (Rectangle item in render.ScreenBounds(this, renderer))
				{
					if (!item.IsEmpty)
					{
						bounds = (bounds.IsEmpty ? item : Rectangle.Union(item, bounds));
					}
				}
			}

			return bounds;
		}

		internal static void AppendPreparedRenderables(List<IRenderable> destination, Actor self, WorldRenderer renderer)
		{
			IRenderModifier[] array = self.renderModifiers;
			for (int i = 0; i < array.Length; i++)
			{
				if (!(array[i] is IRenderVisibilityFilter { IsVisibilityFilterOnly: not false }))
				{
					destination.AddRange(self.Render(renderer));
					return;
				}
			}

			IEnumerable<IRenderable> passThrough = RenderVisibility.PassThrough;
			IEnumerable<IRenderable> enumerable = passThrough;
			Actor self2 = self;
			array = self.renderModifiers;
			for (int i = 0; i < array.Length; i++)
			{
				enumerable = array[i].ModifyRender(self2, renderer, enumerable);
			}

			if (enumerable != passThrough)
			{
				return;
			}

			IRender[] array2 = self.renders;
			foreach (IRender render in array2)
			{
				if (render is IAppendRenderables appendRenderables && appendRenderables.TryAppendRenderables(self, renderer, destination))
				{
					continue;
				}

				foreach (IRenderable item in render.Render(self2, renderer))
				{
					destination.Add(item);
				}
			}
		}

		private static Polygon Round11ForIndex(Rectangle bounds)
		{
			return new Polygon(bounds, null);
		}

		internal Polygon Round11IndexMouseBounds(WorldRenderer renderer)
		{
			Actor self = this;
			IMouseBounds[] array = this.mouseBounds;
			foreach (IMouseBounds mouseBounds in array)
			{
				if (mouseBounds is IRectangleMouseBounds rectangleMouseBounds && rectangleMouseBounds.TryMouseoverRectangle(self, renderer, out var rectangle))
				{
					if (!rectangle.IsEmpty)
					{
						return Round11ForIndex(rectangle);
					}

					continue;
				}

				Polygon result = mouseBounds.MouseoverBounds(self, renderer);
				if (!result.IsEmpty)
				{
					return result;
				}
			}

			return Polygon.Empty;
		}

		internal TargetPositionCursor Round11TargetPositions()
		{
			return new TargetPositionCursor(this, round6PositionTraits);
		}

		public bool Round16IsVisibleToSquad(Player viewer)
		{
			Actor self = this;
			IVisibilityModifier[] array = visibilityModifiers;
			if (!Disposed && array != null && round16VisibilityVersion == TraitQueryVersion)
			{
				IVisibilityModifier[] array2 = array;
				for (int i = 0; i < array2.Length; i++)
				{
					if (array2[i].IsVisible(self, viewer))
					{
						return true;
					}
				}

				return array.Length == 0;
			}

			bool flag = false;
			foreach (IVisibilityModifier item in TraitsImplementing<IVisibilityModifier>())
			{
				flag = true;
				if (item.IsVisible(self, viewer))
				{
					return true;
				}
			}

			return !flag;
		}

		public bool Round17HasOnlyVisibilityProvider(IDefaultVisibility provider)
		{
			if (defaultVisibility == provider)
			{
				return visibilityModifiers.Length == 0;
			}

			return false;
		}

		public IDefaultVisibility Round18DefaultVisibility()
		{
			if (visibilityModifiers.Length != 0)
			{
				return null;
			}

			return defaultVisibility;
		}

		public int Round18ClosestTargetDistance(WPos point)
		{
			using TargetPositionCursor targetPositionCursor = Round11TargetPositions();
			if (!targetPositionCursor.MoveNext())
			{
				throw new InvalidOperationException("Sequence contains no elements");
			}

			int num = (targetPositionCursor.Current - point).Length;
			while (targetPositionCursor.MoveNext())
			{
				num = Math.Min(num, (targetPositionCursor.Current - point).Length);
			}

			return num;
		}

		internal bool Round18ShareTargetPositions(WPos center, out ReadOnlyCollection<WPos> snapshot)
		{
			ITargetablePositions[] array = round6PositionTraits;
			if (array.Length > 1)
			{
				snapshot = null;
				return false;
			}

			ITargetablePositions targetablePositions = ((array.Length == 1) ? array[0] : null);
			IRound18TargetPositionSource round18TargetPositionSource = targetablePositions as IRound18TargetPositionSource;
			if (targetablePositions != null && round18TargetPositionSource == null)
			{
				snapshot = null;
				return false;
			}

			if (targetablePositions == null || !targetablePositions.IsTraitEnabled())
			{
				if (round18SharedPositions == null || round18PositionSource != null || round18PositionCenter != center)
				{
					round18PositionCenter = center;
					round18PositionSource = null;
					round18SharedPositions = Array.AsReadOnly(new WPos[1] { center });
				}
			}
			else
			{
				if (!round18TargetPositionSource.Round18TryGetPositions(this, out var positions) || positions == null)
				{
					snapshot = null;
					return false;
				}

				if (round18PositionSource != positions)
				{
					round18PositionSource = positions;
					round18SharedPositions = Array.AsReadOnly((WPos[])positions.Clone());
				}
			}

			snapshot = round18SharedPositions;
			return true;
		}
	}
}
