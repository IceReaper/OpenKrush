// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Traits;

internal readonly struct Round16ArmamentSelection
{
    readonly Actor attacker;
    readonly Player targetOwner;
    readonly Target target;
    readonly bool forced;
    readonly IEnumerable<Armament> source;

    public Round16ArmamentSelection(Actor attacker, Player targetOwner, Target target, bool forced, IEnumerable<Armament> source)
    {
        this.attacker = attacker;
        this.targetOwner = targetOwner;
        this.target = target;
        this.forced = forced;
        this.source = source;
    }

    public Enumerator GetEnumerator() => new Enumerator(attacker, targetOwner, target, forced, source);

    public struct Enumerator : IDisposable
    {
        readonly Actor attacker;
        readonly Player targetOwner;
        readonly Target target;
        readonly bool forced;
        readonly Armament[] array;
        readonly IEnumerator<Armament> fallback;
        int index;

        public Armament Current { get; private set; }

        internal Enumerator(Actor attacker, Player targetOwner, Target target, bool forced, IEnumerable<Armament> source)
        {
            this.attacker = attacker;
            this.targetOwner = targetOwner;
            this.target = target;
            this.forced = forced;
            array = source as Armament[];
            fallback = array == null ? source?.GetEnumerator() : null;
            index = -1;
            Current = null;
        }

        bool Read(out Armament arm)
        {
            if (array != null && ++index < array.Length)
            {
                arm = array[index];
                return true;
            }

            if (fallback != null && fallback.MoveNext())
            {
                arm = fallback.Current;
                return true;
            }

            arm = null;
            return false;
        }

        public bool MoveNext()
        {
            while (Read(out var arm))
            {
                if (arm.IsTraitDisabled)
                    continue;

                var relationships = forced ? arm.Info.ForceTargetRelationships : arm.Info.TargetRelationships;
                if (targetOwner != null && !relationships.HasRelationship(attacker.Owner.RelationshipWith(targetOwner)))
                    continue;

                if (arm.Weapon.IsValidAgainst(in target, attacker.World, attacker))
                {
                    Current = arm;
                    return true;
                }
            }

            return false;
        }

        public void Dispose() => fallback?.Dispose();
    }
}
