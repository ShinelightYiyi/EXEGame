using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public class ProjectionTests
    {
        CombatBook data;
        Battle b;
        BattleLens lens;
        [SetUp] public void Init()
        {
            data=ScriptableObject.CreateInstance<CombatBook>();
            BookDefaults.Populate(data);
            b=new Run(data,27,true).Battle;
            lens=new BattleLens();
        }
        [TearDown] public void Dispose()=>Object.DestroyImmediate(data);

        [TestCase(0f)]
        [TestCase(1f)]
        [TestCase(1.25f)]
        public void SameRowAlignmentAndSafeOuterEdges(float strength)
        {
            data.feel.perspective=strength;
            data.feel.cameraPunch=2;
            data.feel.cameraFollow=2;
            b.Events.Add(new Feedback(Signal.Destroy,15,3));
            foreach(int direction in new[]{-1,1})
            {
                lens.Track(b,1,Vector2.one*(14*direction));
                Assert.Greater(lens.Magnification,1);
                float near=lens.Scale(635),far=lens.Scale(203);
                Assert.That(near/far,Is.EqualTo(1/(1-.236f*strength)).Within(.001f));
                float lastY=0;
                for(int row=0;row<4;row++)
                {
                    float height=lens.Ground(Ink.Pos(row*4,false)).y;
                    Assert.Greater(height,lastY+60);
                    lastY=height;
                    float x=0;
                    for(int col=0;col<8;col++)
                    {
                        var a=Ink.Pos(row*4+col%4,col>=4);
                        var pos=lens.Ground(a);
                        Assert.AreEqual(row*4+col%4,lens.Pick(pos,out bool enemy));
                        Assert.AreEqual(col>=4,enemy);
                        Assert.AreEqual(-1,lens.Pick(lens.Ground(new Vector2(800,a.y)),out _));
                        Assert.AreEqual(-1,lens.Pick(new Vector2(800,740),out _));
                        Assert.That(pos.y,Is.EqualTo(height).Within(.01f));
                        Assert.Less(lens.Ground(a,24).y,pos.y);
                        Assert.Greater(pos.x,x+55);
                        x=pos.x;
                    }
                }
                foreach(var point in new[]{new Vector2(170,203),new Vector2(1430,203),new Vector2(170,635),new Vector2(1430,635)})
                {
                    var corner=lens.Ground(point);
                    Assert.That(corner.x,Is.InRange(0f,1600f));
                    Assert.That(corner.y,Is.InRange(185f,630f));
                }
            }
        }

        [Test] public void FeedbackDecaysIndependentlyOfCombatAndRespectsZeroSettings()
        {
            var at=Ink.Pos(b.Player,false);
            b.Events.Add(new Feedback(Signal.Parry,b.Player));
            lens.Track(b,.016f,Vector2.zero);
            Assert.Greater(lens.Pulse,.9f);
            Assert.Greater(lens.Magnification,1);
            Assert.That(lens.Center,Is.EqualTo(lens.Ground(at,24)));
            b.Events.Clear();
            for(int i=0;i<60;i++)lens.Track(b,1f/60,Vector2.zero);
            Assert.That(lens.Pulse,Is.Zero);
            Assert.That(lens.Magnification,Is.EqualTo(1).Within(.0001f));
            data.feel.lensFx=data.feel.cameraFollow=data.feel.cameraPunch=0;
            b.Events.Add(new Feedback(Signal.Hurt,b.Player,17));
            lens.Track(b,.01f,Vector2.zero);
            Assert.AreEqual(0,lens.Intensity);
            Assert.AreEqual(1,lens.Magnification);
            Assert.AreEqual(Vector2.zero,lens.Horizon);
            Assert.AreEqual(0,b.Clock);
        }

        [Test] public void TrainingWarningRehearsesActualParryWithoutDamageOrMovingTarget()
        {
            int initialHp=b.Run.Hp;
            int cell=b.Foes[0].Cell;
            b.PracticeDodge();
            Assert.AreEqual(Board.Row(b.Player),b.Foes[0].Mask);
            for(int i=0;i<150;i++)b.Tick(1f/120);
            Assert.AreEqual(initialHp,b.Run.Hp);
            Assert.AreEqual(0,b.Run.Perfects);
            b.PracticeDodge();
            for(int i=0;i<102;i++)b.Tick(1f/120);
            b.Input(ActionKey.Dash,0,-1);
            for(int i=0;i<200;i++)b.Tick(1f/120);
            Assert.AreEqual(1,b.Run.Perfects);
            Assert.AreEqual(cell,b.Foes[0].Cell);
            Assert.AreEqual(0,b.Foes[0].Mask);
            Assert.AreEqual(initialHp,b.Run.Hp);
        }
    }
}
