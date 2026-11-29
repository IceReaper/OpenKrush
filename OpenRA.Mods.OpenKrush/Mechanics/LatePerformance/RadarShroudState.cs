// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Graphics;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.LatePerformance;

public sealed class RadarShroudState
{
	public Map Map;

	public Shroud Shroud;

	public byte[] Data;

	public int Width;

	public int Height;

	public int Stride;

	public bool Initialized;

	public bool Disabled;

	public bool Fog;

	public bool Changed;

	public void Detach()
	{
		if (Shroud != null)
		{
			Shroud.OnShroudChanged -= OnChanged;
		}
		Shroud = null;
		Map = null;
		Data = null;
		Initialized = false;
		Changed = false;
	}

	public void Update(Map map, Shroud shroud, Sheet sheet, byte[] data)
	{
		if (Map == map && Shroud == shroud && Data == data && Initialized && (shroud == null || (Disabled == shroud.Disabled && Fog == shroud.FogEnabled)))
		{
			return;
		}
		if (Shroud != shroud)
		{
			if (Shroud != null)
			{
				Shroud.OnShroudChanged -= OnChanged;
			}
			Shroud = shroud;
			if (Shroud != null)
			{
				Shroud.OnShroudChanged += OnChanged;
			}
		}
		Map = map;
		Data = data;
		Width = map.MapSize.X;
		Height = map.MapSize.Y;
		Stride = sheet.Size.Width;
		if (shroud != null)
		{
			Disabled = shroud.Disabled;
			Fog = shroud.FogEnabled;
		}
		for (int i = 0; i < Height; i++)
		{
			for (int j = 0; j < Width; j++)
			{
				Write(new MPos(j, i));
			}
		}
		Initialized = true;
		Changed = true;
	}

	private void Write(MPos cell)
	{
		if (cell.U < 0 || cell.U >= Width || cell.V < 0 || cell.V >= Height)
		{
			return;
		}
		byte b = 0;
		if (Shroud != null)
		{
			if (!Shroud.IsExplored(cell))
			{
				b = byte.MaxValue;
			}
			else if (!Shroud.IsVisible(cell))
			{
				b = 128;
			}
		}
		int num = (Stride * Height + cell.V * Stride + cell.U) * 4;
		if (Data[num] != 0 || Data[num + 1] != 0 || Data[num + 2] != 0 || Data[num + 3] != b)
		{
			Data[num] = 0;
			Data[num + 1] = 0;
			Data[num + 2] = 0;
			Data[num + 3] = b;
			Changed = true;
		}
	}

	private void OnChanged(PPos cell)
	{
		if (!Initialized)
		{
			return;
		}
		if (Map.Grid.MaximumTerrainHeight == 0)
		{
			Write((MPos)cell);
			return;
		}
		foreach (MPos item in Map.Unproject(cell))
		{
			Write(item);
		}
	}
}
