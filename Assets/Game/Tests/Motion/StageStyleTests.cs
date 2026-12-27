using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Neon.MotionLab.Tests
{
    public sealed class StageStyleTests
    {
        [Test]
        public void DefaultsCoverAllScenesAndEachExistingBuiltin()
        {
            var profiles=StageStyle.Defaults();
            var builtins=MotionDefaults.Create();
            var player=new MotionPlayer(builtins,false);
            var keys=new HashSet<StageScene>();
            Assert.AreEqual(6,profiles.Count);
            foreach(var p in profiles)
            {
                Assert.IsTrue(keys.Add(p.scene));
                Assert.IsNull(p.Error(player));
                Assert.AreEqual(builtins.Count,p.bindings.Count);
                foreach(var motion in builtins)Assert.AreEqual(motion.id,p.Id(motion.id));
            }
            profiles[0].bindings[0].id=MotionIds.Scene;
            Assert.AreEqual(MotionIds.Board,profiles[1].bindings[0].id);
        }

        [Test]
        public void DefaultStageReproducesPreviousWaveEntryAndFlight()
        {
            var s=new StageStyle();
            for(int side=0;side<2;side++)
            for(int row=0;row<4;row++)
            for(int frame=0;frame<100;frame++)
            {
                float t=frame/10f;
                float previous=2.2f*Mathf.Sin(t*1.45f+side*.52f)+.66f*Mathf.Sin(t*2.55f+row*.48f)-28;
                Assert.AreEqual(previous,s.Lift(t,row,side,new MotionFrame{Y=28},false),.00001f);
            }
            var point=new MotionFrame{Progress=.5f,Y=-33};
            Assert.AreEqual(new Vector2(50,-33),s.PointPath(Vector2.zero,new Vector2(100,0),point,false));
            s.pointSide=-15;s.pointHeight=48;
            Assert.AreEqual(new Vector2(35,-48),s.PointPath(Vector2.zero,new Vector2(100,0),point,false));
            Assert.AreEqual(new Vector2(100,0),s.PointPath(Vector2.zero,new Vector2(100,0),MotionFrame.Rest,false));
        }

        [Test]
        public void ReducedModeDisablesExcursionsEvenWithNonReducedFrames()
        {
            var s=new StageStyle{fragmentDensity=2.5f,bobAmplitude=10,pointSide=180,entryTravel=90};
            var f=new MotionFrame{Progress=.25f,Y=28,X=18};
            Assert.AreEqual(0,s.Lift(1,2,1,f,true));
            Assert.AreEqual(Vector2.one,s.PointPath(Vector2.zero,Vector2.one,f,true));
            Assert.AreEqual(0,s.Fragments(20,true));
            Assert.AreEqual(50,s.Fragments(20,false));
            Assert.AreEqual(64,s.Fragments(int.MaxValue,false));
            Assert.AreEqual(0,s.Fragments(-100,false));
            s.bobFrequency=0;
            Assert.AreEqual(-90,s.Lift(1,2,1,f,false));
        }

        [Test]
        public void CopyDoesNotShareBindingsOrChangeTargetKey()
        {
            var source=new StageStyle{scene=StageScene.Overpass,actorScale=1.15f};
            source.Find(MotionIds.Parry).id=MotionIds.Critical;
            var target=new StageStyle{scene=StageScene.Practice};
            target.CopyFrom(source,true,false);
            Assert.AreEqual(1.15f,target.actorScale);
            Assert.AreEqual(MotionIds.Parry,target.Id(MotionIds.Parry));
            source.actorScale=.8f;
            target.CopyFrom(source,false,true);
            source.Find(MotionIds.Parry).id=MotionIds.Board;
            Assert.AreEqual(MotionIds.Critical,target.Id(MotionIds.Parry));
            Assert.AreEqual(1.15f,target.actorScale);
            Assert.AreEqual(StageScene.Practice,target.scene);
            target.CopyFrom(source);
            Assert.AreEqual(.8f,target.actorScale);
            Assert.AreEqual(MotionIds.Board,target.Id(MotionIds.Parry));
            Assert.IsNull(target.Error());
        }

        [Test]
        public void InvalidNumbersAndColorsFailValidation()
        {
            Assert.NotNull(new StageStyle{actorScale=float.NaN}.Error());
            Assert.NotNull(new StageStyle{trailSeconds=0}.Error());
            Assert.NotNull(new StageStyle{impactGap=-.01f}.Error());
            Assert.NotNull(new StageStyle{bobAmplitude=float.PositiveInfinity}.Error());
            Assert.NotNull(new StageStyle{shakeLimit=6.1f}.Error());
            Assert.NotNull(new StageStyle{pointSide=-200}.Error());
            Assert.NotNull(new StageStyle{fragmentLength=3}.Error());
            Assert.NotNull(new StageStyle{heroColor=new Color(0,float.NaN,1)}.Error());
            Assert.NotNull(new StageStyle{scene=(StageScene)6}.Error());
        }

        [Test]
        public void DuplicateAndMissingSemanticsOnlyDisableTheirOwnOverrides()
        {
            var s=new StageStyle();
            s.Find(MotionIds.Result).id=MotionIds.Opening;
            s.bindings.Add(new StageBinding {semantic=MotionIds.Board,id=MotionIds.Scene});
            Assert.NotNull(s.Error());
            Assert.AreEqual(MotionIds.Board,s.Id(MotionIds.Board));
            Assert.AreEqual(MotionIds.Opening,s.Id(MotionIds.Result));
            s.bindings.RemoveAt(s.bindings.Count-1);
            s.Find(MotionIds.Draw).id="missing.id";
            Assert.NotNull(s.Error(new MotionPlayer(null,true)));
            s.Find(MotionIds.Draw).id="不合法";
            Assert.AreEqual(MotionIds.Draw,s.Id(MotionIds.Draw));
            s.bindings.Clear();
            Assert.NotNull(s.Error());
            Assert.AreEqual(MotionIds.Parry,s.Id(MotionIds.Parry));
        }

        [Test]
        public void MissingResourceKeepsIndependentRuntimeDefaults()
        {
            var player=new MotionPlayer(new[]{new MotionClip{id="my.arc"}},true);
            var stages=new StageStyles(null,player);
            var practice=stages[StageScene.Practice];
            practice.Find(MotionIds.Critical).id="my.arc";
            Assert.AreEqual("my.arc",practice.Id(MotionIds.Critical));
            Assert.AreEqual(MotionIds.Critical,stages[StageScene.Duel].Id(MotionIds.Critical));
            practice.Find(MotionIds.Critical).id="not.registered";
            Assert.AreEqual(MotionIds.Critical,practice.Id(MotionIds.Critical));
        }

        [Test]
        public void UnityAssetEditsAreLiveAndAmbiguousScenesSafelyFallBack()
        {
            var asset=ScriptableObject.CreateInstance<StageStyleLibrary>();
            try
            {
                var player=new MotionPlayer(null,true);
                var stages=new StageStyles(asset,player);
                Assert.IsNull(asset.Error(player));
                var bound=stages[StageScene.Summit];
                var profile=asset.Find(StageScene.Summit);
                Assert.AreSame(profile,bound);
                profile.actorScale=1.22f;
                Assert.AreEqual(1.22f,bound.actorScale);
                asset.styles.Reverse();
                Assert.AreSame(bound,stages[StageScene.Summit]);
                profile.actorScale=float.NaN;
                Assert.AreEqual(1,stages[StageScene.Summit].actorScale);
                profile.actorScale=1.22f;
                asset.styles.Add(new StageStyle{scene=StageScene.Summit});
                Assert.NotNull(asset.Error(player));
                Assert.AreEqual(1,stages[StageScene.Summit].actorScale);
                asset.styles.RemoveAll(s=>s.scene==StageScene.Summit);
                Assert.NotNull(asset.Error(player));
                Assert.AreEqual(1,stages[StageScene.Summit].actorScale);
            }
            finally{Object.DestroyImmediate(asset);}
        }
    }
}
