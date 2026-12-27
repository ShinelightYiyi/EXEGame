using System;
using System.Collections.Generic;
using UnityEngine;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        readonly List<byte> roundInputs=new(4096);
        DuelReplay review;
        Fight report;
        WeakReference<Fight> indexedReport;
        float tailWait;
        bool silentSeek;
        Panel reviewReturn;

        void ClearReview()
        {
            d.Reviewing=d.FreezeReplay=d.CanReplay=false;
            report=null;review=null;indexedReport=null;
            roundInputs.Clear();d.Moments.Reset();
        }
        void Replay()=>WatchRound(false);

        // A recovered guest may have silently replayed a missing range of ticks.
        // LastRecordedTick alone cannot tell whether the middle is complete.
        // Use a private cursor once on entry, never during play, redraw or seek.
        bool PrepareReviewMoments()
        {
            if(d.Mode!=Mode.Network)return true;
            if(net.DisconnectCount==0 && d.Moments.LastRecordedTick==d.ReplayEnd)return true;
            if(indexedReport!=null && indexedReport.TryGetTarget(out var indexed) &&
                ReferenceEquals(indexed,report))return true;
            var copy=net.OpenReplay(0);
            if(copy==null || copy.EndTick!=d.ReplayEnd || copy.Fight.Tick!=0 ||
                ReferenceEquals(copy.Fight,report))return false;

            d.Moments.Reset(d.Side);
            // No Present, audio, controls or key inference. Network events are
            // indexed with the same evidence as the live display.
            while(copy.Step())d.Moments.Record(copy.Fight);
            if(copy.Fight.Tick!=d.ReplayEnd)return false;
            indexedReport=new WeakReference<Fight>(report);
            return true;
        }
        void WatchRound(bool whole)
        {
            if(d.Reviewing||!d.CanReplay||d.Fight==null)return;
            if(d.Mode==Mode.Network&&(net.LocalRematch||net.RematchLocked))
            {
                Message("已确认复赛，取消后可回看");return;
            }
            reviewReturn=d.Page==Panel.Recap?Panel.Recap:Panel.Result;
            report=d.Fight;
            d.ReplayEnd=d.Mode==Mode.Network?net.ReplayTicks:d.PlayingDuel?roundInputs.Count/2:d.Trip.Tape.Count;
            if(d.ReplayEnd<=0){report=null;return;}
            if(!PrepareReviewMoments()){report=null;Message("回看记录不完整");return;}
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
        // Rebuild through the previous tick, then present exactly the chosen
        // tick once. No audio backlog or second record of an existing event.
        public bool FocusReplay(int tick)
        {
            if(!d.Reviewing||tick<0||tick>d.ReplayEnd)return false;
            SeekReplay(Math.Max(0,tick-1));
            if(!d.Reviewing)return false;
            silentSeek=true;
            try
            {
                d.FreezeReplay=false;
                if(tick>0)AdvanceReplay(1.001f/(Fight.Hz*d.ReplayRate));
                d.FreezeReplay=true;accumulator=tailWait=0;
                return d.Fight.Tick==tick;
            }
            finally{silentSeek=false;}
        }
        void MoveMoment(bool next)
        {
            int t=next?d.Moments.NextTick(d.Fight.Tick):d.Moments.PreviousTick(d.Fight.Tick);
            if(t>=0)FocusReplay(t);
            else Message(next?"已经是最后一个关键时刻":"已到最早记录的关键时刻",.85f);
        }
        void ReplayClick(float x)
        {
            int tick=Mathf.RoundToInt(Mathf.InverseLerp(70,1530,x)*d.ReplayEnd);
            int closest=tick;
            float distance=12;
            for(int i=0;i<d.Moments.Count;i++)
            {
                var m=d.Moments[i];
                float offset=Mathf.Abs(70+1460f*m.Tick/d.ReplayEnd-x);
                if(offset<distance){distance=offset;closest=m.Tick;}
            }
            FocusReplay(closest);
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
            Switch(reviewReturn);
        }
    }
}
