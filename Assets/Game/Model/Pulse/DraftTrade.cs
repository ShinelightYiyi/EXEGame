namespace Neon.Pulse
{
    // Compare skill cards only. Basic movement, finishers and route bonuses are
    // separate resources, so labels describe the last CARD with this capability.
    public readonly struct DraftTrade
    {
        readonly string label;
        public bool HasLoss=>label!=null;
        public string Label=>label??string.Empty;
        DraftTrade(string label)=>this.label=label;

        [System.Flags]
        enum Ability : byte
        {
            None=0, Forward=1, Retreat=2, Lock=4, Shield=8, White=16, Red=32, Opening=64
        }

        static bool ReadCard(CombatBook book,string id,out Ability value)
        {
            value=Ability.None;
            // The comparison is drawn every frame. Avoid a capturing predicate
            // in CombatBook.Find and keep custom cards independent of their IDs.
            if(string.IsNullOrEmpty(id))return false;
            foreach(var card in book.skills)
            {
                if(card==null || card.id!=id)continue;
                if(card.beats==null || card.beats.Count==0 || card.cost<0 || card.cost>book.rules.maxPoints)return false;
                // Match DraftProfile. A contract from the previous battle does
                // not reduce the standard opening budget shown on this screen.
                if(card.cost<=book.rules.startPoints)value|=Ability.Opening;
                foreach(var b in card.beats)
                {
                    if(b==null || !b.ValidSignalPower)continue;
                    switch(b.effect)
                    {
                        case Effect.Move:value|=b.power>0?Ability.Forward:Ability.Retreat;break;
                        case Effect.Fracture:value|=Ability.Lock;break;
                        case Effect.Shield:value|=Ability.Shield;break;
                        case Effect.Damage:
                            if(b.kind==AttackKind.White)value|=Ability.White;
                            if(b.kind==AttackKind.Red)value|=Ability.Red;
                            break;
                    }
                }
                return true;
            }
            return false;
        }

        public static DraftTrade Read(Journey j,int offer,int slot)
        {
            if(j==null || offer<0 || slot<0 || !j.CanTake(offer,slot) ||
                j.Book==null || j.Book.rules==null || j.Book.skills==null)return default;
            if(!ReadCard(j.Book,j.Deck[slot],out var lost) ||
                !ReadCard(j.Book,j.Offers[offer],out var incoming))return default;
            lost&=~incoming;
            for(int i=0;i<j.Deck.Count && lost!=Ability.None;i++)
            {
                if(i==slot)continue;
                if(!ReadCard(j.Book,j.Deck[i],out var kept))return default;
                lost&=~kept;
            }
            // Prefer effects that are not already counted in the comparison row.
            if((lost&Ability.Forward)!=0)return new("失去唯一前进牌");
            if((lost&Ability.Retreat)!=0)return new("失去唯一后撤牌");
            if((lost&Ability.Lock)!=0)return new("失去唯一封格牌");
            if((lost&Ability.Shield)!=0)return new("失去唯一护盾牌");
            if((lost&Ability.White)!=0)return new("失去唯一白刃牌");
            if((lost&Ability.Red)!=0)return new("失去唯一红弧牌");
            if((lost&Ability.Opening)!=0)return new("失去唯一起手可付牌");
            return default;
        }
    }
}
