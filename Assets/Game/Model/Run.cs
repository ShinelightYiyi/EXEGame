using System;
using System.Collections.Generic;

namespace Neon
{
    public enum Stage { Battle, Loot, Fork, Workshop, Victory, Defeat }
    public enum Relic { Capacitor, Edge, Nanite, Reticle }
    public enum Service { Repair, Upgrade, Remove, Overclock }

    public sealed class Card
    {
        public readonly Skill Data;
        public bool Upgraded;
        public Card(Skill data) => Data = data;
        public int Scale(int power) => Upgraded ? (int)Math.Round(power * 1.5f, MidpointRounding.AwayFromZero) : power;
    }

    // Owns one expedition. Choices affect this model, never the designer's assets.
    public sealed class Run
    {
        public readonly CombatBook Book;
        public readonly List<Card> Deck = new();
        public readonly List<Skill> Offers = new();
        public readonly List<Relic> Relics = new();
        public readonly Random Random;
        public readonly bool Training;
        public Stage Stage { get; private set; }
        public Battle Battle { get; private set; }
        public int Index { get; private set; }
        public bool Elite { get; private set; }
        public int Hp, Credits, Perfects, TotalDamage, Kills, Casts, Slashes;
        public float Elapsed;
        public Relic Prize { get; private set; }
        public int MaxHp => Math.Max(1,Book.feel.health);
        public string Zone => Training ? "调试靶场" : Index == 3 ? "天枢之巅" : Index == 0 ? "天际线" :
            Index == 1 ? (Elite ? "红区暗巷" : "环线月台") : (Elite ? "断电中枢" : "数据高架");

        public Run(CombatBook book,int seed=1,bool training=false)
        {
            Book=book; Training=training; Random=new Random(seed);
            foreach(var id in book.deck)
            {
                var skill=book.Find(id);
                if(skill!=null)Deck.Add(new Card(skill));
            }
            if(Deck.Count<2)throw new ArgumentException("起始牌组至少需要两张有效技能");
            Hp=MaxHp;
            StartBattle();
        }
        public bool Has(Relic item) => Relics.Contains(item);

        void StartBattle()
        {
            Stage=Stage.Battle;
            Battle=new Battle(this);
        }
        internal void Resolve(bool won)
        {
            if(Training||Stage!=Stage.Battle)return;
            if(!won){Stage=Stage.Defeat;return;}
            if(Index==3){Stage=Stage.Victory;return;}
            Credits+=Elite?48:30;
            if(Elite)Relics.Add(Prize);
            Offers.Clear();
            var pool=new List<Skill>(Book.skills);
            while(Offers.Count<3&&pool.Count>0)
            {
                int i=Random.Next(pool.Count);
                if(pool[i]!=null)Offers.Add(pool[i]);
                pool.RemoveAt(i);
            }
            Stage=Stage.Loot;
        }
        public void Take(int choice)
        {
            if(Stage!=Stage.Loot||choice< -1||choice>=Offers.Count)return;
            if(choice<0)Hp=Math.Min(MaxHp,Hp+16);
            else Deck.Add(new Card(Offers[choice]));
            Index++;
            if(Index==2)Stage=Stage.Workshop;
            else if(Index==3){Elite=false;StartBattle();}
            else Fork();
        }
        void Fork()
        {
            Stage=Stage.Fork;
            do Prize=(Relic)Random.Next(4);while(Has(Prize));
        }
        public void Choose(bool elite)
        {
            if(Stage!=Stage.Fork)return;
            Elite=elite;
            if(!elite)Hp=Math.Min(MaxHp,Hp+22);
            StartBattle();
        }
        public static int Price(Service item) => item switch
        {
            Service.Repair=>22, Service.Upgrade=>38,Service.Remove=>24,_=>55
        };
        public bool Buy(Service item,int card=-1)
        {
            if(Stage!=Stage.Workshop||Credits<Price(item))return false;
            switch(item)
            {
                case Service.Repair:
                    if(Hp>=MaxHp)return false;
                    Hp=Math.Min(MaxHp,Hp+55);break;
                case Service.Upgrade:
                    if(card<0||card>=Deck.Count||Deck[card].Upgraded)return false;
                    Deck[card].Upgraded=true;break;
                case Service.Remove:
                    if(card<0||card>=Deck.Count||Deck.Count<=2)return false;
                    Deck.RemoveAt(card);break;
                case Service.Overclock:
                    if(Has(Relic.Capacitor))return false;
                    Relics.Add(Relic.Capacitor);break;
                default:return false;
            }
            Credits-=Price(item);
            return true;
        }
        public void LeaveShop(){if(Stage==Stage.Workshop)Fork();}
    }
}
