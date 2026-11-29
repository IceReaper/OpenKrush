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
using System.Numerics;
using System.Runtime.CompilerServices;

namespace OpenRA.Traits
{
	[TraitLocation(SystemActors.Player | SystemActors.EditorPlayer)]
	[Desc("Required for shroud and fog visibility checks. Add this to the player actor.")]
	public class ShroudInfo : TraitInfo, ILobbyOptions
	{
		[Desc("Descriptive label for the fog checkbox in the lobby.")]
		public readonly string FogCheckboxLabel = "Fog of War";

		[Desc("Tooltip description for the fog checkbox in the lobby.")]
		public readonly string FogCheckboxDescription = "Line of sight is required to view enemy forces";

		[Desc("Default value of the fog checkbox in the lobby.")]
		public readonly bool FogCheckboxEnabled = true;

		[Desc("Prevent the fog enabled state from being changed in the lobby.")]
		public readonly bool FogCheckboxLocked = false;

		[Desc("Whether to display the fog checkbox in the lobby.")]
		public readonly bool FogCheckboxVisible = true;

		[Desc("Display order for the fog checkbox in the lobby.")]
		public readonly int FogCheckboxDisplayOrder = 0;

		[Desc("Descriptive label for the explored map checkbox in the lobby.")]
		public readonly string ExploredMapCheckboxLabel = "Explored Map";

		[Desc("Tooltip description for the explored map checkbox in the lobby.")]
		public readonly string ExploredMapCheckboxDescription = "Initial map shroud is revealed";

		[Desc("Default value of the explore map checkbox in the lobby.")]
		public readonly bool ExploredMapCheckboxEnabled = false;

		[Desc("Prevent the explore map enabled state from being changed in the lobby.")]
		public readonly bool ExploredMapCheckboxLocked = false;

		[Desc("Whether to display the explore map checkbox in the lobby.")]
		public readonly bool ExploredMapCheckboxVisible = true;

		[Desc("Display order for the explore map checkbox in the lobby.")]
		public readonly int ExploredMapCheckboxDisplayOrder = 0;

		[Desc("Options category in which to display the <e.g. 'developer mode checkbox' or 'DefaultCash option'> in the lobby.")]
		public readonly string ExploredMapCheckboxCategory = null;

		IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview map)
		{
			yield return new LobbyBooleanOption("explored", ExploredMapCheckboxLabel, ExploredMapCheckboxDescription,
				ExploredMapCheckboxVisible, ExploredMapCheckboxDisplayOrder, ExploredMapCheckboxEnabled, ExploredMapCheckboxLocked, ExploredMapCheckboxCategory);
			yield return new LobbyBooleanOption("fog", FogCheckboxLabel, FogCheckboxDescription,
				FogCheckboxVisible, FogCheckboxDisplayOrder, FogCheckboxEnabled, FogCheckboxLocked, ExploredMapCheckboxCategory);
		}

