using System;

namespace Neon
{
    public enum AttackKind { None, Basic, Red, White, Blue, Grey }
    public enum ChargeRule { None, Hit, Absorb, Boost, BlockMove }

    // All times use integer simulation ticks. Change these on the rules asset, not in presentation code.
    [Serializable]
    public sealed class SignalRules
    {
        public const int Hz = 120;
        public int maxPoints = 5, startPoints = 1, hitsPerPoint = 3, ultMax = 6, chargeCap = 2;
        public int guardTicks = 24, perfectTicks = 12, missRecovery = 18, guardRecovery = 15, perfectRecovery = 4;
        public int reduction = 60, pointCooldown = 72, switchWindow = 96, switchCooldown = 144;
        public int dodgeWindow = 12, dodgeBonus = 72;
        public int moveTicks = 12, repeatTicks = 18, bufferTicks = 12, dashTicks = 12, dashDistance = 2, dashCooldown = 108;
        public int[] bladeTicks = { 30, 27, 39 };
        public int[] bladeDamage = { 9, 11, 18 };
        public int comboWindow = 90, shotTicks = 33, shotInterval = 42, shotDamage = 6;
        public int skillCancel = 6, guardCancel = 10, finisherExtra = 12;
        public int refillTicks = 12, shuffleTicks = 72, swapTicks = 24, swapCooldown = 360;
    }
}
