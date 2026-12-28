using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Neon.MotionLab;

namespace Neon.Pulse
{
    public sealed partial class PulseGame : IDisposable
    {
        readonly Ink ink;
        readonly RelayAudio audio;
        readonly Playfield field;
        readonly PulseUI ui;
        readonly ScreenData d=new();
        readonly MotionPlayer motion=new();
        DuelSession net;
        readonly Pilot[] auto=new Pilot[2];
        readonly Controls primary=new(), secondary=new();
        readonly bool background;
        Panel parent=Panel.Home, beforePause=Panel.Field, shelfParent, loadoutParent;
        int wipe,offer=-1,modeSeed,roundSeed;
        bool lostFocus,entered,closing,transitioning,settling,autoReplay;
        Action covered;
        Vector2 pointer;
        float accumulator,hitStop,settle,post;
        int hover=-1;
        bool other;
        Order first,second;
        public ScreenData Data=>d;
        public MotionPlayer Animations=>motion;
        public Playfield BoardView=>field;
        public DuelSession Link=>net;
        public bool Busy=>transitioning||closing||settling;
        internal float PickupProgress=>closing?motion.Sample(ui.ConfirmHandle).Progress:0;
        public Order PendingInput=>first;
        public bool HasFocus=>!lostFocus;
        public string Status=>d.Page!=Panel.Field?d.Page.ToString():
            "第 "+d.Fight.Tick+" 刻     伤害 "+d.Player.Stats.Damage+"     完美挡 "+d.Player.Stats.Perfect;
        public PulseGame(CombatBook book,Ink pen,RelayAudio sound)
        {
            ink=pen;audio=sound;d.Book=book;
            if(!d.Book){d.Book=ScriptableObject.CreateInstance<CombatBook>();SignalDefaults.Populate(d.Book);}
            source=d.Book;ownsSource=!book;
            d.ResetDeck();
            LoadBindings();
            background=Application.runInBackground;
            field=new Playfield(ink,motion);
            ui=new PulseUI(ink,motion,field,d);
            net=new DuelSession(d.Book);
            LoadAudio();LoadResponse();
            d.Reduced=PlayerPrefs.GetInt("relay.reduced",0)!=0;
            d.Power=Mathf.Clamp(PlayerPrefs.GetFloat("relay.power",1),.5f,1.5f);
            d.Level=Mathf.Clamp(PlayerPrefs.GetInt("relay.cpu",1),0,2);
            motion.ReducedMotion=d.Reduced;motion.Strength=d.Power;
            SetRunSlot(Application.isBatchMode?new MemoryRunSlot():new LocalRunSlot());
            InputSystem.onEvent+=CaptureEdge;
            Switch(Panel.Home);
        }
        public void Dispose()
        {
            net.Dispose(); Application.runInBackground=background;
            UseSource();
            if(ownsSource&&source)ReleaseBook(source);
            InputSystem.onEvent-=CaptureEdge;
            if(tracked!=null)tracked.onTextInput-=Type;
        }
        void Switch(Panel page)
        {
            if(page==Panel.Home)UseSource();
            if(page is Panel.Resume or Panel.Presets or Panel.Versus)LockRules(page==Panel.Versus);
            if(page==Panel.Resume)ReadSlot();
            d.Page=page;d.Age=0;d.Cursor=d.CardPage=0;d.Mouse=false;d.NoticeTime=0;d.Edit=-1;
            d.Selection=-1;entered=true;first=second=default;
            primary.Reset();secondary.Reset();
            d.Swap=d.Swap2=false;
            if(page is Panel.Versus or Panel.Connect or Panel.Pairing or Panel.Room)field.UseStage(StageScene.Duel);
            else if(page is Panel.Practice)field.UseStage(StageScene.Practice);
            else if(page is Panel.Home or Panel.Presets)field.UseStage(StageScene.Skyline);
            else if(d.Trip!=null&&d.Mode==Mode.Journey)field.UseStage((StageScene)d.Sector);
            ui.Enter();
            if(page is Panel.Loot or Panel.Presets or Panel.Route)audio.Play(SoundCue.Deal);
        }
        void Go(Panel page)=>Transition(()=>Switch(page));
        void Transition(Action commit)
        {
            if(transitioning)return;
            covered=commit;transitioning=true;
            wipe=field.PlayCue(MotionIds.Scene);
            audio.Play(SoundCue.Transition);
        }
        void StepWipe()
        {
            if(!transitioning)return;
            if(covered!=null&&(motion.Consume(wipe,"cover")||!motion.IsPlaying(wipe)))
            {
                var action=covered;covered=null;action();
            }
            if(!motion.IsPlaying(wipe))transitioning=false;
        }
        public void Home()
        {
            CancelPending();
            net.Close();Application.runInBackground=background;
            ClearReview();UseSource();
            d.CanRematch=d.Voted=d.PeerVoted=d.VoteLocked=false;d.MatchNo=1;d.SeedInput="";
            d.Fight=null;d.Trip=null;d.Reading=null;d.Offence=null;d.Mode=Mode.Journey;d.Side=0;d.Slow=false;
            d.InputDelay=1;ResetFrameHold();
            d.Tip=d.Status=d.Detail="";d.Paused=d.Swap=d.Ready=d.PeerReady=d.Rejoin=false;
            d.Countdown=d.ScoreA=d.ScoreB=d.ScoreDraws=0;d.Round=1;d.Winner=-1;
            d.ResetDeck();d.Rival.Clear();d.RivalSpare.Clear();
            auto[0]=auto[1]=null;
            Switch(Panel.Home);
        }
        public void Focus(bool focus)
        {
            lostFocus=!focus;
            if(!focus&&!Application.isEditor&&d.Page==Panel.Field&&(!d.PlayingDuel||d.Mode==Mode.Cpu)&&!Busy&&
               !d.Reviewing&&!Automated)Back();
        }
        public void Message(string text,float duration=1.42f){d.Notice=text;d.NoticeTime=duration;}
        public Action<PulseGame> Driver;
        public Order SimulatedA,SimulatedB;
        public void Update(float delta)
        {
            if(FrameProbe.Active)FrameProbe.BeginUpdate();
            d.Age+=delta;d.Clock+=delta;d.NoticeTime-=delta;
            entered=false;
            labDelta=0;
            if(!HoldingFrame)motion.Tick(d.Reviewing&&!transitioning?(d.FreezeReplay?0:delta*d.ReplayRate):delta);
            StepWipe();
            if(closing&&!motion.IsPlaying(ui.ConfirmHandle))
            {
                closing=false;ApplyOffer();
            }
            var mouse=Mouse.current;
            var location=mouse==null||lostFocus||Automated?new Vector2(-1000,-1000):mouse.position.ReadValue();
            bool click=mouse!=null&&mouse.leftButton.wasPressedThisFrame&&!lostFocus&&!Automated;
            if(!Automated&&!lostFocus&&((location-pointer).sqrMagnitude>1||click))d.Mouse=true;
            pointer=location;
            ink.Begin(d.Mouse?location:new Vector2(-999,-999));
            TrackText();
            if(!Automated&&!Busy&&!entered&&!lostFocus)ProcessInput(delta,mouse);
            tapA=tapB=padA=padB=0;captured=Key.None;padCapture=null;
            Driver?.Invoke(this);
            if(d.Mode==Mode.Network)Pump(delta);
            if(d.Reviewing)
            {
                if(d.Page==Panel.Field&&!entered&&!transitioning)AdvanceReplay(delta);
            }
            else if(d.Mode!=Mode.Network&&d.Page==Panel.Interval&&!entered)BreakClock(delta);
            else if(d.Mode!=Mode.Network&&(d.Page==Panel.Field||d.Page==Panel.Leave&&d.PlayingDuel)&&!entered)Advance(delta);
            FlushAlerts();
            if(d.Mode==Mode.Training)d.LabPending=first;
            if(d.Page==Panel.Field)
                field.Render(HoldingFrame?labDelta:d.Reviewing?(d.FreezeReplay?0:delta*d.ReplayRate):delta,d.Sector,hover,other,PreviewMask());
            else if(d.Page==Panel.Leave && d.Mode is Mode.Network or Mode.Local)
                field.AdvanceHidden(delta);
            if(d.Page==Panel.Response)UpdateResponse(delta);
            if(FrameProbe.Active)FrameProbe.BeginHud();
            ui.Draw(delta);
            ui.Wipe(wipe);
            if(FrameProbe.Active)FrameProbe.BeginUpload();
            ink.End();
            if(FrameProbe.Active)FrameProbe.EndUpload();
            if(click&&!entered&&!Busy&&ui.Over>=0&&d.Mouse)
                Activate(ui.Over);
        }
        int PreviewMask()
        {
            var u=d.Player;
            int slot=d.HeldCard;
            if(slot<0||slot>1||u.Hand[slot]==null)return 0;
            var pattern=SkillFootprint.Read(d.Fight,u,u.Hand[slot],combined:true);
            return pattern.Friendly?0:pattern.Mask;
        }
        void TurnPage(int by)
        {
            d.CardPage=d.Catalog.Change(by);
            d.Cursor=0;
            ui.Enter();
            audio.Click();
        }
        public void Activate(int index)
        {
            if(index<0||Busy)return;
            if(d.CatalogOpen)
            {
                var page=d.Catalog;
                int by=page.Turn(index);
                if(by!=0){TurnPage(by);return;}
                if(index==page.Visible)index=d.Book.skills.Count;
                else
                {
                    index=page.Slot(index);
                    if(index<0)return;
                }
            }
            if(d.Page==Panel.Mixer){MixClick(index);return;}
            if(d.Page==Panel.Response){ResponseClick(index);return;}
            if(d.Page!=Panel.Field)audio.Play(d.Page==Panel.Loot&&index<d.Trip.Offers.Count||
                d.Page==Panel.Library&&d.Shelf==Shelf.Replace&&d.Trip!=null&&index<d.Trip.Deck.Count?
                SoundCue.Confirm:SoundCue.Click);
            switch(d.Page)
            {
                case Panel.Home:
                    if(index==0)Go(d.HasSlot?Panel.Resume:Panel.Presets);
                    if(index==1)Go(Panel.Versus);
                    if(index==2)Go(Panel.Practice);
                    if(index==3||index==4){parent=Panel.Home;Go(index==3?Panel.Guide:Panel.Settings);}
                    if(index==5)Switch(Panel.Exit);
                    break;
                case Panel.Resume:
                    if(index==0)LoadRun();
                    if(index==1){d.SeedInput="";Go(Panel.Presets);}
                    if(index==2)Go(Panel.Home);
                    break;
                case Panel.ReplaceRun:
                    if(index==0)Switch(Panel.Presets);
                    if(index==1&&awaitingPreset>=0)NewTrip(awaitingPreset);
                    break;
                case Panel.Presets:
                    if(index==3){Go(Panel.Home);break;}
                    if(index==4){d.Edit=d.Edit<0?0:-1;break;}
                    if(index==5){d.SeedInput="";d.Edit=-1;break;}
                    if(index<3)StartPreset(index);
                    break;
                case Panel.Briefing:
                    if(index==0)Transition(()=>StartField(d.Trip.Launch()));
                    if(index==1){d.Trip.Reverse();SaveNode();}
                    if(index==2)OpenLibrary(Shelf.Browse);
                    break;
                case Panel.Loot:
                    int n=d.Trip.Offers.Count;
                    if(index==n+1){OpenLibrary(Shelf.Browse);break;}
                    if(index>2*n+1)return;
                    offer=index<n?index:index==n?-1:index-n-2;
                    if(offer>=0&&(index>n+1||d.Trip.Deck.Count>=9))
                    {
                        OpenLibrary(Shelf.Replace);d.Selection=offer;break;
                    }
                    if(offer>=0){ui.Confirm(offer);closing=true;}else ApplyOffer();
                    break;
                case Panel.Route:
                    if(index<2)Transition(()=>{d.Trip.Choose(index==1);SaveNode();Switch(Panel.Briefing);});
                    else if(index==2&&d.Trip.OfferedContract!=JourneyContract.None)
                        Transition(()=>{if(d.Trip.ChooseContract()){SaveNode();Switch(Panel.Briefing);}});
                    break;
                case Panel.Workshop:
                    if(index==0)
                    {
                        if(d.Trip.Repair())SaveNode();
                        else Message("生命已满或信用点不足");
                    }
                    if(index==1||index==2)
                    {
                        if(d.Trip.Money<(index==1?d.Trip.Settings.upgradeCost:d.Trip.Settings.removeCost))Message("信用点不足");
                        else OpenLibrary(index==1?Shelf.Upgrade:Shelf.Remove);
                    }
                    if(index==3){d.Trip.Leave();SaveNode();Go(Panel.Route);}
                    break;
                case Panel.Library:LibraryClick(index);break;
                case Panel.Recap:
                    if(index==0)Go(Panel.Loot);
                    else if(index==1)WatchRound(false);
                    else if(index==2)WatchRound(true);
                    break;
                case Panel.Result:
                    if(index==0){bool duel=d.PlayingDuel;Transition(()=>{Home();Switch(duel?Panel.Versus:Panel.Presets);});}
                    if(index==1)Transition(Home);
                    if(index==2)Replay();
                    if(index==3)WatchRound(true);
                    if(index==4&&d.Trip!=null)
                    {
                        string seed=d.Trip.Seed.ToString();
                        Transition(()=>{Home();d.SeedInput=seed;Switch(Panel.Presets);});
                    }
                    if(index==5&&d.Mode==Mode.Network)d.ShowLink=!d.ShowLink;
                    if(index==4&&d.Mode==Mode.Network)
                    {
                        if(!net.SetRematch(!net.LocalRematch))Message("复赛未能更改，请确认对方仍在房间内");
                    }
                    break;
                case Panel.Practice:
                    if(index==6)Transition(Home);
                    else if(index==5)Transition(()=>Offence(0));
                    else if(index==4)BeginReading(Environment.TickCount&int.MaxValue);
                    else if(index==3)Transition(()=>Preview(null));
                    else if(index<3)Transition(()=>Lesson(index));
                    break;
                case Panel.ReadingResult:
                    if(index==0)BeginReading(d.Reading.Seed);
                    else if(index==1)BeginReading(Environment.TickCount&int.MaxValue);
                    else if(index==2)Go(Panel.Practice);
                    break;
                case Panel.Guide:Go(parent);break;
                case Panel.Pause:
                    if(d.Mode==Mode.Cpu)index=index switch{2=>3,3=>5,0 or 1=>index,_=>-1};
                    if(index==0)Switch(beforePause);
                    if(index==1||index==3){parent=Panel.Pause;Switch(index==1?Panel.Guide:Panel.Settings);}
                    if(index==2){d.Slow=!d.Slow;Message(d.Slow?"播放速度 75%":"正常速度");}
                    if(index==4)Restart();
                    if(index==5)Transition(Home);
                    break;
                case Panel.Settings:
                    if(index==0)Mute();
                    if(index==1){motion.ReducedMotion=d.Reduced=!d.Reduced;PlayerPrefs.SetInt("relay.reduced",d.Reduced?1:0);}
                    if(index==2){d.Power=d.Power>=1.5f?.5f:d.Power+.25f;motion.Strength=d.Power;PlayerPrefs.SetFloat("relay.power",d.Power);}
                    if(index==3)OpenBindings();
                    if(index==4)Go(parent);
                    if(index==5)OpenMixer();
                    if(index==6)OpenResponse();
                    break;
                case Panel.Bindings:
                    BindingClick(index);
                    break;
                case Panel.Exit:
                    if(index==0)Switch(Panel.Home);
                    if(index==1)Quit();
                    break;
                case Panel.Leave:
                    if(index==0)Switch(beforePause);
                    if(index==1)Transition(Home);
                    break;
                case Panel.Field:
                    if(d.CanPractise&&index==4){BeginRehearsal();return;}
                    if(d.Rehearsing)
                    {
                        if(index==4){RestartRehearsal();return;}
                        if(index==5){ReturnToReplay();return;}
                        if(d.Fight.Ended)return;
                    }
                    if(d.Reviewing||d.Countdown>0||motion.IsPlaying(field.Ready)||d.Mode==Mode.Reading)return;
                    if(d.Mode==Mode.Offence)
                    {
                        if(index<3)first=new Order(index==0?Act.Shot:index==1?Act.Blade:Act.Left);
                        if(index==3)Restart();
                        if(index==4)NextOffence();
                        return;
                    }
                    if(index<2){first=new Order(d.Swap?(index==0?Act.SwapLeft:Act.SwapRight):(index==0?Act.Left:Act.Right));d.Swap=false;}
                    if(index==2)d.Swap=!d.Swap;
                    if(index==3)first=new Order(Act.Finish);
                    if(d.Mode==Mode.Training)
                    {
                        if(index==4)SetTrainingPause(!d.FrameHold);
                        if(index==5)RequestTrainingStep();
                        if(index==6)ClearTrainingOrder();
                    }
                    break;
                default:DuelClick(index);break;
            }
        }
        void Mute()
        {
            d.Muted=audio.Muted=!audio.Muted;
            if(d.Page!=Panel.Mixer&&!Automated&&!isolated)PlayerPrefs.SetInt(MixPref+"mute",d.Muted?1:0);
        }
        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying=false;
#else
            Application.Quit();
#endif
        }
        void NewTrip(int preset)
        {
            d.Mode=Mode.Journey;d.Side=0;
            d.Trip=new Journey(d.Book,modeSeed,preset);awaitingPreset=-1;SaveNode();
            Go(Panel.Briefing);
        }
        void ApplyOffer()
        {
            if(d.Trip.Take(offer)){SaveNode();Go(SavedPage(d.Trip.Node));}
        }
        void OpenLibrary(Shelf mode)
        {
            d.Shelf=mode;shelfParent=d.Page;Switch(Panel.Library);
        }
        void LibraryClick(int i)
        {
            if(d.Mode==Mode.Training)
            {
                if(i>=d.Book.skills.Count)Switch(shelfParent);else Preview(d.Book.skills[i].id);
                return;
            }
            if(i>=d.Trip.Deck.Count){Switch(shelfParent);return;}
            if(d.Shelf==Shelf.Browse)return;
            if(d.Shelf==Shelf.Replace)
            {
                if((uint)offer>=(uint)d.Trip.Offers.Count||d.Selection!=offer){Switch(shelfParent);return;}
                if(d.Trip.Take(offer,i)){SaveNode();Go(SavedPage(d.Trip.Node));}
                return;
            }
            bool ok=d.Shelf==Shelf.Remove?d.Trip.Remove(i):d.Trip.Upgrade(i);
            if(ok){SaveNode();Switch(Panel.Workshop);Message("改装完成");}
            else Message("保留 5 张以上与低费起手牌，每张牌只能强化一次");
        }
        public void Back()
        {
            if(Busy)return;
            switch(d.Page)
            {
                case Panel.Pause:case Panel.Leave:Switch(beforePause);break;
                case Panel.Field:
                    if(d.Reviewing){EndReplay();return;}
                    if(d.Rehearsing){ReturnToReplay();return;}
                    if(d.Swap){d.Swap=false;return;}
                    beforePause=Panel.Field;
                    Switch(d.Mode is Mode.Network or Mode.Local?Panel.Leave:Panel.Pause);break;
                case Panel.Home:Switch(Panel.Exit);break;
                case Panel.ReplaceRun:Switch(Panel.Presets);break;
                case Panel.Settings:case Panel.Guide:Switch(parent);break;
                case Panel.Mixer:CloseMixer(false);break;
                case Panel.Response:CloseResponse(false);break;
                case Panel.Bindings:
                    if(d.Buttons.Listen>=0)d.Buttons.Listen=-1;
                    else CloseBindings(false);
                    break;
                case Panel.Library:Switch(shelfParent);break;
                case Panel.Recap:Go(Panel.Loot);break;
                case Panel.ReadingResult:Go(Panel.Practice);break;
                case Panel.Briefing:case Panel.Loot:case Panel.Route:case Panel.Workshop:
                    beforePause=d.Page;Switch(Panel.Leave);break;
                case Panel.Connect:
                    if(d.Edit>=0)d.Edit=-1;else Go(Panel.Versus);break;
                case Panel.Room:case Panel.Pairing:case Panel.Interval:
                    if(d.Mode==Mode.Network){net.Close();Application.runInBackground=background;}
                    d.Mode=Mode.Cpu;d.Side=0;d.InputDelay=1;Go(Panel.Versus);break;
                case Panel.Loadout:Switch(loadoutParent);break;
                case Panel.DeckShelf:LeaveDeckShelf();break;
                default:Transition(Home);break;
            }
        }
    }
}
