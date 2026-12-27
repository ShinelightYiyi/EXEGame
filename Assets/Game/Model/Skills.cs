using System;
using static Neon.Board;

namespace Neon
{
    public sealed partial class Battle
    {
        void Refill(bool mix)
        {
            Queue.Clear();Queue.AddRange(Run.Deck);
            if(mix)for(int i=Queue.Count-1;i>0;i--)
            {
                int j=Run.Random.Next(i+1);
                (Queue[i],Queue[j])=(Queue[j],Queue[i]);
            }
            Hand[0]=Draw();Hand[1]=Draw();Spent=0;
        }
        Card Draw()
        {
            if(Queue.Count==0)return null;
            var next=Queue[0];Queue.RemoveAt(0);return next;
        }
        void Shuffle()
        {
            ShuffleLeft=Math.Max(.01f,Tuning.shuffle);Queue.Clear();Hand[0]=Hand[1]=null;
            Emit(Signal.Shuffle,Player);
        }
        public int Cost(Card card)=>card==null?0:Ready?0:Math.Max(0,card.Data.cost);
        public void Preview(Skill skill)
        {
            if(!Training||skill==null)return;
            Cast(new Card(skill));
        }
        void Cast(Card card)
        {
            StopAction();
            activeCard=card;casting=card.Data;
            boosted=Ready;
            if(boosted)Flow=0;
            triggers=new bool[casting.beats.Count];
            float length=casting.recovery;
            foreach(var beat in casting.beats)if(beat!=null)length=Math.Max(length,beat.time+.001f);
            Animate(Motion.Fire,length);
            unlock=Math.Clamp(casting.cancelAt,0,length);
            Emit(Signal.Cast,Player,boosted?1:0,0,null,casting);
            ExecuteTimeline();
        }
        Enemy First(int mask)
        {
            Enemy first=null;
            foreach(var e in Foes)
                if(e.Alive&&Has(mask,e.Cell)&&(first==null||X(e.Cell)<X(first.Cell)))first=e;
            return first;
        }
        Enemy Nearest()
        {
            Enemy closest=null;int best=int.MaxValue;
            foreach(var e in Foes)if(e.Alive)
            {
                int d=Math.Abs(Y(e.Cell)-Y(Player))+X(e.Cell)+4-X(Player);
                if(d<best){closest=e;best=d;}
            }
            return closest;
        }
        static int Single(Enemy e)=>e==null?0:1<<e.Cell;
        public int Area(Beat beat)
        {
            int row=Row(Player);
            return beat.aim switch
            {
                Aim.Row=>row,Aim.First=>Single(First(row)),Aim.Cross=>Cross(Player),
                Aim.All=>0xffff,Aim.Mask=>beat.mask&65535,Aim.Self=>1<<Player,
                Aim.AdjacentRows=>((row>>4)|(row<<4))&65535,Aim.Nearest=>Single(Nearest()),_=>0
            };
        }
        void ExecuteTimeline()
        {
            // Designers may move markers or insert out of order. Equal times preserve list order.
            int count=Math.Min(triggers.Length,casting.beats.Count);
            // Damage and status at one timestamp refer to the same original target,
            // even when the damage event destroys it.
            float targetTime=-1;
            int first=0,nearest=0;
            for(;;)
            {
                int next=-1;float time=float.PositiveInfinity;
                for(int i=0;i<count;i++)
                {
                    var b=casting.beats[i];
                    if(!triggers[i]&&b!=null&&b.time<=ActionAge+.000001f&&b.time<time){next=i;time=b.time;}
                }
                if(next<0)break;
                if(time!=targetTime)
                {
                    targetTime=time;
                    first=Single(First(Row(Player)));nearest=Single(Nearest());
                }
                var beat=casting.beats[next];
                int area=beat.aim==Aim.First?first:beat.aim==Aim.Nearest?nearest:Area(beat);
                triggers[next]=true;Execute(beat,area);
            }
        }
        void Execute(Beat beat,int area)
        {
            int amount=activeCard.Scale(beat.power);
            if(boosted)amount=(int)Math.Round(amount*1.5f);
            Emit(Signal.Skill,Player,amount,area,beat,casting);
            switch(beat.effect)
            {
                case Effect.Shield:Shield=Math.Clamp(Shield+amount,0,100);return;
                case Effect.Charge:Energy=Math.Clamp(Energy+amount,0,EnergyLimit);return;
                case Effect.Heal:Run.Hp=Math.Clamp(Run.Hp+amount,1,Run.MaxHp);return;
                case Effect.Move:
                    int dest=Player;
                    for(int i=0;i<Math.Min(3,Math.Abs(beat.power));i++)
                    {
                        int next=Step(dest,Math.Sign(beat.power),0);
                        if(HostileFloor[next]>0)break;
                        dest=next;
                    }
                    Previous=Player;Player=dest;Slide=SlideDuration=Math.Max(.01f,Tuning.dashDuration);
                    Emit(Signal.Dash,Previous,dest);return;
                case Effect.Summon:dronePower=amount;SummonLeft=beat.duration;droneTick=.02f;return;
                case Effect.Fracture:
                    for(int i=0;i<16;i++)if(Has(area,i))Broken[i]=beat.duration;
                    return;
            }
            bool hit=false;
            foreach(var e in Foes)
            {
                if(!e.Alive||!Has(area,e.Cell))continue;
                switch(beat.effect)
                {
                    case Effect.Damage:Damage(e,amount);hit=true;break;
                    case Effect.Mark:e.MarkPercent=amount;e.Mark=beat.duration;break;
                    case Effect.Stun:e.Stun=beat.duration;e.Mask=0;e.Wait=.35f;break;
                    case Effect.Burn:e.Burn=beat.duration;e.BurnDamage=amount;e.BurnInterval=.01f;break;
                }
            }
            if(hit)Freeze=Math.Max(Freeze,Tuning.hitStop*.82f);
        }
    }
}
