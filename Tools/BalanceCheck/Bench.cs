using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Neon;
using Neon.Pulse;

// Uses actual game orders and observable post-step events. The probe never changes a live unit.
static class Bench
{
    const int Hz=Fight.Hz;
    static readonly string[] Levels={"新手","普通","高手"};
    static readonly string[] DeckNames={"基础","换手","封路"};
    static readonly string[][] Decks=new string[3][];
    static readonly CombatBook Book=new CombatBook();
    static readonly List<Seat> Seats=new();
    static readonly List<Run> Runs=new();

    sealed class Seat
    {
        public readonly string Mode, Label, Against;
        public readonly int Seed, Side, Level, Deck, Sector;
        public readonly Stats Stats;
        public int First=-1, FirstPoint=-1, FirstUlt=-1, Attempts, GuardPoints, ClaimPoints;
        public int Ticks, Result, Zeros, Unfinished, LongZero, FinalHp;
        public long SpSum;
        public readonly List<int> Starved=new();
        public readonly List<int> Leads=new();
        int empty=-1, unavailable=-1;

        public Seat(string mode,int seed,Unit u,int tier,int deck,string label,string against,int sector=0)
        {
            Mode=mode; Seed=seed; Side=u.Side; Level=tier; Deck=deck; Sector=sector;
            Label=label; Against=against; Stats=u.Stats;
        }

        public void Observe(Fight f,Unit u)
        {
            SpSum+=u.Sp;
            if(Stats.Skills>0 && First<0)First=f.Tick;
            if(Stats.Earned>0 && FirstPoint<0)FirstPoint=f.Tick;
            if(Stats.Finishes>0 && FirstUlt<0)FirstUlt=f.Tick;
            for(int i=0;i<f.Events.Count;i++)
            {
                var e=f.Events[i];
                if(e.Source!=u.Id)continue;
                // The model emits Point immediately before the corresponding Perfect or Claim.
                bool paid=i>0 && f.Events[i-1].Kind==PulseEvent.Point && f.Events[i-1].Source==u.Id;
                if(e.Kind==PulseEvent.Perfect){Leads.Add(e.Value);if(paid)GuardPoints++;}
                if(e.Kind==PulseEvent.Claim && paid)ClaimPoints++;
                if(e.Kind==PulseEvent.Guard)Attempts++;
                if(e.Kind==PulseEvent.Invalid)throw new InvalidOperationException($"Invalid order at {Mode}/{Seed}/{Side}/{f.Tick}");
            }
            if(u.Sp==0)
            {
                if(empty<0){empty=f.Tick; Zeros++;}
                if(unavailable<0)unavailable=f.Tick;
                if(f.Tick-empty==8*Hz)LongZero++;
            }
            else empty=-1;
            // The next input can use the current hand. Exclude positions that make a retreat illegal.
            if(unavailable>=0 && !f.Ended && u.Alive && u.Sp>0 && !u.Guarding && !u.Moving &&
                u.CastReady<=f.Tick+1 && u.StunUntil<=f.Tick+1 && (CanUse(f,u,u.Hand[0])||CanUse(f,u,u.Hand[1])))
            {
                Starved.Add(f.Tick-unavailable);
                unavailable=-1;
            }
        }
        static bool CanUse(Fight f,Unit u,Skill s)
        {
            if(s==null || s.cost>u.Sp)return false;
            foreach(var beat in s.beats)
            {
                if(beat.effect!=Effect.Move || beat.power>=0)continue;
                int next=Board.Step(u.Cell,-1,0);
                if(next==u.Cell)return false;
                foreach(var w in f.Walls)if(w.Side==u.Side && w.Cell==next && w.Until>f.Tick+1)return false;
                foreach(var a in f.Units)
                    if(a!=u && a.Alive && a.Side==u.Side && (a.Cell==next || a.Moving && a.Destination==next))return false;
            }
            return true;
        }
        public void Close(Fight f,Unit u)
        {
            if(!f.Ended)throw new InvalidOperationException($"Simulation limit at {Mode}/{Seed}/{Sector}/{Label}");
            Ticks=f.Tick; FinalHp=u.Hp;
            Result=f.Winner==2?0:f.Winner==Side?1:-1;
            Unfinished=unavailable<0?0:1;
            if(Leads.Count!=Stats.Perfect || GuardPoints+ClaimPoints>Stats.Earned ||
                u.Sp!=Book.rules.startPoints+Stats.Earned-Stats.Paid)
                throw new InvalidOperationException($"Invalid resource accounting at {Mode}/{Seed}/{Side}/{Sector}");
            Seats.Add(this);
        }

