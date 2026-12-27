using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Neon;
using Neon.Pulse;

// Offline deterministic experiment. Includes the project's source files directly.
// No scene, controller, bots with alternate logic, or socket traffic.
static class Rhythm
{
    static readonly CombatBook Book=new CombatBook();
    static readonly StringBuilder Report=new();
    static string folder;
    static int firstSeed,count;
    static SignalRules R=>Book.rules;
    static readonly Order Blade=new(Act.Blade), Gun=new(Act.Shot), Forward=new(Act.Step,1);
    static void Line(string s="")=>Report.AppendLine(s);
    static StreamWriter Csv(string file,string header)
    {
        var w=new StreamWriter(Path.Combine(folder,file+".csv"),false,new UTF8Encoding(false));
        w.WriteLine(header);
        return w;
    }

    public static void Main(string[] args)
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        SignalDefaults.Populate(Book);
        folder=args[0]; firstSeed=int.Parse(args[1]);count=int.Parse(args[2]);
        Line("# 输入节奏探针");Line();
        Line($"模型 {Fight.Hz} Hz，起始种子 {firstSeed}，连续 {count} 个种子，固定标准赛主牌。输出列名及限制见 Docs/Rhythm.md。");
        Line($"缓存 {R.bufferTicks} 刻，移动 {R.moveTicks} 刻，格挡 {R.guardTicks} 刻，完美 {R.perfectTicks} 刻。");
        Windows();
        Guard();
        Combos();
        Mirror();
        Cadence(false);
        Cadence(true);
        File.WriteAllText(Path.Combine(folder,"Summary.md"),Report.ToString(),new UTF8Encoding(false));
    }

    static Fight Arena(bool dummy=true,int cell=6,int seed=1)
    {
        var f=new Fight(Book,seed,true,dummy);
        f.AddHero(0,cell,Book.openings.standard);
        f.AddHero(1,cell,Book.openings.standard);
        return f;
    }

    enum Opener { Cut1,Cut2,Cut3,Gun,Step,Whiff }
    static Fight Begin(Opener start)
    {
        var f=Arena();
        if(start>Opener.Cut3)
        {
            f.Step(start==Opener.Gun?Gun:start==Opener.Step?Forward:new Order(Act.Guard));
            return f;
        }
        for(int i=0;i<=(int)start;i++)
        {
            while(f.Tick+1<f.A.Lock)f.Step();
            f.Step(Blade);
        }
        return f;
    }
    // Start offsets, not inferred cooldown values. A single key event is
    // supplied at offset 'press', then only idle input until recovery.
    static int Probe(Opener start,Act follow,int press,int last,out int bufferedUntil)
    {
        var f=Begin(start);
        int zero=f.Tick;
        bufferedUntil=-1;
        var cmd=follow==Act.Step?new Order(Act.Step,0,1):new Order(follow);
        for(int i=1;i<=last;i++)
        {
            f.Step(i==press?cmd:default);
            if(i==press&&f.A.Buffer.Key==follow)bufferedUntil=f.A.BufferedUntil-zero;
            if(follow==Act.Step?f.A.Depart==f.Tick:f.A.ActionStart==f.Tick && f.A.Action==follow)return f.Tick-zero;
        }
        return -1;
    }
    static void Windows()
    {
        Line();Line("## 单次输入测得的动作窗口");Line();
        Line("每格为最早可按 / 最早执行，单位为上一招开始后的刻数。");Line();
        Line("|上一招|刀|移动|第一槽|点射|格挡|");
        Line("|---|---:|---:|---:|---:|---:|");
        using var windows=Csv("Windows","opener,follow,press,buffer_end,performed");
        using var jitter=Csv("Jitter","opener,lead,half_jitter,immediate,delayed,expired,total");
        foreach(Opener o in Enum.GetValues(typeof(Opener)))
        {
            var opening=Begin(o);
            int last=new[]{opening.A.Lock,opening.A.GuardReady,opening.A.CastReady,opening.A.Arrival}.Max()-opening.Tick+R.missRecovery+10;
            string row="|"+o+"|";
            foreach(var act in new[]{Act.Blade,Act.Step,Act.Left,Act.Shot,Act.Guard})
            {
                int earliest=-1,ready=-1;
                var actual=new int[last+1];
                for(int p=1;p<=last;p++)
                {
                    int when=Probe(o,act,p,last,out int expires);
                    windows.WriteLine($"{o},{act},{p},{expires},{when}");
                    if(when>=0 && earliest<0){earliest=p;ready=when;}
                    actual[p]=when;
                }
                if(earliest<0)throw new InvalidOperationException("No legal input for "+o+" -> "+act);
                row+=$"{earliest} / {ready}|";
                if(o>Opener.Cut3 || act!=Act.Blade)continue;
                // Uniform discrete input error. Test all offsets, no RNG or fitted reaction model.
                foreach(int half in new[]{4,6,8})
                for(int lead=0;lead<=R.bufferTicks;lead++)
                {
                    int exact=0,late=0;
                    for(int d=-half;d<=half;d++)
                    {
                        int input=ready-lead+d;
                        if(input<1||input>=actual.Length||actual[input]<0)continue;
                        if(actual[input]==ready)exact++;else late++;
                    }
                    int total=2*half+1;
                    jitter.WriteLine($"{o},{lead},{half},{exact},{late},{total-exact-late},{total}");
                }
            }
            Line(row);
        }
        Line();Line("首刀后双输入的实测结果");Line();
        var a=Begin(Opener.Cut1);
        int lockIn=a.A.Lock-a.Tick;
        foreach(var follow in new[]{Act.Idle,Act.Blade,Act.Step,Act.Guard,Act.Shot})
        {
            var f=Begin(Opener.Cut1);
            int t1=lockIn-R.bufferTicks-(follow==Act.Blade?1:0),t2=lockIn-R.bufferTicks/2;
            for(int p=1;p<=lockIn;p++)f.Step(p==t1?Blade:p==t2?new Order(follow,follow==Act.Step?1:0):default);
            string result=f.A.Moving?"Step":f.A.Action.ToString();
            Line($"- +{t1} 刀，+{t2} {follow}，+{lockIn} 执行 {result}");
        }
    }

    static void Guard()
    {
        Line();Line("## 单发射击格挡扫描");Line();
        using var log=Csv("Guard","offset,guard_start,hit,perfect,ordinary,miss,hp_loss,lock_at_observation");
        var results=new Dictionary<string,List<int>>();
        for(int offset=-R.guardTicks-2;offset<=2;offset++)
        {
            var f=Arena();
            f.Step(default,Gun);
            int hit=f.Pending[0].At;
            if(hit+offset<=f.Tick)continue;
            bool miss=false;
            while(f.Tick<hit+Math.Max(0,offset))
            {
                f.Step(f.Tick+1==hit+offset?new Order(Act.Guard):default);
                miss|=f.Events.Any(e=>e.Source==0&&e.Kind==PulseEvent.Miss);
            }
            var s=f.A.Stats;
            string kind=s.Perfect>0?"完美":s.Blocks>0?"普通":miss?"早按落空":"迟按";
            if(!results.ContainsKey(kind))results[kind]=new List<int>();
            results[kind].Add(offset);
            log.WriteLine($"{offset},{f.A.LastGuard},{hit},{s.Perfect},{s.Blocks},{(miss?1:0)},{s.Lost},{f.A.Lock}");
        }
        foreach(var pair in results)Line($"- {pair.Key}，相对命中刻 {pair.Value.Min()} 至 {pair.Value.Max()}（只含扫描范围）");
    }

    static void Combos()
    {
        Line();Line("## 三秒内的主动命中");Line();
        Line("|连段|伤害|命中|变招|实际得点|剩余段数|首点刻|第四点刻|");
        Line("|---|---:|---:|---:|---:|---:|---:|---:|");
        using var log=Csv("Combos","pattern,tick,event,damage,hits,links,earned,meter");
        foreach(string sequence in new[]{"B","S","BS","SB","BBS","BSS"})
        {
            var f=Arena();
            int next=0,first=-1,four=-1;
            string atThree="";
            var s=f.A.Stats;
            for(int t=1;t<=Fight.Hz*10;t++)
            {
                Order o=default;
                if(t>=f.A.Lock)o=sequence[next++%sequence.Length]=='B'?Blade:Gun;
                f.Step(o);
                if(first<0&&s.Earned>0)first=t;
                if(four<0&&s.Earned>=4)four=t;
                foreach(var e in f.Events)
                    if(e.Source==0 && (e.Kind==PulseEvent.Swing || e.Kind==PulseEvent.Strike))
                        log.WriteLine($"{sequence},{t},{e.Kind},{s.Damage},{s.Hits},{s.Links},{s.Earned},{f.A.Meter}");
                if(t==Fight.Hz*3)atThree=$"|{sequence}|{s.Damage}|{s.Hits}|{s.Links}|{s.Earned}|{f.A.Meter}|{first}|";
                if(t>=Fight.Hz*3 && four>=0)break;
            }
            Line(atThree+$"{four}|");
        }
    }

    static void Mirror()
    {
        using var log=Csv("Mirror","mover,hit_tick,move_tick,hp,hits,evades,sp,meter,bonus_until");
        Line();Line("## 同刻闪避与命中，左右换边");Line();
        Line("|移动方|射击命中刻|输入移动刻|生命|命中|闪避|技能点|普攻进度|闪避奖励到期刻|");
        Line("|---|---:|---:|---:|---:|---:|---:|---:|---:|");
        for(int side=0;side<2;side++)
        {
            var f=Arena(false,5);
            f.Step(Gun,Gun);
            int at=f.Pending[0].At,move=at-R.moveTicks;
            while(f.Tick<at)
            {
                var input=f.Tick+1==move?new Order(Act.Step,0,-1):default;
                f.Step(side==0?input:default,side==1?input:default);
            }
            var u=f.Units[side];
            var row=$"{side},{at},{move},{u.Hp},{u.Stats.Hits},{u.Stats.Evades},{u.Sp},{u.Meter},{u.BonusUntil}";
            log.WriteLine(row);
            Line("|"+row.Replace(',','|')+"|");
        }
    }

    readonly struct Result
    {
        public readonly int Ticks,Presses,Starts,Thirds,Hits,Damage,Earned,Lost,Outcome;
        public Result(Fight f,Unit me,int presses,int starts,int thirds)
        {
            Ticks=f.Tick;Presses=presses;Starts=starts;Thirds=thirds;
            Hits=me.Stats.Hits;Damage=me.Stats.Damage;Earned=me.Stats.Earned;Lost=me.Stats.Lost;
            Outcome=f.Winner==2?0:f.Winner==me.Side?1:-1;
        }
    }
    static Result Run(int period,bool anchored,int level=-1,int seed=1,int side=0,StreamWriter trace=null)
    {
        // period 0 follows the midpoint of the actual window. -1 holds fire.
        bool dummy=level<0;
        var f=Arena(dummy,5,seed);
        Unit me=f.Units[side],them=f.Units[1-side];
        var cpu=dummy?null:new Pilot(seed,level);
        int presses=0,starts=0,thirds=0;
        int next=period>0?1+(anchored?R.moveTicks:period):1+Math.Max(1,R.moveTicks-R.bufferTicks/2);
        while(dummy?f.Tick<10*Fight.Hz:!f.Ended)
        {
            int tick=f.Tick+1;
            Order mine=default;
            if(tick==1)mine=Forward;
            else if(period<0)mine=Gun;
            else if(tick==next)
            {
                mine=Blade;
                next+=period>0?period:1;
            }
            if(mine.Key==Act.Blade||mine.Key==Act.Shot)presses++;
            var rival=cpu?.Think(f,them)??default;
            if(side==0)f.Step(mine,rival);else f.Step(rival,mine);
            if(period==0 && me.Buffer.Key==Act.Blade && me.BufferedUntil>=Math.Max(me.Lock,me.Arrival))
                next=Math.Max(me.Lock,me.Arrival)+1;
            bool began=me.ActionStart==tick && (me.Action==Act.Blade||me.Action==Act.Shot);
            if(began)
            {
                starts++;
                if(me.Action==Act.Blade&&me.Variant==2)thirds++;
                if(period==0)next=Math.Max(tick+1,me.Lock-R.bufferTicks/2);
            }
            if(trace!=null&&(mine.Key!=Act.Idle || began || f.Events.Any(e=>e.Source==me.Id&&e.Kind==PulseEvent.Strike)))
                trace.WriteLine($"{period},{tick},{mine.Key},{me.Buffer.Key},{me.BufferedUntil},{me.Lock},{(began?me.Variant+1:0)},{me.Stats.Hits},{me.Stats.Damage}");
        }
        return new Result(f,me,presses,starts,thirds);
    }

    static void Cadence(bool anchored)
    {
        string prefix=anchored?"Fixed":"";
        using var trace=Csv(prefix+"Trace","period,tick,key,buffer,expires,lock,start_variant,hits,damage");
        using var dummies=Csv(prefix+"Dummy","period,inputs,starts,thirds,hits,damage,earned");
        using var duel=Csv(prefix+"Duels","period,level,seed,side,ticks,inputs,starts,thirds,hits,damage,earned,lost,outcome");
        using var summary=Csv(prefix+"Summary","period,level,rounds,wins,draws,losses,win_pct,seconds,damage,hits,earned");
        Line();Line(anchored?"## 固定首刀从抵达刻开始":"## 移动起手后隔一个周期首次按刀");Line();
        Line("选列部分按刀间隔。练习为 10 秒静止靶，对战每个种子交换双方阵营。胜率不折算平局。");Line();
        Line("|间隔|练习输入|出招|第三刀|伤害|对新手胜率|对普通胜率|对高手胜率|对普通均时（秒）|");
        Line("|---|---:|---:|---:|---:|---:|---:|---:|---:|");
        int[] highlights={-1,0,12,15,18,19,20,24,30,36,40,45,50,60,90,91};
        var periods=new[]{-1,0}.Concat(Enumerable.Range(8,57)).Concat(new[]{72,90,91});
        foreach(int period in periods)
        {
            var h=Run(period,anchored,trace:trace);
            dummies.WriteLine($"{period},{h.Presses},{h.Starts},{h.Thirds},{h.Hits},{h.Damage},{h.Earned}");
            string name=period<0?"按住枪":period==0?"跟提示中点":period.ToString();
            string row=$"|{name}|{h.Presses}|{h.Starts}|{h.Thirds}|{h.Damage}|";
            double normalTime=0;
            for(int level=0;level<=2;level++)
            {
                int wins=0,draws=0,rounds=0;
                long ticks=0,damage=0,earned=0,hits=0;
                for(int seed=firstSeed;seed<firstSeed+count;seed++)
                for(int side=0;side<2;side++)
                {
                    var r=Run(period,anchored,level,seed,side);
                    rounds++;ticks+=r.Ticks;damage+=r.Damage;earned+=r.Earned;hits+=r.Hits;
                    if(r.Outcome>0)wins++;
                    if(r.Outcome==0)draws++;
                    duel.WriteLine($"{period},{level},{seed},{side},{r.Ticks},{r.Presses},{r.Starts},{r.Thirds},{r.Hits},{r.Damage},{r.Earned},{r.Lost},{r.Outcome}");
                }
                double fraction=100.0*wins/rounds, seconds=(double)ticks/rounds/Fight.Hz;
                if(level==1)normalTime=seconds;
                summary.WriteLine($"{period},{level},{rounds},{wins},{draws},{rounds-wins-draws},{fraction:F2},{seconds:F3},{(double)damage/rounds:F3},{(double)hits/rounds:F3},{(double)earned/rounds:F3}");
                row+=$"{fraction:F1}%|";
            }
            if(highlights.Contains(period))Line(row+$"{normalTime:F2}|");
        }
    }
}
