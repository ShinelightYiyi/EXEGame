namespace Neon.Pulse
{
    public sealed partial class Fight
    {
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
                if(TargetAt<0 && Tick-quietSince>=8*Hz)
                {
                    TargetCell=Board.At(3,Next(4));
                    TargetAt=Tick+Hz;
                    foreach(var u in Units){u.GroundTicks=0;u.Claimed=false;}
                }
                if(TargetAt<0||Tick<TargetAt)return;
                if(Tick-TargetAt>=4*Hz)
                {
                    quietSince=Tick;TargetAt=-1;return;
                }
                foreach(var u in Units)if(!u.Claimed)
                {
                    if(u.HitAt==Tick||u.Cell!=TargetCell){u.GroundTicks=0;continue;}
                    if(++u.GroundTicks<96)continue;
                    u.Claimed=true;Point(u);Emit(PulseEvent.Claim,u);
                }
            }
        }
    }
}
