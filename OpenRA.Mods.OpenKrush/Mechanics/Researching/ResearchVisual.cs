// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Reflection;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Ui.Graphics;
using OpenRA.Mods.OpenKrush.Mechanics.Ui.Traits;
using OpenRA.Mods.OpenKrush.Widgets.Ingame.Buttons;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Researching;

public static class ResearchVisual
{
	private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

	private static readonly FieldInfo Remaining = typeof(Researches).GetField("remainingTime", Flags);

	private static readonly FieldInfo Total = typeof(Researches).GetField("totalTime", Flags);

	private static readonly FieldInfo Target = typeof(Researches).GetField("researchingActor", Flags);

	private static readonly FieldInfo Status = typeof(AdvancedSelectionDecorations).GetField("statusBar", Flags);

	private static readonly FieldInfo StatusInfo = typeof(AdvancedSelectionDecorations).GetField("info", Flags);

	public static bool IsMine(Player viewer, Researchable research)
	{
		if (viewer != null && research.ResearchedBy != null)
		{
			return research.ResearchedBy.Owner == viewer;
		}
		return false;
	}

	public static int Percent(Researchable research)
	{
		Researches researchedByResearches = research.ResearchedByResearches;
		if (researchedByResearches == null)
		{
			return 0;
		}
		int num = (int)Total.GetValue(researchedByResearches);
		int num2 = (int)Remaining.GetValue(researchedByResearches);
		if (num <= 0)
		{
			return 0;
		}
		return Math.Max(0, Math.Min(100, (int)(100 * ((long)num - (long)num2) / num)));
	}

	public static string Label(Player viewer, Researchable research)
	{
		return PlayerName(research) + " " + Percent(research) + "%";
	}

	public static string PlayerName(Researchable research)
	{
		string text = ((research.ResearchedBy == null) ? "Player" : research.ResearchedBy.Owner.PlayerName);
		if (string.IsNullOrWhiteSpace(text))
		{
			text = "Player";
		}
		text = text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ")
			.Trim();
		if (text.Length > 16)
		{
			text = text[..(char.IsHighSurrogate(text[15]) ? 15 : 16)] + "...";
		}
		return text;
	}

	public static Color Tint(Researchable research)
	{
		if (research.ResearchedBy != null)
		{
			return research.ResearchedBy.Owner.Color;
		}
		return Color.White;
	}

	public static string Detail(Researchable research)
	{
		string text = ((research.ResearchedBy == null) ? "" : (research.ResearchedBy.Owner.PlayerName ?? ""));
		text = text.Replace("\r", " ").Replace("\n", " ");
		if (text.Length > 18)
		{
			text = text.Substring(0, 18) + "...";
		}
		return "BY " + text;
	}

	public static IEnumerable<IRenderable> RenderTarget(Actor actor, Researchable research, WorldRenderer wr)
	{
		IRenderable[] result = Array.Empty<IRenderable>();
		Player player = actor.World.RenderPlayer ?? actor.World.LocalPlayer;
		if (player == null || !ResearchCleanup.Live(actor) || !ResearchCleanup.Live(research.ResearchedBy))
		{
			return result;
		}
		if (!actor.Owner.IsAlliedWith(player) || !actor.CanBeViewedByPlayer(player))
		{
			return result;
		}
		return new IRenderable[1]
		{
			new ResearchBadgeRenderable(actor, research, player, expanded: false)
		};
	}

	public static IEnumerable<IRenderable> RenderLab(Actor lab, Researches researches, WorldRenderer wr)
	{
		IRenderable[] result = Array.Empty<IRenderable>();
		Player player = lab.World.RenderPlayer ?? lab.World.LocalPlayer;
		if (lab.Owner != player || !lab.World.Selection.Contains(lab))
		{
			return result;
		}
		Actor actor = (Actor)Target.GetValue(researches);
		if (lab == actor || !ResearchCleanup.Live(actor) || !actor.CanBeViewedByPlayer(player))
		{
			return result;
		}
		return new IRenderable[1]
		{
			new LineAnnotationRenderable(lab.CenterPosition, actor.CenterPosition, 1.5f, lab.Owner.Color)
		};
	}

	public static void Configure(ResearchButtonWidget widget)
	{
		widget.TooltipText = "Research label: responsible player's name and progress.\nBar and border use that player's color.\nDouble left stripe: your lab's task, can cancel.\nSingle left stripe: teammate's task, cannot cancel.\nResearch + click target to cancel your task.\nSelect your lab to trace its target. Right-click toggles auto.";
	}

	public static float NativeBandTop(float top, float zoom, AdvancedSelectionDecorationsInfo info, int rows)
	{
		int num = (info.BigVariant ? 4 : 3);
		int num2 = rows * num - 1;
		return top + (float)(info.Offset.Y - num2 - 4) * zoom;
	}

	public static float BadgeBottom(float nativeTop)
	{
		return (float)Math.Floor(nativeTop) - 4f;
	}

	public static bool ShowNative(bool selected, bool researching, StatusBarsType mode, bool damaged)
	{
		if (!selected && mode != StatusBarsType.AlwaysShow)
		{
			return (mode == StatusBarsType.DamageShow) & damaged;
		}
		return true;
	}

	public static IEnumerable<IRenderable> RenderStatus(Actor actor, AdvancedSelectionDecorations decorations, WorldRenderer wr)
	{
		if (!actor.CanBeViewedByPlayer(actor.World.LocalPlayer))
		{
			return Array.Empty<IRenderable>();
		}
		Researchable researchable = actor.TraitOrDefault<Researchable>();
		Health health = actor.TraitOrDefault<Health>();
		bool researching = researchable != null && actor.Owner.IsAlliedWith(actor.World.LocalPlayer) && ResearchCleanup.Live(researchable.ResearchedBy);
		if (!ShowNative(actor.World.Selection.Contains(actor), researching, Game.Settings.Game.StatusBars, health != null && health.DamageState != DamageState.Undamaged))
		{
			return Array.Empty<IRenderable>();
		}
		StatusBar statusBar = (StatusBar)Status.GetValue(decorations);
		if (statusBar == null)
		{
			statusBar = new StatusBar(actor, (AdvancedSelectionDecorationsInfo)StatusInfo.GetValue(decorations));
			Status.SetValue(decorations, statusBar);
		}
		return new IRenderable[1] { statusBar };
	}
}
