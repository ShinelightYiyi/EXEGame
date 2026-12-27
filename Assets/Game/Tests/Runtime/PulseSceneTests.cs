using System.Collections;
using Neon.Pulse;
using Neon.MotionLab;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class PulseSceneTests
    {
        static IEnumerator Wait(PulseGame game,Panel page)
        {
            float deadline=Time.realtimeSinceStartup+4;
            while((game.Data.Page!=page||game.Busy)&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.AreEqual(page,game.Data.Page);
            Assert.IsFalse(game.Busy);
        }
        [UnityTest] public IEnumerator LiveScenePresentsNewRulesAndBothPreviews()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var host=Object.FindFirstObjectByType<RelayController>();
            var g=host.PulseGame;
            Assert.NotNull(g);Assert.AreEqual(Panel.Home,g.Data.Page);
            Assert.AreSame(Resources.Load<CombatBook>("Neon/SignalBook"),g.Data.Book);
            Assert.Greater(host.GetComponent<MeshFilter>().sharedMesh.vertexCount,800);
            LabBridge.PreviewSignal("arc");
            Assert.AreEqual(Panel.Field,g.Data.Page);
            Assert.AreEqual(StageScene.Practice,g.BoardView.Style.scene);
            var styles=Resources.Load<StageStyleLibrary>(StageStyleLibrary.ResourcePath);
            Assert.NotNull(styles);
            Assert.AreSame(styles.Find(StageScene.Practice),g.BoardView.Style);
            Assert.IsNull(styles.Error(g.Animations));
            int play=g.BoardView.PlayCue(MotionIds.Parry);
            Assert.True(g.Animations.IsPlaying(play));
            Assert.Greater(g.BoardView.CueDuration(MotionIds.Parry),0);
            g.Animations.Skip(play);
            Assert.True(g.Animations.Sample(play).Done);
            float stop=Time.realtimeSinceStartup+4;
            while(g.Data.Fight.Tick<57&&Time.realtimeSinceStartup<stop)yield return null;
            Assert.AreEqual(26,g.Data.Player.Stats.Damage);
            LabBridge.PreviewSignal("ultimate_3");
            Assert.AreEqual(2,g.Data.Fight.Pending.Count);
            Assert.AreEqual(AttackKind.White,g.Data.Fight.Pending[1].Kind);
            LabBridge.ExitSignal();Assert.AreEqual(Panel.Home,g.Data.Page);
        }
        [UnityTest] public IEnumerator RealInputEdgesReachNewController()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var game=Object.FindFirstObjectByType<RelayController>().PulseGame;
#if UNITY_EDITOR
            var original=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var keyboard=InputSystem.AddDevice<Keyboard>();
            var mode=InputSystem.settings.updateMode;
            try
            {
                InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
                InputSystem.EnableDevice(keyboard);keyboard.MakeCurrent();
                game.Focus(true);LabBridge.PreviewSignal(null);
                yield return null;
                // Process the queued device events at known simulation boundaries.
                void Send(KeyboardState state)
                {
                    InputSystem.QueueStateEvent(keyboard,state);
                    InputSystem.Update();
                }
                Send(new KeyboardState(Key.S));
                Assert.True(keyboard.sKey.isPressed,$"enabled={keyboard.enabled} value={keyboard.sKey.ReadValue()}");
                game.Update(1f/60);
                Send(new KeyboardState());
                for(int i=0;i<8;i++){game.Update(1f/60);InputSystem.Update();}
                Assert.AreEqual(10,game.Data.Player.Cell);
                // Exercise even a short tap, with press and release in one input update.
                _=keyboard.fKey.wasPressedThisFrame;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.F));
                Send(new KeyboardState());
                var command=Act.Idle;
                game.Driver=g=>command=g.PendingInput.Key;
                bool edge=keyboard.fKey.wasPressedThisFrame;
                game.Update(1f/60);
                game.Driver=null;
                Send(new KeyboardState());
                int time=game.Data.Player.LastGuard;
                Assert.Greater(time,0,$"edge={edge} cmd={command} tick={game.Data.Fight.Tick} arrival={game.Data.Player.Arrival} ready={game.Data.Player.GuardReady} focus={game.HasFocus}");
                yield return null;
                Assert.AreEqual(time,game.Data.Player.LastGuard);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);LabBridge.ExitSignal();
                InputSystem.settings.updateMode=mode;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode=original;
