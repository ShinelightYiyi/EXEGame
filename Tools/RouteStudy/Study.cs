using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using Neon;
using Neon.Pulse;

// Single-threaded paired experiment. Each run owns a fresh Journey and follows
// its public choices. Policy decisions never sample future rewards or rewind.
public static class RouteStudy
{
    enum Draft { Skip, AddFirst, Cheaper, AddTarget, SwapTarget, OneCheap, Protect }
    enum Shop { Standard, None, Remove, Hybrid, Double, Wall, Conserve, Redirect, Rain, RainTempo }
    sealed class Policy
    {
        public string Id,Against,Route;
        public Draft Draft;
        public Shop Shop;
        public bool Hold,Discount;
        public int Variant;
        public bool EliteTune;
        public Policy(string name,string against="base",string route="NNN",Draft draft=Draft.Skip,
            Shop shop=Shop.Standard,bool hold=false,bool discount=false,int variant=0,bool tune=false)
        {
            Variant=variant;EliteTune=tune;Id=name;Against=against;Route=route;Draft=draft;Shop=shop;Hold=hold;Discount=discount;
        }
    }
    static readonly Policy[] Plans={
        new("base"),new("noShop",shop:Shop.None),
        new("first",draft:Draft.AddFirst),new("cheap",draft:Draft.Cheaper),
        new("add",draft:Draft.AddTarget),new("swap",draft:Draft.SwapTarget),
        new("remove",shop:Shop.Remove),new("pair22",shop:Shop.Hybrid,discount:true),
        new("parry",route:"PNN"),new("hold",hold:true),
        new("bank","hold","NBN",hold:true),new("both","bank","PBN",hold:true),
        new("danger2",route:"DNN"),new("double","danger2","DNN",shop:Shop.Double),
        new("danger3",route:"NDN"),new("danger4",route:"NND"),new("all",route:"DDD"),
        new("riskSwap","all","DDD",Draft.SwapTarget),
        new("jobsSwap","both","PBN",Draft.SwapTarget,hold:true),
        new("oneCheap","cheap",draft:Draft.OneCheap),new("protect","cheap",draft:Draft.Protect),
        new("wallUp",shop:Shop.Wall),new("rift1",variant:1),new("ember2",variant:2),
        new("bothLow",variant:3),new("riskRift","all","DDD",variant:1),
        new("riskEmber","all","DDD",variant:2),new("protectRift","protect",draft:Draft.Protect,variant:1),
        new("eliteTune","danger3","NDN",tune:true),new("allTune","all","DDD",tune:true),
        new("rainFast",variant:4),new("rainFast2",variant:5),new("riskFast","all","DDD",variant:4),
        new("rainEnd",variant:6),new("rainPower",variant:7),new("riskEnd","all","DDD",variant:6),
        new("conserve",shop:Shop.Conserve),new("redirect","danger2","DNN",shop:Shop.Redirect),
        new("dangerFast","danger3","NDN",variant:4),
        new("rainShop",shop:Shop.Rain),new("fastShop","rainShop",shop:Shop.RainTempo),
        new("rainElite","danger3","NDN",shop:Shop.Rain),new("fastElite","rainElite","NDN",shop:Shop.RainTempo),
        new("rainAll","all","DDD",shop:Shop.Rain),new("fastAll","rainAll","DDD",shop:Shop.RainTempo)
    };

    sealed class Row
    {
        public int Seed,Preset,Stride;
        public string Policy,Changes="",Upgraded="";
        public int Reached,Won,Picked,Swapped,Repaired,Restored,Trimmed,Upgrades,ShopMoney,ShopLife,DeadCash;
        public int Parry,Bank,Echo,Adapter,Skyway,AdapterReady,WallCasts,WallBlocks,TwinCasts,TwinHits,RainCasts,RainHits;
        public int Entry,Fuel,Cards,Life,BossHp,SecondsTicks,Finish,ActualCharge;
        public int[] Loss=new int[4];
        public string Detail()=>string.Join(",",new object[]{
            Policy,Preset,Stride,Seed,Reached,Won,Changes,Upgraded,Picked,Swapped,Repaired,Restored,Trimmed,
            Upgrades,ShopMoney,ShopLife,DeadCash,Parry,Bank,Echo,AdapterReady,Adapter,Skyway,
            WallCasts,WallBlocks,TwinCasts,TwinHits,RainCasts,RainHits,Entry,Fuel,Cards,Life,BossHp,SecondsTicks,Finish,ActualCharge,
            Loss[0],Loss[1],Loss[2],Loss[3]});
    }

