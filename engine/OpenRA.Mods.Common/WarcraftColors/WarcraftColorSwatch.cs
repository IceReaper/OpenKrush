// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Widgets;
using OpenRA.Primitives;

namespace OpenRA.Mods.Common.WarcraftColors;

public sealed class WarcraftColorSwatch : ColorBlockWidget
{
	private readonly WarcraftColorPickerLogic picker;

	private readonly int index;

	public WarcraftColorSwatch(ModData data, WarcraftColorPickerLogic picker, int index)
		: base(data)
	{
		this.picker = picker;
		this.index = index;
		Id = "WARCRAFT_COLOR_" + (index + 1).ToString("00");
		Bounds = new Rectangle(3 + index % 6 * 38, 16 + index / 6 * 22, 36, 20);
		ClickSound = "ClickSound";
		GetColor = Paint;
		OnMouseUp = Choose;
		AddChild(new LabelWidget
		{
			Text = (index + 1).ToString("00"),
			Font = "TinyBold",
			Align = TextAlign.Center,
			IgnoreMouseOver = true,
			Bounds = new Rectangle(0, 0, 36, 20),
			GetColor = TextColor,
			GetText = Number
		});
	}

	private Color Paint()
	{
		Color result = WarcraftPalette.Get(index);
		if (!picker.Used(index))
		{
			return result;
		}
		return Color.FromArgb(255, result.R / 3, result.G / 3, result.B / 3);
	}

	private Color TextColor()
	{
		Color color = Paint();
		if (color.R * 299 + color.G * 587 + color.B * 114 <= 140000)
		{
			return Color.White;
		}
		return Color.Black;
	}

	private string Number()
	{
		if (!picker.Used(index))
		{
			return (index + 1).ToString("00");
		}
		return "X";
	}

	private void Choose(MouseInput input)
	{
		picker.Choose(index);
	}

	public override void MouseEntered()
	{
		picker.ShowInfo(index);
	}

	public override void Draw()
	{
		base.Draw();
		if (picker.Selected(index))
		{
			Rectangle renderBounds = RenderBounds;
			WidgetUtils.FillRectWithColor(new Rectangle(renderBounds.X, renderBounds.Y, renderBounds.Width, 1), Color.White);
			WidgetUtils.FillRectWithColor(new Rectangle(renderBounds.X, renderBounds.Y + renderBounds.Height - 1, renderBounds.Width, 1), Color.White);
			WidgetUtils.FillRectWithColor(new Rectangle(renderBounds.X, renderBounds.Y, 1, renderBounds.Height), Color.White);
			WidgetUtils.FillRectWithColor(new Rectangle(renderBounds.X + renderBounds.Width - 1, renderBounds.Y, 1, renderBounds.Height), Color.White);
		}
	}
}
