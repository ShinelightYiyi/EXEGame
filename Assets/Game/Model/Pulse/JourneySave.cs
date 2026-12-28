using System;
using System.Collections.Generic;
using System.Linq;

namespace Neon.Pulse
{
    // Plain values only. Unity does not serialize dictionaries or jagged arrays.
    [Serializable]
    public sealed class JourneySave
    {
        [Serializable] public sealed class Loadout { public string[] deck; }
        [Serializable] public sealed class CardStats
        {
            public string id;
            public int played, connected, held;
        }

        public int seed, preset, sector, battles, ticks, life, fuel, money, charms, battleSeed;
        public Node node;
        public bool danger, reversed;
        // Appended fields deliberately default to zero for pre-contract saves.
        public int contractMask,contractRewards,parryBefore,parryCount,bankBefore;
        public Loadout[] starts;
        public string[] deck, ordered, offers, enhanced;
        public int perfect, blocks, hits, evades, damage, paid, links, earned, skills, finishes, lost;
        public CardStats[] cards;
    }

    public sealed partial class Journey
    {
        readonly string[][] starts=new string[4][];
        partial void RecordDeck()=>starts[Sector]=Deck.ToArray();

        public JourneySave ExportSave()
        {
            if(Node==Node.Complete || Node==Node.Lost || (uint)Sector>=4)return null;
            bool playing=Node==Node.Clash;
            var s=new JourneySave
            {
                seed=Seed,preset=Preset,sector=Sector,node=playing?Node.Briefing:Node,
                battles=Battles,ticks=Ticks,danger=Danger,reversed=Reversed,money=Money,battleSeed=this.battleSeed,
                life=playing?initialLife:Life,fuel=playing?initialFuel:Fuel,charms=playing?initialCharms:Charms,
                contractMask=this.contractMask,contractRewards=this.contractRewards,
                parryBefore=this.parryBefore,parryCount=this.parryCount,bankBefore=this.bankBefore,
                starts=starts.Take(Sector+1).Select(d=>new JourneySave.Loadout{deck=d?.ToArray()}).ToArray(),
                deck=Deck.ToArray(),ordered=ordered.ToArray(),offers=Offers.ToArray(),
                enhanced=Enhanced.OrderBy(id=>id,StringComparer.Ordinal).ToArray(),
                perfect=Totals.Perfect,blocks=Totals.Blocks,hits=Totals.Hits,evades=Totals.Evades,
                damage=Totals.Damage,paid=Totals.Paid,links=Totals.Links,earned=Totals.Earned,
                skills=Totals.Skills,finishes=Totals.Finishes,lost=Totals.Lost,
                cards=Totals.Played.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new JourneySave.CardStats
                {
                    id=p.Key,played=p.Value,
                    connected=Totals.Connected.TryGetValue(p.Key,out int n)?n:0,
                    held=Totals.Held.TryGetValue(p.Key,out int t)?t:0
                }).ToArray()
            };
            return TryRestore(Book,s,out _)?s:null;
        }

        public static bool TryRestore(CombatBook book,JourneySave save,out Journey run)
            =>TryRestore(book,save,out run,out _);

        public static bool TryRestore(CombatBook book,JourneySave save,out Journey run,out string error)
        {
            run=null;
            error="战斗库缺失或不兼容";
            if(!UsableBook(book))return false;
            error="存档没有可继续的远征节点";
            if(save==null || (uint)save.preset>2 || (uint)save.sector>3)return false;
            bool before=save.node==Node.Briefing;
            if(!before && (save.sector==3 || !(save.node==Node.Spoils || save.node==Node.Route ||
                (save.node==Node.Shop && save.sector==1))))return false;
            if(save.battles!=save.sector+(before?0:1) || save.ticks<save.battles ||
                (save.battles==0 && save.ticks!=0))return false;
            error="生命、能量、资金或路线无效";
            if(save.life<1 || save.life>book.feel.health || save.fuel<0 || save.fuel>book.rules.ultMax ||
                save.money<0 || (uint)save.charms>=(1u<<save.sector) || save.danger!=DangerAt(save,save.sector) ||
                (save.battles==0 && (save.life!=book.feel.health || save.fuel!=0)))return false;

            var candidate=new Journey(book,save.seed,save.preset);
            error="委托、奖励模块或挑战记录与路线不符";
            if(!candidate.LoadContracts(save))return false;
            error="牌组、奖励或车间记录与本次远征不符";
            if(!candidate.ReplayNodes(save))return false;
            error="战斗统计与牌组或关卡记录不符";
            if(!candidate.LoadTotals(save))return false;
            candidate.Battles=save.battles;candidate.Ticks=save.ticks;candidate.Money=save.money;
            candidate.initialLife=candidate.Life=save.life;
            candidate.initialFuel=candidate.Fuel=save.fuel;
            candidate.initialCharms=candidate.Charms=save.charms;
            candidate.Danger=save.danger;candidate.Reversed=save.reversed;
            candidate.Enhanced.UnionWith(save.enhanced);
            candidate.Node=save.node;
            run=candidate;
            error=null;
            return true;
        }

