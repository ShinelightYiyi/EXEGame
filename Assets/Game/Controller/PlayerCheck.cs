using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Neon
{
    /// <summary>Optional local render check. Only created when starting with -relayVerify.</summary>
    public sealed class PlayerCheck : MonoBehaviour
    {
        RelayController host;
        int scene;
        Stage stage;
        float age,decision;
        bool warned,finishing,strike,boss,perfect;
        string directory,pending;
        RenderTexture target;
        Keyboard testKeys;
        int practice;
        public void Bind(RelayController controller)
        {
            host=controller;Application.runInBackground=true;
            directory=Path.Combine(Application.dataPath,"..","Verification");Directory.CreateDirectory(directory);
            AudioListener.volume=0;
        }
        void Capture(string label)
        {
            pending=label;
        }
        // The OS may discard the swap chain of a hidden window. Request a genuine camera
        // render to an independent surface for the verification frames only.
        void LateUpdate()
        {
            if(pending==null||target)return;
            var camera=Camera.main;
            target=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Default,4);
            var previous=camera.targetTexture;
            try {camera.targetTexture=target;camera.Render();}
            finally {camera.targetTexture=previous;}
            SaveFrame();
        }
        void SaveFrame()
        {
            var previous=RenderTexture.active;
            var frame=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=target;
                frame.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                if(frame.GetPixel(target.width/2,target.height/2).grayscale<.01f)
                {
                    Debug.LogError("RELAY_FRAME_EMPTY "+pending);Application.Quit(16);return;
                }
                File.WriteAllBytes(Path.Combine(directory,pending+".png"),frame.EncodeToPNG());
                Debug.Log("RELAY_CAPTURE "+pending+" "+frame.width+"x"+frame.height);
            }
            finally
            {
                RenderTexture.active=previous;
                Destroy(frame);RenderTexture.ReleaseTemporary(target);target=null;pending=null;
            }
        }
        void OnDestroy()
        {
            if(target)RenderTexture.ReleaseTemporary(target);
            if(testKeys!=null)InputSystem.RemoveDevice(testKeys);
        }
        void Tap(Key key)
        {
            InputSystem.QueueStateEvent(testKeys,new KeyboardState(key));
            InputSystem.QueueStateEvent(testKeys,new KeyboardState());
        }
        public void Drive(float dt)
        {
            if(Time.realtimeSinceStartup>145){Application.Quit(12);return;}
            age+=dt;
            if(scene==0)
            {
                if(age>.65f){Capture("Title");scene++;age=0;}
                return;
            }
            if(scene==1)
            {
                if(age>.25f){LabBridge.Preview("rift");scene++;age=0;}
                return;
            }
            if(scene==2)
            {
                if(age>.65f)
                {
                    if(host.Current.TotalDamage<=0){Debug.LogError("Lab preview missed");Application.Quit(13);return;}
                    Debug.Log("RELAY_LAB_OK "+host.Current.TotalDamage);Capture("Lab");scene++;age=0;
                }
                return;
            }
            if(scene==3)
            {
                if(practice==0)
                {
                    LabBridge.Preview(null);
                    testKeys=InputSystem.AddDevice<Keyboard>();
                    host.TrackKeys(testKeys);
                    Tap(Key.D);practice++;age=0;return;
                }
                host.TestRead(testKeys,dt);
                if(practice==1&&age>.17f){Tap(Key.J);practice++;}
                if(practice==2&&age>.52f){Tap(Key.U);practice++;}
                if(practice==3&&age>1)
                {
                    var trial=host.Current;
                    if(trial.Battle.Player!=10||trial.Slashes!=1||trial.Casts!=1)
                    {
                        Debug.LogError($"RELAY_INPUT_FAILED {trial.Battle.Player} {trial.Slashes} {trial.Casts}");
                        Application.Quit(17);return;
                    }
                    Debug.Log("RELAY_INPUT_OK move blade cast");
                    InputSystem.RemoveDevice(testKeys);testKeys=null;
                    LabBridge.Exit();host.Select(0);age=0;scene++;
                }
                return;
            }
            var run=host.Current;
            if(stage!=run.Stage){stage=run.Stage;age=0;finishing=false;decision=0;}
            if(stage!=Stage.Battle)
            {
                if(age>.15f&&!finishing){Capture(stage.ToString());finishing=true;}
                if(age<.54f)return;
                switch(stage)
                {
                    case Stage.Loot:host.Select(run.Offers.Count);break;
                    case Stage.Fork:host.Select(0);break;
                    case Stage.Workshop:host.Select(1);host.Select(0);host.Select(4);break;
                    default:
                        Debug.Log($"RELAY_END {stage} HP {run.Hp} time {run.Elapsed:F2} kills {run.Kills} perfects {run.Perfects} skills {run.Casts}");
                        Application.Quit(stage==Stage.Victory?0:14);break;
                }
                return;
            }
            var b=run.Battle;
            if(run.Index==0&&b.Clock<1.72f)
            {
                if(!warned&&b.Clock>1.55f){Capture("Field");warned=true;}
                return;
            }
            if(!strike&&b.Freeze>0&&run.Slashes>0){strike=true;Capture("Slash");}
            if(!perfect&&run.Perfects>0){perfect=true;Capture("Parry");}
            if(!boss&&run.Index==3&&b.Foes[0].Enraged&&b.Foes[0].Charge>.55f){boss=true;Capture("Boss");}
            decision-=dt;
            if(decision>0||b.Freeze>0||b.Cleared)return;
            decision=.075f;
            Enemy nearest=null;float danger=999;
            foreach(var e in b.Foes)
            {
                if(!e.Alive)continue;
                if(Board.Has(e.Mask,b.Player))danger=Mathf.Min(danger,e.Left);
                if(nearest==null||Board.Dist(b.Player,e.Cell)<Board.Dist(b.Player,nearest.Cell))nearest=e;
            }
            if(nearest==null)return;
            if(danger<.4f&&b.DashLeft<=0)
            {
                if(danger<.15f)b.Input(ActionKey.Dash,1);return;
            }
            int dy=Math.Sign(Board.Y(nearest.Cell)-Board.Y(b.Player));
            if(dy!=0&&b.Slide<=0)b.Input(ActionKey.Move,0,dy);
            else if(!b.Front&&b.Slide<=0)b.Input(ActionKey.Move,1);
            else if(b.Hand[0]!=null&&b.Cost(b.Hand[0])<=b.Energy)b.Input(ActionKey.CastA);
            else if(b.Hand[1]!=null&&b.Cost(b.Hand[1])<=b.Energy)b.Input(ActionKey.CastB);
            else b.Input(ActionKey.Blade);
        }
    }
}