    static bool LosesUniqueTool(Journey j,int slot,string incoming)
    {
        bool Has(string id,Effect e)=>j.Book.Find(id).beats.Exists(t=>t.effect==e && (e!=Effect.Move||t.power>0));
        bool Last(Effect e)=>Has(j.Deck[slot],e)&&!Has(incoming,e)&&j.Deck.Count(id=>Has(id,e))==1;
        return Last(Effect.Move)||Last(Effect.Fracture);
    }

    static void ChooseDraft(Journey j,Policy p,Row r)
    {
        int pick=-1,replace=-1;
        if(p.Draft==Draft.AddFirst)pick=j.Offers.Count>0?0:-1;
        if(p.Draft==Draft.Cheaper || p.Draft==Draft.Protect || p.Draft==Draft.OneCheap&&r.Picked==0)
        {
            int best=0;
            for(int i=0;i<j.Offers.Count;i++)
            {
                int slot=j.CheaperSlot(i);
                if(slot<0)continue;
                if(p.Draft==Draft.Protect && LosesUniqueTool(j,slot,j.Offers[i]))continue;
                int saved=j.Book.Find(j.Deck[slot]).cost-j.Book.Find(j.Offers[i]).cost;
                if(saved>best){pick=i;replace=slot;best=saved;}
            }
        }
        if((p.Draft==Draft.SwapTarget||p.Draft==Draft.AddTarget)&&r.Picked==0)
        {
            // Keep the preset's core cards. Fill a missing single-cell white
            // attack in tempo, or add a same-row red attack in the wall deck.
            pick=j.Offers.IndexOf(j.Preset==1?"volta":"arc");
            if(pick>=0&&p.Draft==Draft.SwapTarget)replace=j.Deck.IndexOf("twin");
        }
        string change=pick<0?"-":(replace>=0?j.Deck[replace]+">":"+")+j.Offers[pick];
        if(!j.Take(pick,replace))throw new InvalidOperationException("Invalid reward choice");
        r.Changes+=(j.Sector==0?"":"|")+change;
        if(pick>=0)r.Picked++;
        if(replace>=0)r.Swapped++;
    }
    static void Workshop(Journey j,Policy p,Row r)
    {
        r.ShopMoney=j.Money;
        r.ShopLife=j.Life;
        string main=p.Shop==Shop.Rain||p.Shop==Shop.RainTempo?"ember":j.Preset==1?"arc":"tag";
        void Upgrade(string id)
        {
            if(!j.Upgrade(j.Deck.IndexOf(id)))return;
            r.Upgrades++;r.Upgraded+=(r.Upgrades>1?"|":"")+id;
        }
        bool Trim()
        {
            if(!j.Remove(j.Deck.IndexOf("twin")))return false;
            r.Trimmed++;return true;
        }
        if(p.Shop!=Shop.None)
        {
            if(p.Shop==Shop.Remove)Trim();else Upgrade(p.Shop==Shop.Wall?"rift":main);
            if(p.Shop==Shop.Double)Upgrade(j.Preset==1?"tag":"volta");
            if(p.Shop==Shop.Hybrid && j.Max-j.Life<=j.Settings.normalHeal)Trim();
            int old=j.Life;
            // Only suppress a repair when the selected next fork covers the
            // entire wound anyway. Full-health runs still follow the baseline.
            if((p.Shop==Shop.Conserve||p.Shop==Shop.Redirect) && old<j.Max &&
                p.Route[1]!='D' && j.Max-old<=j.Settings.normalHeal)
            {
                if(p.Shop==Shop.Redirect)Upgrade(j.Preset==1?"tag":"volta");
            }
            else if(j.Repair()){r.Repaired++;r.Restored+=j.Life-old;}
        }
        r.DeadCash=j.Money;
        if((p.Shop==Shop.Rain || p.Shop==Shop.RainTempo) && !j.Enhanced.Contains("ember"))
            throw new InvalidOperationException("Missing rain upgrade");
        j.Leave();
    }

