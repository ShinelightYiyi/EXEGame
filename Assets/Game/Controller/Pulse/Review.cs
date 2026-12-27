using System;
using System.Collections.Generic;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        readonly List<byte> roundInputs=new(4096);
        DuelReplay review;
        Fight report;
        float tailWait;

        void ClearReview()
        {
            d.Reviewing=d.FreezeReplay=d.CanReplay=false;
            report=null;review=null;
            roundInputs.Clear();
        }
        void Replay()=>WatchRound(false);
        void WatchRound(bool whole)
        {
            if(d.Reviewing||!d.CanReplay||d.Fight==null)return;
            if(d.Mode==Mode.Network&&(net.LocalRematch||net.RematchLocked))
            {
                Message("已确认复赛，取消后可回看");return;
            }
            report=d.Fight;
            d.ReplayEnd=d.Mode==Mode.Network?net.ReplayTicks:d.PlayingDuel?roundInputs.Count/2:d.Trip.Tape.Count;
            if(d.ReplayEnd<=0){report=null;return;}
            if(!d.PlayingDuel){d.Mode=Mode.Playback;d.Side=0;}
            d.Reviewing=true;d.FreezeReplay=false;d.ReplayRate=whole?1:.8f;
            SeekReplay(whole?0:d.ReplayEnd-3*Fight.Hz);
        }
        void SeekReplay(int tick)
        {
            if(!d.Reviewing)return;
            tick=Math.Max(0,Math.Min(d.ReplayEnd-1,tick));
            Fight replay;
            if(d.Mode==Mode.Playback)replay=d.Trip.Rebuild(tick);
            else
            {
                if(d.Mode==Mode.Network)review=net.OpenReplay(tick);
                else
                {
                    var copy=new Fight(d.Book,roundSeed,true);
                    int start=d.Round%2==1?5:9;
                    copy.AddHero(0,start,d.Main);copy.AddHero(1,start,d.Rival);
                    review=DuelReplay.FromLocal(copy,roundInputs.ToArray(),tick);
                }
                if(review==null){EndReplay();Message("没有可用的回看记录");return;}
                replay=review.Fight;
            }
            tailWait=0;
            StartField(replay,true);
        }
        void AdvanceReplay(float dt)
        {
            if(d.FreezeReplay)return;
            var f=d.Fight;
            if(f.Tick>=d.ReplayEnd||f.Ended)
            {
                tailWait+=dt;
                if(tailWait>.42f)EndReplay();
                return;
            }
            accumulator+=dt*Fight.Hz*d.ReplayRate;
            while(accumulator>=1&&f.Tick<d.ReplayEnd&&!f.Ended)
            {
                accumulator--;
                if(review!=null)
                {
                    if(!review.Step()){EndReplay();return;}
                }
                else
                {
                    Order.Decode(d.Trip.Tape[f.Tick],out var action);
                    f.Step(action);
                }
                Present(f);
            }
        }
        void EndReplay()
        {
            if(!d.Reviewing)return;
            if(d.Mode==Mode.Playback)d.Mode=Mode.Journey;
            d.Fight=report;
            report=null;review=null;d.FreezeReplay=d.Reviewing=false;
            d.Inspect=false;d.HeldCard=-1;accumulator=hitStop=0;
            Switch(Panel.Result);
        }
    }
}
