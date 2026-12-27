using System;
using UnityEngine;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        int drillAt,passed,guardSuccess,stopAt;
        public Func<Fight,Order> TestPilot;
        void StartField(Fight fight,bool fast=false)
        {
            if(!d.Reviewing&&!d.Rehearsing&&!ReferenceEquals(d.Fight,fight)&&
                !(d.Mode==Mode.Network&&net.Resuming))d.Moments.Reset(d.Side);
            ResetFrameHold();
            d.Fight=fight;
            if(!d.Reviewing&&!d.Rehearsing)
            {
                d.CanReplay=false;
                if(d.Mode is Mode.Local or Mode.Cpu)roundInputs.Clear();
            }
            d.Inspect=false;d.PublicCards.Clear();
            if(d.PlayingDuel)
            {
                if(d.Mode==Mode.Network)d.PublicCards.AddRange(net.OpponentDeck);
                else d.PublicCards.AddRange(d.Rival);
                d.PublicCards.Sort(StringComparer.Ordinal);
            }
            d.Swap=false;d.Paused=false;
            d.Countdown=0;d.HeldCard=-1;d.Tip="";d.LastTiming=999;
            hitStop=post=settle=accumulator=0;settling=false;
            hover=-1;stopAt=-1;
            ui.ClearHandCues();
            field.Begin(fight,d.Side,fast);
            Switch(Panel.Field);
            if(!d.Reviewing)audio.Play(new Feedback(Signal.Ready,0));
        }
        public void Preview(string id)
        {
            if(!CanOpenLab){Message("请退出联机房间后再试招");return;}
            CancelPending();UseSource();ClearReview();
            d.Mode=Mode.Training; d.Side=0;d.Trip=null;d.InputDelay=1;
            var f=new Fight(d.Book,1,false,true);
            f.AddHero(0,6);f.A.Sp=f.Rules.maxPoints;f.A.Fuel=f.Rules.ultMax;
            Skill action=null;
            int enemy=0;
            if(!string.IsNullOrEmpty(id))
            {
                action=id=="ultimate"?d.Book.ultimate:d.Book.Find(id);
                if(action==null)for(int i=0;i<d.Book.enemies.Count;i++)
                {
                    var s=d.Book.enemies[i];
                    foreach(var skill in new[]{s.normal,s.special,s.alternate,s.ultimate})
                        if(skill?.id==id){enemy=i;action=skill;break;}
                    if(action!=null)break;
                }
            }
            f.AddEnemy(enemy,6);
            StartField(f,true);
            if(action!=null)
            {
                PreviewCast(f,action==d.Book.ultimate||d.Book.skills.Contains(action)?f.A:f.B,action);
                d.Tip=action.title;
            }
        }
        void Dummy(int index)
        {
            var f=d.Fight;
            Skill skill=index switch
            {
                0=>d.Book.enemies[0].normal,1=>d.Book.enemies[0].special,
                2=>d.Book.enemies[1].special,_=>d.Book.enemies[3].ultimate
            };
            PreviewCast(f,f.B,skill);
        }
        Skill lessonCounter;
        void Lesson(int index)
        {
            d.Mode=Mode.Drill;d.Side=0;d.Lesson=index;d.Trip=null;
            var f=new Fight(d.Book,6,false,true);
            lessonCounter=d.Book.openings?.Counter(d.Book);
            if(index==2&&lessonCounter==null)
            {
                Switch(Panel.Practice);
                Message("请先在战斗设计器设置能在格挡后支付的反击牌",3);
                return;
            }
            var deck=d.Book.deck;
            if(index==2)
            {
                deck=new System.Collections.Generic.List<string>{lessonCounter.id};
                foreach(string id in d.Book.deck)if(id!=lessonCounter.id)deck.Add(id);
            }
            f.AddHero(0,OpeningSets.CounterCell,deck);
            f.AddEnemy(index==2?1:0,OpeningSets.CounterCell);
            drillAt=57;passed=guardSuccess=0;
            d.Status=LessonHint();
            StartField(f);
        }
        string LessonHint()=>d.Lesson switch
        {
            0=>"白圈闭合时按 "+d.Keys.Guard+"，完美格挡获得 1 点。",
            1=>"白刃无法格挡。看到实心标记后，离开它所在的格子。",
            _=>guardSuccess>0?"完美格挡 +1 点    /    对准敌人所在行，按 "+d.Keys.Skill(0)+" 反击。":
                "按 "+d.Keys.Guard+" 完美挡住红色重炮，再按 "+d.Keys.Skill(0)+" 打出"+lessonCounter.title+"。"
        };
        void NextLesson()
        {
            if(d.Lesson<2)Transition(()=>Lesson(d.Lesson+1));
            else Go(Panel.Practice);
        }
        void CheckLesson(Fight f)
        {
            if(passed>0)
            {
                if(f.Tick>=passed&&!transitioning)NextLesson();
                return;
            }
            if(f.Tick>=drillAt&&guardSuccess==0)
            {
                Dummy(d.Lesson);drillAt=f.Tick+210;
            }
            foreach(var e in f.Events)
            {
                if(e.Kind==PulseEvent.Perfect&&e.Source==0)
                {
                    if(d.Lesson==0)passed=f.Tick+98;
                    if(d.Lesson==2){guardSuccess=f.Tick; d.Status=LessonHint();}
                }
                if(e.Kind==PulseEvent.Strike&&e.Source==1&&d.Lesson==1&&!e.Hit.Hits(f.A))
                    passed=f.Tick+98;
                if(e.Kind==PulseEvent.Damage&&e.Source==1&&d.Lesson==2&&guardSuccess>0&&e.Hit.Cast.Skill==lessonCounter)
                    passed=f.Tick+98;
            }
            if(guardSuccess>0&&f.Tick-guardSuccess>OpeningSets.CounterWindowTicks){Lesson(2);return;}
            if(passed>0)d.Status=d.Lesson==2?"反击成功    /    练习完成":"成功    /    进入下一项";
        }
        void Offence(int index)
        {
            ClearReview();
            d.Mode=Mode.Offence;d.Side=0;d.Trip=null;d.InputDelay=1;
            d.Offence=new OffenceTrial(d.Book,index);
            StartField(d.Offence.Fight);
        }
        void NextOffence()
        {
            int index=d.Offence.Index+1;
            if(index<OffenceTrial.Count)Transition(()=>Offence(index));
            else Go(Panel.Practice);
        }
        void BeginReading(int seed)
        {
            ReadingTrial trial;
            try{trial=new ReadingTrial(d.Book,seed);}
            catch(ArgumentException ex){Message(ex.Message,3);return;}
            Transition(()=>
            {
                ClearReview();
                d.Mode=Mode.Reading;d.Side=0;d.Trip=null;d.Reading=trial;
                StartField(trial.Fight);
            });
        }
        void Restart()
        {
            if(d.Mode==Mode.Reading)BeginReading(d.Reading.Seed);
            else if(d.Mode==Mode.Drill)Lesson(d.Lesson);
            else if(d.Mode==Mode.Offence)Offence(d.Offence.Index);
            else if(d.Mode==Mode.Training)Preview(null);
            else if(d.Trip!=null)StartField(d.Trip.Retry());
        }
        void Advance(float dt)
        {
            if(d.Mode==Mode.Network)return;
            if(d.Rehearsing&&d.Fight.Ended)return;
            if(settling){SettleStep(dt);return;}
            if(transitioning)return;
            if(d.Countdown>0)
            {
                post+=dt*Fight.Hz;
                int elapsed=(int)post;post-=elapsed;
                d.Countdown=Math.Max(0,d.Countdown-elapsed);
                first=second=default;return;
            }
            if(motion.IsPlaying(field.Ready))return;
            if(HoldingFrame)
            {
                if(!advanceOne)return;
                advanceOne=false;
                labDelta=1f/Fight.Hz;
                motion.Tick(labDelta);
                hitStop=0;
                accumulator=1;
            }
            else if(hitStop>0&&!d.PlayingDuel)
            {
                hitStop=Math.Max(0,hitStop-dt);return;
            }
            float rate=d.PlayingDuel?1:Mathf.Clamp(d.Book.feel.pace,.1f,3)*(d.Slow?.75f:1);
            if(!HoldingFrame)accumulator+=dt*Fight.Hz*rate;
            while(accumulator>=1)
            {
                accumulator--;
                var f=d.Fight;
                if(Automated)
                {
                    if(SimulatedA.Key!=Act.Idle)first=SimulatedA;
                    if(SimulatedB.Key!=Act.Idle)second=SimulatedB;
                    SimulatedA=SimulatedB=default;
                }
                if(Automated&&TestPilot!=null)first=TestPilot(f);
                if(d.Mode==Mode.Cpu)second=auto[1].Think(f,f.B);
                if(d.Mode==Mode.Offence)d.Offence.Step(first);
                else if(d.Mode==Mode.Reading)d.Reading.Step(first,d.Slow);
                else if(d.Mode==Mode.Journey)d.Trip.Play(first);
                else
                {
                    if(d.Mode is Mode.Cpu or Mode.Local){roundInputs.Add(first.Code);roundInputs.Add(second.Code);}
                    f.Step(first,second);
                }
                if(d.Mode is Mode.Journey or Mode.Cpu or Mode.Local)d.Moments.Record(f,first,second);
                first=second=default;
                Present(f);
                if(d.Rehearsing)
                {
                    if(f.Tick==d.PracticeTick||f.Ended&&f.Tick<d.PracticeTick)d.PracticeHp=f.A.Hp;
                    if(f.Ended)
                    {
                        audio.Play(f.Winner==0?SoundCue.Clear:SoundCue.Defeat);
                        accumulator=hitStop=0;
                        break;
                    }
                }
                if(d.Mode==Mode.Offence)
                {
                    var trial=d.Offence;
                    if(trial.SuccessTick==f.Tick)audio.Play(trial.Index==OffenceTrial.Count-1?SoundCue.Victory:SoundCue.Clear);
                    if(trial.Complete){NextOffence();break;}
                }
                if(d.Mode==Mode.Drill)CheckLesson(f);
                if(d.Mode==Mode.Reading&&d.Reading.Complete)
                {
                    audio.Play(d.Reading.Correct>=ReadingTrial.Target?SoundCue.Victory:SoundCue.Clear);
                    Go(Panel.ReadingResult);
                    break;
                }
                if(f.Ended)
                {
                    if(d.PlayingDuel)ScoreOffline();
                    EndField();break;
                }
                if(hitStop>0||transitioning||d.Fight!=f){accumulator=0;break;}
            }
        }
        void EndField()
        {
            if(settling)return;
            SaveNode();
            field.Settle();settling=true;settle=0;
            audio.Play(d.Fight.Winner==2?SoundCue.Clear:d.Fight.Winner==d.Side?SoundCue.Victory:SoundCue.Defeat);
        }
        void SettleStep(float dt)
        {
            settle+=dt;
            if(motion.IsPlaying(field.Result)||settle<(d.Reduced?.38f:.83f))return;
            settling=false;
            d.CanReplay=d.Fight.Tick>0;
            if(d.PlayingDuel)
            {
                if(d.Winner>=0)Switch(Panel.Result);
                else Interval();
                return;
            }
            if(d.Trip.Node==Node.Lost&&!autoReplay)
            {autoReplay=true;Transition(Replay);return;}
            Go(d.Trip.Node==Node.Spoils?Panel.Recap:Panel.Result);
        }
        void Present(Fight f)
        {
            if(d.Fight!=f)StartField(f,true);
            if(!d.Reviewing&&d.Mode==Mode.Network)d.Moments.Record(f);
            bool perfect=false,ordinary=false;
            foreach(var ev in f.Events)if(ev.Source==d.Side)
            {
                perfect|=ev.Kind==PulseEvent.Perfect;
                ordinary|=ev.Kind==PulseEvent.Block;
            }
            foreach(var e in f.Events)
            {
                if(e.Kind==PulseEvent.Strike&&e.Hit.Nullified!=0&&f.Units.Count==2)continue;
                field.Receive(e);
                if(!silentSeek)PresentSound(e,f);
                if(!d.PlayingDuel&&!d.Reduced&&d.Mode!=Mode.Playback&&
                   (e.Kind==PulseEvent.Perfect||e.Kind==PulseEvent.Damage&&e.Value>=12))
                    hitStop=Mathf.Clamp(d.Book.feel.hitStop,0,.065f);
                if(e.Source==d.Side)
                {
                    if(e.Kind==PulseEvent.Draw)ui.DrawCard(e.Value);
                    if(e.Kind==PulseEvent.Cast&&e.Hit?.Cast?.Slot>=0&&d.Mode!=Mode.Local)
                        ui.ReleaseCard(e.Hit.Cast.Slot,e.Hit.Cast.Skill);
                    if(e.Kind==PulseEvent.Invalid&&e.Value>=0)ui.DenyCard(e.Value);
                    if(e.Kind==PulseEvent.Invalid&&d.Mode!=Mode.Offence)Message(e.Value switch
                    {
                        -3=>"后方没有空格",-2=>"换牌冷却中",-1=>"终式尚未蓄满",_=>"技能点不足"
                    },.75f);
                }
                if(e.Kind==PulseEvent.Strike&&e.Source!=d.Side&&e.Hit.Attack&&e.Hit.Hits(d.Player)&&
                    (d.Mode==Mode.Training||d.Mode==Mode.Drill))
                {
                    int ticks=f.Tick-d.Player.LastGuard;
                    d.LastTiming=ticks;stopAt=f.Tick;
                    d.Status=!e.Hit.Blockable?"白刃需要移位":ticks>90?"漏挡，"+(e.Hit.Kind==AttackKind.Red?"红弧":"白圈")+"合拢时按 "+d.Keys.Guard+"。":
                        (perfect?"完美格挡":ordinary?"普通格挡":"过早")+
                        "    /    提前 "+Mathf.RoundToInt(ticks*1000/120f)+" ms";
                }
                if(e.Kind==PulseEvent.Guard&&e.Source==d.Side&&stopAt>=0&&f.Tick-stopAt<=22&&
                    (d.Mode==Mode.Training||d.Mode==Mode.Drill))
                {
                    d.LastTiming=stopAt-f.Tick;
                    d.Status="过晚    /    晚了 "+Mathf.RoundToInt((f.Tick-stopAt)*1000/120f)+" ms";
                }
            }
        }
    }
}