        bool LoadContracts(JourneySave s)
        {
            const int parry=(int)Charm.Echo,bank=(int)Charm.Adapter;
            if((s.contractMask&~(parry|bank))!=0 || (s.contractMask&s.charms)!=0 ||
                (s.contractMask>>s.sector)!=0 || s.parryBefore<0 || s.parryCount<0 || s.bankBefore<0)return false;
            int rewards=0;
            if((s.contractMask&parry)!=0)
            {
                if(Book.rules.startPoints<=0 || (long)s.parryBefore+s.parryCount>s.perfect)return false;
                if(s.battles<2 && s.parryCount!=0)return false;
                if(s.battles<=2 && s.parryBefore+s.parryCount!=s.perfect)return false;
                if(s.battles>=2 && s.parryCount>=2)rewards|=parry;
            }
            else if(s.parryBefore!=0 || s.parryCount!=0)return false;
            if((s.contractMask&bank)!=0)
            {
                if(s.bankBefore>s.finishes || (s.battles<3 && s.bankBefore!=s.finishes))return false;
                if(s.battles==3 && s.bankBefore==s.finishes && s.fuel==Book.rules.ultMax)rewards|=bank;
            }
            else if(s.bankBefore!=0)return false;
            if(rewards!=s.contractRewards)return false;
            contractMask=s.contractMask;contractRewards=rewards;
            parryBefore=s.parryBefore;parryCount=s.parryCount;bankBefore=s.bankBefore;
            return true;
        }

        static bool UsableBook(CombatBook b)
        {
            static bool Valid(Skill s)=>s?.beats!=null && s.beats.Count>0 && !s.beats.Contains(null);
            // An unused slot may be absent or explicitly empty. A present skill
            // still needs a list that can be copied by Skill.ForEncounter.
            static bool Optional(Skill s)=>s==null || s.beats?.Count==0 || Valid(s);
            if(b==null || b.version!=2 || b.journey==null || !b.journey.Valid || b.feel==null ||
                b.rules==null || b.rules.ultMax<1 || b.rules.bladeDamage?.Length!=3 ||
                b.rules.bladeTicks?.Length!=3 || !Valid(b.ultimate) || b.enemies?.Count!=4 ||
                b.skills==null || b.deck==null || b.deck.Count<5 || b.deck.Count>9)return false;
            var ids=new HashSet<string>();
            foreach(var s in b.skills)
                if(!Valid(s) || string.IsNullOrWhiteSpace(s.id) || !ids.Add(s.id) ||
                    s.cost<0 || s.cost>b.rules.maxPoints)return false;
            return b.deck.TrueForAll(ids.Contains) && b.enemies.TrueForAll(e=>e!=null && e.hp>0 &&
                Valid(e.normal) && Valid(e.special) && Optional(e.alternate) && e.ultEvery>=0 &&
                (e.ultEvery==0 ? Optional(e.ultimate) : Valid(e.ultimate)));
        }

        static bool DangerAt(JourneySave s,int stage)=>stage>0 && (s.charms&(1<<(stage-1)))!=0;

        // Recreate the real RNG cursor. The seed alone is insufficient because a
        // skip, a replacement and a purchase consume different deck sizes later.
        bool ReplayNodes(JourneySave s)
        {
            bool DeckValid(string[] d)=>d!=null && d.Length>=5 && d.Length<=9 && d.All(id=>Book.Find(id)!=null);
            if(s.starts?.Length!=s.sector+1 || s.starts.Any(h=>!DeckValid(h?.deck)) ||
                !DeckValid(s.deck) || !Deck.SequenceEqual(s.starts[0].deck) ||
                s.ordered==null || s.offers==null || s.enhanced==null || s.enhanced.Length>s.deck.Length ||
                s.enhanced.Distinct().Count()!=s.enhanced.Length || !s.enhanced.All(s.deck.Contains))return false;

            long spent=-(long)s.money;
            for(int i=0;i<s.battles;i++)
                spent+=DangerAt(s,i)?Settings.dangerRevenue:Settings.normalRevenue;
            bool workshop=s.sector>=2 || (s.sector==1 && (s.node==Node.Shop || s.node==Node.Route));
            if(spent<0 || (!workshop && (spent!=0 || s.enhanced.Length!=0)) ||
                spent>(long)Settings.normalRevenue+(DangerAt(s,1)?Settings.dangerRevenue:Settings.normalRevenue))return false;

            for(int i=0;i<=s.sector;i++)
            {
                Sector=i;
                if(i>0)Prepare();
                if(i>=s.battles)break;
                Route.Add(Zone+(DangerAt(s,i)?" · 危险":""));
                Roll();
                if(i==s.sector && s.node==Node.Spoils)break;
                var next=i<s.sector?s.starts[i+1].deck:s.deck;
                if(!ValidDraft(s,next,spent))return false;
                Deck.Clear();Deck.AddRange(next);
            }
            return battleSeed==s.battleSeed && Deck.SequenceEqual(s.deck) &&
                ordered.SequenceEqual(s.ordered) && Offers.SequenceEqual(s.offers);
        }

