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
using OpenRA.Graphics;
namespace OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;

using Common.Traits;
using JetBrains.Annotations;
using LobbyOptions;
using OpenRA.Traits;
using Orders;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Research mechanism, attach to the actor which can research.")]
public class ResearchesInfo : ConditionalTraitInfo, Requires<ResearchableInfo>
{
	public const string Prefix = "RESEARCH::";

	[Desc("Cursor used when target actor is researchable.")]
	public readonly string Cursor = "research";

	[Desc("Cursor used when target actor not not researchable.")]
	public readonly string BlockedCursor = "research-blocked";

	[Desc("Notification when research starts.")]
	public readonly string StartNotification = "ResearchStarted";

	[Desc("Notification when research canceled.")]
	public readonly string CancelNotification = "ResearchCanceled";

	[Desc("Notification when research finishes.")]
	public readonly string CompleteNotification = "ResearchCompleted";

	[Desc("Percentual research duration and cost per tech level.")]
	public readonly int[] ResearchRates = { 100, 90, 80, 70, 60, 50 };

	public override object Create(ActorInitializer init)
	{
		return new Researches(init, this);
	}
}

public class Researches : ConditionalTrait<ResearchesInfo>, IIssueOrder, IResolveOrder, INotifyKilled, ITick, IProvidesResearchables, INotifyRemovedFromWorld, INotifyActorDisposing, INotifyOwnerChanged, IRenderAnnotations
{
	private readonly ResearchesInfo info;

	private readonly Researchable researchable;
	private DeveloperMode? developerMode;
	private PlayerResources? playerResources;
	private readonly int timeFactor;

	private Actor? researchingActor;

	private int totalCost;
	private int totalTime;
	private int remainingCost;
	private int remainingTime;

	internal Actor? ResearchingActor => this.researchingActor;

	internal int ProgressPercent => this.totalTime <= 0 ? 0 : Math.Clamp((int)(100 * ((long)this.totalTime - this.remainingTime) / this.totalTime), 0, 100);

	internal Player? researchSourceOwner;
	internal Player? researchTargetOwner;

	public Researches(ActorInitializer init, ResearchesInfo info)
		: base(info)
	{
		this.info = info;
		this.researchable = init.Self.TraitOrDefault<Researchable>();
		this.BindPayer(init.Self.Owner);
		this.timeFactor = init.Self.World.WorldActor.TraitOrDefault<ResearchDuration>().Duration;
	}

	IEnumerable<IOrderTargeter> IIssueOrder.Orders
	{
		get
		{
			yield return new ResearchOrderTargeter(this.info.Cursor, this.info.BlockedCursor);
		}
	}

	Order? IIssueOrder.IssueOrder(Actor self, IOrderTargeter order, in Target target, bool queued)
	{
		return order.OrderID == ResearchOrderTargeter.Id ? new Order(order.OrderID, self, target, queued) : null;
	}

	void IResolveOrder.ResolveOrder(Actor self, Order order)
	{
		if (ResearchAutomation.ResolveAutomatic(self, this, order) || order.OrderString != "Research" || order.Target.Type != TargetType.Actor || order.Target.Actor == null)
		{
			return;
		}

		ResearchAction action = ResearchUtils.GetAction(self, order.Target.Actor);
		switch (action)
		{
			case ResearchAction.Start:
				StartResearch(self, order.Target.Actor);
				break;
			case ResearchAction.Stop:
			{
				Researchable researchable = order.Target.Actor.TraitOrDefault<Researchable>();
				if (researchable.ResearchedBy != null)
				{
					researchable.ResearchedByResearches?.StopResearch(researchable.ResearchedBy, isCanceled: true);
				}

				break;
			}

			default:
				throw new ArgumentOutOfRangeException(Enum.GetName(action));
			case ResearchAction.None:
			case ResearchAction.Blocked:
				break;
		}
	}

	void INotifyKilled.Killed(Actor self, AttackInfo attackInfo)
	{
		this.StopResearch(self, true);
	}

