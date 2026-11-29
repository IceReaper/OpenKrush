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

using System;
using System.Globalization;
namespace OpenRA.Mods.OpenKrush.Widgets.Ingame;

using Common.Traits;
using Common.Widgets;
using Graphics;
using OpenRA.Widgets;
using Primitives;

public class StatusWidget : Widget
{
	private readonly IngameUiWidget ingameUi;
	private readonly PlayerResources playerResources;
	private readonly SpriteFont? font;
	private readonly int powerHeight;

	public StatusWidget(IngameUiWidget ingameUi)
	{
		this.ingameUi = ingameUi;
		this.playerResources = ingameUi.World.LocalPlayer.PlayerActor.TraitOrDefault<PlayerResources>();
		Game.Renderer.Fonts.TryGetValue("Bold", out this.font);
		this.powerHeight = this.font?.Measure("00:00").Y ?? 0;
		this.Resize();
	}

	private void Resize()
	{
		this.Bounds = new((Game.Renderer.Resolution.Width - 180) / 2, 0, 180, 28);
	}

	public override void Tick()
	{
		var count = 0;
		foreach (var player in ingameUi.World.Players)
			foreach (var power in player.PlayerActor.TraitOrDefault<SupportPowerManager>().Powers.Values)
				if (power.Active)
					count++;
		Bounds.Height = 28 + (count / 4 + (count % 4 != 0 ? 1 : 0)) * powerHeight + (count > 0 ? 5 : 0);
	}

	public override void Draw()
	{
		WidgetUtils.FillRectWithColor(this.RenderBounds, Color.White);

		WidgetUtils.FillRectWithColor(
			new(this.RenderBounds.X + 1, this.RenderBounds.Y, this.RenderBounds.Width - 2, this.RenderBounds.Height - 1),
			Color.Black
		);

		this.DrawTimer();
		this.DrawResources();
		this.DrawSuperweapons();
	}

	void DrawTimer()
	{
		if (font == null)
			return;
		var world = ingameUi.World;
		round19Clock.Update(Round19Seconds(world.WorldTick, world.Timestep), CultureInfo.CurrentCulture, time: true);
		font.DrawText(round19Clock.Text, new int2(RenderBounds.X + 10, RenderBounds.Y + 5), Color.White);
	}

	void DrawResources()
	{
		if (font == null)
			return;
		round19Resources.Update(playerResources.Cash + playerResources.Resources, CultureInfo.CurrentCulture, time: false);
		var text = round19Resources.Text;
		font.DrawText(text, new int2(RenderBounds.X + RenderBounds.Width - 10 - font.Measure(text).X, RenderBounds.Y + 5), Color.White);
	}

	void DrawSuperweapons()
	{
		if (font == null)
			return;
		var powerTimers = round19PowerTimers ??= new Round19PowerTimers();
		var countdowns = powerTimers.Refresh(ingameUi.World);
		for (var i = 0; i < countdowns.Count; i++)
		{
			var row = countdowns[i];
			var color = row.Player.Color;
			var position = new int2(RenderBounds.X + 10 + i % 4 * ((RenderBounds.Width - 20) / 4), RenderBounds.Y + 25 + i / 4 * powerHeight);
			font.DrawTextWithContrast(row.Countdown.Text, position, color, color.GetBrightness() > 0.5 ? Color.Black : Color.White, 1);
		}
	}

	private struct Round19Text
	{
		private int value;
		private CultureInfo culture;
		public string Text;
		public void Update(int next, CultureInfo currentCulture, bool time)
		{
			if (Text == null || next != value || currentCulture != culture)
			{
				value = next;
				culture = currentCulture;
				Text = (time ? WidgetUtils.FormatTimeSeconds(next, leadingMinuteZero: false) : next.ToString(currentCulture));
			}
		}
	}

	private sealed class Round19PowerTimer
	{
		public Player Player;

		public Round19PowerTimer(Player player, int rosterIndex)
		{
			Player = player;
			RosterIndex = rosterIndex;
		}

		public int PlayerIndex;
		public int RosterIndex;
		public int Ticks;
		public Round19Text Countdown;
	}

	private sealed class Round19TimerOrder : IComparer<Round19PowerTimer>
	{
		public int Compare(Round19PowerTimer? left, Round19PowerTimer? right)
		{
			if (left == right)
				return 0;
			if (left == null)
				return -1;
			if (right == null)
				return 1;

			int num = left.PlayerIndex.CompareTo(right.PlayerIndex);
			if (num != 0)
			{
				return num;
			}

			int num2 = left.Ticks.CompareTo(right.Ticks);
			if (num2 == 0)
			{
				return left.RosterIndex.CompareTo(right.RosterIndex);
			}

			return num2;
		}
	}

	private sealed class Round19PowerTimers
	{
		private readonly List<Round19PowerTimer> roster = new List<Round19PowerTimer>();
		private readonly List<Round19PowerTimer> sorted = new List<Round19PowerTimer>();
		private readonly Round19TimerOrder order = new Round19TimerOrder();
		public List<Round19PowerTimer> Refresh(World world)
		{
			int timestep = world.Timestep;
			CultureInfo currentCulture = CultureInfo.CurrentCulture;
			int num = 0;
			Player[] players = world.Players;
			for (int i = 0; i < players.Length; i++)
			{
				Player player = players[i];
				foreach (SupportPowerInstance value in player.PlayerActor.TraitOrDefault<SupportPowerManager>().Powers.Values)
				{
					if (value.Active)
					{
						if (num == roster.Count)
						{
							roster.Add(new Round19PowerTimer(player, num));
						}

						Round19PowerTimer round19PowerTimer = roster[num++];
						round19PowerTimer.Player = player;
						round19PowerTimer.PlayerIndex = i;
						round19PowerTimer.Ticks = value.RemainingTicks;
						round19PowerTimer.Countdown.Update(Round19Seconds(round19PowerTimer.Ticks, timestep), currentCulture, time: true);
					}
				}
			}

			if (num != sorted.Count)
			{
				if (num < roster.Count)
				{
					roster.RemoveRange(num, roster.Count - num);
				}

				sorted.Clear();
				sorted.AddRange(roster);
				sorted.Sort(order);
			}
			else
			{
				for (int j = 1; j < sorted.Count; j++)
				{
					if (order.Compare(sorted[j - 1], sorted[j]) > 0)
					{
						sorted.Sort(order);
						break;
					}
				}
			}

			return sorted;
		}
	}

	private Round19Text round19Clock;

	private Round19Text round19Resources;

	private Round19PowerTimers? round19PowerTimers;

	static int Round19Seconds(int ticks, int timestep) => (int)Math.Ceiling((float)(ticks * timestep) / 1000f);
}
