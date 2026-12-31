using System;

namespace VoicemeeterMuteWidget
{
    /// <summary>One meter: a strip and the Voicemeeter level type (0 = pre-fader, 1 = post-fader).</summary>
    internal readonly struct LevelKey : IEquatable<LevelKey>
    {
        public int Strip { get; }
        public int Type { get; }

        public LevelKey(int strip, int type)
        {
            Strip = strip;
            Type = type;
        }

        public bool Equals(LevelKey other) => Strip == other.Strip && Type == other.Type;
        public override bool Equals(object obj) => obj is LevelKey k && Equals(k);
        public override int GetHashCode() => (Strip * 397) ^ Type;
    }

    internal static class LevelMeter
    {
        public const int PreFader = 0;
        public const int PostFader = 1;
        public const int PollIntervalMs = 33;       // about 30 frames per second
        public const double FloorDb = -60.0;
        public const double RedrawThreshold = 0.01; // 1 % of the microphone height

        /// <summary>
        /// Level channels of an input strip. Each hardware strip has 2 channels;
        /// after all hardware strips, each virtual strip has 8 channels.
        /// </summary>
        public static bool TryGetChannels(int voicemeeterType, int strip, out int first, out int count)
        {
            first = 0;
            count = 0;
            int hardware, virt;
            switch (voicemeeterType)
            {
                case 1: hardware = 2; virt = 1; break; // Voicemeeter Basic
                case 2: hardware = 3; virt = 2; break; // Voicemeeter Banana
                case 3: hardware = 5; virt = 3; break; // Voicemeeter Potato
                default: return false;
            }

            if (strip < 0 || strip >= hardware + virt) return false;
            if (strip < hardware)
            {
                first = strip * 2;
                count = 2;
            }
            else
            {
                first = hardware * 2 + (strip - hardware) * 8;
                count = 8;
            }
            return true;
        }

        public static double ToDecibels(float amplitude)
        {
            if (float.IsNaN(amplitude) || amplitude <= 0f) return double.NegativeInfinity;
            if (float.IsPositiveInfinity(amplitude)) return double.PositiveInfinity;
            return 20.0 * Math.Log10(amplitude);
        }

        /// <summary>Map -60 dB and below to 0, and 0 dB and above to 1.</summary>
        public static double ToFill(float amplitude)
        {
            double db = ToDecibels(amplitude);
            if (double.IsNegativeInfinity(db) || db <= FloorDb) return 0.0;
            if (db >= 0.0) return 1.0;
            return (db - FloorDb) / -FloorDb;
        }

        /// <summary>True if the displayed fill must be drawn again. End points always draw.</summary>
        public static bool ShouldRedraw(double drawn, double next)
        {
            if (drawn == next) return false;
            if (next <= 0.0 || next >= 1.0) return true;
            return Math.Abs(next - drawn) >= RedrawThreshold;
        }
    }

    /// <summary>Time-based smoothing: rises in about 30 ms and falls in about 250 ms.</summary>
    internal sealed class LevelSmoother
    {
        public const double AttackMs = 30.0;
        public const double ReleaseMs = 250.0;
        private const double Settle = 0.005;

        public double Value { get; private set; }

        public double Update(double target, double elapsedMs)
        {
            if (double.IsNaN(target) || target < 0.0) target = 0.0;
            if (target > 1.0) target = 1.0;
            if (double.IsNaN(elapsedMs) || elapsedMs <= 0.0) return Value;

            if (target > Value)
            {
                // Exponential rise: about 95 % of the difference after AttackMs.
                double next = Value + (target - Value) * (1.0 - Math.Exp(-3.0 * elapsedMs / AttackMs));
                Value = target - next <= Settle ? target : next;
            }
            else if (target < Value)
            {
                // Linear fall: a full microphone becomes empty in ReleaseMs.
                double next = Value - elapsedMs / ReleaseMs;
                Value = next <= target ? target : next;
            }
            return Value;
        }

        public void Reset() => Value = 0.0;
    }
}
