using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Neon;
using Neon.Pulse;

// Single-threaded experiment. All rules and heroes live in disposable simulation instances.
static class CurveStudy
{
    const int Hz=Fight.Hz;
    enum Arm { Base, Cancel, Evade, Shift, Earlier, Softer }
    static readonly string[] Labels={"现行","格挡键置空","禁挡改走位","A 转移生命","B 提前终式","C 降首领爆发"};
    static readonly string[] Routes={"NNN","DND","DDD"};

    sealed class Stage
    {
        public int Number,Start,End,Ticks,Loss,Normal,Red,White,Ult,Perfect,Guard,Sp,Collected;
        public int PhaseAt=-1,PhaseLoss,PhaseHp=-1,PhaseBasic,PhaseRed,PhaseWhite,PhaseUlt;
        public int Plays,Effective,Direct,Offered,Repair,Branch,Shop,EnemyUlt,GuardKey;
        public bool Won;
        public string Csv()=>string.Join(",",Number,Start,End,Ticks,Won?1:0,Loss,Normal,Red,White,Ult,EnemyUlt,
            Perfect,Guard,GuardKey,Sp,Collected,PhaseAt,PhaseHp,PhaseLoss,PhaseBasic,PhaseRed,PhaseWhite,
            PhaseUlt,Plays,Effective,Direct,Offered,Repair,Shop,Branch);

        public void Track(Fight f,bool phase,string card)
        {
            if(phase && PhaseAt<0)
            {
                PhaseAt=f.Tick-1;
                // Start HP for this tick, before the first phase-2 damage event.
                PhaseHp=Start-Loss;
            }
            for(int i=0;i<f.Events.Count;i++)
            {
                var e=f.Events[i];
                if(e.Kind==PulseEvent.Cast && e.Source!=0 && e.Hit?.Cast?.Action==Act.Finish)EnemyUlt++;
                if(e.Kind==PulseEvent.Guard && e.Source==0)GuardKey++;
                if(e.Kind==PulseEvent.Perfect && e.Source==0 && i>0 &&
                    f.Events[i-1].Kind==PulseEvent.Point && f.Events[i-1].Source==0)Collected++;
                if(e.Kind!=PulseEvent.Damage || e.Value<=0)continue;
                if(e.Source!=0)
                {
                    if(card!=null && e.Hit.Owner==f.A && e.Hit.Cast.Skill?.id==card)Direct+=e.Value;
                    continue;
                }
                Loss+=e.Value;
                if(phase)PhaseLoss+=e.Value;
                if(e.Hit.Cast.Action==Act.Finish)
                {
                    Ult+=e.Value;
                    if(phase)PhaseUlt+=e.Value;
                }
                switch(e.Hit.Kind)
                {
                    case AttackKind.Basic:Normal+=e.Value;if(phase)PhaseBasic+=e.Value;break;
                    case AttackKind.Red:Red+=e.Value;if(phase)PhaseRed+=e.Value;break;
                    case AttackKind.White:White+=e.Value;if(phase)PhaseWhite+=e.Value;break;
                    default:throw new InvalidOperationException("Unexpected attack category");
                }
            }
        }
    }

    sealed class Trial
    {
        public Arm Mode;
        public string Route,Card;
        public int Seed,Tier,Deck,Offer,DrawSlot=-1;
        public bool Add=>Offer>=15;
        public bool Early=>Offer>=12 && Offer<=14 || Offer>=18;
        public readonly List<Stage> Fights=new(4);
        public bool Won=>Fights.Count==4 && Fights[3].Won;
        public bool Reached(int stage)=>Fights.Count>=stage;
        public int BossEntry=>Reached(4)?Fights[3].Start:-1;
        public string Prefix=>string.Join(",",Mode,Route,Seed,Tier,Deck,Offer,Card??"-");
    }

    static CombatBook Recipe(Arm arm)
    {
        var b=new CombatBook();
        SignalDefaults.Populate(b);
        // One isolated database per arm. Journey may itself choose a different profile on Launch.
        return b;
    }