        public string Row()=>string.Join(",",Mode,Seed,Side,Level,Deck,Sector,Label,Against,Result,Ticks,FinalHp,
            First,FirstPoint,FirstUlt,Stats.Earned,Stats.Paid,SpSum,Attempts,Stats.Perfect,Stats.Blocks,GuardPoints,
            ClaimPoints,Stats.Links,Stats.Skills,Stats.Finishes,Stats.Lost,Zeros,LongZero,Unfinished,
            string.Join("|",Starved),string.Join("|",Leads));
    }

    sealed class Run
    {
        public int Seed, Deck, Level, Battles, Ticks, Hp, Loss, Cash;
        public string Route;
        public bool Won;
        public string Row()=>string.Join(",",Seed,Deck,Level,Route,Won?1:0,Battles,Ticks,Hp,Loss,Cash);
    }

    static void Duel(int seed,bool ratings,int i,int j)
    {
        var f=new Fight(Book,seed,true);
        int left=ratings?0:i, right=ratings?0:j, x=ratings?i:1, y=ratings?j:1;
        var a=f.AddHero(0,5,Decks[left]);
        var b=f.AddHero(1,5,Decks[right]);
        var p=new Pilot(seed,x);
        var q=new Pilot(seed+1000003,y);
        string mode=ratings?"等级":"预组";
        var names=ratings?Levels:DeckNames;
        var l=new Seat(mode,seed,a,x,left,names[i],names[j]);
        var r=new Seat(mode,seed,b,y,right,names[j],names[i]);
        while(!f.Ended && f.Tick<86*Hz)
        {
            f.Step(p.Think(f,a),q.Think(f,b));
            l.Observe(f,a); r.Observe(f,b);
        }
        l.Close(f,a); r.Close(f,b);
    }

    static void JourneyRun(int seed,int tier,int deck,bool danger)
    {
        var run=new Journey(Book,seed,deck);
        string path=danger?"全危险":"全普通";
        for(int stage=1;stage<=4;stage++)
        {
            var f=run.Launch();
            var u=f.A;
            var pilot=new Pilot(seed+stage*7919,tier);
            var data=new Seat("单人",seed,u,tier,deck,DeckNames[deck],path,stage);
            while(!f.Ended && f.Tick<120*Hz)
            {
                run.Play(pilot.Think(f,u));
                data.Observe(f,u);
            }
            data.Close(f,u);
            if(run.Node==Node.Complete || run.Node==Node.Lost)break;
            if(!run.Take(-1))throw new InvalidOperationException("Expected a spoils choice.");
            if(run.Node==Node.Shop)
            {
                run.Repair();
                if(!run.Upgrade(0))throw new InvalidOperationException("Cannot upgrade first card.");
                run.Leave();
            }
            run.Choose(danger);
        }
        Runs.Add(new Run { Seed=seed, Deck=deck, Level=tier, Route=path, Won=run.Node==Node.Complete,
            Battles=run.Battles, Ticks=run.Ticks, Hp=run.Life, Loss=run.Totals.Lost, Cash=run.Money });
    }

    static string Ratio(int n,int d)=>d==0?"—":(100d*n/d).ToString("0.0")+"%";
    static string Time(IEnumerable<int> ticks,double p=.5)
    {
        var data=ticks.Where(t=>t>=0).OrderBy(t=>t).ToArray();
        return data.Length==0?"—":((double)data[(int)Math.Ceiling(p*data.Length)-1]/Hz).ToString("0.00");
    }
    static string Distribution(IEnumerable<int> ticks)=>Time(ticks)+" / "+Time(ticks,.90);

