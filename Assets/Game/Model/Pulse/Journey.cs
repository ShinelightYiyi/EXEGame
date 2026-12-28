using System;
using System.Collections.Generic;

namespace Neon.Pulse
{
    public enum Node { Briefing, Clash, Spoils, Shop, Route, Complete, Lost }

    // A run owns its copies of the deck and enhancements. Resource assets are
    // never mutated when the player buys, drops or upgrades a card.
    public sealed partial class Journey
    {
        public readonly CombatBook Book;
        public readonly List<string> Deck=new(), Offers=new();
        public readonly HashSet<string> Enhanced=new();
        public readonly List<string> Route=new();
        public readonly List<byte> Tape=new();
        public readonly Stats Totals=new();
        public readonly int Seed, Preset;
        public int Life, Fuel, Money, Sector, Charms, Ticks, Battles;
        public bool Danger, Reversed;
        public Node Node {get;private set;}=Node.Briefing;
        public Fight Fight {get;private set;}
        public int Max=>Book.feel.health;
        public Charm Prize=>Sector==0?Charm.Echo:Sector==1?Charm.Adapter:Charm.Skyway;
        public string Zone=>Name(Sector);
        public static string Name(int index)=>index switch{0=>"天际线",1=>"环线月台",2=>"数据高架",_=>"天枢之巅"};
        public static string Label(Charm c)=>c switch{Charm.Echo=>"回声片",Charm.Adapter=>"双向接头",_=>"空轨"};
        public static string Detail(Charm c)=>c switch
        {
            Charm.Echo=>"完美挡后 1.2 秒内出红牌，命中获得 6 盾",
            Charm.Adapter=>"刀枪变招成功，下次换牌即时完成",
            _=>"白刃逼出走位，下次红招命中追加 6 伤"
        };
        public ExpeditionRules Settings=>Book.journey;
        public int Revenue=>Danger?Settings.dangerRevenue:Settings.normalRevenue;
        public int DraftHeal=>Sector==2?Settings.lastDraftHeal:Settings.draftHeal;
        public int SkipHeal=>Sector==2?Settings.lastSkipHeal:Settings.skipHeal;
        int random, battleSeed, initialLife, initialFuel, initialCharms;
        string[] ordered;
        public Journey(CombatBook book,int seed,int preset=0)
        {
            Book=book;Seed=random=seed;Life=Max;
            Preset=preset==1||preset==2?preset:0;
            var selected=book.openings?.Adventure(book,Preset);
            if(selected==null||selected.Count<5||selected.Count>9||selected.Exists(s=>book.Find(s)==null))
                selected=book.deck;
            Deck.AddRange(selected);
            Prepare();
        }
        int Next(int count)
        {
            random=unchecked(1103515245*random+12345);
            return (int)(((uint)random>>8)%(uint)count);
        }
        partial void RecordDeck();
        // Optional hooks keep the standalone balance runner's original source list valid.
        partial void AdjustOpening(ref int points);
        partial void ApplyContracts(Unit hero);
        partial void SettleContract(bool won);
        void Prepare()
        {
            Node=Node.Briefing;Reversed=false;
            RecordDeck();
            ordered=Deck.ToArray();battleSeed=Next(1<<24);
            if(Sector>0)
            {
                for(int i=ordered.Length-1;i>0;i--)
                {
                    int j=Next(i+1);
                    (ordered[i],ordered[j])=(ordered[j],ordered[i]);
                }
                int points=Book.rules.startPoints;
                AdjustOpening(ref points);
                int one=Array.FindIndex(ordered,id=>Book.Find(id).cost<=points);
                // No zero-cost card? Keep the usual affordable draw after one earned point.
                if(one<0 && points<Book.rules.startPoints)
                    one=Array.FindIndex(ordered,id=>Book.Find(id).cost<=Book.rules.startPoints);
                if(one>1)(ordered[one],ordered[0])=(ordered[0],ordered[one]);
            }
            initialLife=Life;initialFuel=Fuel;initialCharms=Charms;
        }
        public Skill Opening(int slot)=>Book.Find(ordered[Reversed?1-slot:slot]);
        public void Reverse()
        {
            if(Node==Node.Briefing)Reversed=!Reversed;
        }
        public Fight Launch()
        {
            if(Node!=Node.Briefing)return Fight;
            Node=Node.Clash;Tape.Clear();
            Fight=Rebuild();return Fight;
        }
        public Fight Retry()
        {
            if(Node!=Node.Clash)return Fight;
            Tape.Clear();
            return Fight=Rebuild();
        }
        public Fight Rebuild(int until=0)
        {
            var f=new Fight(Book,battleSeed);
            var u=f.AddHero(0,6,ordered);
            if(Reversed)(u.Hand[0],u.Hand[1])=(u.Hand[1],u.Hand[0]);
            u.Hp=initialLife;u.Fuel=initialFuel;u.Charms=initialCharms;
            ApplyContracts(u);
            u.Upgrades.UnionWith(Enhanced);
            if(Enhanced.Count!=0)
            {
                for(int i=0;i<u.Hand.Length;i++)
                    if(u.Hand[i]!=null&&Enhanced.Contains(u.Hand[i].id))
                        u.Hand[i]=UpgradeTempo.Apply(u.Hand[i]);
                for(int i=0;i<u.Stack.Count;i++)
                    if(Enhanced.Contains(u.Stack[i].id))u.Stack[i]=UpgradeTempo.Apply(u.Stack[i]);
            }
            f.AddEnemy(Sector,6,Danger);
            if(Danger&&Sector==1)f.AddEnemy(0,9,false,103);
            if(Danger&&Sector>=2)
            {
                var foe=f.B;
                var variant=foe.Enemy=foe.Enemy.ForEncounter();
                variant.hp+=Sector==2?Settings.eliteHealth:Settings.bossHealth;
                foe.Hp=foe.Max=variant.hp;
                if(Sector==2)
                {
                    if(variant.ultEvery>0&&Settings.elitePeriod>0)variant.ultEvery=Settings.elitePeriod;
                }
                else
                {
                    Relieve(variant.special,Settings.bossSpecialRelief);
                    Relieve(variant.ultimate,Settings.bossFinishRelief);
                }
            }
            int n=Math.Min(until,Tape.Count);
            for(int i=0;i<n;i++)if(Order.Decode(Tape[i],out var cmd))f.Step(cmd);
            return f;
        }
        static void Relieve(Skill skill,int amount)
        {
            if(skill==null)return;
            foreach(var b in skill.beats)
                if(b.effect==Effect.Damage&&b.power>0)b.power=Math.Max(1,b.power-amount);
        }
        public void Play(Order order)
        {
            if(Node!=Node.Clash)return;
            Fight.Step(order);Tape.Add(order.Code);
            if(!Fight.Ended)return;
            var hero=Fight.A;
            Life=hero.Hp;Fuel=hero.Fuel;Ticks+=Fight.Tick; Battles++;
            Collect(hero.Stats);
            SettleContract(Fight.Winner==0);
            Route.Add(Zone+(Danger?" · 危险":""));
            if(Fight.Winner!=0){Node=Node.Lost;return;}
            Money+=Revenue;
            if(Sector>=3){Node=Node.Complete;return;}
            Roll();
            Node=Node.Spoils;
        }
        void Collect(Stats s)
        {
            Totals.Perfect+=s.Perfect;Totals.Blocks+=s.Blocks;Totals.Hits+=s.Hits;
            Totals.Damage+=s.Damage;Totals.Paid+=s.Paid;Totals.Earned+=s.Earned;
            Totals.Links+=s.Links;Totals.Evades+=s.Evades;Totals.Skills+=s.Skills;
            Totals.Finishes+=s.Finishes;Totals.Lost+=s.Lost;
            foreach(var pair in s.Played)Stats.Count(Totals.Played,pair.Key,pair.Value);
            foreach(var pair in s.Connected)Stats.Count(Totals.Connected,pair.Key,pair.Value);
            foreach(var pair in s.Held)Stats.Count(Totals.Held,pair.Key,pair.Value);
        }
        void Roll()
        {
            Offers.Clear();
            foreach(var group in new[]{AttackKind.Red,AttackKind.White,AttackKind.Blue})
            {
                var pool=new List<string>();
                foreach(var s in Book.skills)
                {
                    if(s.Category!=group&&!(group==AttackKind.Blue&&s.Category==AttackKind.Grey))continue;
                    if(!Deck.Contains(s.id))pool.Add(s.id);
                }
                if(pool.Count>0)Offers.Add(pool[Next(pool.Count)]);
            }
            var other=Book.skills.FindAll(s=>!Deck.Contains(s.id)&&!Offers.Contains(s.id));
            while(Offers.Count<3 && other.Count>0)
            {
                int p=Next(other.Count);Offers.Add(other[p].id);other.RemoveAt(p);
            }
        }
        public bool CanTake(int offer,int replace=-1)
        {
            if(Node!=Node.Spoils || offer< -1 || offer>=Offers.Count)return false;
            if(offer==-1)return replace==-1;
            return replace==-1?Deck.Count<9:(uint)replace<(uint)Deck.Count;
        }
        public int RewardHealing(bool skip)=>Math.Min(Math.Max(0,Max-Life),skip?SkipHeal:DraftHeal);

