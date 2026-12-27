using System.Collections;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class BindingTests
    {
        [Test]
        public void KeyboardSharesAcrossPlayersButPadsAreIndependent()
        {
            var b=new BattleBindings();
            Assert.True(b.Bind(0,Command.Guard,Key.Numpad5,out int old));
            Assert.AreEqual(12+(int)Command.Second,old);
            Assert.AreEqual(Key.F,b.KeyAt(1,Command.Second));
            Assert.True(b.Bind(1,Command.Guard,GamepadButton.South,out old));
            Assert.AreEqual(12+(int)Command.Dash,old);
            Assert.AreEqual(GamepadButton.LeftShoulder,b.PadAt(1,Command.Dash));
            Assert.AreEqual(GamepadButton.South,b.PadAt(0,Command.Dash));
            Assert.True(b.Bind(0,Command.Ultimate,GamepadButton.RightStick,out old));
            Assert.AreEqual(-1,old);
            Assert.False(b.Bind(0,Command.Guard,Key.Escape,out _));
            Assert.False(b.Bind(0,Command.Dash,Key.T,out _));
            Assert.False(b.Bind(0,Command.Dash,Key.M,out _));
            Assert.False(b.Bind(0,Command.Dash,Key.Digit1,out _));
            Assert.False(b.Bind(0,Command.Up,GamepadButton.North,out _));
            Assert.False(b.Bind(0,Command.Guard,GamepadButton.Start,out _));
            Assert.AreEqual(Key.Numpad5,b.KeyAt(0,Command.Guard));
        }

        [Test]
        public void DraftIsDetachedAndSettingsRoundTrip()
        {
            var b=new BattleBindings();var edit=b.Copy();
            edit.Bind(0,Command.Guard,Key.G,out _);edit.ToggleSwap(1);
            Assert.AreEqual(Key.F,b.KeyAt(0,Command.Guard));Assert.False(b.Toggle(1));
            Assert.True(BattleBindings.TryRead(edit.Encode(),out var restored));
            var hints=new ButtonHints();restored.Present(0,false,hints);
            Assert.AreEqual("G",hints.Guard);
            Assert.AreEqual("WASD",hints.Move);
            restored.Present(1,false,hints);
            Assert.True(hints.Toggle);Assert.AreEqual("N4",hints.Skill(0));
            restored.Present(1,true,hints);
            Assert.AreEqual("LB",hints.Guard);
            Assert.False(BattleBindings.TryRead(edit.Encode().Replace("\"version\":1","\"version\":9"),out _));
            Assert.False(BattleBindings.TryRead("{\"version\":1,\"keys\":[]}",out _));
            Assert.False(BattleBindings.TryRead("{}",out _));
            Assert.False(BattleBindings.TryRead("oops",out var fallback));
            Assert.AreEqual(Key.F,fallback.KeyAt(0,Command.Guard));
        }

        [UnityTest] public IEnumerator MixerRollbackAndReboundGamepadTap()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.SetBindings(null);
            var bank=Resources.Load<RelaySoundBank>(RelaySoundBank.ResourcePath);
            Assert.NotNull(bank);Assert.IsNull(bank.Error());
            g.Activate(4);
            float end=Time.realtimeSinceStartup+5;
            while(g.Busy&&Time.realtimeSinceStartup<end)yield return null;
            g.Activate(5);
            Assert.AreEqual(Panel.Mixer,g.Data.Page);
            var originalMix=g.Data.Mix[1];
            g.Data.Mouse=false;g.Activate(1);
            Assert.AreNotEqual(originalMix,g.Data.Mix[1]);
            g.Activate(4);g.Activate(5);g.Activate(6);g.Back();
            Assert.AreEqual(originalMix,g.Data.Mix[1]);
            g.Activate(3);g.Activate(1);g.Activate(4);
            Assert.AreEqual((int)Command.Guard,g.Data.Buttons.Listen);
#if UNITY_EDITOR
            var original=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var pad=InputSystem.AddDevice<Gamepad>();
            var mode=InputSystem.settings.updateMode;
            try
            {
                InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
                InputSystem.EnableDevice(pad);pad.MakeCurrent();g.Focus(true);
                void Tap()
                {
                    InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.North));
                    InputSystem.QueueStateEvent(pad,new GamepadState());
                    InputSystem.Update();g.Update(1f/60);
                }
                Tap();
                Assert.AreEqual(-1,g.Data.Buttons.Listen);
                Assert.AreEqual("Y",g.Data.Buttons.Draft.Guard);
                g.Activate(13);g.Preview(null);
                InputSystem.Update();g.Update(1f/60);
                Tap();
                Assert.AreEqual("Y",g.Data.Keys.Guard);
                Assert.Greater(g.Data.Player.LastGuard,0);
                Assert.AreEqual(0,g.Data.Player.Stats.Skills);
            }
            finally
            {
                g.Home();g.SetBindings(null);
                InputSystem.RemoveDevice(pad);InputSystem.settings.updateMode=mode;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode=original;
#endif
            }
        }
        [UnityTest] public IEnumerator ReboundGuardAndToggleReachFight()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.SetBindings(null);
            g.Focus(true);
            g.Activate(4);
            float end=Time.realtimeSinceStartup+5;
            while(g.Busy&&Time.realtimeSinceStartup<end)yield return null;
            Assert.AreEqual(Panel.Settings,g.Data.Page);
            g.Activate(3);Assert.AreEqual(Panel.Bindings,g.Data.Page);
            g.Activate(2);g.Activate(3+(int)Command.Guard);
            Assert.AreEqual((int)Command.Guard,g.Data.Buttons.Listen);
