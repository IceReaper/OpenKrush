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

namespace OpenRA.Mods.OpenKrush.Mechanics.Misc.Traits;

using Activities;
using Common.Traits;
using GameRules;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"The wreck of a plane, spawned by its SpawnActorOnDeath, see CrashesOnDeath.",
	"As in KKnD2 (StartPlaneCrash, PlaneCrashFall, PlaneCrashImpact, PlaneWreckTick): a plane shot down falls along its",
	"flight path, hits the ground once and slides on until it is gone. A plane destroyed on the ground only burns out."
)]
public class PlaneWreckInfo : TraitInfo, Requires<AircraftInfo>, IRulesetLoaded
{
	[Desc("Descent per tick while falling.")]
	public readonly WDist FallVelocity = new(32);

	[WeaponReference]
	[FieldLoader.Require]
	[Desc("Weapon hitting the ground where a falling plane touches down.")]
	public readonly string Impact = "";

	[WeaponReference]
	[FieldLoader.Require]
	[Desc("Explosion shown on the ground and every ExplosionInterval ticks after.")]
	public readonly string Explosion = "";

	[Desc("Ticks the wreck stays on the ground, sliding on at the plane's speed.")]
	public readonly int Duration = 21;

	public readonly int ExplosionInterval = 5;

	public WeaponInfo? ImpactWeapon { get; private set; }

	public WeaponInfo? ExplosionWeapon { get; private set; }

	public override object Create(ActorInitializer init)
	{
		return new PlaneWreck(init, this);
	}

	public void RulesetLoaded(Ruleset rules, ActorInfo ai)
	{
		this.ImpactWeapon = rules.Weapons[this.Impact.ToLowerInvariant()];
		this.ExplosionWeapon = rules.Weapons[this.Explosion.ToLowerInvariant()];
	}
}

public class PlaneWreck : INotifyCreated
{
	private readonly PlaneWreckInfo info;
	private readonly WVec velocity;

	public PlaneWreck(ActorInitializer init, PlaneWreckInfo info)
	{
		this.info = info;
		this.velocity = init.GetValue<WreckVelocityInit, WVec>(info, WVec.Zero);
	}

	void INotifyCreated.Created(Actor self)
	{
		self.QueueActivity(false, new Crash(self, this.info, this.velocity));
	}

	private sealed class Crash : Activity
	{
		private readonly Aircraft aircraft;
		private readonly PlaneWreckInfo info;
		private readonly WVec velocity;
		private bool falling;
		private int remaining;

		public Crash(Actor self, PlaneWreckInfo info, WVec velocity)
		{
			this.IsInterruptible = false;
			this.aircraft = self.Trait<Aircraft>();
			this.info = info;
			this.velocity = velocity;
		}

		protected override void OnFirstRun(Actor self)
		{
			this.falling = self.World.Map.DistanceAboveTerrain(self.CenterPosition).Length > 0;

			if (!this.falling)
				this.Touchdown(self);
		}

		public override bool Tick(Actor self)
		{
			var altitude = self.World.Map.DistanceAboveTerrain(self.CenterPosition).Length;

			if (this.falling)
			{
				var descent = Math.Min(this.info.FallVelocity.Length, altitude);
				this.aircraft.SetPosition(self, self.CenterPosition + this.velocity - new WVec(0, 0, descent));

				if (descent < altitude)
					return false;

				this.falling = false;
				this.info.ImpactWeapon!.Impact(Target.FromPos(self.CenterPosition), self);
				this.Touchdown(self);

				return false;
			}

			if (this.remaining % this.info.ExplosionInterval == 0)
				this.info.ExplosionWeapon!.Impact(Target.FromPos(self.CenterPosition), self);

			if (this.remaining-- == 0)
			{
				self.Dispose();

				return true;
			}

			// Sliding follows the ground.
			var position = self.CenterPosition + this.velocity;
			this.aircraft.SetPosition(self, position - new WVec(0, 0, self.World.Map.DistanceAboveTerrain(position).Length));

			return false;
		}

		private void Touchdown(Actor self)
		{
			this.info.ExplosionWeapon!.Impact(Target.FromPos(self.CenterPosition), self);
			this.remaining = this.info.Duration - 1;
		}
	}
}
