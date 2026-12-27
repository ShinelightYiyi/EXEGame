using System;

namespace Neon.Pulse
{
    // An inexpensive projection. No deck writes, RNG draws or changes to reward state.
    public readonly struct DraftProfile
    {
        public readonly int Count, Cost, Affordable, Red, White;
        public readonly bool HasFracture, LosesUpgrade;

        internal DraftProfile(Journey run,int offer,int replace)
        {
            Count=run.Deck.Count+(offer>=0 && replace<0?1:0);
            Cost=Affordable=Red=White=0;
            HasFracture=false;
            LosesUpgrade=replace>=0 && run.Enhanced.Contains(run.Deck[replace]);
            for(int i=0;i<Count;i++)
            {
                string id=i==replace || i==run.Deck.Count?run.Offers[offer]:run.Deck[i];
                Skill skill=run.Book.Find(id);
                Cost+=skill.cost;
                if(skill.cost<=run.Book.rules.startPoints)Affordable++;
                switch(skill.Category)
                {
                    case AttackKind.Red:Red++;break;
                    case AttackKind.White:White++;break;
                }
                foreach(var beat in skill.beats)
                    if(beat.effect==Effect.Fracture)HasFracture=true;
            }
        }
    }

    public sealed partial class Journey
    {
        public DraftProfile Composition=>new(this,-1,-1);

        public bool PreviewDraft(int offer,int replace,out DraftProfile result)
        {
            result=default;
            if(!CanTake(offer,replace))return false;
            result=new DraftProfile(this,offer,replace);
            return true;
        }

        // One optional comparison target. Keep the first equally good slot so
        // highlighting it cannot affect the reward RNG or the keyboard cursor.
        public int CheaperSlot(int offer)
        {
            if(Node!=Node.Spoils || (uint)offer>=(uint)Offers.Count)return -1;
            var before=Composition;
            int best=-1,cost=before.Cost;
            for(int i=0;i<Deck.Count;i++)
            {
                if(!PreviewDraft(offer,i,out var after) || after.LosesUpgrade ||
                    after.Cost>=cost || after.Affordable==0 ||
                    (before.Red>0 && after.Red==0) || (before.White>0 && after.White==0))continue;
                best=i;cost=after.Cost;
            }
            return best;
        }

        // Maximum per cast after the card-specific condition succeeds. Charge is
        // credited once even if a skill strikes several times or hits two enemies.
        public int ChargeCeiling(Skill card)=>card==null || card.charge==ChargeRule.None
            ?0:Math.Min(card.cost,Book.rules.chargeCap);
    }
}
