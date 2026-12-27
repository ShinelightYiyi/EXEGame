using Neon.Pulse;
using NUnit.Framework;

namespace Neon.Tests
{
    public sealed class LinkHistoryTests
    {
        LinkHistory history;

        [SetUp] public void Setup()=>history=new LinkHistory();

        void Pump(double now,int tick,int rtt=15,bool live=true,int round=1,int match=1,
            int edges=0,int shots=0,int losses=0,int buffer=25)
            =>history.Observe(now,match,round,live,tick,rtt,buffer,edges,shots,losses);

        [Test] public void TimeSamplesIgnoreDrawRateUnknownRttAndNonCombatPhases()
        {
            Assert.AreEqual(-1,default(LinkSummary).MedianMs);
            Pump(0,0,800,false);
            Pump(1,0,-1);
            Assert.AreEqual(0,history.Match.RttSamples);
            Assert.AreEqual(-1,history.Match.SpreadMs);
            Pump(2,1,0);
            for(int i=1;i<500;i++)Pump(2+i*.001,1+i/8,200);
            Assert.AreEqual(1,history.Round.RttSamples);
            Assert.AreEqual(0,history.Round.MedianMs);
            Assert.AreEqual(-1,history.Round.SpreadMs);
            Pump(3,120,25);
            Pump(4,240,55);
            Pump(5,360,10);
            Pump(6,480,15);
            Pump(7,481,700,false);
            Pump(20,481,800,false);
            var r=history.Round;
            Assert.AreEqual(5,r.RttSamples);
            Assert.AreEqual(15,r.MedianMs);
            Assert.AreEqual(55,r.PeakMs);
            Assert.AreEqual(55,r.P95Ms);
            Assert.AreEqual(40,r.SpreadMs);
        }

        [Test] public void DelayedProgressCountsOneContinuousStallAndCapturesScoringBatch()
        {
            Pump(0,0);
            Pump(.033,4);
            Pump(.066,8);
            Pump(.1659,8);
            Assert.AreEqual(0,history.Match.Stalls);
            Assert.AreEqual(0,history.Match.Bursts);
            Pump(.166,8);
            Pump(.245,8);
            Assert.AreEqual(1,history.Match.Stalls);
            Pump(.256,14);
            Pump(.375,28,live:false,edges:1,shots:3);
            Pump(30,28,live:false,edges:1,shots:3);
            var r=history.Round;
            Assert.AreEqual(2,r.Stalls);
            Assert.AreEqual(190,r.LongestGapMs);
            Assert.AreEqual(2,r.Bursts);
            Assert.AreEqual(14,r.PeakAdvanceTicks);
            Assert.AreEqual(1,r.MissedEdges);
            Assert.AreEqual(3,r.LateShots);
        }

        [Test] public void ReconnectionAndRebuiltFightDoNotCreatePhantomStallOrBurst()
        {
            Pump(1,120,40,edges:3,shots:2);
            Pump(1.04,124,40,edges:3,shots:2);
            Pump(2,124,-1,false,edges:3,shots:2,losses:1);
            Pump(5,520,90,false,edges:2,shots:1,losses:1);
            Pump(7,520,75,edges:3,shots:2,losses:1,buffer:98);
            Pump(7.02,522,80,edges:3,shots:2,losses:1,buffer:98);
            var m=history.Match;
            Assert.AreEqual(0,m.Stalls);
            Assert.AreEqual(0,m.Bursts);
            Assert.AreEqual(40,m.LongestGapMs);
            Assert.AreEqual(4,m.PeakAdvanceTicks);
            Assert.AreEqual(98,m.BufferMs);
            Assert.AreEqual(75,m.PeakMs);
            Assert.AreEqual(2,m.RttSamples);
            Assert.AreEqual(3,m.MissedEdges);
            Assert.AreEqual(2,m.LateShots);
            Assert.AreEqual(1,m.Disconnects);
            Assert.AreEqual(1,history.Round.Disconnects);
        }

