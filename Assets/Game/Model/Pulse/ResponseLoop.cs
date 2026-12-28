using System;

namespace Neon.Pulse
{
    // A single, disposable pass. Callers own playback speed, hit stop and restart.
    // Every cue below is a real order or a training cast on the same Fight.
    public sealed class ResponseLoop
    {
        public const int Duration=576;
        const int First=18, Tell=216, Contact=300, Heavy=390;
        public readonly Fight Fight;
        public string Caption {get;private set;}="准备";
        public bool Complete=>Fight.Tick>=Duration;

        readonly int second,third,guard;
        readonly Skill incoming,heavy;
        readonly bool combo;

        public ResponseLoop(CombatBook book)
        {
            Fight=new Fight(book,1,false,true);
            var hero=Fight.AddHero(0,6,Array.Empty<string>());
            if(book.enemies!=null && book.enemies.Count>0 && book.enemies[0]?.hp>0)
                Fight.AddEnemy(0,6);
            else Fight.AddHero(1,6,Array.Empty<string>());

            var r=Fight.Rules;
            combo=Schedule(r,out second,out third);
            // Use the middle of the perfect window, or the contact tick itself
            // for a one-tick window. Never start a cast through a guard lock.
            int window=Math.Min(r.perfectTicks,r.guardTicks);
            if(window>0 && r.perfectTicks<=Contact-Tell && r.guardTicks<=int.MaxValue-Duration &&
               r.perfectRecovery>=0 && r.perfectRecovery<=Heavy-Contact)
            {
                guard=Contact-Math.Min(6,window/2);
                incoming=Sample("response_ring","试探射击",AttackKind.Basic,Contact-Tell,6,Cue.Laser);
            }

            // Prefer a real, single-impact red card that can hit this dummy.
            // The stock library supplies the three-point ring pulse. A missing
            // card or an empty meter falls back to the normal preview path.
            if(book.skills!=null)foreach(var skill in book.skills)
            {
                if(skill?.beats?.Count!=1 || string.IsNullOrWhiteSpace(skill.id) || skill.cost<=0 ||
                   skill.after<0 || skill.commit<0 || skill.releaseTick!=0)continue;
                var hit=skill.beats[0];
                if(hit==null || hit.kind!=AttackKind.Red || hit.effect!=Effect.Damage || hit.power<18 ||
                   hit.tick<skill.commit || hit.warn<0 || hit.lockAt<hit.warn || hit.lockAt>hit.tick ||
                   hit.tick-hit.warn<Math.Max(1,r.perfectTicks) || (long)hit.tick+skill.after>Duration-Heavy-48 ||
                   hit.aim==Aim.Self || !Board.Has(Fight.PreviewArea(hero,hit),Fight.B.Cell))continue;
                heavy=skill;
                hero.Hand[0]=skill;
                break;
            }
            heavy??=Sample("response_red","重击预览",AttackKind.Red,66,30,Cue.Slash);
        }

        static Skill Sample(string id,string title,AttackKind kind,int time,int power,Cue cue)=>new Skill
        {
            id=id,title=title,cost=0,beats=new()
            {
                new Beat {kind=kind,tick=time,power=power,aim=Aim.Row,effect=Effect.Damage,cue=cue}
            }
        };

        static bool Schedule(SignalRules r,out int second,out int third)
        {
            second=third=0;
            if(r.bladeTicks?.Length!=3 || r.bladeDamage?.Length!=3 ||
               r.comboWindow<1 || r.comboWindow>int.MaxValue-Duration ||
               r.guardCancel<0 || r.skillCancel<0 || r.finisherExtra<0)return false;
            long start=First;
            for(int i=0;i<3;i++)
            {
                if(r.bladeTicks[i]<1 || r.bladeDamage[i]<1)return false;
                long contact=(long)r.bladeTicks[i]+(i==2?r.finisherExtra:0);
                long ready=contact+r.guardCancel;
                if(start+ready>Tell || start+contact+r.skillCancel>Heavy)return false;
                if(i==2)return true;
                if(ready>r.comboWindow)return false;
                start+=Math.Max(ready,Math.Min(54,r.comboWindow));
                if(i==0)second=(int)start;else third=(int)start;
            }
            return true;
        }

        public void Step()
        {
            if(Complete)return;
            var f=Fight;
            int tick=f.Tick+1;
            var hero=f.A;
            Act action=Act.Idle;
            if(combo && (tick==First || tick==second || tick==third))action=Act.Blade;
            if(tick==guard)action=Act.Guard;
            if(tick==Heavy && hero.Hand[0]==heavy && hero.Sp>=heavy.cost && hero.CastReady<=tick)
                action=Act.Left;
            f.Step(new Order(action));

            // Preview after Step: its cast and warning stay visible in this tick's event list.
            if(tick==First && !combo)
                f.Preview(hero,Sample("response_tap","轻击预览",AttackKind.Basic,30,9,Cue.Slash));
            if(tick==Tell && incoming!=null)f.Preview(f.B,incoming);
            if(tick==Heavy && action==Act.Idle && hero.CastReady<=tick)f.Preview(hero,heavy);
            foreach(var e in f.Events)
            {
                switch(e.Kind)
                {
                    case PulseEvent.Swing: Caption=e.Value switch {0=>"起斩",1=>"追斩",_=>"重斩"};break;
                    case PulseEvent.Cast: Caption=e.Source==f.B.Id?"来袭":tick==First?"轻击预览":"红技蓄力";break;
                    case PulseEvent.Guard: Caption="架势";break;
                    case PulseEvent.Perfect: Caption="完美格挡";break;
                    case PulseEvent.Damage when e.Value>0 && e.Hit.Kind==AttackKind.Red:
                        Caption="红技重击";break;
                }
            }
        }
    }
}
