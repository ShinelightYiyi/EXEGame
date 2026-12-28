// Deterministic, offline HUD audit. The pilots create a position, then issue
// no more orders until the prompted attack resolves. This is not opponent AI.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Neon;
using Neon.Pulse;

static class ComboCheck
{
    const int SampleTicks=5400, Observation=65;
    static readonly int[] Delays={1,3,6};
    static readonly CombatBook Book=new();
    static readonly List<string> Rows=new()
    {
        "Seed,Seat,Delay,OfferTick,Previous,LastHit,LastMask,LinkReady,SwitchTo,Submit,ExpectedStart,Start,ExpectedHit,Hit,Link,Result"
    };
    static readonly List<string> Failures=new();

    sealed class Counts
    {
        public int Matches,Blade,Shot,Confirmed,Ended;
        public int Offered=>Blade+Shot;
    }

    static void Sample(int seed,int seat,int delay,Counts totals)
    {
        var f=new Fight(Book,seed,true);
        f.AddHero(0,6,Book.deck);
        f.AddHero(1,6,Book.deck);
        var a=new Pilot(seed*71+1,1);
        var b=new Pilot(seed*89+7,1);
        var u=f.Units[seat];
        totals.Matches++;
        while(!f.Ended && f.Tick<SampleTicks)
        {
            var choice=new ComboReadout(f,u,delay).SwitchTo;
            if(choice==Act.Idle)
            {
                f.Step(a.Think(f,f.A),b.Think(f,f.B));
                continue;
            }

            if(choice==Act.Blade)totals.Blade++;else totals.Shot++;
            int at=f.Tick,prior=u.LastNormal,mask=u.LastTargets,ready=u.LinkReady,links=u.Stats.Links;
            Act previous=u.PreviousNormal;
            var order=new Order(choice);
            var timing=new ActionTiming(f,u,order,delay);
            int stage=timing.ReadyAt<=u.ComboUntil?u.Combo:0;
            int windup=choice==Act.Blade?f.Rules.bladeTicks[stage]:f.Rules.shotTicks;
            int expected=timing.ReadyAt+windup;
            int started=0,hit=0,linked=0;
            // Time still advances. Existing moves, guards and attacks resolve
            // normally. Both pilots resume from the resulting state.
            while(!f.Ended && f.Tick<at+Observation && u.Stats.Links==links)
            {
                Order input=f.Tick+1==at+delay?order:default;
                f.Step(seat==0?input:default,seat==1?input:default);
                foreach(var e in f.Events)
                {
                    if(e.Source!=u.Id)continue;
                    if(e.Kind==PulseEvent.Swing && u.Action==choice)started=e.Tick;
                    if(e.Kind==PulseEvent.Strike && e.Hit.Cast.Action==choice &&
                       e.Hit.Cast.Start==started && (e.Hit.Landed&mask)!=0)hit=e.Tick;
                    if(e.Kind==PulseEvent.Link)linked=e.Tick;
                }
            }
            string result=started==timing.ReadyAt && hit==expected && linked==hit && u.Stats.Links==links+1?
                "OK":f.Ended && linked==0?"Ended":started==0?"NoStart":hit==0?"NoHit":
                linked==0?"NoLink":"TimingMismatch";
            if(result=="OK")totals.Confirmed++;
            else
            {
                if(result=="Ended")totals.Ended++;
                Failures.Add($"种子 {seed}，席位 {seat}，延迟 {delay}，第 {at} 刻提示 {choice}，结果 {result}");
            }
            Rows.Add($"{seed},{seat},{delay},{at},{previous},{prior},{mask},{ready},{choice},"+
                $"{timing.Submit},{timing.ReadyAt},{started},{expected},{hit},{linked},{result}");
        }
    }

    public static int Main(string[] args)
    {
        if(args.Length!=3 || !int.TryParse(args[1],out int first) || !int.TryParse(args[2],out int count) ||
           first<1 || first>20000000 || count<1 || count>512)return 2;
        SignalDefaults.Populate(Book);
        var groups=new Counts[2,Delays.Length];
        for(int seat=0;seat<2;seat++)
        for(int i=0;i<Delays.Length;i++)groups[seat,i]=new Counts();
        for(int seed=first;seed<first+count;seed++)
        for(int seat=0;seat<2;seat++)
        for(int i=0;i<Delays.Length;i++)Sample(seed,seat,Delays[i],groups[seat,i]);

        int matches=0,offers=Rows.Count-1,confirmed=offers-Failures.Count;
        foreach(var c in groups)matches+=c.Matches;
        var r=Book.rules;
        var report=new List<string>
        {
            "# 变招机会复核","",
            $"种子 {first}–{first+count-1}，{matches} 场。共 {offers} 次提示，{confirmed} 次按预期命中并触发 Link，未确认 {Failures.Count} 次。","",
            "本地离线运行，直接编译当前 Fight、Pilot、ActionTiming 和 ComboReadout，使用 SignalDefaults.Populate 默认规则，不读取编辑器资产、玩家设置或网络数据。",
            $"两席均从本方 6 号格起手，牌序为 {string.Join("、",Book.deck)}。每秒 {Fight.Hz} 刻，变招窗口 {r.switchWindow} 刻，冷却 {r.switchCooldown} 刻，输入缓存 {r.bufferTicks} 刻。","",
            "| 席位 | 延迟刻 | 场次 | 提示刀 | 提示枪 | 确认 | 未确认 | 其中提前结束 |",
            "|---:|---:|---:|---:|---:|---:|---:|---:|"
        };
        for(int seat=0;seat<2;seat++)
        for(int i=0;i<Delays.Length;i++)
        {
            var c=groups[seat,i];
            report.Add($"| {seat} | {Delays[i]} | {c.Matches} | {c.Blade} | {c.Shot} | {c.Confirmed} | {c.Offered-c.Confirmed} | {c.Ended} |");
        }
        report.Add("");
        report.Add($"双方由普通 Pilot 逐刻决策，种子分别为 71×种子+1 与 89×种子+7。每场在第 {SampleTicks} 刻之前采样。出现 SwitchTo 后暂停双方决策，仅在提示刻加指定延迟时提交一次推荐普攻。现有移动、护盾和在途攻击继续结算。触发变招、对局结束或观察满 {Observation} 刻后恢复采样。");
        report.Add("");
        report.Add("确认要求实际起手刻、同目标命中刻、Link 事件刻都与时序相符，并且变招次数增加一次。Cases.csv 的 Start、Hit 或 Link 为 0 表示没有观察到对应事件。可用 -StartSeed 对应种子 -Count 1 复跑，再按席位、延迟和提示刻定位。");
        report.Add("");
        report.Add("结论只适用于对方不再输入的短窗口。工具不预测对手后续走位、格挡或其他反制，也不测网络、显示延迟、真人命中率或提示覆盖率。");
        if(offers==0)report.Add("本轮没有触发提示，缺少可验证样本。");
        if(Failures.Count>0)
        {
            report.Add("");report.Add("## 前 12 条未确认提示");
            for(int i=0;i<Math.Min(12,Failures.Count);i++)report.Add("- "+Failures[i]);
        }
        File.WriteAllLines(Path.Combine(args[0],"Cases.csv"),Rows,new UTF8Encoding(true));
        File.WriteAllLines(Path.Combine(args[0],"Summary.md"),report,new UTF8Encoding(false));
        bool ok=offers>0 && Failures.Count==0;
        Console.WriteLine($"COMBO_CHECK_{(ok?"OK":"FAILED")} matches={matches} offers={offers} confirmed={confirmed} failures={Failures.Count}");
        return ok?0:1;
    }
}