    // Freeze the historical controls even when the shipping library opts into haste.
    // Only the three fast workshop arms use the actual Journey enhancement path.
    static CombatBook StudyBook(bool tempo=false)
    {
        var book=new CombatBook();
        SignalDefaults.Populate(book);
        foreach(var card in book.skills)card.upgradeHaste=0;
        if(tempo)book.Find("ember").upgradeHaste=30;
        return book;
    }

    // Separate counterfactual: retime unupgraded rain from the very first encounter.
    static void ShortenRain(CombatBook book)
    {
        var rain=book.Find("ember");
        rain.beats[0].tick=48;rain.beats[1].tick=72;
    }
    static int N(Dictionary<string,int> m,string id)=>m.TryGetValue(id,out int value)?value:0;

    static Row Trial(CombatBook b,int seed,int preset,int stride,Policy p)
    {
        var r=new Row{Policy=p.Id,Seed=seed,Preset=preset,Stride=stride};
        var j=new Journey(b,seed,preset);
        for(int sector=0;sector<4;sector++)
        {
            if(j.Node!=Node.Briefing || j.Sector!=sector)throw new InvalidOperationException("Node mismatch");
            r.Reached=sector+1;
            if(sector==3){r.Entry=j.Life;r.Fuel=j.Fuel;r.Cards=j.Deck.Count;}
            var f=j.Launch();
            var u=f.A;
            if(p.Shop==Shop.Rain || p.Shop==Shop.RainTempo)
            {
                bool fast=p.Shop==Shop.RainTempo && sector>=2;
                var card=u.Hand.Concat(u.Stack).Single(s=>s.id=="ember");
                if(card.beats[0].tick!=(fast?48:66) || card.beats[1].tick!=(fast?72:102) ||
                    card.EndTick!=(fast?90:120) || b.Find("ember").EndTick!=120)
                    throw new InvalidOperationException("Unexpected expedition rain timing or modified source");
            }
            var bot=new Pilot(unchecked(73*seed+811+733*sector),1);
            while(!f.Ended && f.Tick<180*Fight.Hz)
            {
                Order order=f.Tick%stride==0?bot.Think(f,u):default;
                if(p.Hold && sector==2 && order.Key==Act.Finish)order=new Order(Act.Shot);
                bool quick=u.QuickSwap;
                j.Play(order);
                if(quick && !u.QuickSwap)r.Adapter++;
                if(!quick && u.QuickSwap)r.AdapterReady++;
                if(u.EchoReady==f.Tick+360)r.Echo++;
                if(u.SkyReady==f.Tick+480)r.Skyway++;
                foreach(var e in f.Events)
                    if(e.Source==0 && e.Kind==PulseEvent.Charge)r.ActualCharge+=e.Value;
            }
            if(!f.Ended)throw new InvalidOperationException("Encounter exceeded 180s");
            r.Loss[sector]=u.Stats.Lost;
            if(sector==1 && j.ContractWon)r.Parry++;
            if(sector==2 && j.ContractWon)r.Bank++;
            if(sector==3)r.BossHp=f.B.Hp;
            if(f.Winner!=0 || sector==3)break;
            ChooseDraft(j,p,r);
            if(sector==2 && p.EliteTune)
            {
                // Deliberate counterfactual, only on this tool's post-elite branch:
                // buy one ordinary enhancement for a surviving frequent damage card.
                string id=j.Deck.Where(k=>!j.Enhanced.Contains(k)&&b.Find(k).charge==ChargeRule.Hit)
                    .OrderByDescending(k=>N(j.Totals.Connected,k)).First();
                if(!j.Danger || j.Money<b.journey.upgradeCost || !j.Enhanced.Add(id))
                    throw new InvalidOperationException("Elite tune not available");
                j.Money-=b.journey.upgradeCost;
                r.Upgraded+="|bonus:"+id;r.Upgrades++;
            }
            if(j.Node==Node.Shop)Workshop(j,p,r);
            char fork=p.Route[sector];
            if(fork=='P'||fork=='B')
            {
                if(!j.ChooseContract())throw new InvalidOperationException("Contract missing");
            }
            else j.Choose(fork=='D');
        }
        r.Won=j.Node==Node.Complete?1:0;
        r.Life=j.Life;
        r.SecondsTicks=j.Ticks;r.Finish=j.Totals.Finishes;
        r.WallCasts=N(j.Totals.Played,"rift");r.WallBlocks=N(j.Totals.Connected,"rift");
        r.TwinCasts=N(j.Totals.Played,"twin");r.TwinHits=N(j.Totals.Connected,"twin");
        r.RainCasts=N(j.Totals.Played,"ember");r.RainHits=N(j.Totals.Connected,"ember");
        if(r.ActualCharge!=r.Finish*b.rules.ultMax+j.Fuel)throw new InvalidOperationException("Fuel accounting failed");
        return r;
    }