#endif
            }
        }
        [UnityTest] public IEnumerator SavedJourneyResumesWithOpeningAndSurvivesCancelledReplacement()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;
            var slot=new MemoryRunSlot();
            g.SetRunSlot(slot);
            g.Activate(0);yield return Wait(g,Panel.Presets);
            g.Data.SeedInput="7";g.Activate(0);yield return Wait(g,Panel.Briefing);
            g.Activate(1);
            string json=slot.Data;
            Assert.IsNotEmpty(json);
            g.Activate(0);yield return Wait(g,Panel.Field);
            g.Back();g.Activate(5);yield return Wait(g,Panel.Home);
            g.SetRunSlot(new MemoryRunSlot{Data=json});
            Assert.IsTrue(g.Data.HasSlot);Assert.IsNotNull(g.Data.Saved);
            g.Activate(0);yield return Wait(g,Panel.Resume);
            g.Activate(1);yield return Wait(g,Panel.Presets);
            g.Activate(1);Assert.AreEqual(Panel.ReplaceRun,g.Data.Page);
            g.Back();g.Back();yield return Wait(g,Panel.Home);
            g.Activate(0);yield return Wait(g,Panel.Resume);
            g.Activate(0);yield return Wait(g,Panel.Briefing);
            Assert.AreEqual(7,g.Data.Trip.Seed);
            Assert.IsTrue(g.Data.Trip.Reversed);
            Assert.AreEqual("guard",g.Data.Trip.Opening(0).id);
            g.Home();
            var broken=new MemoryRunSlot{Data="{}"};
            g.SetRunSlot(broken);
            Assert.That(g.Data.SlotIssue,Is.Not.Empty);
            Assert.AreEqual("{}",broken.Data);
            g.Activate(0);yield return Wait(g,Panel.Resume);
            g.Activate(0);Assert.AreEqual(Panel.Resume,g.Data.Page);
            g.Activate(1);yield return Wait(g,Panel.Presets);
            g.Data.SeedInput="24";g.Activate(1);
            Assert.AreEqual("{}",broken.Data);
            g.Activate(1);yield return Wait(g,Panel.Briefing);
            Assert.AreEqual(24,g.Data.Trip.Seed);
            Assert.AreEqual(1,g.Data.Trip.Preset);Assert.AreNotEqual("{}",broken.Data);
        }
#if UNITY_EDITOR
        [UnityTest] public IEnumerator EditorSnapshotsSurviveRoundsAndYieldToLivePreviews()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;
            var live=g.Data.Book;
            g.Activate(0);yield return Wait(g,Panel.Presets);
            var run=g.Data.Book;
            Assert.AreNotSame(live,run);
            Assert.AreNotSame(live.rules.bladeDamage,run.rules.bladeDamage);
            Assert.AreNotSame(live.skills[0].beats[0],run.skills[0].beats[0]);
            Assert.AreNotSame(live.enemies[0].special,run.enemies[0].special);
            int original=live.skills[0].cost;
            run.skills[0].cost++;
            Assert.AreEqual(original,live.skills[0].cost);
            g.Activate(0);yield return Wait(g,Panel.Briefing);
            Assert.AreSame(run,g.Data.Trip.Book);
            g.Activate(0);yield return Wait(g,Panel.Field);
            Assert.AreSame(run,g.Data.Fight.Book);
            g.Home();yield return null;
            Assert.IsFalse(run);
            Assert.AreSame(live,g.Data.Book);
            g.Activate(0);yield return Wait(g,Panel.Resume);
            g.Activate(2);yield return Wait(g,Panel.Home);
            Assert.AreSame(live,g.Data.Book);
            g.Activate(1);yield return Wait(g,Panel.Versus);
            var duel=g.Data.Book;
            Assert.AreNotSame(live,duel);
            Assert.AreEqual(original,duel.skills[0].cost);
            g.Activate(0);yield return Wait(g,Panel.Pairing);
            g.Activate(8);yield return Wait(g,Panel.Field);
            Assert.AreSame(duel,g.Data.Fight.Book);
            g.Home();yield return null;
            Assert.IsFalse(duel);
            g.Activate(1);
            Assert.IsTrue(g.Busy);
            LabBridge.PreviewSignal("arc");
            Assert.AreSame(live,g.Data.Fight.Book);
            for(int i=0;i<45;i++)g.Update(1f/60);
            Assert.IsFalse(g.Busy);
            Assert.AreEqual(Mode.Training,g.Data.Mode);
            Assert.AreEqual(Panel.Field,g.Data.Page);
            Assert.AreEqual(26,g.Data.Player.Stats.Damage);
            g.Home();
        }
#endif
        [UnityTest] public IEnumerator JourneyAndDuelCanBeEnteredWithoutAssetMutation()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var game=Object.FindFirstObjectByType<RelayController>().PulseGame;
            game.Automated=true;
            game.Activate(0);yield return Wait(game,Panel.Presets);
            game.Activate(0);yield return Wait(game,Panel.Briefing);
            game.Activate(1);game.Activate(0);yield return Wait(game,Panel.Field);
            Assert.AreEqual(StageScene.Skyline,game.BoardView.Style.scene);
            Assert.AreEqual("guard",game.Data.Player.Hand[0].id);
            Assert.AreEqual("volta",game.Data.Book.deck[0]);
            game.Back();Assert.AreEqual(Panel.Pause,game.Data.Page);
            game.Activate(5);yield return Wait(game,Panel.Home);
            game.Activate(1);yield return Wait(game,Panel.Versus);
            game.Activate(0);yield return Wait(game,Panel.Pairing);
            game.Activate(8);yield return Wait(game,Panel.Field);
            Assert.AreEqual(0,game.Data.Fight.Tick);
            Assert.IsTrue(game.Data.Fight.Duel);
            Assert.AreEqual(StageScene.Duel,game.BoardView.Style.scene);
            Assert.AreEqual(6,game.Data.PublicCards.Count);
            Assert.AreEqual(Mode.Cpu,game.Data.Mode);
            game.Home();
        }
    }
}
