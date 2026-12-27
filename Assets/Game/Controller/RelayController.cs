using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Neon
{
    [DisallowMultipleComponent]
    public sealed class RelayController : MonoBehaviour
    {
        [SerializeField] CombatBook database;
        Ink pen;
        Arena arena;
        Interface hud;
        RelayAudio sfx;
        Kinetics fx;
        readonly BattleLens lens=new();
        Run run;
        Page screen=Page.Title, previousPage;
        int cursor,returnCursor;
        bool slow,byMouse,focusLost;
        float time,repeat,toastTime;
        Vector2 lastPointer;
        string toast;
        Vector2Int lastDir;
        PlayerCheck check;
        bool classic,original;
        public Pulse.PulseGame PulseGame {get;private set;}
        Keyboard tracked;
        public Run Current=>run;
        public Page ScreenPage=>screen;
        bool InGame=>screen==Page.Field&&run!=null&&run.Stage==Stage.Battle;

        void Awake()
        {
            if(!database)database=Resources.Load<CombatBook>("Neon/CombatBook");
            Application.targetFrameRate=144;
            TrackKeys(Keyboard.current);
            pen=new Ink(Camera.main,gameObject);
            arena=new Arena(pen);hud=new Interface(pen,arena);fx=new Kinetics();sfx=new RelayAudio(gameObject);
            var args=Environment.GetCommandLineArgs();
            classic=original=Array.IndexOf(args,"-classic")>=0||Array.IndexOf(args,"-relayVerify")>=0;
            PulseGame=new Pulse.PulseGame(Resources.Load<CombatBook>("Neon/SignalBook"),pen,sfx);
            if(Array.Exists(args,x=>x=="-signalVerify"||x=="-signalLoss"||x=="-signalRisk"||x=="-signalHost"||x=="-signalJoin"||
                x=="-signalCpu"||x=="-signalLocal"||x=="-signalLab"||x=="-signalKeys"||x=="-signalFrames"||x=="-signalSetup"||x=="-signalJobs"||x=="-signalReading"))
                gameObject.AddComponent<Pulse.SignalVerifier>().Bind(PulseGame,args);
            else if(Array.Exists(args,x=>x=="-signalProbeHost"||x=="-signalProbeJoin"))
                gameObject.AddComponent<Pulse.LinkProbe>().Bind(PulseGame,args);
            LabBridge.Preview=id=>{if(PulseGame.CanOpenLab){classic=true;Preview(id);}};
            LabBridge.Exit=()=>{Home();classic=original;};
            LabBridge.PreviewSignal=id=>{if(PulseGame.CanOpenLab)classic=false;PulseGame.Preview(id);};
            LabBridge.ExitSignal=()=>{
                if(!PulseGame.CanOpenLab){PulseGame.Message("请从联机房间内退出");return;}
                PulseGame.Home();classic=original;
            };
            LabBridge.Status=()=>!classic?PulseGame.Status:run==null?"标题":run.Training?"假人   伤害 "+run.TotalDamage+"   连段 "+run.Battle.Combo:run.Zone;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-relayVerify")>=0)
            {
                check=gameObject.AddComponent<PlayerCheck>();check.Bind(this);
            }
        }
        void OnDestroy()
        {
            LabBridge.Unbind();PulseGame?.Dispose();sfx?.Dispose();pen?.Dispose();
        }
        void OnApplicationFocus(bool focus)
        {
            focusLost=!focus;
            if(!classic){PulseGame?.Focus(focus);return;}
            if(!focus&&!Application.isEditor&&InGame&&!check)Switch(Page.Pause);
        }
        internal void Switch(Page page)
        {
            if(screen==Page.Field&&(page==Page.Deck||page==Page.Pause))returnCursor=cursor;
            cursor=page==Page.Field&&(screen==Page.Pause||screen==Page.Deck)?returnCursor:0;
            previousPage=screen;screen=page;byMouse=false;toastTime=0;repeat=0;lastDir=Vector2Int.zero;
        }
        void Home(){run=null;fx.Reset();Switch(Page.Title);}
        internal void StartRun(bool training)
        {
            run=new Run(database,Environment.TickCount,training);
            Switch(Page.Field);fx.Reset();
        }
        void Preview(string id)
        {
            StartRun(true);
            if(!string.IsNullOrEmpty(id))run.Battle.Preview(database.Find(id));
        }
        void Notify(string message){toast=message;toastTime=1.3f;}
        void Back()
        {
            switch(screen)
            {
                case Page.Title:
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying=false;
#else
                    Application.Quit();
#endif
                    break;
                case Page.Manual:Switch(previousPage);break;
                case Page.Pause:case Page.Trim:case Page.Tune:case Page.Deck:Switch(Page.Field);break;
                case Page.Field:
                    if(run.Stage==Stage.Victory||run.Stage==Stage.Defeat)Home();
                    else Switch(Page.Pause);
                    break;
            }
        }
        int Count()
        {
            if(screen==Page.Title)return 3;
            if(screen==Page.Pause)return 4;
            if(screen==Page.Manual)return 1;
            if(screen!=Page.Field)return run.Deck.Count+1;
            return run.Stage switch
            {
                Stage.Battle=>0,Stage.Loot=>run.Offers.Count+1,Stage.Workshop=>5,_=>2
            };
        }
        internal void Select(int choice)
        {
            if(choice<0||choice>=Count())return;
            sfx.Click();
            if(screen==Page.Title)
            {
                if(choice==2)Switch(Page.Manual);
                else StartRun(choice==1);
                return;
            }
            if(screen==Page.Manual){Back();return;}
            if(screen==Page.Pause)
            {
                if(choice==0)Switch(Page.Field);
                if(choice==1)Switch(Page.Manual);
                if(choice==2)slow=!slow;
                if(choice==3)Home();
                return;
            }
            if(screen==Page.Deck||screen==Page.Tune||screen==Page.Trim)
            {
                if(choice==run.Deck.Count){Back();return;}
                if(screen==Page.Deck)return;
                if(run.Buy(screen==Page.Tune?Service.Upgrade:Service.Remove,choice))Switch(Page.Field);
                else Notify("无法继续强化或移除这张牌");
                return;
            }
            switch(run.Stage)
            {
                case Stage.Loot:run.Take(choice==run.Offers.Count?-1:choice);break;
                case Stage.Fork:run.Choose(choice==1);break;
                case Stage.Workshop:
                    if(choice==4)run.LeaveShop();
                    else if(run.Credits<Run.Price((Service)choice)){Notify("信用点不足");return;}
                    else if(choice==1){Switch(Page.Tune);return;}
                    else if(choice==2){Switch(Page.Trim);return;}
                    else if(!run.Buy((Service)choice)){Notify("已达到上限");return;}
                    break;
                case Stage.Victory:case Stage.Defeat:
                    if(choice==0)StartRun(false);else Home();return;
            }
            cursor=0;fx.Reset();toastTime=0;
        }
        void Update()
        {
            if(!classic)
            {
                TrackKeys(Keyboard.current);
                PulseGame.Update(Mathf.Min(Time.unscaledDeltaTime,.10f));
                return;
            }
            var mouse=Mouse.current;var keys=Keyboard.current;
            var pointer=mouse==null?new Vector2(-999,-999):mouse.position.ReadValue();
            bool click=!check&&!focusLost&&mouse!=null&&mouse.leftButton.wasPressedThisFrame&&!InGame;
            if(pointer!=lastPointer||click){lastPointer=pointer;byMouse=true;}
            pen.Begin(byMouse?pointer:new Vector2(-999,-999));
            float dt=Mathf.Min(Time.unscaledDeltaTime,.075f);
            int pointed=-1;
            bool enemy=false;
            if(InGame&&!check&&!focusLost&&mouse!=null&&byMouse)
            {
                pointed=lens.Pick(pen.Pointer,out enemy);
                MouseBattle(mouse,pointed,enemy);
            }
            if(!check&&keys!=null&&!focusLost)Read(keys,mouse,dt);
            if(check)check.Drive(dt);
            bool active=InGame;
            float step=dt*Mathf.Clamp(database.feel.pace,.1f,3)*(slow?.75f:1);
            if(active)
            {
                var b=run.Battle;b.Tick(step);
                foreach(var e in b.Events){fx.Receive(e,b);sfx.Play(e);}
                if(run.Stage!=Stage.Battle){cursor=0;byMouse=false;}
                else lens.Track(b,dt,fx.Shake);
                b.Events.Clear();
            }
            if(screen!=Page.Pause&&screen!=Page.Deck)time+=dt;
            toastTime-=dt;
            arena.Ground(time,screen==Page.Title);
            hud.Begin(time,byMouse?-1:cursor);
            switch(screen)
            {
                case Page.Title:hud.Title(sfx.Muted);break;
                case Page.Manual:hud.Manual();break;
                case Page.Pause:hud.Pause(run,slow);break;
                case Page.Tune:case Page.Trim:case Page.Deck:
                    int offset=Mathf.Min(cursor,run.Deck.Count-1)/8*8;
                    hud.Manifest(run,screen,offset);break;
                case Page.Field:
                    if(run.Stage==Stage.Battle)
                    {
                        arena.Draw(run.Battle,time,lens,enemy?-1:pointed);
                        fx.Draw(pen,dt);pen.Composite();hud.Hud(run,slow,sfx.Muted,pointed>=0,enemy);
                    }
                    else hud.Choice(run);
                    break;
            }
            if(toastTime>0)pen.Text(toast,1270,817,20,Ink.Red,TextAnchor.MiddleCenter,true);
            pen.End();
            if(click&&byMouse&&hud.Hover>=0)Select(hud.Hover);
        }
        // ButtonControl starts tracking transitions on the first query. Prime it before
        // reading gameplay, including keys not used until leaving the title screen.
        internal void TrackKeys(Keyboard keyboard)
        {
            if(keyboard==null||tracked==keyboard)return;
            tracked=keyboard;
            foreach(var key in keyboard.allKeys)_=key.wasPressedThisFrame;
        }
        internal void TestRead(Keyboard k,float dt){if(check)Read(k,null,dt);}

        void MouseBattle(Mouse mouse,int cell,bool enemy)
        {
            var b=run.Battle;
            bool left=mouse.leftButton.wasPressedThisFrame,right=mouse.rightButton.wasPressedThisFrame;
            if(cell>=0&&enemy)
            {
                if(left)b.Input(ActionKey.Blade);
                else if(right||mouse.rightButton.isPressed)b.Input(ActionKey.Fire);
                return;
            }
            if(cell>=0&&(left||right))
            {
                int dx=Board.X(cell)-Board.X(b.Player),dy=Board.Y(cell)-Board.Y(b.Player);
                if(Math.Abs(dx)>Math.Abs(dy))dy=0;else dx=0;
                if(right)b.Input(ActionKey.Dash,Math.Sign(dx),Math.Sign(dy));
                else if(dx!=0||dy!=0)b.Input(ActionKey.Move,Math.Sign(dx),Math.Sign(dy));
                return;
            }
            if(!left)return;
            switch(Interface.Control(pen.Pointer,run.Training))
            {
                case Hotspot.Pause:Switch(Page.Pause);break;
                case Hotspot.Deck:Switch(Page.Deck);break;
                case Hotspot.Reset:Preview(null);break;
                case Hotspot.Warning:b.PracticeDodge();break;
                case Hotspot.Shuffle:b.Input(ActionKey.Shuffle);break;
                case Hotspot.First:b.Input(ActionKey.CastA);break;
                case Hotspot.Second:b.Input(ActionKey.CastB);break;
            }
        }

        void Read(Keyboard k,Mouse m,float dt)
        {
            TrackKeys(k);
            if(k.mKey.wasPressedThisFrame)sfx.Muted=!sfx.Muted;
            if(k.escapeKey.wasPressedThisFrame){Back();return;}
            if(k.tabKey.wasPressedThisFrame)
            {
                if(screen==Page.Deck)Back();
                else if(screen==Page.Field&&(InGame||run.Stage==Stage.Loot))Switch(Page.Deck);
                return;
            }
            if(InGame)
            {
                if(run.Training&&k.tKey.wasPressedThisFrame){Preview(null);return;}
                if(run.Training&&k.gKey.wasPressedThisFrame)run.Battle.PracticeDodge();
                BattleKeys(k,dt);return;
            }
            if(m!=null&&m.leftButton.wasPressedThisFrame)return;
            int count=Count();
            if(count==0)return;
            int dir=0;
            if(Down(k.aKey,k.leftArrowKey))dir=-1;
            if(Down(k.dKey,k.rightArrowKey))dir=1;
            bool list=screen==Page.Deck||screen==Page.Tune||screen==Page.Trim;
            if(Down(k.wKey,k.upArrowKey))dir=list?-2:-1;
            if(Down(k.sKey,k.downArrowKey))dir=list?2:1;
            if(m!=null&&list&&m.scroll.y.ReadValue()!=0)
                dir=m.scroll.y.ReadValue()<0?2:-2;
            if(dir!=0)
            {
                byMouse=false;
                cursor=list?Mathf.Clamp(cursor+dir,0,count-1):(cursor+dir+count)%count;
            }
            if(k.enterKey.wasPressedThisFrame||k.spaceKey.wasPressedThisFrame||k.numpadEnterKey.wasPressedThisFrame)
            {byMouse=false;Select(cursor);return;}
            for(int i=0;i<Math.Min(9,count);i++)
                if(k[(Key)((int)Key.Digit1+i)].wasPressedThisFrame){Select(i);break;}
        }
        static bool Down(KeyControl a,KeyControl b)=>a.wasPressedThisFrame||b.wasPressedThisFrame;
        static bool Held(KeyControl a,KeyControl b)=>a.isPressed||b.isPressed||Down(a,b);
        void BattleKeys(Keyboard k,float dt)
        {
            var b=run.Battle;
            int x=(Held(k.dKey,k.rightArrowKey)?1:0)-(Held(k.aKey,k.leftArrowKey)?1:0);
            int y=(Held(k.sKey,k.downArrowKey)?1:0)-(Held(k.wKey,k.upArrowKey)?1:0);
            if(x!=0&&y!=0)
            {
                if(Down(k.aKey,k.leftArrowKey)||Down(k.dKey,k.rightArrowKey)||lastDir.x==x&&!Down(k.wKey,k.upArrowKey)&&!Down(k.sKey,k.downArrowKey))y=0;
                else x=0;
            }
            var dir=new Vector2Int(x,y);
            repeat-=dt*database.feel.pace*(slow?.75f:1);
            if(k.spaceKey.wasPressedThisFrame||k.leftShiftKey.wasPressedThisFrame)
            {
                b.Input(ActionKey.Dash,x,y);repeat=Mathf.Max(database.feel.dashDuration,database.feel.repeat);
            }
            else
            {
                if(dir!=Vector2Int.zero&&(lastDir!=dir||repeat<=0))
                {
                    if(lastDir!=dir)
                    {
                        b.Input(ActionKey.Move,x,y);repeat=Mathf.Max(.035f,database.feel.repeat);
                    }
                    else if(b.RepeatMove(x,y))repeat=Mathf.Max(.035f,database.feel.repeat);
                }
                if(k.jKey.wasPressedThisFrame)b.Input(ActionKey.Blade);
                else if(k.uKey.wasPressedThisFrame)b.Input(ActionKey.CastA);
                else if(k.iKey.wasPressedThisFrame)b.Input(ActionKey.CastB);
                else if(k.rKey.wasPressedThisFrame)b.Input(ActionKey.Shuffle);
                else if(k.kKey.isPressed||k.kKey.wasPressedThisFrame)b.Input(ActionKey.Fire);
            }
            lastDir=dir;
        }
    }
}