	void ITick.Tick(Actor self)
	{
		ResearchCleanup.Validate(self, this);
		if (researchingActor == null)
		{
			return;
		}

		if (ResearchUtils.GetAction(self, researchingActor) == ResearchAction.None)
		{
			StopResearch(self, isCanceled: true);
			return;
		}

		int num = ((remainingTime != 1) ? (totalCost * remainingTime / Math.Max(1, totalTime)) : 0);
		int num2 = remainingCost - num;
		if (num2 == 0 || playerResources?.TakeCash(num2, notifyLowFunds: true) == true)
		{
			remainingCost -= num2;
			remainingTime--;
			Actor actor = researchingActor;
			Researchable researchable = actor.TraitOrDefault<Researchable>();
			if (remainingTime == 0)
			{
				StopResearch(self, isCanceled: false);
				researchable.Researched(actor);
				Game.Sound.PlayNotification(self.World.Map.Rules, self.Owner, "Speech", info.CompleteNotification, self.Owner.Faction.InternalName);
			}
			else
			{
				researchable.SetProgress((float)(totalTime - remainingTime) / (float)totalTime);
			}
		}
	}

	internal void StartResearch(Actor self, Actor target)
	{
		if (this.playerResources == null || (researchingActor != null && researchingActor.Equals(target)))
		{
			return;
		}

		Researchable researchable = target.TraitOrDefault<Researchable>();
		if (researchable.ResearchedBy == null)
		{
			if (researchingActor != null)
			{
				StopResearch(self, isCanceled: true);
			}

			researchingActor = target;
			remainingCost = (totalCost = researchable.Info.ResearchCostBase + researchable.Info.ResearchCostTechLevel * researchable.NextTechLevel() * info.ResearchRates[this.researchable.Level] / 100);
			if (developerMode?.FastBuild == true)
			{
				remainingTime = (totalTime = 1);
			}
			else
			{
				remainingTime = (totalTime = researchable.Info.ResearchTimeBase + researchable.Info.ResearchTimeTechLevel * researchable.NextTechLevel() * info.ResearchRates[this.researchable.Level] / 100 * timeFactor / 100);
			}

			researchable.ResearchedBy = self;
			researchable.ResearchedByResearches = this;
			researchable.SetProgress(0f);
			ResearchCleanup.Record(self, this, target);
			Game.Sound.PlayNotification(self.World.Map.Rules, self.Owner, "Speech", info.StartNotification, self.Owner.Faction.InternalName);
		}
	}

	private void StopResearch(Actor self, bool isCanceled)
	{
		ResearchCleanup.Stop(self, this, isCanceled);
	}

	internal void BindPayer(Player? owner)
	{
		var payer = owner?.PlayerActor;
		this.playerResources = payer?.TraitOrDefault<PlayerResources>();
		this.developerMode = payer?.TraitOrDefault<DeveloperMode>();
	}

	internal void ClearResearch()
	{
		this.researchingActor = null;
		this.researchSourceOwner = null;
		this.researchTargetOwner = null;
		this.totalCost = 0;
		this.remainingCost = 0;
		this.totalTime = 0;
		this.remainingTime = 0;
	}

	public ResarchState GetState()
	{
		if (this.IsTraitDisabled)
			return ResarchState.Unavailable;

		return this.researchingActor != null ? ResarchState.Researching : ResarchState.Available;
	}

	public Dictionary<string, int> GetResearchables(Actor self)
	{
		var technologies = new Dictionary<string, int>();

		for (var i = 0; i < this.info.ResearchRates.Length; i++)
			technologies.Add(ResearchesInfo.Prefix + i, i);

		return technologies;
	}

	void INotifyRemovedFromWorld.RemovedFromWorld(Actor self)
	{
		ResearchCleanup.Stop(self, this, canceled: true);
	}

	void INotifyActorDisposing.Disposing(Actor self)
	{
		ResearchCleanup.Stop(self, this, canceled: true);
	}

	void INotifyOwnerChanged.OnOwnerChanged(Actor self, Player oldOwner, Player newOwner)
	{
		ResearchCleanup.Transfer(self, this, newOwner);
	}

	IEnumerable<IRenderable> IRenderAnnotations.RenderAnnotations(Actor self, WorldRenderer wr)
	{
		return ResearchVisual.RenderLab(self, this, wr);
	}

	bool IRenderAnnotations.SpatiallyPartitionable
	{
		get
		{
			return true;
		}
	}
}