        // Only the workshop after battle two may shrink the deck. For each
        // possible draft, survivors must still occur in the same relative order.
        bool ValidDraft(JourneySave s,string[] next,long spent)
        {
            bool Matches(List<string> draft)
            {
                if(Sector!=1)return draft.SequenceEqual(next);
                if(next.Length>draft.Count || !s.enhanced.All(next.Contains))return false;
                int p=0;
                foreach(string id in draft)if(p<next.Length && next[p]==id)p++;
                if(p!=next.Length)return false;
                int removed=draft.Count-next.Length;
                if(removed>0 && !next.Any(id=>Book.Find(id).cost<=Book.rules.startPoints))return false;
                // A removed card or a later replacement can lose an upgrade.
                bool replaced=s.sector==3 || (s.sector==2 && s.node==Node.Route);
                int max=s.enhanced.Length+removed+(replaced?1:0);
                for(int u=s.enhanced.Length;u<=max;u++)
                {
                    long left=spent-(long)removed*Settings.removeCost-(long)u*Settings.upgradeCost;
                    if(left==0 || (left>0 && Settings.repairCost>0 && left%Settings.repairCost==0 &&
                        (left/Settings.repairCost-1)*Settings.repairHp<Max-1))return true;
                }
                return false;
            }
            if(Matches(Deck))return true;
            foreach(var id in Offers)
                for(int i=0;i<=Deck.Count && i<9;i++)
                {
                    var draft=new List<string>(Deck);
                    if(i==Deck.Count)draft.Add(id);else draft[i]=id;
                    if(Matches(draft))return true;
                }
            return false;
        }

        bool LoadTotals(JourneySave s)
        {
            // Only settled encounters contribute to totals. Parry removes one
            // opening point, leaving room for one additional point to be earned.
            long opening=(long)s.battles*Book.rules.startPoints;
            if(s.battles>=2 && (contractMask&(int)Charm.Echo)!=0)opening--;
            if(s.cards==null || s.cards.Length>Book.skills.Count || s.perfect<0 || s.blocks<0 ||
                (long)s.perfect+s.blocks>s.ticks || s.hits<0 || s.hits>s.ticks || s.evades<0 || s.evades>s.ticks ||
                s.links<0 || s.links>s.hits || s.damage<0 || s.lost<0 || s.earned<0 || s.paid<0 ||
                s.skills<0 || s.finishes<0 || (long)s.skills+s.finishes>s.ticks ||
                s.paid>s.earned+opening || s.earned>s.paid+(long)s.battles*Book.rules.maxPoints-opening ||
                s.lost<Max-s.life ||
                (s.battles==0 && (s.damage!=0 || s.earned!=0 || s.lost!=0)))return false;
            long plays=0,paid=0,charge=0,held=0;
            foreach(var row in s.cards)
            {
                if(string.IsNullOrEmpty(row?.id) || row.played<1 || row.played>s.ticks ||
                    row.connected<0 || row.connected>row.played || row.held<0 || Totals.Played.ContainsKey(row.id) ||
                    !s.starts.Take(s.battles).Any(h=>h.deck.Contains(row.id)))return false;
                var skill=Book.Find(row.id);
                if(row.connected>0 && (skill.cost==0 || skill.charge==ChargeRule.None))return false;
                plays+=row.played;
                paid+=(long)skill.cost*row.played;
                charge+=(long)Math.Min(skill.cost,Book.rules.chargeCap)*row.connected;
                held+=row.held;
                Totals.Played.Add(row.id,row.played);
                if(row.connected>0)Totals.Connected.Add(row.id,row.connected);
                Totals.Held.Add(row.id,row.held);
            }
            if(plays!=s.skills || paid!=s.paid || held>2L*s.ticks ||
                (long)s.finishes*Book.rules.ultMax+s.fuel>charge)return false;
            Totals.Perfect=s.perfect;Totals.Blocks=s.blocks;Totals.Hits=s.hits;Totals.Evades=s.evades;
            Totals.Damage=s.damage;Totals.Paid=s.paid;Totals.Links=s.links;Totals.Earned=s.earned;
            Totals.Skills=s.skills;Totals.Finishes=s.finishes;Totals.Lost=s.lost;
            return true;
        }
    }
}
