using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Neon;
using Neon.Pulse;

// Each condition gets its own temporary book, and starts each leg from the same seeds as the reference.
static class RiftStudy
{
    enum Arm { Control, Sham, Blind, HalfPrice, LongWall, Detour, SwapRift, SwapTwin, Drone, Arc, Front, LightCast, HoldTwin, FollowShot }
    static readonly string[] Names={
        "历史基线 · 自动 66 刻","只取消墙","对手忽略墙","裂界 1 费","墙延长至 3 秒","邻墙移格奖 1 蓄能",
        "择机换掉裂界","择机换掉离弦","裂界换纸鸢","离弦换光轨斩","双方前移一格","当前默认 · 独立 36 刻","移动中暂缓离弦","裂界后强化下一枪"
    };
    static readonly string[] Cards={"volta","rift","twin","ember","guard","tag","wisp","lance","arc","jolt","drone"};
    const int Hz=Fight.Hz;
    static int Read(Dictionary<string,int> stats,string id)=>stats.TryGetValue(id,out var n)?n:0;

    sealed class Counter
    {
        public readonly Unit Hero;
        public readonly int[] Held=new int[Cards.Length], Damage=new int[Cards.Length];
        public int GuardSp, ClaimSp, Fuel, Bonus, Invalid, RiftFuelMin, RiftFuelMax, FirstFull=-1;
        int lastRift, lastCapacity;
        public Stats Stats=>Hero.Stats;
        public Counter(Unit hero){Hero=hero;}
        public int LastRejected=-1;

        public void Observe(Fight f)
        {
            int received=0;
            foreach(var hand in Hero.Hand)if(hand!=null)Held[Array.IndexOf(Cards,hand.id)]++;
            for(int i=0;i<f.Events.Count;i++)
            {
                var e=f.Events[i];
                if(e.Kind==PulseEvent.Damage && e.Hit.Owner==Hero && e.Hit.Cast.Slot>=0 && e.Value>0)
                    Damage[Array.IndexOf(Cards,e.Hit.Cast.Skill.id)]+=e.Value;
                if(e.Source!=Hero.Id)continue;
                if(e.Kind==PulseEvent.Invalid){Invalid++; LastRejected=f.Tick;}
                if(e.Kind==PulseEvent.Charge)received+=e.Value;
                bool point=i>0 && f.Events[i-1].Source==Hero.Id && f.Events[i-1].Kind==PulseEvent.Point;
                if(point && e.Kind==PulseEvent.Perfect)GuardSp++;
                if(point && e.Kind==PulseEvent.Claim)ClaimSp++;
            }
            if(Hero.Fuel==f.Rules.ultMax && FirstFull<0)FirstFull=f.Tick;
            Fuel+=received;
            // Connected can also increase at max fuel. A Charge event carries the actual clipped
            // value but no card id, so bound simultaneous sources instead of guessing their order.
            int capacity=0;
            foreach(var item in Stats.Connected)
                capacity+=item.Value*Math.Min(f.Rules.chargeCap,f.Book.Find(item.Key).cost);
            int triggered=Read(Stats.Connected,"rift");
            if(triggered>lastRift)
            {
                int cap=Math.Min(f.Rules.chargeCap,f.Book.Find("rift").cost);
                int other=capacity-lastCapacity-cap;
                RiftFuelMin+=Math.Max(0,received-other);
                RiftFuelMax+=Math.Min(received,cap);
                lastRift=triggered;
            }
            lastCapacity=capacity;
        }
        public void Check(Fight f)
        {
            if(Hero.Sp!=f.Rules.startPoints+Stats.Earned-Stats.Paid ||
                Hero.Fuel+Stats.Finishes*f.Rules.ultMax!=Fuel+Bonus ||
                GuardSp+ClaimSp>Stats.Earned)
                throw new InvalidOperationException("Resource mismatch in rift study.");
        }
    }

    sealed class Leg
    {
        public int Seed,Side,Result,Ticks,Swaps,Placed,Walls,Adjacent,StepBlocks,SkillBlocks,OtherBlocks;
        public int TwinMoving,TwinStrikes,TwinMiss,TwinGuard,Deferred;
        public Counter Z,H;
        public Arm Test;
        readonly HashSet<Cast> deployed=new();
        readonly HashSet<Obstacle> seen=new();

