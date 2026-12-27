using System;
using System.Collections.Generic;

namespace Neon.Pulse
{
    // The exercises observe a normal stationary training fight. The only setup
    // changes are zero starting points and a single payable card in lesson 3.
    public sealed class OffenceTrial
    {
        public const int Count=3, PauseTicks=84;
        public readonly Fight Fight;
        public readonly int Index;
        public readonly Skill Card;
        public readonly bool FallbackCard;
        public bool Success=>SuccessTick!=0;
        public bool Complete=>Success && Fight.Tick-SuccessTick>=PauseTicks;
        public int SuccessTick {get;private set;}
        public int Progress {get;private set;}
        public int Required=>Index==1?3:2;
        public int Hits {get;private set;}
        public int Links {get;private set;}
        public int Earned {get;private set;}
        public int Damage {get;private set;}
        public int Early {get;private set;}
        public int Late {get;private set;}
        public int Conflicts {get;private set;}
        public int Deadline {get;private set;}
        public ActionTiming Timing=>new ActionTiming(Fight,Fight.A,new Order(Next));
        public int TargetTick
        {
            get
            {
                if(Next==Act.Idle)return 0;
                var t=Timing;
                int centre=Math.Max(t.Submit,t.ReadyAt-(t.Window+1)/2);
                return t.Phase==InputPhase.Stale?Math.Max(centre,Hero.BufferedUntil+1):centre;
            }
        }

        readonly Dictionary<int,int> variants=new();
        int feedbackUntil,shotImpact;
        string feedback;
        bool linked,cast;
        Unit Hero=>Fight.A;
        SignalRules Rules=>Fight.Rules;

        public string Goal=>Index switch
        {
            0=>"先枪后刀，触发变招并赚到技能点",
            1=>"连续命中第一、第二和第三刀",
            _=>"普攻攒到 1 点，再用左槽命中"
        };

        public Act Next
        {
            get
            {
                if(Success || cast)return Act.Idle;
                if(Index==1)return Hero.Combo==0 && variants.Count>0?Act.Idle:Act.Blade;
                if(Index==2 && Hero.Sp>=Card.cost)return Act.Left;
                if(variants.Count>0)return Act.Idle;
                if(Index==2 || linked)return shotImpact>0 || Hero.PreviousNormal==Act.Shot?Act.Blade:Act.Shot;
                if(Deadline>0)return Act.Blade;
                // After a failed/reversed link, let the old blade and cooldown
                // expire. The player can always shoot earlier than this hint.
                if(Hero.PreviousNormal==Act.Blade && Fight.Tick+1+Rules.shotTicks<=Hero.LastNormal+Rules.switchWindow ||
                    Fight.Tick+1<Hero.LinkReady)return Act.Idle;
                return Act.Shot;
            }
        }

        public string Hint
        {
            get
            {
                if(Success)return Index switch
                {
                    0=>"变招命中，技能点已到账",1=>"三段刀击全部命中",_=>"左槽命中，技能点已转为伤害"
                };
                if(Fight.Tick<feedbackUntil)return feedback;
                if(cast || Next==Act.Idle && variants.Count>0)return "已出手，等待实际命中";
                if(Next==Act.Idle)return "稍等变招重置，再从枪开始";
                var t=Timing;
                if(t.Phase==InputPhase.Buffered)return "下一招已排队，无需连按";
                if(t.Phase==InputPhase.Stale)return "缓存会提前过期，等恢复后再按";
                if(t.Phase==InputPhase.Window)return "现在可以提前接招";
                if(Index==1)return "跟着收招接刀，三段都要打中";
                if(Index==2 && Next==Act.Left)return FallbackCard?"点数已够，打出左槽练习牌":"点数已够，打出左槽";
                if(linked)return "变招已完成，继续命中攒点";
                return Next==Act.Shot?"从零点起步，先打一枪":"接刀命中同一目标，变招多算一段";
            }
        }

        public OffenceTrial(CombatBook book,int index)
        {
            if((uint)index>=Count)throw new ArgumentOutOfRangeException(nameof(index));
            Index=index;
            Fight=new Fight(book,1,false,true);
            var hero=Fight.AddHero(0,6,Array.Empty<string>());
            hero.Sp=0;
            if(book.enemies!=null && book.enemies.Count>0 && book.enemies[0]?.hp>0)
                Fight.AddEnemy(0,6);
            else Fight.AddHero(1,6,Array.Empty<string>());
            if(index!=2)return;
            if(book.skills!=null)foreach(var s in book.skills)
            {
                if(s==null || s.cost!=1 || string.IsNullOrWhiteSpace(s.id) || string.IsNullOrWhiteSpace(s.title) ||
                   s.beats==null || s.beats.Count!=1 || s.commit<0 || s.after<0 || s.releaseTick!=0)continue;
                var b=s.beats[0];
                if(b==null || b.effect!=Effect.Damage || b.power<=0 || b.warn<0 || b.lockAt<b.warn ||
                   b.tick<b.lockAt || b.tick<s.commit || b.tick<1 || b.tick>2*SignalRules.Hz ||
                   (b.kind==AttackKind.White?b.tick-b.lockAt<36:!b.Blockable || b.tick-b.warn<Rules.perfectTicks) ||
                   b.aim==Aim.Self || !Board.Has(Fight.PreviewArea(hero,b),Fight.B.Cell))continue;
                Card=s;
                break;
            }
            if(Card==null)
            {
                FallbackCard=true;
                Card=SignalDefaults.NewCard();
                Card.id="trial_shot"; Card.title="练习直射"; Card.cost=1;
                Card.beats[0].tick=Math.Max(Card.beats[0].tick,Rules.perfectTicks);
            }
            hero.Hand[0]=Card;
        }