        [Test] public void NewRoundResetsTheRoundOnlyAndNeverAddsCumulativeValuesTwice()
        {
            Pump(0,0,45,buffer:70);
            Pump(.125,15,45,edges:2,shots:5,buffer:70);
            Pump(.133,16,45,false,edges:2,shots:5);
            var saved=history.Round;
            Pump(16,0,800,false,round:2,edges:2,shots:5);
            Assert.AreEqual(0,history.Round.RttSamples);
            Pump(19,0,20,round:2,edges:2,shots:5);
            Pump(19.02,2,20,round:2,edges:3,shots:7);
            Pump(19.04,4,20,round:2,edges:3,shots:7);
            Assert.AreEqual(1,history.Round.MissedEdges);
            Assert.AreEqual(2,history.Round.LateShots);
            Assert.AreEqual(0,history.Round.Stalls);
            Assert.AreEqual(0,history.Round.Bursts);
            Assert.AreEqual(20,history.Round.PeakMs);
            Assert.AreEqual(25,history.Round.BufferMs);
            Assert.AreEqual(3,history.Match.MissedEdges);
            Assert.AreEqual(7,history.Match.LateShots);
            Assert.AreEqual(1,history.Match.Stalls);
            Assert.AreEqual(1,history.Match.Bursts);
            Assert.AreEqual(70,history.Match.BufferMs);
            Assert.AreEqual(2,history.Match.RttSamples);
            Assert.AreEqual(45,saved.PeakMs);
            Assert.AreEqual(2,saved.MissedEdges);
        }

        [Test] public void ARematchDropsOldCountersAndResetAllowsReusingRoomNumbers()
        {
            Pump(0,20,70,edges:3,shots:4,losses:1);
            Pump(1,20,70,edges:3,shots:4,losses:2,live:false);
            Assert.AreEqual(2,history.Match.Disconnects);
            Pump(2,0,-1,false,match:2);
            Pump(3,0,10,match:2);
            Pump(4,25,999,match:1,edges:8,shots:8,losses:2);
            Assert.AreEqual(0,history.Match.MissedEdges);
            Assert.AreEqual(0,history.Match.LateShots);
            Assert.AreEqual(0,history.Match.Disconnects);
            Assert.AreEqual(10,history.Match.PeakMs);
            history.Reset();
            Assert.AreEqual(0,history.Match.RttSamples);
            Assert.AreEqual(-1,history.Round.P95Ms);
            Pump(0,0,15);
            Assert.AreEqual(15,history.Match.PeakMs);
        }

        [Test] public void InvalidTimeAndTickRollbackNeverTurnIntoLongGaps()
        {
            Pump(10,60);
            Pump(double.NaN,65,999,edges:4);
            Pump(double.PositiveInfinity,90,999);
            Pump(9,50,999);
            Pump(10.05,55);
            Pump(10.07,57);
            Assert.AreEqual(2,history.Match.PeakAdvanceTicks);
            Assert.AreEqual(20,history.Match.LongestGapMs);
            Assert.AreEqual(1,history.Match.RttSamples);
            Assert.AreEqual(0,history.Match.MissedEdges);
        }

        [Test] public void BoundMemoryAndKeepMedianTailAndPeakDistinct()
        {
            for(int i=0;i<2048;i++)Pump(i,i,2047-i);
            var s=history.Match;
            Assert.AreEqual(1024,s.RttSamples);
            Assert.AreEqual(511,s.MedianMs);
            Assert.AreEqual(972,s.P95Ms);
            Assert.AreEqual(461,s.SpreadMs);
            Assert.AreEqual(1023,s.PeakMs);
            for(int i=2048;i<3072;i++)Pump(i,i,15);
            Assert.AreEqual(15,history.Match.MedianMs);
            Assert.AreEqual(0,history.Match.SpreadMs);
            Assert.AreEqual(15,history.Match.PeakMs);
        }
    }
}
