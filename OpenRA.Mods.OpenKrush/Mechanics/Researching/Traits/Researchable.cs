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

using System.Runtime.CompilerServices;
namespace OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;

using Common.Traits;
using Common.Traits.Render;
using Graphics;
using JetBrains.Annotations;
using LobbyOptions;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Research mechanism, attach to the actor which has tech levels.")]
public class ResearchableInfo : ConditionalTraitInfo, Requires<RenderSpritesInfo>, Requires<BodyOrientationInfo>
{
	[Desc("Research sequence name to use.")]
	public readonly string Sequence = "research";

	[Desc("Base duration of research.")]
	public readonly int ResearchTimeBase = 400;

	[Desc("Additional duration of research per tech level.")]
	public readonly int ResearchTimeTechLevel = 300;

	[Desc("Base cost of research.")]
	public readonly int ResearchCostBase = 250;

	[Desc("Additional cost of research per tech level.")]
	public readonly int ResearchCostTechLevel = 500;

	[Desc("Offset for the research sequence.")]
	public readonly int2 Offset = int2.Zero;

	public override object Create(ActorInitializer init)
	{
		return new Researchable(init, this);
	}
}

public class Researchable : ConditionalTrait<ResearchableInfo>, INotifyAddedToWorld, IRenderAnnotations
{
	private class Technology
	{
		public readonly string Id;
		public readonly int Level;
		public bool Researched;

		public Technology(string id, int level)
		{
			this.Id = id;
			this.Level = level;
		}
	}

	private readonly ResearchableInfo info;

	private readonly Animation overlay;
	private readonly int researchSteps;

	private Technology[] technologies = Array.Empty<Technology>();
	public int Level;
	public int MaxLevel;
	public int LimitedLevels;
	public Actor? ResearchedBy;
	public Researches? ResearchedByResearches;

	public Researchable(ActorInitializer init, ResearchableInfo info) : base(info)
	{
		Researchable researchable = this;
		this.info = info;
		RenderSprites renderSprites = init.Self.TraitOrDefault<RenderSprites>();
		BodyOrientation bodyOrientation = init.Self.TraitOrDefault<BodyOrientation>();
		Func<bool> func = () => true;
		overlay = new Animation(init.Self.World, "indicators", func);
		overlay.PlayRepeating(info.Sequence + 0);
		AnimationWithOffset anim = new AnimationWithOffset(overlay, () => bodyOrientation.LocalToWorld(new WVec(info.Offset.Y * -32, info.Offset.X * -32, 0).Rotate(bodyOrientation.QuantizeOrientation(init.Self, init.Self.Orientation))), func, (WPos p) => RenderUtils.ZOffsetFromCenter(init.Self, p, 1));
		renderSprites.Add(anim);
		while (overlay.HasSequence(info.Sequence + researchSteps))
		{
			researchSteps++;
		}
	}

	public void SetProgress(float progress)
	{
		var sequence = this.info.Sequence + (int)Math.Floor(this.researchSteps * progress);

		if (this.overlay.CurrentSequence.Name != sequence)
			this.overlay.PlayRepeating(sequence);
	}

	void INotifyAddedToWorld.AddedToWorld(Actor self)
	{
		var researchMode = self.World.WorldActor.TraitOrDefault<ResearchMode>().Mode;
		var techLimit = self.World.WorldActor.TraitOrDefault<TechLimit>().Limit;

		var techTrees = self.TraitsImplementing<IProvidesResearchables>();

		var allTechnologies = new List<Technology>();

		foreach (var techTree in techTrees)
		{
			allTechnologies.AddRange(
				techTree.GetResearchables(self)
					.Where(
						entry =>
						{
							var (_, value) = entry;

							if (value <= techLimit)
								return value >= 0;

							if (researchMode == ResearchModeType.FullLevel)
								this.LimitedLevels = Math.Max(value - techLimit, this.LimitedLevels);
							else
								this.LimitedLevels++;

							return false;
						}
					)
					.Select(entry => new Technology(entry.Key, entry.Value))
			);
		}

		if (!allTechnologies.Any())
			return;

		this.technologies = allTechnologies.OrderBy(technology => technology.Level).ToArray();

		this.Level = this.technologies[0].Level;

		foreach (var technology in this.technologies.Where(technology => technology.Level == this.Level))
			technology.Researched = true;

		if (researchMode == ResearchModeType.FullLevel)
			this.MaxLevel = this.technologies[^1].Level;
		else
		{
			this.Level = 0;
			this.MaxLevel = this.technologies.Count(technology => !technology.Researched);
		}
	}

	public void Researched(Actor self)
	{
		if (this.Level == this.MaxLevel)
			return;

		var researchMode = self.World.WorldActor.TraitOrDefault<ResearchMode>().Mode;

		if (researchMode == ResearchModeType.SingleTech)
		{
			this.Level++;
			var technology = this.technologies.FirstOrDefault(technology => technology.Researched == false);

			if (technology != null)
				technology.Researched = true;
		}
		else
		{
			this.Level = this.NextTechLevel();

			foreach (var technology in this.technologies.Where(technology => technology.Level == this.Level))
				technology.Researched = true;
		}
	}

	public bool IsResearched(string id)
	{
		foreach (var tech in technologies)
			if (tech.Id == id)
				return tech.Researched;
		return false;
	}

	public int NextTechLevel()
	{
		foreach (var tech in technologies)
			if (!tech.Researched)
				return tech.Level;
		return 0;
	}

	IEnumerable<IRenderable> IRenderAnnotations.RenderAnnotations(Actor self, WorldRenderer wr)
	{
		return ResearchVisual.RenderTarget(self, this, wr);
	}

	bool IRenderAnnotations.SpatiallyPartitionable
	{
		get
		{
			return true;
		}
	}
}