    static void Results(StringBuilder md,string mode,string[] names)
    {
        md.AppendLine($"## {mode}对战").AppendLine()
            .AppendLine("| 对阵 | 胜 / 负 / 平 | 左列胜率 | 局长 P50 / P90 秒 | 左列首牌 P50 / P90 秒 |")
            .AppendLine("|---|---:|---:|---:|---:|");
        for(int i=0;i<names.Length;i++)
        for(int j=i;j<names.Length;j++)
        {
            var a=Seats.Where(s=>s.Mode==mode && s.Label==names[i] && s.Against==names[j] && (i!=j || s.Side==0)).ToArray();
            int wins=a.Count(s=>s.Result>0), draws=a.Count(s=>s.Result==0);
            md.AppendLine($"| {names[i]} vs {names[j]} | {wins} / {a.Length-wins-draws} / {draws} | {Ratio(wins,a.Length)} | {Distribution(a.Select(s=>s.Ticks))} | {Distribution(a.Select(s=>s.First))} |");
        }
        md.AppendLine();
        var pair=Seats.Where(s=>s.Mode==mode).ToArray();
        string Lead(Func<Seat,int> tick)
        {
            int total=0,wins=0;
            for(int n=0;n<pair.Length;n+=2)
            {
                var a=pair[n];var b=pair[n+1];
                if(a.Side!=0 || b.Side!=1 || a.Seed!=b.Seed)throw new InvalidOperationException("Invalid seat pairing.");
                int x=tick(a),y=tick(b);
                if(x==y)continue;
                var first=y<0 || x>=0 && x<y ? a:b;
                if(first.Result>0)wins++;
                total++;
            }
            return $"{wins}/{total}（{Ratio(wins,total)}）";
        }
        md.AppendLine($"先得点方胜 {Lead(s=>s.FirstPoint)}，先放终结方胜 {Lead(s=>s.FirstUlt)}。双方同刻或均未触发的场次不计。").AppendLine();
    }
    static void Economy(StringBuilder md)
    {
        md.AppendLine("## 技能点与格挡").AppendLine()
            .AppendLine("| 样本 | 人战数 | 场均得 / 花 SP | 逐刻平均 SP | 完美 / 按挡 | 完美得点 / 完美 | 完美得点占全部收入 | 争点所得 |")
            .AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        string Group(Seat s)=>s.Mode+" · "+(s.Mode=="单人"?Levels[s.Level]:s.Label);
        var groups=Seats.GroupBy(Group).OrderBy(g=>g.Key,StringComparer.Ordinal).ToArray();
        foreach(var g in groups)
        {
            int earned=g.Sum(s=>s.Stats.Earned), perfect=g.Sum(s=>s.Stats.Perfect), reward=g.Sum(s=>s.GuardPoints);
            double sp=(double)g.Sum(s=>s.SpSum)/g.Sum(s=>(long)s.Ticks);
            md.AppendLine($"| {g.Key} | {g.Count()} | {g.Average(s=>s.Stats.Earned):0.00} / {g.Average(s=>s.Stats.Paid):0.00} | {sp:0.00} | {perfect} / {g.Sum(s=>s.Attempts)} | {reward} / {perfect} | {Ratio(reward,earned)} | {g.Sum(s=>s.ClaimPoints)} |");
        }
        md.AppendLine().AppendLine("## 起手与空点").AppendLine()
            .AppendLine("| 样本 | 首牌 P50 / P90 秒 | 无出牌场次 | 空点至可出牌 P50 / P90 秒 | 已恢复 / 未恢复 | 持续零点超 8 秒 / 总段数 | 场均变招 / 终结 |")
            .AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        foreach(var g in groups)
        {
            var waits=g.SelectMany(s=>s.Starved).ToArray();
            md.AppendLine($"| {g.Key} | {Distribution(g.Select(s=>s.First))} | {g.Count(s=>s.First<0)} | {Distribution(waits)} | {waits.Length} / {g.Sum(s=>s.Unfinished)} | {g.Sum(s=>s.LongZero)} / {g.Sum(s=>s.Zeros)} | {g.Average(s=>s.Stats.Links):0.00} / {g.Average(s=>s.Stats.Finishes):0.00} |");
        }
        md.AppendLine().AppendLine("## 完美窗口内的按键分布").AppendLine()
            .AppendLine("列名是挡键早于命中的逻辑刻数。每行中各格之和为该组完美格挡次数。").AppendLine();
        var leads=Enumerable.Range(0,Book.rules.perfectTicks);
        md.AppendLine("| 样本 | "+string.Join(" | ",leads)+" |").AppendLine("|---|"+string.Concat(leads.Select(_=>"---:|")));
        foreach(var g in groups)
        {
            int[] counts=new int[Book.rules.perfectTicks];
            foreach(int lead in g.SelectMany(s=>s.Leads))counts[lead]++;
            md.AppendLine("| "+g.Key+" | "+string.Join(" | ",counts)+" |");
        }
        md.AppendLine();
    }

    static void Routes(StringBuilder md)
    {
        md.AppendLine("## 单人连续四战").AppendLine();
        foreach(var path in Runs.GroupBy(r=>r.Route))
        {
            int n=path.Count(), wins=path.Count(r=>r.Won);
            string failures=string.Join(" / ",Enumerable.Range(1,4).Select(i=>path.Count(r=>!r.Won && r.Battles==i)));
            md.AppendLine($"{path.Key}通关 {wins}/{n}（{Ratio(wins,n)}），第 1 至 4 战失败数为 {failures}。").AppendLine();
        }
        md.AppendLine("| 等级 | 预组 | 路线 | 通关 / 尝试 | 通关率 | 抵达首领 | 通关战斗时长 P50 / P90 秒 | 通关平均余血 |")
            .AppendLine("|---|---|---|---:|---:|---:|---:|---:|");
        foreach(var g in Runs.GroupBy(r=>(r.Level,r.Deck,r.Route)))
        {
            var wins=g.Where(r=>r.Won).ToArray();
            string hp=wins.Length==0?"—":wins.Average(r=>r.Hp).ToString("0.0");
            md.AppendLine($"| {Levels[g.Key.Level]} | {DeckNames[g.Key.Deck]} | {g.Key.Route} | {wins.Length} / {g.Count()} | {Ratio(wins.Length,g.Count())} | {g.Count(r=>r.Battles==4)} | {Distribution(wins.Select(r=>r.Ticks))} | {hp} |");
        }
        md.AppendLine();
    }

