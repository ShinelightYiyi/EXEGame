using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Neon.Pulse
{
    // Opt-in smoke harness. Uses the normal menus, protocol, commands and
    // renderer. No test-only stats, spawn positions, damage or card changes.
    public sealed class SignalVerifier : MonoBehaviour
    {
        PulseGame game;
        ScreenData d;
        readonly HashSet<string> saved=new();
        string directory,pending,identity;
        float started;
        int stage,lastRound,button,phaseStart=-1;
        bool network,host,local,cpu,practice,done,keyboardMode,loss,risk,watched;
        Fight baseline;
        int challenge,resumes;
        bool setup,compared,jobs,examined,reading,frames;
        bool jumped,checkedMoments,practised,retried;
        int markerCount,branchTick;
        string branchSave;
        float advanceAt;
        readonly MemoryRunSlot slot=new();
        Keyboard keyboard;
        Pilot actor;
        public void Bind(PulseGame app,string[] args)
        {
            game=app;d=game.Data;
            host=Array.IndexOf(args,"-signalHost")>=0;
            network=host||Array.IndexOf(args,"-signalJoin")>=0;
            local=Array.IndexOf(args,"-signalLocal")>=0;
            cpu=Array.IndexOf(args,"-signalCpu")>=0;
            practice=Array.IndexOf(args,"-signalLab")>=0;
            reading=Array.IndexOf(args,"-signalReading")>=0;
            setup=Array.IndexOf(args,"-signalSetup")>=0;
            frames=Array.IndexOf(args,"-signalFrames")>=0;
            keyboardMode=setup||frames||Array.IndexOf(args,"-signalKeys")>=0;
            loss=Array.IndexOf(args,"-signalLoss")>=0;
            risk=Array.IndexOf(args,"-signalRisk")>=0;
            jobs=Array.IndexOf(args,"-signalJobs")>=0;
            challenge=jobs?6:loss?36:risk?24:7;
            identity=frames?"Frames":reading?"Reading":jobs?"Jobs":setup?"Setup":loss?"Loss":risk?"Risk":network?(host?"Host":"Guest"):local?"Local":cpu?"Cpu":practice?"Lab":keyboardMode?"Keys":"Solo";
            directory=Path.Combine(Application.dataPath,"..","Verification",identity);
            Directory.CreateDirectory(directory);
            Application.runInBackground=true;
            game.LoopbackOnly=true;game.Port=29651;
            game.Automated=!keyboardMode;
            game.SetRunSlot(slot);
            game.SetBindings(null);
            game.Driver=Drive;
            started=Time.realtimeSinceStartup;
            if(keyboardMode)
            {
                keyboard=InputSystem.AddDevice<Keyboard>();keyboard.MakeCurrent();
                game.Focus(true);if(!setup)game.Preview(null);
            }
            Debug.Log("PULSE_VERIFY_START "+identity);
        }
        void Snap(string id)
        {
            if(FrameProbe.Active){saved.Add(id);return;}
            if(pending==null&&saved.Add(id))pending=id;
        }
        void End(bool ok,string detail)
        {
            if(done)return;
            done=true;
            Debug.Log("PULSE_"+(ok?"OK ":"FAILED ")+identity+" "+detail);
            Application.Quit(ok?0:24);
        }
        void Drive(PulseGame app)
        {
            if(done)return;
            if(Time.realtimeSinceStartup-started>155)
            {
                End(false,"timeout "+d.Page+" "+app.Link.Phase+" "+d.Status+" "+app.Link.LastError);return;
            }
            if(reading){ReadDefence();return;}
            if(setup){Setup();return;}
            if(frames){FrameKeys();return;}
            if(keyboardMode){Keys();return;}
            if(d.Rehearsing)
            {
                var b=d.Fight;
                if(d.Countdown>0){if(d.Countdown<100)Snap("Takeover");return;}
                if(b.Tick>=d.PracticeTick||b.Ended)
                {
                    if(!retried)
                    {
                        retried=true;Snap("Attempt");return;
                    }
                    if(!saved.Contains("Repeat"))
                    {
                        game.Activate(4);
                        if(d.Fight.Tick!=d.PracticeStart){End(false,"rehearsal reset");return;}
                        Snap("Repeat");return;
                    }
                    int hp=d.PracticeHp;
                    game.Activate(5);
                    if(!d.FreezeReplay||d.Fight.Tick!=branchTick||d.Moments.Count!=markerCount||
                       d.Trip.Fight!=baseline||slot.Data!=branchSave||hp<0)
                    {End(false,"rehearsal isolation");return;}
                    Debug.Log("PULSE_REHEARSAL at="+branchTick+" from="+d.PracticeStart+" reference="+d.ReferenceHp+" branch="+hp);
                    practised=true;
                }
                else game.SimulatedA=new Order(Act.Shot);
                return;
            }
            if(d.Reviewing)
            {
                if(jobs&&d.Sector==1&&jumped&&!practised&&d.Age>.35f)
                {
                    branchTick=d.Fight.Tick;branchSave=slot.Data;
                    game.TestPilot=null;
                    game.Activate(4);
                    if(!d.Rehearsing||d.Fight.Tick!=Math.Max(0,branchTick-Fight.Hz))End(false,"takeover");
                    return;
                }
                if(d.PlayingDuel&&game.BeginRehearsal()){End(false,"duel branch");return;}
                if(!jumped&&d.Age>.27f&&d.Moments.Count>0)
                {
                    markerCount=d.Moments.Count;
                    int last=d.Moments.PreviousTick(d.ReplayEnd);
                    if(last<=0||!game.FocusReplay(last)||!d.FreezeReplay||!d.Moments.TryAt(last,out var key))
                    {End(false,"moment seek");return;}
                    Debug.Log("PULSE_MOMENT "+markerCount+" at="+last+" "+key.Label);
                    jumped=true;Snap("Moment");return;
                }
                if(jumped&&!checkedMoments&&d.Age>.35f)
                {
                    int begin=d.ReplayEnd-3*Fight.Hz;
                    checkedMoments=game.FocusReplay(Math.Max(0,begin))&&d.Moments.Count==markerCount;
                    if(!checkedMoments){End(false,"moment count");return;}
                    d.FreezeReplay=false;
                }
                if(d.Age>.47f)Snap("Replay");
                if(d.Fight.Tick>=d.ReplayEnd)
                {
                    var original=baseline??d.Trip?.Fight;
                    if(original==null||ReferenceEquals(original,d.Fight)||original.Tick!=d.Fight.Tick||
                        original.Winner!=d.Fight.Winner||original.A.Hp!=d.Fight.A.Hp||original.B.Hp!=d.Fight.B.Hp||
                        original.A.Stats.Damage!=d.Fight.A.Stats.Damage||original.B.Stats.Damage!=d.Fight.B.Stats.Damage)
                    {End(false,"replay does not match final state");return;}
                    if(!checkedMoments||d.Moments.Count!=markerCount){End(false,"missing replay markers");return;}
                    if(!watched)Debug.Log("PULSE_REPLAY "+identity+" ticks="+original.Tick);
                    watched=true;
                }
                return;
            }
            if(d.Page==Panel.Presets)d.SeedInput=challenge.ToString();
            if(d.Page==Panel.Field)
            {
                var f=d.Fight;
                if(d.Age>.12f&&d.Age<.3f)Snap("Entry");
                if(d.Age>.30f&&d.Age<.46f)Snap("Opening");
                if(d.Mode==Mode.Journey&&game.BoardView.SequenceActive)
                {
                    if(d.Sector==3&&f.Tick==0&&d.Age>.21f)Snap("BossArrival");
                    if(f.Ended&&game.BoardView.TrySequenceFrame("rails",out var rails)&&rails.Progress>.45f)Snap("ReturnRail");
                }
                if(d.Mode==Mode.Journey&&d.Sector==3&&!f.Ended&&f.SecondPhase(f.B))
                {
                    if(phaseStart<0)phaseStart=f.Tick;
                    if(f.Tick-phaseStart>=44)Snap("BossPhase");
                }
                if(f.Tick>60&&!practice)Snap("Area"+d.Sector);
                if(d.Mode==Mode.Journey&&!saved.Contains("SwitchCue")&&game.BoardView.Threat(f.A)==null&&
                    new ComboReadout(f,f.A).SwitchTo!=Act.Idle)Snap("SwitchCue");
                if(f.Tick>186&&d.PlayingDuel&&!local&&d.Mode!=Mode.Playback)
                {
                    d.Inspect=!saved.Contains("Public");
                    if(d.Inspect)Snap("Public");
                }
                if(f.Ended&&d.Age>.9f)
                {
                    Snap("FinalHit");
                    var result=game.Animations.Sample(game.BoardView.Result);
                    if(result.Progress>.32f)Snap("Gather");
                    if(result.Done)Snap("Resolve");
                }
                if(f.Tick>5)Snap("Field");
                if(f.Tick>120)Snap("Action");
                if(d.Sector==3&&f.Tick>120)Snap("Boss");
                foreach(var e in f.Events)
                {
                    if(e.Kind==PulseEvent.Perfect)Snap("Guard");
                    if(e.Kind==PulseEvent.Damage&&e.Value>=12)Snap("Impact");
                }
                if(d.Fight.Ended&&lastRound!=d.Round+100*d.Sector)
                {
                    lastRound=d.Round+100*d.Sector;
                    Debug.Log($"PULSE_ROUND {lastRound} ticks={f.Tick} A={f.A.Hp}/{f.A.Stats.Damage} B={f.B.Hp}/{f.B.Stats.Damage} win={f.Winner} drops={game.Link.DroppedInputs}");
                }
            }
            if(d.Page==Panel.Loot&&app.PickupProgress is >.35f and <.8f)Snap("Pickup");
            if(app.Busy)return;
            if(practice){Practice();return;}
            if(network||cpu||local){Duel();return;}
            if(d.Page==Panel.Field)return;
            if(d.Page==Panel.Loot&&d.Age>.17f)Snap("Deal");
            if(d.Age>.49f)
            {
                bool chapter=jobs&&(d.Page==Panel.Briefing||d.Page==Panel.Recap||d.Page==Panel.Route);
                Snap(chapter?d.Page.ToString()+d.Sector:d.Page==Panel.Library&&d.Shelf==Shelf.Replace?"Compare":d.Page.ToString());
            }
            if(d.Age<.56f)return;
            switch(d.Page)
            {
                case Panel.Home:app.Activate(0);break;
                case Panel.Presets:app.Activate(0);break;
                case Panel.Resume:app.Activate(0);break;
                case Panel.Leave:
                    app.Activate(1);break;
                case Panel.Briefing:
                    if(jobs&&d.Sector>0&&resumes<d.Sector){Reload();break;}
                    if(jobs)
                    {
                        if(d.Sector==1&&(d.Trip.Contract!=JourneyContract.Parry||d.Trip.OpeningPoints!=0)||
                           d.Sector==2&&d.Trip.Contract!=JourneyContract.Bank||
                           d.Sector==3&&d.Trip.EquippedCharms!=((int)Charm.Echo|(int)Charm.Adapter))
                        {End(false,"contract state sector "+d.Sector);return;}
                        Debug.Log("PULSE_TASK "+d.Sector+" "+d.Trip.Contract+" sp="+d.Trip.OpeningPoints+" buffs="+d.Trip.EquippedCharms);
                    }
                    actor=new Pilot(435+d.Sector+(jobs?37*challenge:0),2);
                    app.TestPilot=f=>{
                        var order=actor.Think(f,f.A);
                        return jobs&&d.Sector==2&&order.Key==Act.Finish?new Order(Act.Shot):order;
                    };
                    app.Activate(0);break;
                case Panel.Recap:
                    if(jobs&&d.Sector>0&&!d.Trip.ContractWon){End(false,"commission failed "+d.Sector);return;}
                    if(jobs&&d.Sector==1&&!examined)
                    {
                        if(!watched){baseline=d.Fight;app.Activate(1);break;}
                        if(baseline!=d.Fight){End(false,"missing report");return;}
                        baseline=null;examined=true;watched=checkedMoments=jumped=false;
                    }
                    app.Activate(0);break;
                case Panel.Loot:
                    if(jobs){app.Activate(d.Trip.Offers.Count);break;}
                    if(risk&&resumes==0){Reload();break;}
                    if(risk&&!compared){app.Activate(d.Trip.Offers.Count+2);break;}
                    app.Activate(0);break;
                case Panel.Workshop:
                    if(risk&&stage==1&&resumes==1){Reload();break;}
                    if(stage==0){app.Activate(1);stage++;}
                    else if(jobs&&stage==1){app.Activate(0);stage++;}
                    else app.Activate(3);
                    break;
                case Panel.Library:
                    if(d.Shelf==Shelf.Replace)
                    {
                        if(d.Selection!=0||d.Trip.Deck.Count!=6){End(false,"preview changed deck");break;}
                        app.Back();compared=true;break;
                    }
                    app.Activate(0);break;
                case Panel.Route:app.Activate(jobs&&d.Sector<2?2:risk?1:0);break;
                case Panel.Result:
                    if(!loss&&baseline==null)
                    {
                        baseline=d.Fight;game.Activate(2);return;
                    }
                    End(watched&&(!risk||resumes==2&&compared)&&string.IsNullOrEmpty(slot.Data)&&d.Trip.Seed==challenge&&d.Trip.Node==(loss?Node.Lost:Node.Complete)&&d.Trip.Battles==4&&
                        (jobs?resumes==3&&examined&&practised:d.Trip.Totals.Damage==(loss?667:risk?859:720))&&d.Trip.Life==(jobs?88:loss?0:risk?77:90),
                        $"result={d.Trip.Node} seed={d.Trip.Seed} hp={d.Trip.Life} cards={d.Trip.Deck.Count} perfects={d.Trip.Totals.Perfect} damage={d.Trip.Totals.Damage}");break;
            }
        }
        void Reload()
        {
            game.SetRunSlot(slot);
            if(d.Saved==null||d.SlotIssue!=""){End(false,"save "+d.SlotIssue);return;}
            Debug.Log("PULSE_RESUME "+d.Page+" life="+d.Saved.life+" credits="+d.Saved.money+" deck="+d.Saved.deck.Length);
            resumes++;game.Back();
        }
        void Setup()
        {
            if(d.Page==Panel.Response&&stage==32)
            {
                int t=d.ResponseTick;
                if(t>=165&&t<201)Snap("Weight");
                if(t>=300&&t<341)Snap("Response");
                if(t>=456&&t<508)Snap("Heavy");
                if(t<519)return;
                if(!saved.Contains("Response")||d.DraftEffects[0]!=5||d.ReferenceEffects)
                {End(false,"missing response preview");return;}
                Debug.Log("PULSE_RESPONSE cycles="+d.Cycles+" tick="+t+" draft="+d.DraftEffects.Shake);
            }
            if(game.Busy||d.Age<.38f||d.Clock<advanceAt)return;
            advanceAt=d.Clock+.32f;
            switch(stage++)
            {
                case 0:
                    game.Activate(4);break;
                case 1:Snap("Settings");break;
                case 2:game.Activate(3);break;
                case 3:Snap("Controls");break;
                case 4:game.Activate(2);game.Activate(3+(int)Command.Guard);break;
                case 5:Snap("Listen");Tap(Key.G);break;
                case 6:
                    if(d.Buttons.Listen>=0||d.Buttons.Draft.Guard!="G"){End(false,"bind "+d.Buttons.Feedback);return;}
                    Snap("Rebound");break;
                case 7:game.Activate(1);break;
                case 8:Snap("Pad");break;
                case 9:game.Activate(13);break;
                case 10:game.Activate(5);stage=25;break;
                case 25:Snap("Mixer");break;
                case 26:game.Activate(4);break;
                case 27:game.Activate(5);break;
                case 28:game.Activate(6);break;
                case 29:game.Back();break;
                case 30:game.Activate(6);break;
                case 31:
                    if(d.Page!=Panel.Response){End(false,"missing settings page");return;}
                    game.Activate(8);break;
                case 32:game.Activate(9);break;
                case 33:
                    if(!d.ReferenceEffects){End(false,"A/B");return;}
                    Snap("Original");break;
                case 34:game.Back();break;
                case 35:
                    if(d.Page!=Panel.Settings||d.ReferenceEffects||d.DraftEffects[0]!=d.Effects[0])
                    {End(false,"preview cancel");return;}
                    game.Back();stage=11;break;
                case 11:game.Activate(1);break;
                case 12:game.Activate(0);break;
                case 13:Snap("Pairing");break;
                case 14:game.Activate(0);game.Activate(1);game.Activate(12);game.Activate(1);break;
                case 15:advanceAt=d.Clock+1.3f;break;
                case 16:Snap("Saved");break;
                case 17:game.Back();game.Activate(9);game.Activate(12);game.Activate(1);break;
                case 18:Snap("Overwrite");break;
                case 19:game.Back();game.Activate(0);break;
                case 20:
                    if(d.Page!=Panel.Pairing||d.Main[0]!="guard"||d.Ready||!d.Keys.Toggle||d.Keys.Guard!="G")
                    {End(false,"loadout "+d.Page+" "+d.Main[0]);return;}
                    game.Preview(null);break;
                case 21:Tap(Key.G);break;
                case 22:Tap(Key.R);break;
                case 23:Snap("Armed");break;
                case 24:
                    End(d.Swap&&d.Player.LastGuard>0&&string.IsNullOrEmpty(slot.Data),
                        $"guard={d.Keys.Guard} at={d.Player.LastGuard} toggle={d.Swap} deck={d.Main[0]}");break;
            }
        }
        int freezeAt;
        bool release;
        void FrameKeys()
        {
            if(!game.HasFocus){game.Focus(true);return;}
            var f=d.Fight;
            if(f.Tick<15)return;
            void Press(Key k)
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(k));
                release=true;
            }
            if(release)
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                release=false;return;
            }
            if(stage==0){Press(Key.Enter);freezeAt=f.Tick;stage++;return;}
            if(stage<10&&!d.FrameHold){End(false,"not held at "+stage);return;}
            int t=f.Tick-freezeAt;
            switch(stage)
            {
                case 1:
                    if(t!=0){End(false,"armed tick "+t);return;}
                    Press(Key.F);stage++;break;
                case 2:
                    if(game.PendingInput.Key!=Act.Guard){End(false,"no guard");return;}
                    Snap("Pending");Press(Key.Backspace);stage++;break;
                case 3:
                    if(game.PendingInput.Key!=Act.Idle){End(false,"clear");return;}
                    Press(Key.J);stage++;break;
                case 4:
                    if(game.PendingInput.Key!=Act.Blade||t!=0){End(false,"blade");return;}
                    Press(Key.Period);stage++;break;
                case 5:
                    if(t!=1||f.A.Action!=Act.Blade){End(false,"first step "+t);return;}
                    stage++;break;
                case 6:
                    if(t<34){game.RequestTrainingStep();break;}
                    if(t!=34||!new ActionTiming(f,f.A,new Order(Act.Blade)).Centre)
                    {End(false,"centre "+t);return;}
                    if(!new ComboReadout(f,f.A).CanChain){End(false,"chain light");return;}
                    Snap("Window");Press(Key.J);stage++;break;
                case 7:
                    if(game.PendingInput.Key!=Act.Blade){End(false,"no second blade");return;}
                    game.Activate(5);stage++;break;
                case 8:
                    if(t!=35||new ActionTiming(f,f.A,new Order(Act.Blade)).Phase!=InputPhase.Buffered)
                    {End(false,"not buffered "+t);return;}
                    if(!new ComboReadout(f,f.A).Queued){End(false,"queue light");return;}
                    Snap("Buffered");stage++;break;
                case 9:
                    if(t<41){game.Activate(5);break;}
                    if(t!=41||f.A.Variant!=1||f.A.ActionStart!=freezeAt+41)
                    {End(false,"combo "+t);return;}
                    game.Activate(4);stage++;break;
                case 10:
                    if(t<85)return;
                    End(!d.FrameHold&&f.A.Stats.Hits==2&&string.IsNullOrEmpty(slot.Data),
                        "start="+freezeAt+" ready=41 midpoint=34 buffered=35 hits="+f.A.Stats.Hits);
                    break;
            }
        }
        void Keys()
        {
            int t=d.Fight.Tick;
            if(t<30)return;
            if(stage==0){Tap(Key.S);stage++;}
            if(t>=63&&stage==1){Tap(Key.F);stage++;}
            if(t>=128&&stage==2){Tap(Key.J);stage++;}
            if(t>=200&&stage==3){Tap(Key.U);stage++;}
            if(t>=290)
            {
                var u=d.Player;
                End(u.Cell==10&&u.LastGuard>0&&u.Stats.Skills==1&&u.Stats.Damage==10,
                    $"cell={u.Cell} F={u.LastGuard} skills={u.Stats.Skills} damage={u.Stats.Damage} focus={game.HasFocus}");
            }
        }
        void Tap(Key key)
        {
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(key));
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
        }
        void ReadDefence()
        {
            if(game.Busy)return;
            if(d.Page==Panel.Home&&d.Age>.4f){game.Activate(2);return;}
            if(d.Page==Panel.Practice&&d.Age>.6f)
            {
                Snap("Lessons");
                game.TestPilot=ReadInput;game.Activate(4);return;
            }
            var q=d.Reading;
            if(q==null)return;
            if(d.Page==Panel.ReadingResult&&d.Age>.65f)
            {
                if(stage==0){Snap("Report");stage=1;return;}
                if(d.Age>.82f)
                {
                    if(q.Correct!=18||q.Perfect!=12||q.Total(ReadingMark.Early)!=1||
                        q.Total(ReadingMark.Late)!=1||q.Total(ReadingMark.Moved)!=6)
                    {End(false,"score "+q.Correct+" perfect="+q.Perfect+" late="+q.Total(ReadingMark.Late));return;}
                    challenge=q.Seed;game.Activate(0);stage=2;
                }
            }
            if(d.Page!=Panel.Field)return;
            if(stage==2&&d.Age>.4f)
            {
                End(q.Seed==challenge&&q.Done==0&&string.IsNullOrEmpty(slot.Data),
                    "18/20 perfect=12 early=1 late=1 repeat="+q.Seed);
                return;
            }
            if(q.Active!=null&&q.Active.At-q.Fight.Tick<26&&q.Done>=8)
                Snap(q.Active.Kind.ToString());
        }
        Order ReadInput(Fight fight)
        {
            var q=d.Reading;
            var hit=q.Active;
            if(hit==null)return default;
            int left=hit.At-fight.Tick;
            if(hit.Blockable)
            {
                int guard=q.Total(ReadingMark.Early)==0?fight.Rules.guardTicks+9:7;
                return left==guard?new Order(Act.Guard):default;
            }
            int lead=q.Total(ReadingMark.Late)==0?fight.Rules.moveTicks-3:fight.Rules.moveTicks+16;
            return left==lead?new Order(Act.Step,0,Board.Y(fight.A.Cell)==1?1:-1):default;
        }
        Order DrillInput(Fight f)
        {
            var q=d.Offence;
            // Give every lesson a short reading beat before striking. Follow
            // live buffer and recovery data so that tuning is exercised too.
            if(f.Tick<81||q.Next==Act.Idle||q.Timing.Phase==InputPhase.Buffered)return default;
            if(q.TargetTick>q.Timing.Submit)return default;
            return new Order(q.Next);
        }
        void Practice()
        {
            if(d.Page==Panel.Home&&d.Age>.4f){game.Activate(2);return;}
            if(d.Page==Panel.Practice&&d.Age>.45f)
            {
                Snap("Lessons");if(stage==0){stage=1;game.Activate(0);}
                else if(stage==4){stage=5;game.TestPilot=DrillInput;game.Activate(5);}
                else End(stage==8,"lessons=3 offence="+(stage-5));
                return;
            }
            if(d.Page!=Panel.Field)return;
            var f=d.Fight;
            if(d.Mode==Mode.Offence)
            {
                var q=d.Offence;
                if(f.Tick>24&&f.Tick<80)Snap("Offence"+q.Index);
                if(!q.Success&&f.Tick>88&&q.Timing.Phase==InputPhase.Window)Snap("Timing"+q.Index);
                if(q.Success&&stage==q.Index+5)
                {
                    Debug.Log($"PULSE_OFFENCE index={q.Index} tick={q.SuccessTick} hit={q.Hits} damage={q.Damage} links={q.Links} earn={q.Earned} sp={f.A.Sp} early={q.Early} late={q.Late} conflict={q.Conflicts}");
                    stage++;
                }
                if(q.Success&&f.Tick>q.SuccessTick+13)Snap("ComboDone"+q.Index);
                return;
            }
            if(d.Status.StartsWith("成功")||d.Status.StartsWith("反击成功"))
            {
                stage=Math.Max(stage,d.Lesson+2);Snap("Lesson"+d.Lesson);return;
            }
            if(d.Lesson==2&&f.A.Stats.Perfect>0)
            {game.SimulatedA=new Order(Act.Left);return;}
            foreach(var h in f.Pending)
            {
                if(h.Owner!=f.B)continue;
                if(h.At-f.Tick<35)Snap("Warn"+d.Lesson);
                if(d.Lesson==1&&f.A.Cell==6&&h.At-f.Tick<54&&!f.A.Moving)game.SimulatedA=new Order(Act.Step,0,1);
                if(d.Lesson!=1&&h.At-f.Tick<=10&&!f.A.Guarding)game.SimulatedA=new Order(Act.Guard);
            }
        }
        bool sharedClaim;
        void CaptureObjective(Fight f)
        {
            var a=new ClaimStatus(f,f.A);
            var b=new ClaimStatus(f,f.B);
            if(!a.Active)
            {
                if(f.Tick>=Fight.ClaimQuietTicks)End(false,"no contested cell");
                return;
            }
            Order Approach(Unit u)
            {
                if(u.Moving||u.Cell==a.Cell)return default;
                int y=Board.Y(a.Cell)-Board.Y(u.Cell);
                return y!=0?new Order(Act.Step,0,Math.Sign(y)):new Order(Act.Step,1,0);
            }
            game.SimulatedA=Approach(f.A);game.SimulatedB=Approach(f.B);
            if(a.Preview)Snap("Announce");
            if(a.Progress>.48f&&a.Progress<1&&b.Holding)Snap("Holding");
            if(a.Claimed&&b.Claimed)
            {
                if(f.A.Stats.Earned!=1||f.B.Stats.Earned!=1){End(false,"claim income");return;}
                Snap("Award");
                if(f.Tick>=f.TargetAt+Fight.ClaimHoldTicks+36)
                {
                    sharedClaim=true;
                    Debug.Log($"PULSE_CLAIM row={a.Row} tick={f.Tick} points={f.A.Sp}/{f.B.Sp} holds={f.A.GroundTicks}/{f.B.GroundTicks}");
                }
            }
        }
        int pausedTick;
        void Duel()
        {
            if(cpu&&d.Page==Panel.Pause)
            {
                if(d.Fight.Tick!=pausedTick){End(false,"CPU advanced while paused");return;}
                if(d.Age>.5f){Snap("Paused");}
                if(d.Age>.85f)
                {
                    Debug.Log("PULSE_CPU_PAUSE frozen="+pausedTick);
                    game.Activate(0);
                }
                return;
            }
            if(d.Page==Panel.Field)
            {
                if(d.Countdown>0)return;
                var f=d.Fight;
                if(f.Ended)return;
                if(local&&!sharedClaim){CaptureObjective(f);return;}
                bool fast=!network||host;
                if(cpu)
                {
                    if(pausedTick==0&&f.Tick>220)
                    {
                        pausedTick=f.Tick;game.Back();
                        if(d.Page!=Panel.Pause)End(false,"CPU pause");
                        return;
                    }
                    if(actor==null)actor=new Pilot(22,2);
                    game.TestPilot=x=>actor.Think(x,x.A);
                    return;
                }
                if(fast||f.Tick%109<18)game.SimulatedA=new Order(Act.Shot);
                if(local&&f.Tick%113<16)game.SimulatedB=new Order(Act.Shot);
                return;
            }
            if(d.Age>(d.Page==Panel.Result?.58f:.32f))Snap(d.Page.ToString());
            if(d.Age<.42f)return;
            switch(d.Page)
            {
                case Panel.Home:game.Activate(1);break;
                case Panel.Versus:game.Activate(network?2:cpu?0:1);break;
                case Panel.Connect:
                    if(!host&&Time.realtimeSinceStartup-started<2)break;
                    if(d.Age>12){End(false,"connect "+d.Status);break;}
                    const string invite="NR 127.0.0.1:29651 #053487";
                    if(!game.LoadInvitation(invite)||d.Page!=Panel.Connect){End(false,"invitation parse");return;}
                    Snap("Connect");
                    game.Activate(host?2:3);
                    if(host&&(!game.TryInvitation(out var published)||published!=invite))
                        End(false,"invitation export");
                    break;
                case Panel.Pairing:case Panel.Interval:
                    if(d.Ready)return;
                    if(local&&d.Page==Panel.Interval&&button==0)
                    {
                        // P1 deliberately lets the clock expire. P2 must get a
                        // fresh clock even after the last possible hand-off.
                        if(d.Side==0)return;
                        if(d.Seconds<14){End(false,"P2 did not get a fresh clock");return;}
                        Debug.Log("PULSE_HANDOFF side="+d.Side+" seconds="+d.Seconds);
                        button=1;Snap("SecondClock");
                    }
                    if(network&&d.Page==Panel.Interval&&button<d.Round)
                    {
                        game.Activate(5);game.Activate(6);button=d.Round;
                        Debug.Log("PULSE_SWAP "+d.Main[5]);
                    }
                    game.Activate(8);break;
                case Panel.Result:
                    if(network&&baseline==null&&d.Age>.78f&&!d.ShowLink)
                    {game.Activate(5);return;}
                    if(network&&d.ShowLink&&d.Age>.86f)Snap("LinkReport");
                    if(d.Age<1.3f)return;
                    if(network&&baseline==null)
                    {
                        var m=d.LinkMatch;
                        Debug.Log($"PULSE_LINK samples={m.RttSamples} median={m.MedianMs} p95={m.P95Ms} late={m.MissedEdges} stalls={m.Stalls} disconnects={m.Disconnects}");
                        if(!d.ShowLink||m.RttSamples==0||m.BufferMs<=0||d.LinkRound.RttSamples==0)
                        {End(false,"link observations");return;}
                        game.Activate(5);
                    }
                    if(baseline==null)
                    {
                        baseline=d.Fight;game.Activate(2);return;
                    }
                    bool ok=watched&&ReferenceEquals(baseline,d.Fight)&&(!local||button==1)&&(!cpu||pausedTick>0)&&
                        (cpu?d.Winner>=0:d.Winner==0&&d.Round==2&&d.Fight.A.Stats.Damage>0&&d.Fight.B.Stats.Damage>0);
                    End(ok,$"win={d.Winner} rounds={d.Round} tick={d.Fight.Tick} A={d.Fight.A.Hp} B={d.Fight.B.Hp} RTT={d.Rtt} dropped={game.Link.DroppedInputs}");
                    break;
            }
        }
        void LateUpdate()
        {
            if(pending==null||done)return;
            var cam=Camera.main;
            var target=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
            var old=cam.targetTexture;var prior=RenderTexture.active;
            var frame=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                cam.targetTexture=target;cam.Render();RenderTexture.active=target;
                frame.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                File.WriteAllBytes(Path.Combine(directory,pending+".png"),frame.EncodeToPNG());
                Debug.Log("PULSE_FRAME "+identity+" "+pending);
            }
            finally
            {
                cam.targetTexture=old;RenderTexture.active=prior;
                Destroy(frame);RenderTexture.ReleaseTemporary(target);pending=null;
            }
        }
        void OnDestroy()
        {
            if(keyboard!=null)InputSystem.RemoveDevice(keyboard);
        }
    }
}
