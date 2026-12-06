using System;
using ACE.DatLoader;
using ACE.Entity.Enum;
using ACE.Server.Network.GameMessages.Messages;
using ACE.Server.WorldObjects.Entity;

namespace ACE.Server.WorldObjects
{
    partial class Player
    {
        internal const uint RidingRunCurrentLimit = 799;
        internal const uint RidingRunContributionLimit = 300;
        private uint mountedRidingRunBonus;
        private bool refreshingRidingRunBonus;

        // This is a runtime overlay, never a replacement for PropertiesSkill.InitLevel.
        internal uint MountedRidingRunBonus => IsMounted ? mountedRidingRunBonus : 0;

        private static bool HasRidingSkillTable => DatManager.PortalDat != null &&
            DatManager.PortalDat.SkillTable.SkillBaseHash.ContainsKey((uint)Skill.Riding);

        /// <summary>Existing characters receive an ordinary untrained skill record when the matched DAT offers Riding.</summary>
        internal void EnsureRidingSkill()
        {
            if (HasRidingSkillTable)
                GetCreatureSkill(Skill.Riding);
        }

        /// <summary>Returns the temporary client value without modifying the saved Run skill.</summary>
        internal uint GetClientSkillInitLevel(CreatureSkill skill)
        {
            var extra = skill.Skill == Skill.Run ? MountedRidingRunBonus : 0;
            return (uint)Math.Min((ulong)skill.InitLevel + extra, uint.MaxValue);
        }

        internal void RidingSkillChanged(Skill skill)
        {
            if (skill == Skill.Riding || skill == Skill.Run)
                RefreshMountedRidingBonus();
        }

        /// <summary>Synchronizes the cached contribution used by server physics and both client skill serializers.</summary>
        internal void RefreshMountedRidingBonus(bool sendUpdate = true)
        {
            if (refreshingRidingRunBonus) return;
            refreshingRidingRunBonus = true;
            try
            {
                uint contribution = 0;
                if (IsMounted && HasRidingSkillTable && !mountRuntime.Exhausted)
                {
                    EnsureRidingSkill();
                    var run = GetCreatureSkill(Skill.Run);
                    var riding = GetCreatureSkill(Skill.Riding);
                    var normalRun = run.CalculateCurrent();
                    if (normalRun < RidingRunCurrentLimit)
                    {
                        uint low = 0;
                        uint high = mountRuntime.Stats.RunContribution(riding.Current);
                        // Positive initial-skill bonuses are monotonic through normal skill enchantments/vitae.
                        // Stay below retail's special Run==800 branch; preserve existing high extremes unchanged.
                        while (low < high)
                        {
                            var middle = low + (high - low + 1) / 2;
                            if (run.CalculateCurrent(middle) <= RidingRunCurrentLimit) low = middle;
                            else high = middle - 1;
                        }
                        contribution = low;
                    }
                }

                if (mountedRidingRunBonus == contribution) return;
                mountedRidingRunBonus = contribution;
                if (!sendUpdate || Session?.Network == null) return;

                Session.Network.EnqueueSend(new GameMessagePrivateUpdateSkill(this, GetCreatureSkill(Skill.Run)));
                if (PhysicsObj != null && CurrentMovementData != null && CurrentMoveToState != null)
                    HandleRunRateUpdate();
            }
            finally
            {
                refreshingRidingRunBonus = false;
            }
        }
    }
}
