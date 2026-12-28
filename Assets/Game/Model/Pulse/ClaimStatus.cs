using System;

namespace Neon.Pulse
{
    /// <summary>Read-only snapshot after the current duel tick has resolved.</summary>
    public readonly struct ClaimStatus
    {
        // Active includes the preview. Claimed records settlement, not whether
        // the unit had space for a point when that settlement happened.
        public readonly bool Active, Preview, OnCell, Holding, Claimed, Full, Interrupted, TooLate;
        public readonly int Cell, Row, StartsIn, Remaining, Available, Need;
        public readonly float Progress, Window;

        public ClaimStatus(Fight f,Unit hero)
        {
            this=default;
            // The knockout path can leave TargetAt set. GroundTicks and Claimed
            // can also survive expiry, until the next target is announced.
            if(f==null || !f.Duel || f.Training || f.Ended || f.Overtime || f.TargetAt<0 ||
               hero==null || !hero.Alive || (uint)hero.Id>=f.Units.Count || f.Units[hero.Id]!=hero)return;

            Active=true;
            Cell=f.TargetCell;
            Row=Board.Y(Cell)+1;
            OnCell=hero.Cell==Cell;
            Full=hero.Sp>=f.Rules.maxPoints;
            StartsIn=Math.Max(0,f.TargetAt-f.Tick);
            Preview=StartsIn>0;

            // TargetAt itself scores, but expiry and overtime do not. The
            // current tick is already reflected in GroundTicks. Remaining
            // includes the warning, Available only counts future scoring ticks.
            int last=Math.Min(f.TargetAt+Fight.ClaimWindowTicks,Fight.RoundTicks)-1;
            Remaining=Math.Max(0,last-f.Tick);
            Available=Math.Max(0,last-Math.Max(f.Tick,f.TargetAt-1));
            Window=Preview?StartsIn/(float)Fight.ClaimPreviewTicks:Available/(float)Fight.ClaimWindowTicks;

            Claimed=hero.Claimed;
            Interrupted=!Preview && !Claimed && OnCell && hero.HitAt==f.Tick;
            Holding=!Preview && !Claimed && OnCell && hero.GroundTicks>0;
            Need=Math.Max(0,Fight.ClaimHoldTicks-hero.GroundTicks);
            Progress=(Fight.ClaimHoldTicks-Need)/(float)Fight.ClaimHoldTicks;
            // Deliberately optimistic: no prediction of routes or future hits.
            TooLate=!Claimed && Available<Need;
        }
    }
}
