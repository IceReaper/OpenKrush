// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Widgets;

namespace OpenRA.Mods.Common.WarcraftColors;

public sealed class WarcraftColorPickerLogic : ChromeLogic
{
	private static int lastTab = 2;

	private readonly Widget mixerPanel;

	private readonly Widget palettePanel;

	private readonly Widget warcraftPanel;

	private readonly ButtonWidget mixerButton;

	private readonly ButtonWidget paletteButton;

	private readonly ButtonWidget warcraftButton;

	private readonly ColorMixerWidget mixer;

	private readonly ColorPickerManagerInfo manager;

	private readonly LabelWidget description;

	private readonly Color initialColor;

	private readonly OrderManager orders;

	private readonly Action<Color> change;

	private readonly Action oldMixerClick;

	private readonly Action oldPaletteClick;

	private readonly Action oldStoreClick;

	private int tab;

	[ObjectCreator.UseCtor]
	public WarcraftColorPickerLogic(Widget widget, ModData modData, World world, OrderManager orderManager, Color initialColor, Action<Color> onChange)
	{
		this.initialColor = initialColor;
		change = onChange;
		orders = orderManager;
		manager = modData.DefaultRules.Actors[SystemActors.World].TraitInfo<ColorPickerManagerInfo>();
		mixer = widget.Get<ColorMixerWidget>("MIXER");
		mixerPanel = widget.Get("MIXER_TAB");
		palettePanel = widget.Get("PALETTE_TAB");
		warcraftPanel = widget.Get("WARCRAFT_TAB");
		mixerButton = widget.Get<ButtonWidget>("MIXER_TAB_BUTTON");
		paletteButton = widget.Get<ButtonWidget>("PALETTE_TAB_BUTTON");
		warcraftButton = widget.Get<ButtonWidget>("WARCRAFT_TAB_BUTTON");
		description = widget.Get<LabelWidget>("WARCRAFT_DESCRIPTION");
		oldMixerClick = mixerButton.OnClick;
		oldPaletteClick = paletteButton.OnClick;
		mixerPanel.IsVisible = ShowMixer;
		palettePanel.IsVisible = ShowPalette;
		warcraftPanel.IsVisible = ShowWarcraft;
		mixerButton.OnClick = SelectMixer;
		paletteButton.OnClick = SelectPalette;
		warcraftButton.OnClick = SelectWarcraft;
		mixerButton.IsHighlighted = ShowMixer;
		warcraftButton.IsHighlighted = ShowWarcraft;
		ButtonWidget buttonWidget = widget.Get<ButtonWidget>("STORE_BUTTON");
		oldStoreClick = buttonWidget.OnClick;
		buttonWidget.OnClick = Store;
		tab = lastTab;
		for (int i = 0; i < WarcraftPalette.Entries.Length; i++)
		{
			warcraftPanel.AddChild(new WarcraftColorSwatch(modData, this, i));
		}
		int num = WarcraftPalette.Index(initialColor);
		ShowInfo((num >= 0) ? num : 0);
	}

	private bool ShowMixer()
	{
		return tab == 0;
	}

	private bool ShowPalette()
	{
		return tab == 1;
	}

	private bool ShowWarcraft()
	{
		return tab == 2;
	}

	private void SelectMixer()
	{
		tab = (lastTab = 0);
		oldMixerClick();
	}

	private void SelectPalette()
	{
		tab = (lastTab = 1);
		oldPaletteClick();
	}

	private void SelectWarcraft()
	{
		tab = (lastTab = 2);
	}

	public bool Selected(int index)
	{
		return manager.Color == WarcraftPalette.Get(index);
	}

	public bool Used(int index)
	{
		if (orders == null || orders.LobbyInfo == null)
		{
			return false;
		}
		Color color = WarcraftPalette.Get(index);
		bool flag = false;
		foreach (Session.Client client in orders.LobbyInfo.Clients)
		{
			if (!flag && client.Color == initialColor)
			{
				flag = true;
			}
			else if (client.Color == color)
			{
				return true;
			}
		}
		return false;
	}

	public void ShowInfo(int index)
	{
		description.Text = (index + 1).ToString("00") + "  " + WarcraftPalette.Name(index) + (Used(index) ? " - IN USE" : "");
	}

	public void Choose(int index)
	{
		ShowInfo(index);
		if (!Used(index))
		{
			Color color = WarcraftPalette.Get(index);
			mixer.Set(color);
			change(color);
		}
	}

	private void Store()
	{
		Color color = manager.Color;
		if (WarcraftPalette.Index(color) < 0)
		{
			oldStoreClick();
			return;
		}
		List<Color> list = new List<Color>();
		Color[] customColors = Game.Settings.Player.CustomColors;
		foreach (Color color2 in customColors)
		{
			if (color2 != color)
			{
				list.Add(color2);
			}
		}
		list.Add(color);
		while (list.Count > 8)
		{
			list.RemoveAt(0);
		}
		Game.Settings.Player.CustomColors = list.ToArray();
		Game.Settings.Save();
	}
}