        public void Inspect(Fight f,Order oppOrder,bool skillMove,int before)
        {
            Z.Observe(f);H.Observe(f);
            foreach(var e in f.Events)
            {
                if(e.Hit?.Cast?.Skill?.id!="twin" || e.Hit.Owner!=Z.Hero)continue;
                if(e.Kind==PulseEvent.Strike)
                {
                    TwinStrikes++;
                    if(!Board.Has(e.Mask,H.Hero.Cell))TwinMiss++;
                }
                if(e.Kind==PulseEvent.Perfect || e.Kind==PulseEvent.Block)TwinGuard++;
            }
            int triggers=Read(Z.Stats.Connected,"rift")-before;
            if(triggers>0)
            {
                if(oppOrder.Key==Act.Step || oppOrder.Key==Act.Dash)StepBlocks+=triggers;
                else if(skillMove || H.LastRejected==f.Tick && (oppOrder.Key==Act.Left || oppOrder.Key==Act.Right))SkillBlocks+=triggers;
                else OtherBlocks+=triggers;
            }
            foreach(var w in f.Walls)
            {
                if(w.From.Skill.id!="rift")continue;
                if(w.Owner!=Z.Hero || w.Side!=H.Hero.Side)throw new InvalidOperationException("Unexpected obstacle owner.");
                if(seen.Add(w))
                {
                    Walls++;
                    if(deployed.Add(w.From))
                    {
                        Placed++;
                        if(Test==Arm.FollowShot)
                        {
                            // The lock deck has no other boost. No extra fuel is granted by this effect.
                            Z.Hero.ShotBonus=5;
                            Z.Hero.BoostUntil=f.Tick+72;
                        }
                    }
                    if(Board.Dist(w.Cell,H.Hero.Cell)==1)Adjacent++;
                    continue;
                }
                if(Test!=Arm.Detour || w.From.Charged || Z.Hero.Fuel>=f.Rules.ultMax)continue;
                foreach(var e in f.Events)
                {
                    if(e.Source!=H.Hero.Id || (e.Kind!=PulseEvent.Step && e.Kind!=PulseEvent.Dash))continue;
                    if(Board.Dist(w.Cell,e.Cell)!=1)continue;
                    // Counterfactual only. Reuse the cast cap to prevent a second reward for an actual collision.
                    w.From.Charged=true;
                    Z.Bonus++; Z.Hero.Fuel++;
                    if(Z.Hero.Fuel==f.Rules.ultMax && Z.FirstFull<0)Z.FirstFull=f.Tick;
                    break;
                }
            }
        }

        public string Row()=>string.Join(",",Test,Seed,Side,Result,Ticks,Swaps,Placed,Walls,Adjacent,
            StepBlocks,SkillBlocks,OtherBlocks,H.Invalid,Z.RiftFuelMin,Z.RiftFuelMax,Z.Bonus,
            Z.Stats.Earned,Z.Stats.Paid,Z.GuardSp,Z.ClaimSp,Z.Fuel,Z.FirstFull,Z.Stats.Finishes,Z.Hero.Hp,
            H.Stats.Earned,H.Stats.Paid,H.GuardSp,H.ClaimSp,H.Fuel,H.FirstFull,H.Stats.Finishes,H.Hero.Hp,TwinMoving,TwinStrikes,TwinMiss,TwinGuard,Deferred);
    }

    static Order AlterSwap(Fight f,Unit u,Order order,string id,out bool changed)
    {
        changed=false;
        int now=f.Tick+1;
        if(u.Moving || u.Guarding || u.StunUntil>now || u.Lock>now || u.SwapReady>now || u.Stack.Count==0)return order;
        if(order.Key!=Act.Shot && order.Key!=Act.Blade && order.Key!=Act.Left && order.Key!=Act.Right)return order;
        for(int i=0;i<2;i++)
        {
            if(u.Hand[i]?.id!=id || now-u.Drawn[i]<Hz)continue;
            if((order.Key==Act.Left && i!=0)||(order.Key==Act.Right && i!=1))continue;
            changed=true;
            return new Order(i==0?Act.SwapLeft:Act.SwapRight);
        }
        return order;
    }