		public override object Create(ActorInitializer init) { return new Shroud(init.Self, this); }
	}

	public class Shroud : ISync, INotifyCreated, ITick
	{
		public enum SourceType : byte { PassiveVisibility, Shroud, Visibility }
		public event Action<PPos> OnShroudChanged;

		enum ShroudCellType : byte { Shroud, Fog, Visible }
		class ShroudSource
		{
			public readonly SourceType Type;
			public PPos[] ProjectedCells;

			public ShroudSource(SourceType type, PPos[] projectedCells)
			{
				Type = type;
				ProjectedCells = projectedCells;
			}

			public Round14Coverage round14Coverage;
		}

		readonly Actor self;
		readonly ShroudInfo info;
		readonly Map map;

		// Individual shroud modifier sources (type and area)
		readonly Dictionary<object, ShroudSource> sources = new Dictionary<object, ShroudSource>();

		// Per-cell count of each source type, used to resolve the final cell type
		readonly ProjectedCellLayer<short> passiveVisibleCount;
		readonly ProjectedCellLayer<short> visibleCount;
		readonly ProjectedCellLayer<short> generatedShroudCount;
		readonly ProjectedCellLayer<bool> explored;
		readonly ProjectedCellLayer<bool> touched;
		bool anyCellTouched;

		// Per-cell cache of the resolved cell type (shroud/fog/visible)
		readonly ProjectedCellLayer<ShroudCellType> resolvedType;

		[Sync]
		bool disabled;
		public bool Disabled
		{
			get => disabled;

			set
			{
				if (disabled == value)
					return;

				disabled = value;
			}
		}

		bool fogEnabled;
		public bool FogEnabled => !Disabled && fogEnabled;
		public bool ExploreMapEnabled { get; private set; }

		public int Hash { get; private set; }

		// Enabled at runtime on first use
		bool shroudGenerationEnabled;
		bool passiveVisibilityEnabled;

		public Shroud(Actor self, ShroudInfo info)
		{
			this.self = self;
			this.info = info;
			map = self.World.Map;

			passiveVisibleCount = new ProjectedCellLayer<short>(map);
			visibleCount = new ProjectedCellLayer<short>(map);
			generatedShroudCount = new ProjectedCellLayer<short>(map);
			explored = new ProjectedCellLayer<bool>(map);
			touched = new ProjectedCellLayer<bool>(map);
			anyCellTouched = true;

			// Defaults to 0 = Shroud
			resolvedType = new ProjectedCellLayer<ShroudCellType>(map);
		}

		void INotifyCreated.Created(Actor self)
		{
			var gs = self.World.LobbyInfo.GlobalSettings;
			fogEnabled = gs.OptionOrDefault("fog", info.FogCheckboxEnabled);

			ExploreMapEnabled = gs.OptionOrDefault("explored", info.ExploredMapCheckboxEnabled);
			if (ExploreMapEnabled)
				self.World.AddFrameEndTask(w => ExploreAll());
		}

		void ITick.Tick(Actor self)
		{
			if (!anyCellTouched)
			{
				return;
			}

			if (round4ForceDense && OnShroudChanged != null)
			{
				ResolveDenseIndexed(self);
				return;
			}

			if (OnShroudChanged != null && round4Touched != null)
			{
				int num = 0;
				int num2 = touched.MaxIndex / 8;
				ulong[] array = round4Touched;
				foreach (ulong value in array)
				{
					num += BitOperations.PopCount(value);
					if (num > num2)
					{
						ResolveDenseIndexed(self);
						return;
					}
				}
			}

			anyCellTouched = false;
			if (OnShroudChanged == null)
			{
				return;
			}

			if (round4Touched != null)
			{
				for (int j = 0; j < round4Touched.Length; j++)
				{
					int num3 = 0;
					while (num3 < 64)
					{
						ulong num4 = round4Touched[j] & (ulong)(-1L << num3);
						if (num4 == 0L)
						{
							break;
						}

						int num5 = BitOperations.TrailingZeroCount(num4);
						int num6 = j * 64 + num5;
						num3 = num5 + 1;
						round4Touched[j] &= (ulong)(~(1L << num5));
						touched[num6] = false;
						ShroudCellType shroudCellType = ShroudCellType.Shroud;
						if (explored[num6])
						{
							short num7 = visibleCount[num6];
							if (!shroudGenerationEnabled || num7 > 0 || generatedShroudCount[num6] == 0)
							{
								if (passiveVisibilityEnabled)
								{
									num7 += passiveVisibleCount[num6];
								}

								shroudCellType = ((num7 <= 0) ? ShroudCellType.Fog : ShroudCellType.Visible);
							}
						}

						ShroudCellType previous;
						if (shroudCellType != (previous = resolvedType[num6]))
						{
							Round18SetResolvedCell(resolvedType, num6, shroudCellType, previous, this);
							PPos pPos = touched.PPosFromIndex(num6);
							if (map.Contains(pPos))
							{
								OnShroudChanged(pPos);
							}
						}

						if (round4ForceDense)
						{
							ResolveTouchedTail(num6 + 1);
							Hash = Sync.HashPlayer(self.Owner) + self.World.WorldTick;
							return;
						}
					}
				}
			}

			Hash = Sync.HashPlayer(self.Owner) + self.World.WorldTick;
		}

		public static IEnumerable<PPos> ProjectedCellsInRange(Map map, WPos pos, WDist minRange, WDist maxRange, int maxHeightDelta = -1)
		{
			// Account for potential extra half-cell from odd-height terrain
			var r = (maxRange.Length + 1023 + 512) / 1024;
			var minLimit = minRange.LengthSquared;
			var maxLimit = maxRange.LengthSquared;

			// Project actor position into the shroud plane
			var projectedPos = pos - new WVec(0, pos.Z, pos.Z);
			var projectedCell = map.CellContaining(projectedPos);
			var projectedHeight = pos.Z / 512;

			foreach (var c in map.FindTilesInAnnulus(projectedCell, minRange.Length / 1024, r, true))
			{
				var dist = (map.CenterOfCell(c) - projectedPos).HorizontalLengthSquared;
				if (dist <= maxLimit && (dist == 0 || dist > minLimit))
				{
					var puv = (PPos)c.ToMPos(map);
					if (maxHeightDelta < 0 || map.ProjectedHeight(puv) < projectedHeight + maxHeightDelta)
						yield return puv;
				}
			}
		}

		public static IEnumerable<PPos> ProjectedCellsInRange(Map map, CPos cell, WDist range, int maxHeightDelta = -1)
		{
			return ProjectedCellsInRange(map, map.CenterOfCell(cell), WDist.Zero, range, maxHeightDelta);
		}

		public void AddSource(object key, SourceType type, PPos[] projectedCells)
		{
			if (sources.ContainsKey(key))
			{
				throw new InvalidOperationException("Attempting to add duplicate shroud source");
			}

			sources[key] = new ShroudSource(type, projectedCells);
			foreach (PPos pPos in projectedCells)
			{
				if (map.Contains(pPos))
				{
					int index = touched.Index(pPos);
					SetTouchedIndexed(index, value: true);
					anyCellTouched = true;
					switch (type)
					{
						case SourceType.PassiveVisibility:
							passiveVisibilityEnabled = true;
							passiveVisibleCount[index]++;
							explored[index] = true;
							break;
						case SourceType.Visibility:
							visibleCount[index]++;
							explored[index] = true;
							break;
						case SourceType.Shroud:
							shroudGenerationEnabled = true;
							generatedShroudCount[index]++;
							break;
					}
				}
			}
		}

		public void RemoveSource(object key)
		{
			if (!sources.TryGetValue(key, out var value))
			{
				return;
			}

			Round14Coverage round14Coverage = value.round14Coverage;
			if (round14Coverage.HasOffsets)
			{
				ProjectedCellLayer<short> projectedCellLayer = ((value.Type == SourceType.Visibility) ? visibleCount : passiveVisibleCount);
				for (int i = 0; i < round14Coverage.Count; i++)
				{
					PPos pPos = round14Coverage.CellAt(i);
					if (map.Contains(pPos))
					{
						int index = touched.Index(pPos);
						projectedCellLayer[index]--;
						SetTouchedIndexed(index, value: true);
						anyCellTouched = true;
					}
				}
			}
			else
			{
				PPos[] projectedCells = value.ProjectedCells;
				foreach (PPos pPos2 in projectedCells)
				{
					if (map.Contains(pPos2))
					{
						int index2 = touched.Index(pPos2);
						SetTouchedIndexed(index2, value: true);
						anyCellTouched = true;
						switch (value.Type)
						{
							case SourceType.PassiveVisibility:
								passiveVisibleCount[index2]--;
								break;
							case SourceType.Visibility:
								visibleCount[index2]--;
								break;
							case SourceType.Shroud:
								generatedShroudCount[index2]--;
								break;
						}
					}
				}
			}

			sources.Remove(key);
		}

		public void ExploreProjectedCells(World world, IEnumerable<PPos> cells)
		{
			foreach (PPos cell in cells)
			{
				if (map.Contains(cell))
				{
					int index = touched.Index(cell);
					if (!explored[index])
					{
						SetTouchedIndexed(index, value: true);
						anyCellTouched = true;
						explored[index] = true;
					}
				}
			}
		}

		public void Explore(Shroud s)
		{
			InvalidateTouchedIndex();
			if (map.Bounds != s.map.Bounds)
			{
				throw new ArgumentException("The map bounds of these shrouds do not match.", "s");
			}

			PPos[] projectedCells = map.ProjectedCells;
			foreach (PPos uv in projectedCells)
			{
				int index = touched.Index(uv);
				if (!explored[index] && s.explored[index])
				{
					touched[index] = true;
					anyCellTouched = true;
					explored[index] = true;
				}
			}
		}

		public void ExploreAll()
		{
			InvalidateTouchedIndex();
			PPos[] projectedCells = map.ProjectedCells;
			foreach (PPos uv in projectedCells)
			{
				int index = touched.Index(uv);
				if (!explored[index])
				{
					touched[index] = true;
					anyCellTouched = true;
					explored[index] = true;
				}
			}
		}

		public void ResetExploration()
		{
			InvalidateTouchedIndex();
			PPos[] projectedCells = map.ProjectedCells;
			foreach (PPos uv in projectedCells)
			{
				int index = touched.Index(uv);
				touched[index] = true;
				explored[index] = visibleCount[index] + passiveVisibleCount[index] > 0;
			}

			anyCellTouched = true;
		}

		public bool IsExplored(WPos pos)
		{
			return IsExplored(map.ProjectedCellCovering(pos));
		}

		public bool IsExplored(CPos cell)
		{
			return IsExplored(cell.ToMPos(map));
		}

		public bool IsExplored(MPos uv)
		{
			if (!map.Contains(uv))
				return false;

			foreach (var puv in map.ProjectedCellsCovering(uv))
				if (IsExplored(puv))
					return true;

			return false;
		}

		public bool IsExplored(PPos puv)
		{
			if (Disabled)
				return map.Contains(puv);

			return resolvedType.Contains(puv) && resolvedType[puv] > ShroudCellType.Shroud;
		}

		public bool IsVisible(WPos pos)
		{
			return IsVisible(map.ProjectedCellCovering(pos));
		}

		public bool IsVisible(CPos cell)
		{
			return IsVisible(cell.ToMPos(map));
		}

		public bool IsVisible(MPos uv)
		{
			foreach (var puv in map.ProjectedCellsCovering(uv))
				if (IsVisible(puv))
					return true;

			return false;
		}

		// In internal shroud coords
		public bool IsVisible(PPos puv)
		{
			if (!FogEnabled)
				return map.Contains(puv);

			return resolvedType.Contains(puv) && resolvedType[puv] == ShroudCellType.Visible;
		}

		public bool Contains(PPos uv)
		{
			// Check that uv is inside the map area. There is nothing special
			// about explored here: any of the CellLayers would have been suitable.
			return explored.Contains(uv);
		}

		private ulong[] round4Touched;

		private bool round4ForceDense;

		private long round17ExplorationRevision;

		private void ResolveDenseTouchedCells(Actor self)
		{
			if (!anyCellTouched)
			{
				return;
			}

			anyCellTouched = false;
			if (OnShroudChanged == null)
			{
				return;
			}

			int maxIndex = touched.MaxIndex;
			for (int i = 0; i < maxIndex; i++)
			{
				if (!touched[i])
				{
					continue;
				}

				touched[i] = false;
				ShroudCellType shroudCellType = ShroudCellType.Shroud;
				if (explored[i])
				{
					short num = visibleCount[i];
					if (!shroudGenerationEnabled || num > 0 || generatedShroudCount[i] == 0)
					{
						if (passiveVisibilityEnabled)
						{
							num += passiveVisibleCount[i];
						}

						shroudCellType = ((num <= 0) ? ShroudCellType.Fog : ShroudCellType.Visible);
					}
				}

				ShroudCellType previous;
				ShroudCellType shroudCellType2 = (previous = resolvedType[i]);
				if (shroudCellType != shroudCellType2)
				{
					Round18SetResolvedCell(resolvedType, i, shroudCellType, previous, this);
					PPos pPos = touched.PPosFromIndex(i);
					if (map.Contains(pPos))
					{
						OnShroudChanged(pPos);
					}
				}
			}

			Hash = Sync.HashPlayer(self.Owner) + self.World.WorldTick;
		}

		private void InvalidateTouchedIndex()
		{
			round4ForceDense = true;
		}

		private void SetTouchedIndexed(int index, bool value)
		{
			if (round4Touched == null)
			{
				round4Touched = new ulong[(touched.MaxIndex + 63) / 64];
			}

			if (!value || !touched[index])
			{
				touched[index] = value;
				ulong num = (ulong)(1L << (index & 0x3F));
				if (value)
				{
					round4Touched[index >> 6] |= num;
				}
				else
				{
					round4Touched[index >> 6] &= ~num;
				}
			}
		}

		private void ResolveTouchedTail(int first)
		{
			for (int i = first; i < touched.MaxIndex; i++)
			{
				if (!touched[i])
				{
					continue;
				}

				touched[i] = false;
				ShroudCellType shroudCellType = ShroudCellType.Shroud;
				if (explored[i])
				{
					short num = visibleCount[i];
					if (!shroudGenerationEnabled || num > 0 || generatedShroudCount[i] == 0)
					{
						if (passiveVisibilityEnabled)
						{
							num += passiveVisibleCount[i];
						}

						shroudCellType = ((num <= 0) ? ShroudCellType.Fog : ShroudCellType.Visible);
					}
				}

				ShroudCellType previous;
				if (shroudCellType != (previous = resolvedType[i]))
				{
					Round18SetResolvedCell(resolvedType, i, shroudCellType, previous, this);
					PPos pPos = touched.PPosFromIndex(i);
					if (map.Contains(pPos))
					{
						OnShroudChanged(pPos);
					}
				}
			}
		}

		private void ResolveDenseIndexed(Actor self)
		{
			round4ForceDense = false;
			if (round4Touched != null)
			{
				Array.Clear(round4Touched, 0, round4Touched.Length);
			}

			ResolveDenseTouchedCells(self);
			if (round4Touched == null)
			{
				return;
			}

			for (int i = 0; i < round4Touched.Length; i++)
			{
				ulong num = round4Touched[i];
				while (num != 0L)
				{
					int num2 = BitOperations.TrailingZeroCount(num);
					ulong num3 = (ulong)(1L << num2);
					num &= ~num3;
					if (!touched[i * 64 + num2])
					{
						round4Touched[i] &= ~num3;
					}
				}
			}
		}

		public bool CanReplaceSourceCells(object key, SourceType type, PPos[] expected)
		{
			if (sources.TryGetValue(key, out var value) && value.Type == type && value.ProjectedCells == expected)
			{
				if (type != SourceType.Visibility)
				{
					return type == SourceType.PassiveVisibility;
				}

				return true;
			}

			return false;
		}

		public void ReplaceSourceCells(object key, SourceType type, PPos[] expected, PPos[] next, List<PPos> removed, List<PPos> added)
		{
			if (!CanReplaceSourceCells(key, type, expected))
			{
				throw new InvalidOperationException("Visibility source changed before commit");
			}

			ProjectedCellLayer<short> projectedCellLayer = ((type == SourceType.Visibility) ? visibleCount : passiveVisibleCount);
			foreach (PPos item in removed)
			{
				if (map.Contains(item))
				{
					int index = explored.Index(item);
					SetTouchedIndexed(index, value: true);
					anyCellTouched = true;
					projectedCellLayer[index]--;
				}
			}

			foreach (PPos item2 in added)
			{
				if (map.Contains(item2))
				{
					projectedCellLayer[explored.Index(item2)]++;
				}
			}

			foreach (PPos pPos in next)
			{
				if (map.Contains(pPos))
				{
					int index2 = explored.Index(pPos);
					SetTouchedIndexed(index2, value: true);
					anyCellTouched = true;
					explored[index2] = true;
					if (type == SourceType.PassiveVisibility)
					{
						passiveVisibilityEnabled = true;
					}
				}
			}

			sources[key] = new ShroudSource(type, next);
		}

		public bool CanReplaceIndexedSource(Map indexMap, object key, SourceType type, PPos[] expected)
		{
			if (indexMap == map)
			{
				return CanReplaceSourceCells(key, type, expected);
			}

			return false;
		}

		public void ReplaceIndexedSource(Map indexMap, object key, SourceType type, PPos[] expected, PPos[] cells, List<int> removed, List<int> added, List<int> covered)
		{
			if (indexMap != map || (type != SourceType.PassiveVisibility && type != SourceType.Visibility) || !sources.TryGetValue(key, out var value) || value.Type != type || value.ProjectedCells != expected)
			{
				throw new InvalidOperationException("Visibility source or projected grid changed before commit.");
			}

			bool flag = type == SourceType.PassiveVisibility;
			ProjectedCellLayer<short> projectedCellLayer = (flag ? passiveVisibleCount : visibleCount);
			foreach (int item in removed)
			{
				projectedCellLayer[item]--;
				SetTouchedIndexed(item, value: true);
			}

			foreach (int item2 in added)
			{
				projectedCellLayer[item2]++;
				SetTouchedIndexed(item2, value: true);
			}

			foreach (int item3 in covered)
			{
				if (!explored[item3])
				{
					explored[item3] = true;
					SetTouchedIndexed(item3, value: true);
				}
			}

			anyCellTouched |= removed.Count != 0 || covered.Count != 0;
			passiveVisibilityEnabled |= flag && covered.Count != 0;
			value.ProjectedCells = cells;
		}

		public void Round14AddMovingSource(object key, SourceType type, Round14Coverage coverage)
		{
			if (type != SourceType.Visibility && type != SourceType.PassiveVisibility)
			{
				throw new ArgumentOutOfRangeException("type");
			}

			if (sources.ContainsKey(key))
			{
				throw new InvalidOperationException("Attempting to add duplicate shroud source");
			}

			sources.Add(key, new ShroudSource(type, null) { round14Coverage = coverage });
			ProjectedCellLayer<short> projectedCellLayer = ((type == SourceType.Visibility) ? visibleCount : passiveVisibleCount);
			for (int i = 0; i < coverage.Count; i++)
			{
				PPos pPos = coverage.CellAt(i);
				if (map.Contains(pPos))
				{
					int index = touched.Index(pPos);
					projectedCellLayer[index]++;
					explored[index] = true;
					SetTouchedIndexed(index, value: true);
					anyCellTouched = true;
					passiveVisibilityEnabled |= type == SourceType.PassiveVisibility;
				}
			}
		}

		public bool Round14MatchesMovingSource(object key, SourceType type, Round14Coverage previous)
		{
			if (sources.TryGetValue(key, out var value) && value.Type == type && value.round14Coverage.HasOffsets)
			{
				return value.round14Coverage.SameAs(previous);
			}

			return false;
		}

		public void Round14ReplaceMovingSource(object key, SourceType type, Round14Coverage previous, Round14Coverage next, List<int> removed, List<int> added, List<int> covered)
		{
			if (!sources.TryGetValue(key, out var source) || source.Type != type || !source.round14Coverage.SameAs(previous))
				throw new InvalidOperationException("Moving vision source changed before commit.");
			if (type == SourceType.Visibility)
			{
				foreach (var index in removed)
					Round19UpdateVisibleCount(index, -1);
				foreach (var index in added)
					Round19UpdateVisibleCount(index, 1);
			}
			else
			{
				foreach (var index in removed)
				{
					passiveVisibleCount[index]--;
					SetTouchedIndexed(index, true);
				}

				foreach (var index in added)
				{
					passiveVisibleCount[index]++;
					SetTouchedIndexed(index, true);
				}
			}

			foreach (var index in covered)
			{
				if (explored[index])
					continue;
				explored[index] = true;
				SetTouchedIndexed(index, true);
			}

			// Preserve the shroud update/hash cadence even when all touched cells remain visible.
			anyCellTouched |= removed.Count != 0 || covered.Count != 0;
			passiveVisibilityEnabled |= type == SourceType.PassiveVisibility && covered.Count != 0;
			source.round14Coverage = next;
		}

		public long Round17GetExplorationRevision()
		{
			return round17ExplorationRevision;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static void Round18SetResolvedCell(ProjectedCellLayer<ShroudCellType> layer, int index, ShroudCellType resolved, ShroudCellType previous, Shroud shroud)
		{
			layer[index] = resolved;
			if (previous == ShroudCellType.Shroud != (resolved == ShroudCellType.Shroud))
			{
				shroud.round17ExplorationRevision++;
			}
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		void Round19UpdateVisibleCount(int index, int delta)
		{
			var before = visibleCount[index];
			var after = unchecked((short)(before + delta));
			visibleCount[index] = after;
			if (before > 0 && after > 0)
			{
				if (!passiveVisibilityEnabled)
					return;
				// Resolve uses short arithmetic for combined active and passive coverage.
				var passive = passiveVisibleCount[index];
				if ((unchecked((short)(before + passive)) > 0) == (unchecked((short)(after + passive)) > 0))
					return;
			}

			SetTouchedIndexed(index, true);
		}
	}
}