        void Explain(string message)
        {
            feedback=message;
            feedbackUntil=Fight.Tick+60;
        }

        public void Step(Order input=default)
        {
            if(Complete)return;
            if(Success){Fight.Step();return;}
            bool other=input.Key!=Act.Idle && input.Key!=Act.Shot && input.Key!=Act.Blade &&
                !(Index==2 && input.Key==Act.Left);
            if(other)input=default;
            var timing=new ActionTiming(Fight,Hero,input);
            bool expired=Deadline>0 && timing.Submit>Deadline;
            Fight.Step(input);
            if(input.Key!=Act.Idle && (timing.Phase==InputPhase.Window || timing.Phase==InputPhase.Ready))
                feedbackUntil=0;
            if(expired)
            {
                Deadline=0;Progress=0;Late++;
                Explain(Index==0?"变招时限已过，再打一枪":"连段时限已过，从第一刀重来");
            }
            if(other){Conflicts++;Explain(Index==2?"本课只用枪、刀和左槽":"本课只用枪和刀");}
            else if(input.Key!=Act.Idle && Hero.ActionStart!=Fight.Tick &&
                timing.Phase is InputPhase.Locked or InputPhase.Stale)
            {
                Early++;
                Explain(timing.Phase==InputPhase.Stale?"同一按键不会延长缓存，等恢复再按":
                    input.Key==Act.Shot?"枪不能提前缓存，等收招再按":"按得太早，缓存会在收招前过期");
            }

            Hits=Hero.Stats.Hits;Links=Hero.Stats.Links;Earned=Hero.Stats.Earned;Damage=Hero.Stats.Damage;
            Act attack=Act.Idle;
            foreach(var e in Fight.Events)
            {
                if(e.Source!=Hero.Id)continue;
                if(e.Kind==PulseEvent.Swing)Swing(e.Value);
                if(e.Kind==PulseEvent.Invalid && Index==2 && e.Value==0)
                {
                    Conflicts++;Explain("左槽需要 1 点，先用普攻命中");
                }
                if(e.Kind==PulseEvent.Cast && e.Value==0 && Index==2)cast=true;
                if(e.Kind==PulseEvent.Strike && e.Hit!=null)
                {
                    attack=e.Hit.Cast.Action;
                    Impact(e.Hit);
                }
                // Link follows the exact impact that earned it. A reverse link
                // really gives points but cannot pass the gun-then-blade task.
                if(Index==0 && e.Kind==PulseEvent.Link)
                {
                    if(attack==Act.Blade){linked=true;Progress=1;feedbackUntil=0;}
                    else if(!linked)
                    {
                        Progress=0;Deadline=0;Conflicts++;
                        Explain("刚才是先刀后枪，稍等再从枪开始");
                    }
                }
            }
            if(Index==0 && linked && Earned>0 || Index==1 && Progress==3 || Index==2 && Progress==2)
            {
                SuccessTick=Fight.Tick;Progress=Required;Deadline=0;
            }
        }

        void Swing(int stage)
        {
            if(Hero.Action==Act.Shot)
            {
                shotImpact=Fight.Tick+Rules.shotTicks;
                if(Index==0 && !linked)
                    Deadline=shotImpact+Rules.switchWindow-Rules.bladeTicks[0];
                if(Index==1)
                {
                    Deadline=0;Progress=0;Conflicts++;
                    Explain("枪会重置刀段，从第一刀接起");
                }
                return;
            }
            // The cast id distinguishes a finishing hit from the next swing
            // even if an author permits both on the very same tick.
            variants[Fight.NextId]=stage;
            if(Index==1)Deadline=stage<2?Hero.ComboUntil:0;
            if(Index==0 && !linked)
            {
                if(Deadline==0 && Fight.Tick>=feedbackUntil)
                {
                    Conflicts++;Explain("这一刀前没有有效枪击，先用枪起手");
                }
                Deadline=0;
            }
        }

        void Impact(Strike hit)
        {
            bool landed=(hit.Landed&(1<<Fight.B.Id))!=0;
            var c=hit.Cast;
            if(c.Action==Act.Blade)
            {
                if(!variants.TryGetValue(c.Id,out int stage))return;
                variants.Remove(c.Id);
                if(Index==1)Progress=landed && (stage==0 || Progress==stage)?stage+1:0;
                if(Index==0 && !linked)
                {
                    Progress=0;
                    if(Hero.LinkReady>Fight.Tick)Explain("变招奖励冷却中，稍等再从枪开始");
                }
            }
            if(c.Action==Act.Shot)
            {
                if(shotImpact==Fight.Tick)shotImpact=0;
                if(Index==0 && !linked)Progress=landed?1:0;
            }
            if(Index!=2)return;
            if(c.Normal && Earned>0)Progress=1;
            if(c.Action!=Act.Left || c.Slot!=0 || c.Skill!=Card)return;
            cast=false;
            if(landed && c.Paid>0 && Progress==1)Progress=2;
        }
    }
}