    static Leg Sim(CombatBook book,Arm arm,string[] lockDeck,string[] combo,int seed,int side)
    {
        int cell=arm==Arm.Front?6:5;
        var f=new Fight(book,seed,true);
        f.AddHero(0,cell,side==0?lockDeck:combo);
        f.AddHero(1,cell,side==1?lockDeck:combo);
        Unit z=f.Units[side], h=f.Units[1-side];
        var a=new Pilot(seed+side*1000003,1);
        var b=new Pilot(seed+(1-side)*1000003,1);
        var leg=new Leg { Test=arm, Seed=seed, Side=side, Z=new Counter(z), H=new Counter(h) };
        var hidden=new List<Obstacle>();
        while(!f.Ended && f.Tick<86*Hz)
        {
            var first=a.Think(f,z);
            if(arm==Arm.SwapRift || arm==Arm.SwapTwin)
            {
                first=AlterSwap(f,z,first,arm==Arm.SwapRift?"rift":"twin",out bool swapped);
                if(swapped)leg.Swaps++;
            }
            int slot=first.Key==Act.Left?0:first.Key==Act.Right?1:-1;
            if(slot>=0 && z.Hand[slot]?.id=="twin" && h.Moving)
            {
                if(arm==Arm.HoldTwin){first=default;leg.Deferred++;}
                else leg.TwinMoving++;
            }
            // A deliberately map-blind opponent is an upper-bound probe for attempts, not normal play.
            if(arm==Arm.Blind && f.Walls.Count!=0)
            {
                hidden.AddRange(f.Walls);
                f.Walls.Clear();
            }
            var second=b.Think(f,h);
            if(hidden.Count>0){f.Walls.AddRange(hidden);hidden.Clear();}
            bool skillMove=false;
            foreach(var hit in f.Pending)
            {
                if(hit.At!=f.Tick+1)continue;
                if(hit.Owner==h && hit.Beat.effect==Effect.Move)skillMove=true;
                // Replace just the queued effect with an inert, zero-point support beat, after both choices.
                // Cost, draw, timing and the decision to play the card are identical until walls could matter.
                if(arm==Arm.Sham && hit.Owner==z && hit.Beat.effect==Effect.Fracture)
                    hit.Beat=new Beat { effect=Effect.Charge, power=0, aim=Aim.Self, kind=AttackKind.Grey };
            }
            int before=Read(z.Stats.Connected,"rift");
            f.Step(side==0?first:second,side==0?second:first);
            leg.Inspect(f,second,skillMove,before);
        }
        leg.Z.Check(f);leg.H.Check(f);
        if(!f.Ended || leg.Z.Invalid>0 || arm!=Arm.Blind && leg.H.Invalid>0)
            throw new InvalidOperationException($"Unexpected termination or invalid order {arm}/{seed}/{side}");
        leg.Ticks=f.Tick;
        leg.Result=f.Winner==2?0:f.Winner==side?1:-1;
        return leg;
    }

    sealed class Cell
    {
        public int I, Casts, Triggers, Paid, Ticks, Direct;
        public string Side;
        public string Row(Arm arm)=>string.Join(",",arm,Side,Cards[I],Casts,Paid,Triggers,Ticks,Direct);
    }
    static IEnumerable<Cell> CardTable(IEnumerable<Leg> rows,CombatBook book,bool lockSide)
    {
        var players=rows.Select(r=>lockSide?r.Z:r.H).ToArray();
        for(int i=0;i<Cards.Length;i++)
        {
            string id=Cards[i];
            int casts=players.Sum(p=>Read(p.Stats.Played,id));
            int ticks=players.Sum(p=>p.Held[i]);
            if(casts+ticks==0)continue;
            yield return new Cell { I=i, Side=lockSide?"封路":"换手", Casts=casts, Paid=casts*book.Find(id).cost,
                Ticks=ticks, Triggers=players.Sum(p=>Read(p.Stats.Connected,id)), Direct=players.Sum(p=>p.Damage[i]) };
        }
    }

    static string Rate(int n,int d)=>d==0?"—":(n*100.0/d).ToString("0.0")+"%";
    static string Range(int low,int high)=>low==high?low.ToString():low+"–"+high;

