using System;

namespace Neon.Pulse
{
    // Inspect one authored attack in isolation. This is a disposable fight:
    // no input, events, decks or unit state are shared with a live session.
    public sealed class NormalPreview
    {
        readonly Fight sample;
        public readonly int Impact,Span;
        public readonly Act Attack;
        public readonly int Variant;
        public ActionTiming At(Act next,int offset=1)=>new(sample,sample.A,new Order(next),offset);
        public int Ready(Act next)=>At(next).ReadyAt-sample.Tick;
        public int First(Act next)=>Math.Max(1,Ready(next)-At(next).Window);
        public int Centre(Act next)=>Math.Max(1,Ready(next)-(At(next).Window+1)/2);

        NormalPreview(CombatBook book,int index)
        {
            Attack=index==3?Act.Shot:Act.Blade;
            Variant=index%3;
            sample=new Fight(book,1,false,true);
            var actor=sample.AddHero(0,6,Array.Empty<string>());
            sample.AddHero(1,6,Array.Empty<string>());
            actor.Combo=Variant;actor.ComboUntil=1;
            sample.Step(new Order(Attack));
            Impact=sample.Pending[0].At-sample.Tick;
            Span=Math.Max(Impact,Math.Max(Ready(Act.Left),Math.Max(Ready(Act.Blade),Ready(Act.Guard))))+8;
        }

        public static bool TryCreate(CombatBook book,int index,out NormalPreview preview)
        {
            preview=null;
            var r=book?.rules;
            if((uint)index>3 || r==null || book.feel==null || book.feel.health<1 ||
                r.bladeTicks?.Length!=3 || r.bladeDamage?.Length!=3)return false;
            bool InRange(int n,int min=0)=>n>=min&&n<=36000;
            if(!InRange(r.bufferTicks)||!InRange(r.skillCancel)||!InRange(r.guardCancel)||
                !InRange(r.finisherExtra)||!InRange(r.shotInterval,1)||!InRange(r.shotTicks,1))return false;
            for(int i=0;i<3;i++)if(!InRange(r.bladeTicks[i],1))return false;
            preview=new NormalPreview(book,index);
            return true;
        }
    }
}