        public bool Take(int offer,int replace=-1)
        {
            if(!CanTake(offer,replace))return false;
            if(replace>=0)
            {
                Enhanced.Remove(Deck[replace]);Deck[replace]=Offers[offer];
            }
            else if(offer>=0)Deck.Add(Offers[offer]);
            Life+=RewardHealing(offer<0);
            Node=Sector==1?Node.Shop:Node.Route;return true;
        }
        public bool Repair()
        {
            if(Node!=Node.Shop||Money<Settings.repairCost||Life==Max)return false;
            Money-=Settings.repairCost;Life=(int)Math.Min(Max,(long)Life+Settings.repairHp);return true;
        }
        public bool Upgrade(int index)
        {
            if(Node!=Node.Shop||Money<Settings.upgradeCost||index<0||index>=Deck.Count||!Enhanced.Add(Deck[index]))return false;
            Money-=Settings.upgradeCost;return true;
        }
        public bool Remove(int index)
        {
            if(Node!=Node.Shop||Money<Settings.removeCost||Deck.Count<=5||index<0||index>=Deck.Count)return false;
            int starters=0;
            for(int i=0;i<Deck.Count;i++)if(i!=index&&Book.Find(Deck[i]).cost<=Book.rules.startPoints)starters++;
            if(starters==0)return false;
            Money-=Settings.removeCost; Enhanced.Remove(Deck[index]);Deck.RemoveAt(index);return true;
        }
        public void Leave(){if(Node==Node.Shop)Node=Node.Route;}
        public void Choose(bool danger)
        {
            if(Node!=Node.Route)return;
            Danger=danger;
            // Equip before the encounter, so even a final fork is meaningful.
            if(Danger)Charms|=(int)Prize;
            else Life=(int)Math.Min(Max,(long)Life+Settings.normalHeal);
            Sector++;Prepare();
        }
    }
}
