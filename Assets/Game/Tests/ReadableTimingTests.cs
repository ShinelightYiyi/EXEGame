using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class ReadableTimingTests
    {
        [Test] public void WhiteTimingAccountsForDelayAndActionRecovery()
        {
            var rules=new SignalRules{moveTicks=12,dashTicks=14};
            var u=new Unit(0,6,120);
            Assert.AreEqual(0,Playfield.EscapeMargin(u,rules,30,3,45));
            Assert.AreEqual(-1,Playfield.EscapeMargin(u,rules,31,3,45));
            u.Arrival=36;
            Assert.AreEqual(-3,Playfield.EscapeMargin(u,rules,30,3,45));
            u.Arrival=0;u.Lock=39;
            Assert.AreEqual(-6,Playfield.EscapeMargin(u,rules,30,3,45));
            u.Action=Act.Shot;
            Assert.AreEqual(0,Playfield.EscapeMargin(u,rules,30,3,45));
            rules.dashTicks=6;
            Assert.AreEqual(6,Playfield.EscapeMargin(u,rules,30,3,45));
            u.DashReady=38;
            Assert.AreEqual(1,Playfield.EscapeMargin(u,rules,30,3,45));
        }

        [Test] public void FocusTravelsFromOfferToItsTradeThenBackUp()
        {
            var nav=new MenuFocus();
            for(int i=0;i<3;i++)nav.Add(new Rect(91+i*482,209,451,430));
            nav.Add(new Rect(91,741,328,57));
            nav.Add(new Rect(1230,741,276,57));
            for(int i=0;i<3;i++)nav.Add(new Rect(91+i*482,656,451,56));
            for(int i=0;i<3;i++)
            {
                Assert.AreEqual(i+5,nav.Move(i,0,1));
                Assert.AreEqual(i,nav.Move(i+5,0,-1));
            }
            Assert.AreEqual(4,nav.Move(7,0,1));
            Assert.AreEqual(7,nav.Move(4,0,-1));
            Assert.AreEqual(2,nav.Move(0,-1,0));
            nav.Clear();Assert.AreEqual(0,nav.Move(9,1,0));
        }

        [Test] public void LastButtonCanBeDrawnBeforeItsLeftNeighbor()
        {
            var nav=new MenuFocus();
            foreach(int x in new[]{70,415,1304,656,975})nav.Add(new Rect(x,682,220,63));
            Assert.AreEqual(3,nav.Move(1,1,0));
            Assert.AreEqual(2,nav.Move(4,1,0));
            Assert.AreEqual(4,nav.Move(2,-1,0));
        }
    }
}