#if UNITY_EDITOR
            var original=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var k=InputSystem.AddDevice<Keyboard>();
            var mode=InputSystem.settings.updateMode;
            try
            {
                InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
                InputSystem.EnableDevice(k);k.MakeCurrent();g.Focus(true);
                void Send(params Key[] keys)
                {
                    InputSystem.QueueStateEvent(k,new KeyboardState(keys));
                    InputSystem.Update();g.Update(1f/60);
                }
                Send();
                InputSystem.QueueStateEvent(k,new KeyboardState(Key.G));
                Send();
                Assert.AreEqual(-1,g.Data.Buttons.Listen,$"focus={g.HasFocus} page={g.Data.Page} notice={g.Data.Buttons.Feedback}");
                Assert.AreEqual("G",g.Data.Buttons.Draft.Guard);
                g.Activate(17);
                Assert.AreEqual(Panel.Settings,g.Data.Page);
                Assert.True(g.Data.Keys.Toggle);
                Assert.AreEqual("G",g.Data.Keys.Guard);
                g.Activate(3);g.Activate(15);g.Back();
                Assert.AreEqual("G",g.Data.Keys.Guard);
                g.Preview(null);
                Send();
                Act input=Act.Idle;
                g.Driver=x=>input=x.PendingInput.Key;
                Send(Key.F);Assert.AreEqual(Act.Idle,input);
                Send();
                InputSystem.QueueStateEvent(k,new KeyboardState(Key.G));
                Send();
                Assert.AreEqual(Act.Guard,input);
                Assert.Greater(g.Data.Player.LastGuard,0);
                for(int i=0;i<28;i++)Send();
                Send(Key.R);Send();
                Assert.True(g.Data.Swap);
                Send(Key.I);Assert.AreEqual(Act.SwapRight,input);
                Assert.False(g.Data.Swap);
                Send();Send(Key.R);Send();Send(Key.R);Send();
                Assert.False(g.Data.Swap);
                Send(Key.U);Assert.AreEqual(Act.Left,input);
            }
            finally
            {
                g.Driver=null;g.Home();g.SetBindings(null);
                InputSystem.RemoveDevice(k);
                InputSystem.settings.updateMode=mode;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode=original;
#endif
            }
        }
    }
}
