using System.Collections;
using Neon.Pulse;
using Neon.MotionLab;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class ResponseMenuTests
    {
        [Test] public void DeviceMixDoesNotAffectDuelTimingOrTheRuleBook()
        {
            var b=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(b);
            try
            {
                var mix=new ImpactMix();var loop=new ResponseLoop(b);
                string original=JsonUtility.ToJson(b);
                while(loop.Fight.Tick<165)loop.Step();
                var hit=loop.Fight.Events.Find(x=>x.Kind==PulseEvent.Damage);
                Assert.AreEqual(18,hit.Value);
                Assert.AreEqual(.04f,mix.Pause(hit,loop.Fight,false),.0001f);
                mix[4]=100;
                Assert.AreEqual(.06f,mix.Pause(hit,loop.Fight,false),.0001f);
                Assert.Zero(mix.Pause(hit,loop.Fight,true));
                Assert.Zero(mix.Pause(hit,new Fight(b,1,true),false));
                mix[4]=-1;mix[3]=0;
                Assert.Zero(mix.Pause(hit,loop.Fight,false));
                Assert.Zero(mix.Fragments(64));
                mix.Preset(2);Assert.AreEqual(64,mix.Fragments(60));
                Assert.AreEqual(original,JsonUtility.ToJson(b));
            }
            finally{Object.DestroyImmediate(b);}
        }

        [UnityTest] public IEnumerator PreviewCancelApplyAndABLeaveThePausedBattleIntact()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;g.SetBindings(null);
            var d=g.Data;
            g.Preview(null);g.Update(.06f);
            var live=d.Fight;
            int tick=live.Tick;
            string book=JsonUtility.ToJson(d.Book);
            g.Back();g.Activate(3);
            Assert.AreEqual(Panel.Settings,d.Page);
            d.Effects.Preset(1);g.Activate(6);
            Assert.AreEqual(Panel.Response,d.Page);
            g.Activate(6);Assert.Zero(d.DraftEffects[0]);
            g.Activate(9);Assert.True(d.ReferenceEffects);
            g.Update(.08f);
            Assert.Greater(d.ResponseTick,0);Assert.AreEqual(4,d.Effects[0]);
            g.Back();
            Assert.AreEqual(4,d.Effects[0]);Assert.False(d.ReferenceEffects);
            g.Activate(6);g.Activate(8);
            for(int i=0;i<80;i++)g.Update(.08f);
            Assert.GreaterOrEqual(d.Cycles,2);
            Assert.AreEqual(4,d.Effects[0]);g.Activate(11);
            Assert.AreEqual(5,d.Effects[0]);
            Assert.AreEqual(Panel.Settings,d.Page);
            g.Back();g.Back();
            Assert.AreEqual(Panel.Field,d.Page);
            Assert.AreSame(live,d.Fight);Assert.AreEqual(tick,live.Tick);
            Assert.AreEqual(book,JsonUtility.ToJson(d.Book));
        }

        [UnityTest] public IEnumerator SeekingAPerfectGuardDoesNotConsumeTheMotionPool()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;g.SetRunSlot(new MemoryRunSlot());
            var d=g.Data;
            void Reach(Panel p)
            {
                for(int i=0;i<400&&(g.Busy||d.Page!=p);i++)g.Update(.08f);
                Assert.AreEqual(p,d.Page);
            }
            g.Activate(0);Reach(Panel.Presets);
            d.SeedInput="24";g.Activate(0);Reach(Panel.Briefing);
            var pilot=new Pilot(435,2);
            g.TestPilot=f=>pilot.Think(f,f.A);
            g.Activate(0);Reach(Panel.Recap);g.TestPilot=null;
            int tick=-1;
            for(int i=0;i<d.Moments.Count;i++)
                if(d.Moments[i].Kind==PulseEvent.Perfect){tick=d.Moments[i].Tick;break;}
            Assert.Greater(tick,0);
            g.Activate(2);
            int witness=g.Animations.Play(MotionIds.Parry);
            Assert.Greater(witness,0);
            for(int n=0;n<180;n++)
            {
                Assert.True(g.FocusReplay(tick));
                Assert.True(d.FreezeReplay);
            }
            Assert.True(g.Animations.IsPlaying(witness));
            Assert.Greater(g.Animations.Play(MotionIds.Parry),0);
            Assert.AreEqual(tick,d.Fight.Tick);
            Assert.True(d.Fight.Events.Exists(x=>x.Kind==PulseEvent.Perfect));
        }
    }
}
