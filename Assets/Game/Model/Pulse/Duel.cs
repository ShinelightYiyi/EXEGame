namespace Neon.Pulse
{
    public sealed partial class Fight
    {
        public const int ClaimQuietTicks=8*Hz, ClaimPreviewTicks=Hz, ClaimWindowTicks=4*Hz, ClaimHoldTicks=96;

        void FinishTick()
        {
            if(Training)return;
            bool left=false,right=false;
            foreach(var u in Units)if(u.Alive)
            {
                if(u.Side==0)left=true;else right=true;
            }
            if(!left||!right)Winner=left?0:right?1:2;
            else if(Duel)
            {
                if(Tick>=RoundTicks)
                {
                    TargetAt=-1;
                    long diff=(long)A.Hp*B.Max-(long)B.Hp*A.Max;
                    if(diff!=0)Winner=diff>0?0:1;
                    else if(Tick>=RoundTicks+Hz*10)Winner=2;
                    return;
                }
                if(TargetAt<0 && Tick-quietSince>=ClaimQuietTicks)
                {
                    TargetCell=Board.At(3,Next(4));
                    TargetAt=Tick+ClaimPreviewTicks;
                    foreach(var u in Units){u.GroundTicks=0;u.Claimed=false;}
                }
                if(TargetAt<0||Tick<TargetAt)return;
                if(Tick-TargetAt>=ClaimWindowTicks)
                {
                    quietSince=Tick;TargetAt=-1;return;
                }
                foreach(var u in Units)if(!u.Claimed)
                {
                    if(u.HitAt==Tick||u.Cell!=TargetCell){u.GroundTicks=0;continue;}
                    if(++u.GroundTicks<ClaimHoldTicks)continue;
                    u.Claimed=true;Point(u);Emit(PulseEvent.Claim,u);
                }
            }
        }
    }
}
