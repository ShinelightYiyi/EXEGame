using System;

namespace Neon.Pulse
{
    // Measured on this screen only. No action IDs, inputs, address or session
    // object are kept, and no event is attributed to the network or to a guard.
    public readonly struct LinkSummary
    {
        public readonly int RttSamples, BufferMs, Stalls, LongestGapMs, Bursts, PeakAdvanceTicks;
        public readonly int MissedEdges, LateShots, Disconnects;
        readonly int median, p95, peak;
        public int MedianMs=>RttSamples>0?median:-1;
        public int P95Ms=>RttSamples>0?p95:-1;
        public int PeakMs=>RttSamples>0?peak:-1;
        public int SpreadMs=>RttSamples>1?p95-median:-1;

        internal LinkSummary(LinkHistory.Window w)
        {
            RttSamples=w.Count;
            median=w.Percentile(50);
            p95=w.Percentile(95);
            peak=w.Percentile(100);
            BufferMs=w.BufferMs;
            Stalls=w.Stalls;
            LongestGapMs=w.LongestGapMs;
            Bursts=w.Bursts;
            PeakAdvanceTicks=w.PeakAdvanceTicks;
            MissedEdges=w.MissedEdges;
            LateShots=w.LateShots;
            Disconnects=w.Disconnects;
        }
    }

    public sealed class LinkHistory
    {
        public const int StallMs=100, BurstTicks=6;
        readonly Window round=new(), match=new();
        public LinkSummary Round=>new(round);
        public LinkSummary Match=>new(match);

        // Six rounds of up to 85 seconds normally need at most 516 reads.
        // Fixed ring with a sorted companion keeps the most recent 1024 per
        // window. Inserts are at most once per second, snapshots are O(1).
        internal sealed class Window
        {
            const int Capacity=1024;
            readonly int[] values=new int[Capacity], sorted=new int[Capacity];
            int cursor;
            internal int Count, BufferMs, Stalls, LongestGapMs, Bursts, PeakAdvanceTicks;
            internal int MissedEdges, LateShots, Disconnects;

            internal void Clear()
            {
                Count=cursor=BufferMs=Stalls=LongestGapMs=Bursts=PeakAdvanceTicks=0;
                MissedEdges=LateShots=Disconnects=0;
            }

            internal void Sample(int ms)
            {
                if(Count==Capacity)
                {
                    int index=Array.BinarySearch(sorted,values[cursor]);
                    Count--;
                    Array.Copy(sorted,index+1,sorted,index,Count-index);
                }
                values[cursor]=ms;
                cursor=(cursor+1)%Capacity;
                int at=Count++;
                while(at>0 && sorted[at-1]>ms)
                {
                    sorted[at]=sorted[at-1];
                    at--;
                }
                sorted[at]=ms;
            }

            internal int Percentile(int p)=>Count>0?sorted[(Count*p+99)/100-1]:-1;

            internal void Progress(int ticks,int gapMs,bool newStall)
            {
                LongestGapMs=Math.Max(LongestGapMs,gapMs);
                PeakAdvanceTicks=Math.Max(PeakAdvanceTicks,ticks);
                if(newStall)Stalls++;
                if(ticks>=BurstTicks)Bursts++;
            }
        }

        int matchNumber, roundNumber, lastTick;
        double advancedAt, lastTime, nextSample;
        bool live, stalled;

        // Also call when switching rooms, whose match numbers restart at 1.
        public void Reset()
        {
            match.Clear();round.Clear();
            matchNumber=roundNumber=lastTick=0;
            advancedAt=lastTime=nextSample=0;
            live=stalled=false;
        }

        static int Increase(ref int seen,int current)
        {
            if(current<=seen)return 0;
            int delta=current-seen;
            seen=current;
            return delta;
        }

        // Call once after Pump, even on the frame that finishes a round.
        // now is a local monotonic clock in seconds, not a clamped frame delta.
        public void Observe(double now,int matchNo,int roundNo,bool fighting,int tick,
            int rttMs,int bufferMs,int missedEdges,int lateShots,int disconnects)
        {
            if(matchNo<=0 || roundNo<=0 || matchNo<matchNumber || now<0 ||
                double.IsNaN(now) || double.IsInfinity(now))return;
            if(matchNo!=matchNumber)
            {
                Reset();matchNumber=matchNo;
            }
            if(roundNo<roundNumber || now<lastTime)return;
            lastTime=now;
            if(roundNo!=roundNumber)
            {
                round.Clear();roundNumber=roundNo;
                nextSample=0;live=false;
            }

            // Session values are cumulative across rounds. A repeated ack or a
            // stale smaller value after reconnect must not count a loss twice.
            round.MissedEdges+=Increase(ref match.MissedEdges,missedEdges);
            round.LateShots+=Increase(ref match.LateShots,lateShots);
            int lost=Increase(ref match.Disconnects,disconnects);
            round.Disconnects+=lost;
            if(lost>0 || tick<lastTick || tick<0)live=false;

            // A scoring batch may advance the final ticks and change phase in
            // a single pump. Never include time spent in result or recovery UI.
            if(live && (fighting || tick>lastTick))
            {
                int ticks=tick-lastTick;
                int gap=(int)Math.Min(int.MaxValue,(now-advancedAt)*1000+1e-6);
                bool crossing=!stalled && gap>=StallMs;
                round.Progress(ticks,gap,crossing);
                match.Progress(ticks,gap,crossing);
                if(crossing)stalled=true;
            }
            if(!fighting || tick<0){live=false;return;}
            if(!live || tick>lastTick)
            {
                advancedAt=now;
                stalled=false;
            }
            live=true;
            lastTick=tick;
            round.BufferMs=Math.Max(round.BufferMs,bufferMs);
            match.BufferMs=Math.Max(match.BufferMs,bufferMs);
            // Snapshot the current RTT, not every draw of the same heartbeat.
            if(rttMs>=0 && now>=nextSample)
            {
                round.Sample(rttMs);
                match.Sample(rttMs);
                nextSample=now+1;
            }
        }
    }
}
