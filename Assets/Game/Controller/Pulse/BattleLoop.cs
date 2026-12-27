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
            d.Fight=fight;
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
            field.Begin(fight,d.Side,fast);
            Switch(Panel.Field);
            audio.Play(new Feedback(Signal.Ready,0));
        }
        public void Preview(string id)
        {
            if(d.Mode==Mode.Network){net.Close();Application.runInBackground=background;}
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
                f.Preview(action==d.Book.ultimate||d.Book.skills.Contains(action)?f.A:f.B,action);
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
            f.Preview(f.B,skill);
        }
        void Lesson(int index)
        {
            d.Mode=Mode.Drill;d.Side=0;d.Lesson=index;d.Trip=null;
            var f=new Fight(d.Book,6,false,true);
            f.AddHero(0,6,index==2?new[]{"arc","guard","volta","tag"}:d.Book.deck);
            f.AddEnemy(index==2?1:0,6);
            d.Status=index switch
            {
                0=>"白圈闭合时按 F，完美格挡获得 1 点。",
                1=>"白刃无法格挡。看到实心标记后，离开它所在的格子。",
                _=>"按 F 完美挡住红色重炮，再按 U 打出光轨斩。"
            };
            StartField(f);
            drillAt=57;passed=guardSuccess=0;
        }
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
                    if(d.Lesson==2){guardSuccess=f.Tick; d.Status="完美格挡 +1 点    /    对准敌人所在行，按 U 反击。";}
                }
                if(e.Kind==PulseEvent.Strike&&e.Source==1&&d.Lesson==1&&!e.Hit.Hits(f.A))
                    passed=f.Tick+98;
                if(e.Kind==PulseEvent.Damage&&e.Source==1&&d.Lesson==2&&guardSuccess>0&&e.Hit.Cast.Skill?.id=="arc")
                    passed=f.Tick+98;
            }
            if(guardSuccess>0&&f.Tick-guardSuccess>430){Lesson(2);return;}
            if(passed>0)d.Status=d.Lesson==2?"反击成功    /    练习完成":"成功    /    进入下一项";
        }
        void Restart()
        {
            if(d.Mode==Mode.Drill)Lesson(d.Lesson);
            else if(d.Mode==Mode.Training)Preview(null);
            else if(d.Trip!=null)StartField(d.Trip.Retry());
        }
        void Replay()
        {
            var trip=d.Trip;
            d.Mode=Mode.Playback;d.Side=0;
            d.ReplayEnd=trip.Tape.Count;
            StartField(trip.Rebuild(Math.Max(0,d.ReplayEnd-3*Fight.Hz)),true);
        }
        void EndReplay()
        {
            d.Mode=Mode.Journey;d.Fight=d.Trip.Fight;Switch(Panel.Result);
        }
        void Advance(float dt)
        {
            if(d.Mode==Mode.Network)return;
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
            if(hitStop>0&&!d.PlayingDuel)
            {
                hitStop=Math.Max(0,hitStop-dt);return;
            }
            float rate=d.PlayingDuel?1:d.Mode==Mode.Playback?.8f:Mathf.Clamp(d.Book.feel.pace,.1f,3)*(d.Slow?.75f:1);
            accumulator+=dt*Fight.Hz*rate;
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
                if(d.Mode==Mode.Journey)d.Trip.Play(first);
                else if(d.Mode==Mode.Playback)
                {
                    if(f.Tick>=d.ReplayEnd){EndReplay();return;}
                    Order.Decode(d.Trip.Tape[f.Tick],out var a);f.Step(a);
                }
                else f.Step(first,second);
                first=second=default;
                Present(f);
                if(d.Mode==Mode.Drill)CheckLesson(f);
                if(f.Ended)
                {
                    if(d.Mode==Mode.Playback){EndReplay();return;}
                    if(d.PlayingDuel)ScoreOffline();
                    EndField();break;
                }
                if(hitStop>0||transitioning||d.Fight!=f){accumulator=0;break;}
            }
        }
        void EndField()
        {
            if(settling)return;
            field.Settle();settling=true;settle=0;
            audio.Play(new Feedback(d.Fight.Winner==d.Side?Signal.Clear:Signal.Destroy,6));
        }
        void SettleStep(float dt)
        {
            settle+=dt;
            if(motion.IsPlaying(field.Result)||settle<(d.Reduced?.38f:.83f))return;
            settling=false;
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
                Signal? cue=e.Kind switch
                {
                    PulseEvent.Dash=>Signal.Dash,PulseEvent.Step=>Signal.Step,
                    PulseEvent.Cast=>Signal.Cast,PulseEvent.Shield=>Signal.Skill,
                    PulseEvent.Draw=>Signal.Shuffle,
                    PulseEvent.Perfect=>Signal.Parry,PulseEvent.Block=>Signal.Ready,
                    PulseEvent.Damage=>e.Source==d.Side?Signal.Hurt:Signal.Impact,
                    PulseEvent.Warn=>e.Source==d.Side?null:Signal.Warning,
                    PulseEvent.Strike=>e.Hit.Cast.Normal?e.Hit.Cast.Action==Act.Shot?Signal.Shot:Signal.Blade:Signal.Skill,
                    PulseEvent.Drop=>Signal.Destroy,PulseEvent.Invalid=>Signal.Invalid,
                    PulseEvent.Shuffle=>Signal.Shuffle,_=>null
                };
                if(cue.HasValue)audio.Play(new Feedback(cue.Value,e.Cell,cue==Signal.Blade?f.Units[e.Source].Variant+1:e.Value,
                    0,e.Kind==PulseEvent.Strike?e.Hit?.Beat:null));
                if(!d.PlayingDuel&&!d.Reduced&&d.Mode!=Mode.Playback&&
                   (e.Kind==PulseEvent.Perfect||e.Kind==PulseEvent.Damage&&e.Value>=12))
                    hitStop=Mathf.Clamp(d.Book.feel.hitStop,0,.065f);
                if(e.Source==d.Side)
                {
                    if(e.Kind==PulseEvent.Draw)ui.DrawCard(e.Value);
                    if(e.Kind==PulseEvent.Invalid)Message(e.Value switch
                    {
                        -3=>"后方没有空格",-2=>"换牌冷却中",-1=>"终式尚未蓄满",_=>"技能点不足"
                    },.75f);
                }
                if(e.Kind==PulseEvent.Strike&&e.Source!=d.Side&&e.Hit.Attack&&e.Hit.Hits(d.Player)&&
                    (d.Mode==Mode.Training||d.Mode==Mode.Drill))
                {
                    int ticks=f.Tick-d.Player.LastGuard;
                    d.LastTiming=ticks;stopAt=f.Tick;
                    d.Status=!e.Hit.Blockable?"白刃要换格，不能格挡。":ticks>90?"漏挡，白圈合拢时按 F。":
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