    static void Main(string[] args)
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        string dir=args[0];
        int begin=int.Parse(args[1]), count=int.Parse(args[2]);
        if(args.Length>3 && args[3]=="curve")
        {
            CurveStudy.Run(dir,begin,count);
            return;
        }
        SignalDefaults.Populate(Book);
        bool historical=args.Length>3 && args[3]=="historical";
        var rift=Book.Find("rift");
        if(historical)rift.releaseTick=0;
        string timing=$"裂界{(historical?"历史自动基线":"当前源码默认值")}，releaseTick={rift.releaseTick}，第 {rift.EndTick} 刻收招，第 {rift.beats[0].tick} 刻落墙";
        Console.WriteLine(timing);
        for(int d=0;d<3;d++)
        {
            Decks[d]=new Journey(Book,begin,d).Deck.ToArray();
            if(d==1)
            {
                int slot=Array.IndexOf(Decks[d],"twin");
                if(slot<0)throw new InvalidOperationException("Check the switch deck before running the duel benchmark.");
                Decks[d][slot]="jolt";
            }
            var errors=SignalDeck.Check(Book,Decks[d]);
            if(errors.Count>0)throw new InvalidOperationException(string.Join(" / ",errors));
        }

        if(args.Length>3 && !historical)
        {
            int check=int.Parse(args[3]);
            if(Math.Max(begin,check)<Math.Min(begin+count,check+count*2))
                throw new ArgumentException("Use disjoint -StartSeed and -ValidationSeed ranges.");
            RiftStudy.Run(dir,begin,count,Decks[2],Decks[1]);
            var extra=Path.Combine(dir,"Confirmation");
            Directory.CreateDirectory(extra);
            RiftStudy.Run(extra,check,count*2,Decks[2],Decks[1]);
            return;
        }
        for(int seed=begin;seed<begin+count;seed++)
        for(int i=0;i<3;i++)
        for(int j=0;j<3;j++)
        {
            Duel(seed,false,i,j);
            Duel(seed,true,i,j);
            JourneyRun(seed,i,j,false);
            JourneyRun(seed,i,j,true);
        }

        var md=new StringBuilder();
        md.AppendLine("# 离线平衡抽样").AppendLine()
            .AppendLine(timing+"。"+(historical?"只还原收招参数，其余战斗逻辑沿用当前源码。":"")).AppendLine()
            .AppendLine($"种子 {begin}–{begin+count-1}，每个条件 {count} 个种子。固定牌序对战 {18*count} 局，单人路线 {Runs.Count} 条。").AppendLine()
            .AppendLine("机器人模拟，使用 SignalDefaults 的源码默认值。单人按原始预组，竞技换手组将离弦替换为断路。预组对战双方均为普通，等级对战双方均为基础组。异组交换两方，镜像统计左方。").AppendLine()
            .AppendLine("单人均跳过奖励，商店尝试一次修复并升级第一张。仅计算逻辑时间。无出牌或结束前未恢复的样本单列。场均按每位参战英雄每场计算。两组实验重复使用同一个基础普通镜像对照组，不能合并为独立样本。详细口径见 Docs/Playtest.md。").AppendLine();
        Results(md,"预组",DeckNames);
        Results(md,"等级",Levels);
        Economy(md);
        Routes(md);
        var encoding=new UTF8Encoding(true);
        File.WriteAllLines(Path.Combine(dir,"Players.csv"),new[]{
            "mode,seed,side,level,deck,stage,label,opponent_or_route,result,ticks,hp,first_card,first_point,first_finish,sp_earned,sp_paid,sp_sum,guard_attempts,perfect,blocks,guard_points,claim_points,links,skills,finishes,hp_lost,zero_count,zero_long,wait_unfinished,wait_ticks,perfect_lead_ticks"
        }.Concat(Seats.Select(s=>s.Row())),encoding);
        File.WriteAllLines(Path.Combine(dir,"Runs.csv"),new[]{
            "seed,deck,level,route,won,battles,ticks,hp,hp_lost,cash"
        }.Concat(Runs.Select(r=>r.Row())),encoding);
        File.WriteAllText(Path.Combine(dir,"Summary.md"),md.ToString(),encoding);
        Console.WriteLine($"BALANCE_CHECK_OK {18*count} duels, {Runs.Count} runs, {Seats.Count} participant records");
    }
}