    static void FixEncounter(Fight f,int stage,bool danger,Arm mode)
    {
        if(stage<3)return;
        // Assign absolute values after launch. Do not stack a live elite HP or damage bonus.
        var u=f.B;
        if(u.Stage!=stage-1 || u.Elite!=danger || f.Tick!=0)
            throw new InvalidOperationException("Unexpected encounter setup");
        bool shifted=danger && mode>=Arm.Shift;
        var e=u.Enemy;
        if(stage==3)
        {
            u.Hp=u.Max=!danger?135:shifted?180:160;
            e.ultEvery=danger && mode>=Arm.Earlier?1:2;
            return;
        }
        bool soft=danger && mode==Arm.Softer;
        u.Hp=u.Max=!danger?415:shifted?449:469;
        e.special.beats[0].power=soft?16:18;
        e.ultimate.beats[0].power=soft?22:26;
        e.ultimate.beats[1].power=soft?18:22;
    }

    static int Reward(int stage,int offer,bool picked)
    {
        if(!picked)return stage==3 && offer==-2?8:10;
        if(stage!=3 || offer<6)return 0;
        return offer<9?10:5;
    }

    static Order Input(Fight f,Pilot hero,Arm arm)
    {
        if(arm==Arm.Evade)
        {
            // Restrict the pilot's perceived options, then restore real cooldowns BEFORE Step.
            int old=f.A.GuardReady;
            try
            {
                f.A.GuardReady=int.MaxValue;
                return hero.Think(f,f.A);
            }
            finally { f.A.GuardReady=old; }
        }
        var order=hero.Think(f,f.A);
        return arm==Arm.Cancel && order.Key==Act.Guard ? default:order;
    }

    static Trial Sim(CombatBook book,int seed,int tier,int deck,string route,Arm arm,int offer)
    {
        var run=new Journey(book,seed,deck);
        var t=new Trial {Mode=arm,Route=route,Seed=seed,Tier=tier,Deck=deck,Offer=offer};
        for(int stage=1;stage<=4;stage++)
        {
            var f=run.Launch();
            FixEncounter(f,stage,run.Danger,arm);
            if(stage==4 && t.Card!=null && offer>=3)
            {
                var stack=f.A.Stack;
                int pos=stack.FindIndex(s=>s.id==t.Card);
                // Keep both opening hands and the low-cost opening guarantee intact. If the new card
                // was already in positions 1–4, leave it there. Otherwise insert into position 3 or 4.
                if(t.Early && pos>=2)
                {
                    var card=stack[pos];stack.RemoveAt(pos);
                    pos=(seed+deck+tier)&1;
                    stack.Insert(pos,card);
                }
                t.DrawSlot=pos>=0?pos+3:f.A.Hand[0].id==t.Card?1:f.A.Hand[1].id==t.Card?2:-1;
                if(t.DrawSlot<1 || (t.Early && t.DrawSlot>4))throw new InvalidOperationException("Bad first-cycle guarantee");
            }
            var hero=new Pilot(seed+stage*7919,tier);
            var entry=new Stage {Number=stage,Start=f.A.Hp};
            t.Fights.Add(entry);
            while(!f.Ended && f.Tick<120*Hz)
            {
                bool phase=stage==4 && f.SecondPhase(f.B);
                run.Play(Input(f,hero,arm));
                entry.Track(f,phase,t.Card);
            }
            var s=f.A.Stats;
            if(!f.Ended || entry.Loss!=s.Lost || entry.Loss!=entry.Start-f.A.Hp ||
                entry.Loss!=entry.Normal+entry.Red+entry.White ||
                entry.PhaseLoss!=entry.PhaseBasic+entry.PhaseRed+entry.PhaseWhite ||
                ((arm==Arm.Cancel || arm==Arm.Evade) && entry.GuardKey!=0))
                throw new InvalidOperationException($"Stage ledger mismatch {t.Prefix} stage {stage}");
            entry.End=f.A.Hp;entry.Ticks=f.Tick;entry.Won=f.Winner==0;
            entry.Perfect=s.Perfect;entry.Guard=s.Blocks;entry.Sp=s.Earned;
            if(t.Card!=null)
            {
                s.Played.TryGetValue(t.Card,out entry.Plays);
                s.Connected.TryGetValue(t.Card,out entry.Effective);
            }
            if(run.Node==Node.Complete || run.Node==Node.Lost)break;
            int before=run.Life;
            if(offer>=0 && stage==(offer<3?2:3))
            {
                int slot=run.Deck.IndexOf("tag");
                if(slot<0 || run.Offers.Count<3)throw new InvalidOperationException("Check the three fixed decks and offers.");
                t.Card=run.Offers[offer%3];
                if(!run.Take(offer%3,t.Add?-1:slot))throw new InvalidOperationException("Offer unavailable");
                entry.Offered=1;
            }
            else if(!run.Take(-1))throw new InvalidOperationException("Spoils unavailable");
            // Take controls offers and the deck only. Override its healing from pre-choice HP
            // before the shop or Choose snapshots next-stage life, including on the no-reward arm.
            run.Life=Math.Min(run.Max,before+Reward(stage,offer,entry.Offered==1));
            entry.Repair=run.Life-before;
            if(run.Node==Node.Shop)
            {
                before=run.Life;
                run.Repair();
                entry.Shop=run.Life-before;
                if(!run.Upgrade(0))throw new InvalidOperationException("First upgrade unavailable");
                run.Leave();
            }
            before=run.Life;
            run.Choose(route[stage-1]=='D');
            entry.Branch=run.Life-before;
        }
        return t;
    }