    public static void Run(string dir,int begin,int count,string[] lockDeck,string[] combo)
    {
        var reference=new List<Leg>();
        var table=new StringBuilder();
        var cards=new StringBuilder();
        var walls=new StringBuilder();
        var flow=new StringBuilder();
        var utf8=new UTF8Encoding(true);
        using var matches=new StreamWriter(Path.Combine(dir,"RiftMatches.csv"),false,utf8);
        using var byCard=new StreamWriter(Path.Combine(dir,"RiftCards.csv"),false,utf8);
        matches.WriteLine("arm,seed,lock_side,lock_result,ticks,forced_swaps,wall_casts,wall_tiles,adjacent_tiles,move_contacts,skill_contacts,other_contacts,rejected_combo,rift_fuel_min,rift_fuel_max,experimental_fuel,lock_earned,lock_paid,lock_guard,lock_claim,lock_fuel,lock_first_full,lock_ult,lock_hp,combo_earned,combo_paid,combo_guard,combo_claim,combo_fuel,combo_first_full,combo_ult,combo_hp,twin_moving,twin_resolved,twin_miss,twin_guard,held_orders");
        byCard.WriteLine("arm,side,skill,plays,paid,charge_triggers,held_ticks,direct_hp");
        table.AppendLine("# 换手与封路的配对实验").AppendLine()
            .AppendLine($"种子 {begin}–{begin+count-1}，每项 {count*2} 局，两方为普通机器人。每行只改变标题所述条件，胜负均从封路方看。首行是历史自动收招 66 刻的共同基准。仅「当前默认」使用独立收招 36 刻，两者均在第 48 刻落墙。仅覆盖裂界收招参数，战斗逻辑使用当前源码。")
            .AppendLine().AppendLine("| 条件 | 胜 / 负 / 平 | 胜率 | 左 / 右胜 | 新增胜 / 丢胜 | 场均净剩血 |")
            .AppendLine("|---|---:|---:|---:|---:|---:|");
        walls.AppendLine("## 裂界的实际触发").AppendLine()
            .AppendLine("| 条件 | 出牌 / 铺墙 | 铺格 / 邻格 | 首次拦截 步移 / 技能 / 其他 | 原规则实收蓄能 | 临时奖励 | 换手指令被拒 | 主动换槽 |")
            .AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        flow.AppendLine("## 资源账本").AppendLine()
            .AppendLine("每行先列封路，再列换手。技能点只计新增，终式蓄能按结算事件实收并单独累加临时奖励。").AppendLine()
            .AppendLine("| 条件 | 场均新增 SP | 其中完美挡 | 场均实收蓄能 | 至少满槽一次的局数 | 终式次数 |")
            .AppendLine("|---|---:|---:|---:|---:|---:|");
        cards.AppendLine("## 历史基线下的每张牌").AppendLine()
            .AppendLine("| 阵营 | 牌名 | 打出 | 总消耗 SP | 满足蓄能条件 | 场均手持秒 | 直接扣血 |")
            .AppendLine("|---|---|---:|---:|---:|---:|---:|");

        foreach(Arm arm in Enum.GetValues(typeof(Arm)))
        {
            var book=new CombatBook();
            SignalDefaults.Populate(book);
            var deck=(string[])lockDeck.Clone();
            if(arm==Arm.HalfPrice)book.Find("rift").cost=1;
            // All sensitivity arms keep the original 66-tick lock except the dedicated live-default arm.
            var rift=book.Find("rift");
            if(rift.releaseTick!=36 || rift.EndTick!=36 || rift.AutomaticEndTick!=66 || rift.beats[0].tick!=48)
                throw new InvalidOperationException("Rift timings changed. Review historical and current arm definitions.");
            if(arm!=Arm.LightCast)rift.releaseTick=0;
            if(arm==Arm.LongWall)book.Find("rift").beats[0].durationTicks=3*Hz;
            if(arm==Arm.Drone)deck[Array.IndexOf(deck,"rift")]="drone";
            if(arm==Arm.Arc)deck[Array.IndexOf(deck,"twin")]="arc";
            if(SignalDeck.Check(book,deck).Count>0 || SignalDeck.Check(book,combo).Count>0)
                throw new InvalidOperationException("Invalid variant deck: "+arm);
            var rows=new List<Leg>();
            int gained=0,lost=0;
            for(int seed=begin;seed<begin+count;seed++)
            for(int side=0;side<2;side++)
            {
                var leg=Sim(book,arm,deck,combo,seed,side);
                if(arm==Arm.Control)reference.Add(leg);
                var original=reference[rows.Count];
                if(original.Seed!=seed || original.Side!=side)throw new InvalidOperationException("Unpaired match");
                if(leg.Result>0 && original.Result<=0)gained++;
                if(leg.Result<=0 && original.Result>0)lost++;
                rows.Add(leg);
                matches.WriteLine(leg.Row());
            }
            foreach(var c in CardTable(rows,book,true).Concat(CardTable(rows,book,false)))
            {
                byCard.WriteLine(c.Row(arm));
                if(arm==Arm.Control)
                    cards.AppendLine($"| {c.Side} | {book.Find(Cards[c.I]).title} | {c.Casts} | {c.Paid} | {c.Triggers} | {(double)c.Ticks/Hz/rows.Count:0.00} | {c.Direct} |");
            }
            int win=rows.Count(r=>r.Result>0), left=rows.Count(r=>r.Result>0 && r.Side==0), draw=rows.Count(r=>r.Result==0);
            string title=Names[(int)arm];
            table.AppendLine($"| {title} | {win} / {rows.Count-win-draw} / {draw} | {Rate(win,rows.Count)} | {left} / {win-left} | {gained} / {lost} | {rows.Average(r=>r.Z.Hero.Hp-r.H.Hero.Hp):0.0} |");
            int casts=rows.Sum(r=>Read(r.Z.Stats.Played,"rift"));
            var fuel=Range(rows.Sum(r=>r.Z.RiftFuelMin),rows.Sum(r=>r.Z.RiftFuelMax));
            walls.AppendLine($"| {title} | {casts} / {rows.Sum(r=>r.Placed)} | {rows.Sum(r=>r.Walls)} / {rows.Sum(r=>r.Adjacent)} | {rows.Sum(r=>r.StepBlocks)} / {rows.Sum(r=>r.SkillBlocks)} / {rows.Sum(r=>r.OtherBlocks)} | {fuel} | {rows.Sum(r=>r.Z.Bonus)} | {rows.Sum(r=>r.H.Invalid)} | {rows.Sum(r=>r.Swaps)} |");
            var z=rows.Select(r=>r.Z).ToArray();
            var h=rows.Select(r=>r.H).ToArray();
            flow.AppendLine($"| {title} | {z.Average(x=>x.Stats.Earned):0.00} / {h.Average(x=>x.Stats.Earned):0.00} | {z.Average(x=>x.GuardSp):0.00} / {h.Average(x=>x.GuardSp):0.00} | {z.Average(x=>x.Fuel+x.Bonus):0.00} / {h.Average(x=>x.Fuel+x.Bonus):0.00} | {z.Count(x=>x.FirstFull>=0)} / {h.Count(x=>x.FirstFull>=0)} | {z.Sum(x=>x.Stats.Finishes)} / {h.Sum(x=>x.Stats.Finishes)} |");
        }
        table.AppendLine().AppendLine($"基准组离弦启动时，对方正在移动 {reference.Sum(r=>r.TwinMoving)} 次。结算 {reference.Sum(r=>r.TwinStrikes)} 次，其中落空 {reference.Sum(r=>r.TwinMiss)} 次，被挡 {reference.Sum(r=>r.TwinGuard)} 次。").AppendLine().AppendLine(walls.ToString()).AppendLine(flow.ToString()).AppendLine(cards.ToString())
            .AppendLine("机器人模拟，仅供筛选复查场景。新增胜与丢胜按同种子同座次逐局对照。拦截每张牌至多一次。若同刻多个蓄能来源遇到封顶，实收范围按各自上限估计。说明见 Docs/Playtest.md。");
        File.WriteAllText(Path.Combine(dir,"Rift.md"),table.ToString(),utf8);
        Console.WriteLine($"RIFT_STUDY_OK {count*2*Names.Length} paired duel simulations.");
    }
}
