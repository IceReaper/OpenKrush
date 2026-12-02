#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Lint;

using Common.Lint;
using Common.Traits.Render;
using Graphics;
using JetBrains.Annotations;
using Mechanics.DataFromAssets.Graphics;
using Mechanics.DataFromAssets.Traits;

// A FireSequence fires only from the weapon points of its frames: one without any never fires, which points at the
// wrong frames being picked.
[UsedImplicitly]
public class CheckFireSequences : ILintSequencesPass
{
	public void Run(Action<string> emitError, Action<string> emitWarning, ModData modData, Ruleset rules, SequenceSet sequences)
	{
		sequences.LoadSprites();

		foreach (var actor in rules.Actors.Values)
		{
			var render = actor.TraitInfoOrDefault<RenderSpritesInfo>();

			if (render == null)
				continue;

			var image = render.GetImage(actor, null).ToLowerInvariant();

			foreach (var armament in actor.TraitInfos<OffsetsArmamentInfo>().Where(a => !string.IsNullOrEmpty(a.FireSequence)))
			{
				if (!sequences.HasSequence(image, armament.FireSequence))
					continue;

				var sequence = sequences.GetSequence(image, armament.FireSequence);
				var facings = Math.Max(1, Math.Abs(sequence.Facings));
				var fires = sequence is OffsetsSpriteSequence offsets
					&& Enumerable.Range(0, facings)
						.All(facing => Enumerable.Range(0, sequence.Length)
							.Any(frame => offsets.EmbeddedOffsets.TryGetValue(sequence.GetSprite(frame, new(1024 * facing / facings)), out var points)
								&& points.Any(point => point.Id == armament.FirePoint)));

				if (!fires)
					emitError($"Actor `{actor.Name}`: FireSequence `{image}.{armament.FireSequence}` has a facing without points of FirePoint {armament.FirePoint}, it never fires there.");
			}
		}
	}
}