    sealed class Choice
    {
        public Trial Skip,Pick;
        public int SkipHeal=>Skip.Offer==-2?8:10;
        public bool Paired=>Skip.Reached(3) && Pick.Reached(3);
        public bool BothBoss=>Skip.Reached(4) && Pick.Reached(4);
        public int Flip=>(Pick.Won?1:0)-(Skip.Won?1:0);
        public int ExtraHp=>BothBoss?Pick.BossEntry-Skip.BossEntry:0;
        public int At=>Pick.Offer<3?2:3;
        public int Heal=>Pick.Offer<6?0:Pick.Offer<9?10:5;
        public int Spent=>Skip.Fights[At-1].Repair-Pick.Fights[At-1].Repair;
        public int Delta3=>Pick.Fights[2].Loss-Skip.Fights[2].Loss;
        public int DeltaEntry=>Pick.Fights[2].Start-Skip.Fights[2].Start;
        public int Times=>Pick.Fights.Sum(x=>x.Plays);
        public int Effective=>Pick.Fights.Sum(x=>x.Effective);
        public int Direct=>Pick.Fights.Sum(x=>x.Direct);
        public string Csv()=>string.Join(",",Pick.Prefix,At,Heal,SkipHeal,Pick.Add?1:0,Pick.Early?1:0,Pick.DrawSlot,Skip.Won?1:0,Pick.Won?1:0,Flip,Spent,DeltaEntry,
            Delta3,Skip.BossEntry,Pick.BossEntry,BothBoss?ExtraHp.ToString():"",Times,Effective,Direct);
    }
    static string Pct(int n,int d)=>d==0?"—":(100d*n/d).ToString("0.0")+"%";
    static string Mean(IEnumerable<int> v)
    {
        int n=0; long total=0;
        foreach(int i in v){n++;total+=i;}
        return n==0?"—":((double)total/n).ToString("+0.0;-0.0;0");
    }
    static string Spread(IEnumerable<int> values)
    {
        var d=values.OrderBy(n=>n).ToArray();
        if(d.Length==0)return "—";
        int Q(int pct)=>d[(d.Length*pct+99)/100-1];
        return $"{Q(10)} / {Q(50)} / {Q(90)}";
    }
    static string Label(Trial trial)=>Labels[(int)trial.Mode]+" · "+trial.Route;
    static string Sources(Stage[] stages)
        =>$"{stages.Sum(s=>s.Normal)} / {stages.Sum(s=>s.Red)} / {stages.Sum(s=>s.White)}";
    static void Stages(StringBuilder md,List<Trial> rows)
    {
        md.AppendLine("## 决策和恢复").AppendLine()
            .AppendLine("| 条件 | 第三战满血入场 | 首领战满血入场 | 过关总战斗秒数 P50 | 过关总得点均值 | 过关总完美挡回点均值 |")
            .AppendLine("|---|---:|---:|---:|---:|---:|");
        foreach(var g in rows.GroupBy(Label))
        {
            var won=g.Where(r=>r.Won).ToArray();
            var time=won.Select(t=>t.Fights.Sum(s=>s.Ticks)).OrderBy(t=>t).ToArray();
            string median=time.Length==0?"—":((double)time[(time.Length-1)/2]/Hz).ToString("0.00");
            md.AppendLine($"| {g.Key} | {Pct(g.Count(t=>t.Reached(3)&&t.Fights[2].Start==t.Fights[0].Start),g.Count(t=>t.Reached(3)))} | {Pct(g.Count(t=>t.BossEntry==t.Fights[0].Start),g.Count(t=>t.Reached(4)))} | {median} | {Mean(won.Select(t=>t.Fights.Sum(s=>s.Sp)))} | {Mean(won.Select(t=>t.Fights.Sum(s=>s.Collected)))} |");
        }
        md.AppendLine().AppendLine("## 分关失血").AppendLine()
            .AppendLine("失血按实际扣除生命计算，首领合计含两个阶段。终式失血已计入红白两类。").AppendLine()
            .AppendLine("| 路线 | 关 | 到达 / 阵亡 | 入场 P10 / P50 / P90 | 失血 P10 / P50 / P90 | 无伤率 | 普攻 / 红 / 白失血 | 终式失血 | 完美挡回点 | 跳过实际回血均值 |")
            .AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach(var group in rows.GroupBy(Label))
        for(int n=1;n<=4;n++)
        {
            var a=group.Where(x=>x.Reached(n)).Select(x=>x.Fights[n-1]).ToArray();
            if(a.Length==0)continue;
            md.AppendLine($"| {group.Key} | {n} | {a.Length} / {a.Count(x=>!x.Won)} | {Spread(a.Select(x=>x.Start))} | {Spread(a.Select(x=>x.Loss))} | {Pct(a.Count(x=>x.Loss==0),a.Length)} | {Sources(a)} | {a.Sum(x=>x.Ult)} | {a.Sum(x=>x.Collected)} | {Mean(a.Where(x=>x.Won).Select(x=>x.Repair))} |");
        }
        md.AppendLine().AppendLine("## 首领阶段").AppendLine()
            .AppendLine("阶段按该逻辑刻开始时的生命线归类。后半段只统计实际进入该阶段的对局。").AppendLine()
            .AppendLine("| 路线 | 到达 / 已进二阶段 | 前段 / 后段阵亡 | 前段失血 P10 / P50 / P90 | 二阶段入场余血 | 后段失血 | 前段普 / 红 / 白 | 后段普 / 红 / 白 |")
            .AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach(var group in rows.GroupBy(Label))
        {
            var a=group.Where(x=>x.Reached(4)).Select(x=>x.Fights[3]).ToArray();
            var b=a.Where(x=>x.PhaseAt>=0).ToArray();
            string x1=$"{a.Sum(x=>x.Normal-x.PhaseBasic)} / {a.Sum(x=>x.Red-x.PhaseRed)} / {a.Sum(x=>x.White-x.PhaseWhite)}";
            string x2=$"{b.Sum(x=>x.PhaseBasic)} / {b.Sum(x=>x.PhaseRed)} / {b.Sum(x=>x.PhaseWhite)}";
            md.AppendLine($"| {group.Key} | {a.Length} / {b.Length} | {a.Count(x=>!x.Won && x.PhaseAt<0)} / {b.Count(x=>!x.Won)} | {Spread(a.Select(x=>x.Loss-x.PhaseLoss))} | {Spread(b.Select(x=>x.PhaseHp))} | {Spread(b.Select(x=>x.PhaseLoss))} | {x1} | {x2} |");
        }
    }
    static void Choices(StringBuilder md,List<Choice> observations,CombatBook book)
    {
        md.AppendLine().AppendLine("## 战后选择是否改变通关").AppendLine()
            .AppendLine("每个战后状态分别试三张真实候选。换牌固定换掉追迹弹，加牌保留原六张。首四保底保留起手，若新牌在第五张及以后则移到第三或第四张。同血量诊断拿牌也补至多 10 生命。").AppendLine()
            .AppendLine("| 条件 | 战后 | 拿牌 / 跳过回血 | 策略 | 状态数 | 有牌救回 / 跳过败 | 三牌皆败 / 跳过胜 | 平均净胜率差 | 平均放弃回血 | 新牌打出率 |")
            .AppendLine("|---|---:|---:|---|---:|---:|---:|---:|---:|---:|");
        foreach(var g in observations.GroupBy(p=>(p.Pick.Mode,p.At,p.Heal,p.SkipHeal,p.Pick.Add,p.Pick.Early)))
        {
            var states=g.GroupBy(p=>(p.Pick.Seed,p.Pick.Deck,p.Pick.Tier)).ToArray();
            if(states.Any(s=>s.Count()!=3))throw new InvalidOperationException("Unpaired offer set.");
            int lost=states.Count(s=>!s.First().Skip.Won);
            int rescue=states.Count(s=>!s.First().Skip.Won && s.Any(p=>p.Pick.Won));
            int trap=states.Count(s=>s.First().Skip.Won && s.All(p=>!p.Pick.Won));
            string policy=(g.Key.Add?"加牌":"换牌")+(g.Key.Early?" · 首四":"");
            md.AppendLine($"| {Labels[(int)g.Key.Mode]} | {g.Key.At} | {g.Key.Heal} / {g.Key.SkipHeal} | {policy} | {states.Length} | {rescue} / {lost} | {trap} / {states.Length-lost} | {g.Average(p=>p.Flip)*100:+0.0;-0.0;0} 个百分点 | {Mean(g.Select(x=>x.Spent))} | {Pct(g.Count(x=>x.Times>0),g.Count())} |");
        }
        md.AppendLine().AppendLine("## 配对选牌").AppendLine()
            .AppendLine("每次只用真实候选替换追迹弹。新增胜与丢胜相对同起点跳过修复。每牌伤害只计直接扣血，蓄能条件按触发次数，未扣除封顶。").AppendLine()
            .AppendLine("| 条件 | 战后 | 牌 | 有此选项 | 新增胜 / 丢胜 | 平均放弃修复 | 第三战失血差 | 首领入场余血差 | 打出 / 有效 | 直接扣血 |")
            .AppendLine("|---|---:|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach(var group in observations.Where(p=>p.Heal==0).GroupBy(p=>(p.Pick.Mode,p.At,p.Pick.Card)).OrderBy(g=>g.Key.Mode).ThenBy(g=>g.Key.At).ThenBy(g=>g.Key.Card,StringComparer.Ordinal))
        {
            var key=group.Key;
            md.AppendLine($"| {Labels[(int)key.Mode]} | {key.At} | {book.Find(key.Card).title} | {group.Count()} | {group.Count(x=>x.Flip>0)} / {group.Count(x=>x.Flip<0)} | {Mean(group.Select(x=>x.Spent))} | {Mean(group.Select(x=>x.Delta3))} | {Mean(group.Where(x=>x.BothBoss).Select(x=>x.ExtraHp))} | {group.Sum(x=>x.Times)} / {group.Sum(x=>x.Effective)} | {group.Sum(x=>x.Direct)} |");
        }
    }

    static void Runs(StringBuilder md,List<Trial> rows)
    {
        md.AppendLine("| 条件 | 通关 / 总数 | 通关率 | 第三战失血 P10 / P50 / P90 | 第三战失血 ≥ 35 | 第三战终式启动次数 | 首领入场 P10 / P50 / P90 | 新增胜 / 丢胜 |")
            .AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        var baseline=rows.Where(t=>t.Mode==Arm.Base).ToDictionary(t=>(t.Route,t.Seed,t.Tier,t.Deck));
        foreach(var group in rows.GroupBy(Label))
        {
            var third=group.Where(t=>t.Reached(3)).Select(t=>t.Fights[2]).ToArray();
            int wins=group.Count(t=>t.Won), gain=0,lost=0;
            foreach(var t in group)
            {
                var prev=baseline[(t.Route,t.Seed,t.Tier,t.Deck)];
                if(t.Won && !prev.Won)gain++;
                if(!t.Won && prev.Won)lost++;
            }
            md.AppendLine($"| {group.Key} | {wins} / {group.Count()} | {Pct(wins,group.Count())} | {Spread(third.Select(s=>s.Loss))} | {Pct(third.Count(s=>s.Loss>=35),third.Length)} | {third.Sum(s=>s.EnemyUlt)} | {Spread(group.Where(t=>t.Reached(4)).Select(t=>t.BossEntry))} | {gain} / {lost} |");
        }
        md.AppendLine();
    }

    public static void Run(string dir,int begin,int count)
    {
        var utf8=new UTF8Encoding(true);
        using var stages=new StreamWriter(Path.Combine(dir,"Stages.csv"),false,utf8);
        using var choices=new StreamWriter(Path.Combine(dir,"Choices.csv"),false,utf8);
        const string prefix="arm,route,seed,tier,deck,offer,card,";
        stages.WriteLine(prefix+"stage,hp_in,hp_out,ticks,win,loss,basic,red,white,ultimate,ult_casts,perfect,block,guard_key,sp_earned,sp_from_guard,phase_tick,phase_hp,phase_loss,phase_basic,phase_red,phase_white,phase_ult,new_plays,new_connected,new_direct,selected,heal_skip,heal_shop,heal_route");
        choices.WriteLine(prefix+"choice_after,pick_heal,skip_heal,add_card,early,first_slot,baseline_won,pick_won,win_delta,heal_forgone,entry_3_delta,loss_3_delta,baseline_entry_4,pick_entry_4,entry_4_delta,plays,triggers,direct");
        var rows=new List<Trial>();
        var pairs=new List<Choice>();
        var books=Enum.GetValues(typeof(Arm)).Cast<Arm>().ToDictionary(arm=>arm,Recipe);
        int total=0;
        Trial Play(int seed,int tier,int deck,Arm mode,string route,int offer=-1)
        {
            var result=Sim(books[mode],seed,tier,deck,route,mode,offer);
            if(offer==-1)rows.Add(result);
            foreach(var s in result.Fights)stages.WriteLine(result.Prefix+","+s.Csv());
            // Pace a single worker so the interactive desktop and the editor stay responsive.
            if(++total%16==0)Thread.Sleep(3);
            return result;
        }
        for(int seed=begin;seed<begin+count;seed++)
        for(int tier=0;tier<3;tier++)
        for(int deck=0;deck<3;deck++)
        foreach(Arm mode in Enum.GetValues(typeof(Arm)))
        {
            if(mode==Arm.Base)Play(seed,tier,deck,mode,Routes[1]);
            if(mode<=Arm.Evade)Play(seed,tier,deck,mode,Routes[0]);
            var reference=Play(seed,tier,deck,mode,Routes[2]);
            if(mode!=Arm.Base && mode!=Arm.Softer)continue;
            var skip8=Play(seed,tier,deck,mode,Routes[2],-2);
            if(reference.Reached(4) && (!skip8.Reached(4) || skip8.Fights[2].End!=reference.Fights[2].End ||
                skip8.Fights[2].Ticks!=reference.Fights[2].Ticks))throw new InvalidOperationException("Mismatched 8 HP reference.");
            for(int k=mode==Arm.Base?0:3;k<21;k++)
            {
                int after=k<3?2:3;
                if(!reference.Reached(after+1))continue;
                var pick=Play(seed,tier,deck,mode,Routes[2],k);
                for(int i=0;i<after;i++)
                    if(reference.Fights[i].End!=pick.Fights[i].End || reference.Fights[i].Ticks!=pick.Fights[i].Ticks)
                        throw new InvalidOperationException("Choices were not paired at "+pick.Prefix);
                var pair=new Choice {Skip=reference,Pick=pick};
                if(!pair.Paired || pick.Card==null)throw new InvalidOperationException("Bad offer");
                pairs.Add(pair);choices.WriteLine(pair.Csv());
                if(k>=9)
                {
                    var alt=new Choice {Skip=skip8,Pick=pick};
                    pairs.Add(alt);choices.WriteLine(alt.Csv());
                }
            }
        }

        var md=new StringBuilder();
        md.AppendLine("# 远征难度和选牌实验").AppendLine()
            .AppendLine($"种子 {begin}–{begin+count-1}，路线尝试 {total} 次，真实候选配对 {pairs.Count} 组。独立模拟，不写入资源。")
            .AppendLine().AppendLine("N 为普通，D 为危险，三字母依次代表第二到第四战。整条路线按相同玩家预组、种子和难度逐一配对。选牌实验以外均跳过奖励取修复，选牌组单列。").AppendLine()
            .AppendLine("「现行」指实验建立时的固定基线。刃螳与首领的普通生命 135 / 415，危险生命 160 / 469。危险第三战后拿牌修复 0、跳过修复 10。各组按绝对值重设，避免叠加客户端规则。").AppendLine()
            .AppendLine("A 仅在全危险路线把首领 20 生命转给刃螳。B 在 A 上把精英刃螳的终式周期从两次特殊技改为一次。C 在 B 上将危险首领双轨红炮设为 16，终式设为 22 / 18。均不改预警时长。").AppendLine()
            .AppendLine("格挡键置空直接吞掉原按键。禁挡改走位会让同一机器人提前改选闪避或护盾，实际结算前恢复全部状态。两种都无法代表真人。").AppendLine();
        Runs(md,rows);
        Stages(md,rows);
        Choices(md,pairs,books[Arm.Base]);
        File.WriteAllText(Path.Combine(dir,"Curve.md"),md.ToString(),utf8);
        Console.WriteLine($"CURVE_OK {total} journeys, {pairs.Count} paired choices.");
    }
}
