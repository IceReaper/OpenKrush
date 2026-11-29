// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.CombatProduction;

public sealed class CombatUnitClass
{
	public readonly int Level = -1;

	public CombatUnitClass(ActorInfo actor)
	{
		if (!actor.HasTraitInfo<IMoveInfo>() || !actor.HasTraitInfo<ArmamentInfo>() || !actor.HasTraitInfo<AttackBaseInfo>() || actor.HasTraitInfo<BaseBuildingInfo>())
		{
			return;
		}
		switch (actor.Name)
		{
		case "survivors_vehicle_derrick":
			return;
		case "evolved_vehicle_oiltanker":
			return;
		case "evolved_vehicle_derrick":
			return;
		case "evolved_infantry_vandal":
			return;
		case "survivors_vehicle_oiltanker":
			return;
		case "survivors_infantry_saboteur":
			return;
		case "survivors_infantry_technician":
			return;
		case "evolved_infantry_mekanik":
			return;
		}
		BuildableInfo buildableInfo = actor.TraitInfoOrDefault<BuildableInfo>();
		if (buildableInfo != null)
		{
			FieldInfo field = buildableInfo.GetType().GetField("Level", BindingFlags.Instance | BindingFlags.Public);
			if (field != null && field.FieldType == typeof(int))
			{
				Level = (int)field.GetValue(buildableInfo);
			}
		}
	}
}