    static string Mean(IEnumerable<int> values)
    {
        var list=values.ToArray();
        return list.Length>0?list.Average().ToString("F2",CultureInfo.InvariantCulture):"-";
    }
    static string Report(CombatBook book,Policy p,int preset,int stride,Row[] rows,Row[] reference)
    {
        int gains=0,drops=0,changed=0;
        for(int i=0;i<rows.Length;i++)
        {
            if(reference[i].Seed!=rows[i].Seed)throw new InvalidOperationException("Bad seed pairing");
            if(rows[i].Won>reference[i].Won)gains++;
            if(rows[i].Won<reference[i].Won)drops++;
            if(rows[i].Changes!=reference[i].Changes || rows[i].Trimmed!=reference[i].Trimmed ||
               rows[i].Upgraded!=reference[i].Upgraded || rows[i].Repaired!=reference[i].Repaired)changed++;
        }
        var boss=rows.Where(r=>r.Reached==4).ToArray();
        var shop=rows.Where(r=>r.Reached>=3).ToArray();
        return string.Join(",",new object[]{
            p.Id,p.Against,preset,stride,rows.Length,rows.Sum(r=>r.Won),gains,drops,changed,boss.Length,
            Mean(boss.Select(r=>r.Entry)),Mean(boss.Select(r=>r.Fuel)),Mean(boss.Select(r=>r.Cards)),
            Mean(boss.Select(r=>r.Life-r.BossHp)),Mean(rows.Select(r=>r.ActualCharge)),Mean(rows.Select(r=>r.Finish)),
            rows.Count(r=>r.Picked>0),rows.Sum(r=>r.Picked),rows.Sum(r=>r.Swapped),
            shop.Count(r=>r.ShopLife==book.feel.health),shop.Count(r=>r.Repaired>0 && r.ShopLife+book.journey.normalHeal>=book.feel.health && p.Route[1]!='D'),shop.Sum(r=>r.Trimmed),shop.Sum(r=>r.Upgrades),shop.Sum(r=>r.Repaired),
            shop.Sum(r=>r.Restored),Mean(shop.Select(r=>r.DeadCash)),rows.Sum(r=>r.Parry),rows.Sum(r=>r.Bank),
            rows.Count(r=>r.Echo>0),rows.Count(r=>r.AdapterReady>0),rows.Count(r=>r.Adapter>0),rows.Count(r=>r.Skyway>0),
            rows.Sum(r=>r.WallCasts),rows.Sum(r=>r.WallBlocks),rows.Sum(r=>r.TwinCasts),rows.Sum(r=>r.TwinHits),rows.Sum(r=>r.RainCasts),rows.Sum(r=>r.RainHits),
            Mean(rows.Where(r=>r.Reached>=2).Select(r=>r.Loss[1])),Mean(shop.Select(r=>r.Loss[2])),
            Mean(boss.Select(r=>r.Loss[3]))});
    }

