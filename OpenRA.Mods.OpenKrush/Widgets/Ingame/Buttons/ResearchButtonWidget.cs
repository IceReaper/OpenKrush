#region Copyright & License Information

/*
 * Copyright 2007-2021 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

using OpenRA.Mods.OpenKrush.Mechanics.AutoToolbar;
namespace OpenRA.Mods.OpenKrush.Widgets.Ingame.Buttons;

using Common.Widgets;
using Mechanics.Researching;
using Mechanics.Researching.Orders;
using Mechanics.Researching.Traits;
using Primitives;
using Traits;

public class ResearchButtonWidget : SidebarButtonWidget
{
	private bool researchAvailable;
	private bool autoResearchEnabled;

	public ResearchButtonWidget(SidebarWidget sidebar) : base(sidebar, "button")
	{
		TooltipTitle = "Research";
		ResearchVisual.Configure(this);
	}

	public override bool HandleKeyPress(KeyInput e)
	{
		if (!this.IsUsable()
			|| e.IsRepeat
			|| e.Event != KeyInputEvent.Down
			|| e.Key != Game.ModData.Hotkeys["Research"].GetValue().Key
			|| e.Modifiers != Game.ModData.Hotkeys["Research"].GetValue().Modifiers)
			return false;

		this.Active = !this.Active;

		if (this.Active)
			this.Sidebar.IngameUi.World.OrderGenerator = new ResearchOrderGenerator();
		else if (this.Sidebar.IngameUi.World.OrderGenerator is ResearchOrderGenerator)
			this.Sidebar.IngameUi.World.CancelInputMode();

		return true;
	}

	protected override bool HandleLeftClick(MouseInput mi)
	{
		if (!base.HandleLeftClick(mi))
			return false;

		if (this.autoResearchEnabled)
			this.autoResearchEnabled = false;
		else if (this.Active)
			this.Sidebar.IngameUi.World.OrderGenerator = new ResearchOrderGenerator();
		else if (this.Sidebar.IngameUi.World.OrderGenerator is ResearchOrderGenerator)
			this.Sidebar.IngameUi.World.CancelInputMode();

		return true;
	}

	protected override bool HandleRightClick(MouseInput mi)
	{
		Game.Sound.PlayNotification(this.Sidebar.IngameUi.World.Map.Rules, null, "Sounds", "ClickSound", null);
		this.autoResearchEnabled = !this.autoResearchEnabled;

		return true;
	}

	protected override bool IsUsable()
	{
		return this.researchAvailable;
	}

	public override void Tick()
	{
		TraitPair<Researches>[] array = (
			from e in Sidebar.IngameUi.World.ActorsWithTrait<Researches>()
			where e.Actor.Owner == Sidebar.IngameUi.World.LocalPlayer && !e.Trait.IsTraitDisabled
			select e).ToArray();
		researchAvailable = array.Length != 0;
		autoResearchEnabled = researchAvailable && autoResearchEnabled;
		Active = !autoResearchEnabled && Sidebar.IngameUi.World.OrderGenerator is ResearchOrderGenerator;
		if (autoResearchEnabled && Sidebar.IngameUi.World.WorldTick % 50 == 0)
		{
			TraitPair<Researches> traitPair = array.FirstOrDefault((TraitPair<Researches> r) => r.Trait.GetState() != ResarchState.Researching);
			if (traitPair.Trait != null)
			{
				ResearchAutomation.PlayerTick(Sidebar.IngameUi.World, traitPair.Actor);
			}
		}
	}

	protected override void DrawContents()
	{
		if (this.autoResearchEnabled)
			WidgetUtils.FillRectWithColor(this.RenderBounds, Color.FromArgb(25, 255, 255, 255));

		this.Sidebar.Buttons.PlayFetchIndex("research", () => 0);
		WidgetUtils.DrawSpriteCentered(this.Sidebar.Buttons.Image, this.Sidebar.IngameUi.Palette, this.Center + new int2(0, this.Active ? 1 : 0));
	}

	public override void Draw()
	{
		AutoToolbarVisual.DrawResearch(this, Sidebar, this.researchAvailable, this.autoResearchEnabled);
	}
}
