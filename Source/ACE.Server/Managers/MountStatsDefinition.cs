using System;
using System.IO;
using System.Linq;

namespace ACE.Server.Managers
{
    /// <summary>Gameplay values shared by every fitted rider body for one mount appearance.</summary>
    public sealed class MountStatsDefinition
    {
        public string CommandKey { get; set; }
        public uint RequiredRiding { get; set; }
        public uint BaseRunBonus { get; set; }
        public double RidingRunBonusFactor { get; set; } = 0.5;
        public uint MaximumRunBonus { get; set; } = 300;
        // Zero retains the old unlimited-stamina riding behavior for existing configurations.
        public double MaximumStamina { get; set; }
        public double RunningStaminaPerSecond { get; set; }
        public double RestStaminaPerSecond { get; set; }

        public MountStatsDefinition Copy() => (MountStatsDefinition)MemberwiseClone();

        internal double ResumeStaminaThreshold => Math.Min(MaximumStamina, Math.Max(1, MaximumStamina * 0.1));

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(CommandKey) || CommandKey.Length > 100 || CommandKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
                throw new InvalidDataException("Invalid mount stats command key.");
            if (RequiredRiding > 10000 || BaseRunBonus > 1000 || MaximumRunBonus > 1000 ||
                !double.IsFinite(RidingRunBonusFactor) || RidingRunBonusFactor < 0 || RidingRunBonusFactor > 2 ||
                !double.IsFinite(MaximumStamina) || MaximumStamina < 0 || MaximumStamina > 100000 ||
                !double.IsFinite(RunningStaminaPerSecond) || RunningStaminaPerSecond < 0 || RunningStaminaPerSecond > 1000 ||
                !double.IsFinite(RestStaminaPerSecond) || RestStaminaPerSecond < 0 || RestStaminaPerSecond > 1000 ||
                MaximumStamina == 0 && (RunningStaminaPerSecond != 0 || RestStaminaPerSecond != 0))
                throw new InvalidDataException("Mount stats must contain finite, bounded gameplay values.");
        }

        internal uint RunContribution(uint riding)
        {
            var amount = BaseRunBonus + Math.Floor(riding * RidingRunBonusFactor);
            return (uint)Math.Min(amount, MaximumRunBonus);
        }

        internal double AdvanceStamina(double current, double elapsedSeconds, bool running, bool resting)
        {
            // Bounded catch-up prevents a clock jump or long world pause from producing an unbounded change.
            var elapsed = double.IsFinite(elapsedSeconds) ? Math.Clamp(elapsedSeconds, 0, 5) : 0;
            var stamina = double.IsFinite(current) ? Math.Clamp(current, 0, MaximumStamina) : 0;
            var delta = running ? -RunningStaminaPerSecond * elapsed : resting ? RestStaminaPerSecond * elapsed : 0;
            return Math.Clamp(stamina + delta, 0, MaximumStamina);
        }
    }
}