    public static string Run(int firstSeed,int count,bool detail)
    {
        var baseline=StudyBook();
        var tempo=StudyBook(tempo:true);
        var discount=StudyBook();
        discount.journey.removeCost=22; // Private candidate. The asset is never loaded.
        var variants=new CombatBook[8];
        variants[0]=baseline;
        for(int i=1;i<variants.Length;i++)
        {
            variants[i]=StudyBook();
            var rain=variants[i].Find("ember");
            if(i==1||i==3)variants[i].Find("rift").cost=1;
            if(i==2||i==3||i==5)rain.cost=2;
            if(i==4||i==5)ShortenRain(variants[i]);
            if(i==6)rain.after=0;
            if(i==7)foreach(var beat in rain.beats)beat.power+=4;
        }
        var text=new StringBuilder();
        text.AppendLine(detail?
            "policy,preset,stride,seed,reached,won,choices,upgraded,picked,swaps,repairs,restored,trims,upgrades,shop_money,shop_hp,unspent,parry,bank,echo,adapter_ready,adapter,skyway,rift_plays,rift_links,twin_plays,twin_links,ember_plays,ember_links,boss_entry,boss_fuel,boss_cards,hp,boss_hp,ticks,finish,charge,loss1,loss2,loss3,loss4":
            "policy,vs,preset,stride,n,wins,gains,drops,choices_changed,boss_runs,boss_entry,boss_fuel,boss_cards,boss_margin,charge,finishes,takers,picks,swaps,full_shop,covered_repair,trims,upgrades,repairs,restored,unspent,parry,bank,echo_runs,adapter_ready_runs,adapter_runs,skyway_runs,rift_plays,rift_links,twin_plays,twin_links,ember_plays,ember_links,loss2,loss3,loss4");
        foreach(int preset in new[]{1,2})
        foreach(int stride in new[]{1,6})
        {
            var groups=new Dictionary<string,Row[]>();
            foreach(var p in Plans)
            {
                if(preset!=2 && (p.Variant>0||p.Shop==Shop.Wall||p.Shop==Shop.Rain||p.Shop==Shop.RainTempo))continue;
                var rows=new Row[count];
                for(int i=0;i<count;i++)
                {
                    rows[i]=Trial(p.Shop==Shop.RainTempo?tempo:p.Discount?discount:variants[p.Variant],firstSeed+i,preset,stride,p);
                    if(detail)text.AppendLine(rows[i].Detail());
                }
                groups.Add(p.Id,rows);
                if(p.Shop==Shop.RainTempo)
                    for(int i=0;i<count;i++)
                    {
                        var a=rows[i];var b=groups[p.Against][i];
                        if(a.ShopLife!=b.ShopLife || a.ShopMoney!=b.ShopMoney || a.Upgraded!=b.Upgraded ||
                           a.Loss[0]!=b.Loss[0] || a.Loss[1]!=b.Loss[1])
                            throw new InvalidOperationException("Workshop timings leaked into opening encounters");
                    }
                if(p.Shop==Shop.Conserve)
                    for(int i=0;i<count;i++)
                    {
                        var a=rows[i];var b=groups[p.Against][i];
                        if(a.Won!=b.Won || a.Entry!=b.Entry || a.Life!=b.Life || a.SecondsTicks!=b.SecondsTicks ||
                           a.Fuel!=b.Fuel || a.BossHp!=b.BossHp || a.ActualCharge!=b.ActualCharge)
                            throw new InvalidOperationException("Skipping a redundant repair changed combat");
                    }
                if(!detail)text.AppendLine(Report(baseline,p,preset,stride,rows,groups[p.Against]));
            }
        }
        return text.ToString();
    }
}
