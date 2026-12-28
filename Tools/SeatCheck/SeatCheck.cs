// Offline mirror checks for the live Pulse model. Each script runs twice,
// exchanging the two local boards, with exactly the same commands per role.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Neon;
using Neon.Pulse;

static class SeatCheck
{
    const int Seed=2;
    static readonly CombatBook book=new();
    static readonly List<string> rows=new(){"Group,Case,Cell,Setup,DeckA,DeckB,OrdersA,OrdersB,Tick,Result,Reason"};
    static readonly List<string> failures=new();
    static readonly Dictionary<string,int> counts=new();
    static readonly Order Up=new(Act.Step,0,-1), Down=new(Act.Step,0,1), Forward=new(Act.Step,1),
        Back=new(Act.Step,-1), Shot=new(Act.Shot), Guard=new(Act.Guard), Left=new(Act.Left);
    static readonly string[] legal={"rift","volta","tag","wave","arc","guard"};

    sealed class Script
    {
        public readonly string[] Deck;
        public readonly SortedDictionary<int,Order> Keys=new();
        public Script(string first=null)
        {
            Deck=first=="rift"?legal:first==null?book.deck.ToArray():
                new[]{first}.Concat(book.deck.Where(id=>id!=first)).Take(6).ToArray();
        }
        public Script At(int t,Order order){ Keys.Add(t,order);return this; }
        public Order Read(int t)=>Keys.TryGetValue(t,out var order)?order:default;
        public override string ToString()=>string.Join(" ",Keys.Select(kv=>
            kv.Key+"="+kv.Value.Key+(kv.Value.Key==Act.Step?"("+kv.Value.X+","+kv.Value.Y+")":"")));
    }

    static void Require(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException(message);
    }
    static void Equal(string key,int a,int b)
    {
        if(a!=b)throw new InvalidOperationException($"{key} seat0={a}, seat1={b}");
    }

    static Fight Start(Script a,Script b,int cell,bool swap,string setup)
    {
        var f=new Fight(book,Seed,true);
        for(int side=0;side<2;side++)
        {
            var u=f.AddHero(side,cell,((side==0)^swap?a:b).Deck);
            if(setup=="full")u.Sp=book.rules.maxPoints;
            if(setup=="finish")u.Fuel=book.rules.ultMax;
            if(setup=="lethal")u.Hp=book.rules.shotDamage;
        }
        return f;
    }

    static int Walls(Fight f,int side)
    {
        int mask=0;
        foreach(var w in f.Walls)if(w.Side==side)mask|=1<<w.Cell;
        return mask;
    }
    static int Winner(Fight f,int side)=>f.Winner<0||f.Winner==2?f.Winner:f.Winner^side;

    // Unit IDs and cast serials follow creation order. Compare target bits and
    // pending actions from each role's perspective, never raw global IDs.
    static void Actor(Fight f,Fight g,int role)
    {
        var a=f.Units[role]; var b=g.Units[1-role];
        Equal("HP",a.Hp,b.Hp); Equal("shield",a.Shield,b.Shield);
        Equal("SP",a.Sp,b.Sp); Equal("meter",a.Meter,b.Meter); Equal("fuel",a.Fuel,b.Fuel);
        Equal("cell",a.Cell,b.Cell); Equal("destination",a.Destination,b.Destination);
        Equal("arrival",a.Arrival,b.Arrival); Equal("walls",Walls(f,a.Side),Walls(g,b.Side));
        Equal("action",(int)a.Action,(int)b.Action); Equal("lock",a.Lock,b.Lock);
        Equal("guard",a.GuardAt,b.GuardAt); Equal("guardReady",a.GuardReady,b.GuardReady);
        Equal("castReady",a.CastReady,b.CastReady); Equal("swapReady",a.SwapReady,b.SwapReady);
        Equal("dashReady",a.DashReady,b.DashReady); Equal("buffer",a.Buffer.Code,b.Buffer.Code);
        Equal("bonusUntil",a.BonusUntil,b.BonusUntil); Equal("mark",a.Mark,b.Mark);
        Equal("lastDodge",a.LastDodge,b.LastDodge); Equal("shotBonus",a.ShotBonus,b.ShotBonus);
        Equal("targets",a.LastTargets>>(1-role)&1,b.LastTargets>>role&1);
        Equal("hits",a.Stats.Hits,b.Stats.Hits); Equal("evades",a.Stats.Evades,b.Stats.Evades);
        Equal("damage",a.Stats.Damage,b.Stats.Damage); Equal("lost",a.Stats.Lost,b.Stats.Lost);
        Equal("blocks",a.Stats.Blocks,b.Stats.Blocks); Equal("perfect",a.Stats.Perfect,b.Stats.Perfect);
        Equal("earned",a.Stats.Earned,b.Stats.Earned); Equal("links",a.Stats.Links,b.Stats.Links);
        Equal("skills",a.Stats.Skills,b.Stats.Skills); Equal("paid",a.Stats.Paid,b.Stats.Paid);
        Require(a.Hand[0]?.id==b.Hand[0]?.id && a.Hand[1]?.id==b.Hand[1]?.id,"hand differs");
        int index=0;
        foreach(var h in f.Pending)
        {
            if(h.Owner!=a)continue;
            while(index<g.Pending.Count && g.Pending[index].Owner!=b)index++;
            Require(index<g.Pending.Count,"missing pending action");
            var other=g.Pending[index++];
            Equal("mask",h.Mask,other.Mask);
            Equal("impact",h.At,other.At); Equal("lockAt",h.Locked,other.Locked);
            Equal("warn",h.Warn,other.Warn); Equal("power",h.Beat.power,other.Beat.power);
            Equal("kind",(int)h.Kind,(int)other.Kind);
            Equal("effect",(int)h.Beat.effect,(int)other.Beat.effect);
            Equal("nullified",h.Nullified>>(1-role)&1,other.Nullified>>role&1);
        }
    }

    static string Csv(string s)=>"\""+s.Replace("\"","\"\"")+"\"";
    static void Run(string group,string name,int cell,int end,Script a,Script b,
        Action<Fight> check=null,string setup="full")
    {
        counts.TryGetValue(group,out int n);counts[group]=n+1;
        int t=0;string reason="";
        try
        {
            var f=Start(a,b,cell,false,setup);var g=Start(a,b,cell,true,setup);
            for(t=1;t<=end;t++)
            {
                var x=a.Read(t);var y=b.Read(t);
                f.Step(x,y);g.Step(y,x);
                Equal("winner",Winner(f,0),Winner(g,1));
                Equal("pending",f.Pending.Count,g.Pending.Count);
                for(int role=0;role<2;role++)
                {
                    try{Actor(f,g,role);}
                    catch(Exception e){throw new InvalidOperationException((role==0?"A ":"B ")+e.Message);}
                }
                check?.Invoke(f);
                Require(!f.Ended||t==end,"round ended early");
            }
            t=end;
        }
        catch(Exception ex)
        {
            reason=ex.GetType().Name+" "+ex.Message;
            failures.Add($"{group}/{name} cell={cell} tick={t} {setup} A [{a}] B [{b}] {reason}");
        }
        rows.Add(string.Join(",",new[]{group,name,cell.ToString(),setup,string.Join(" ",a.Deck),
            string.Join(" ",b.Deck),a.ToString(),b.ToString(),t.ToString(),reason==""?"PASS":"FAIL",reason}.Select(Csv)));
    }

    static void Matrix()
    {
        var options=new List<(string,Script)>();
        foreach(var pair in new[]{("up",Up),("down",Down),("forward",Forward),("back",Back),
            ("dash",new Order(Act.Dash)),("shot",Shot),("blade",new Order(Act.Blade)),
            ("guard",Guard),("idle",default(Order))})
            options.Add((pair.Item1,new Script().At(1,pair.Item2)));
        foreach(var skill in book.skills)options.Add((skill.id,new Script(skill.id).At(1,Left)));
        Require(book.skills.Count>=12,"Expected at least the 12 signal cards");
        foreach(int cell in new[]{5,9})
        for(int i=0;i<options.Count;i++)
        for(int j=i+1;j<options.Count;j++)
            Run("matrix",options[i].Item1+" vs "+options[j].Item1,cell,180,options[i].Item2,options[j].Item2);
    }
    static void Natural()
    {
        Require(SignalDeck.Check(book,legal,book.reserve).Count==0,"Rift loadout must be legal");
        Require(SignalDeck.Check(book,book.deck,book.reserve).Count==0,"Default loadout must be legal");
        foreach(int cell in new[]{5,9})
        {
            Run("natural","dodge and spend",cell,88,
                new Script().At(1,Shot).At(22,Up).At(43,Down).At(55,Shot),
                new Script().At(1,Shot),f=>
                {
                    var a=f.A;
                    if(f.Tick==34)
                    {
                        Require(a.Hp==120 && a.Stats.Hits==1 && a.Stats.Evades==1,"shot/dodge missing");
                        Require(a.Meter==1 && a.BonusUntil==106,"same-tick shot consumed new dodge bonus");
                    }
                    if(f.Tick==88)Require(a.Stats.Hits==2 && a.Meter==0 && a.Sp==2 && a.BonusUntil==0,
                        "later shot did not spend bonus");
                },"start");

            foreach(int step in new[]{129,130,131,166,167,179})
            {
                // Tie-break by ascending tile index. At cell 9 the first
                // closest pair is (1,5), ahead of the equally close (4,5).
                int lockMask=cell==5?(step<130?0x11:0x03):(step<130?0x110:0x22);
                int placed=step<130||step>178?lockMask:(cell==5?0x01:0x02);
                Run("natural","rift vs step "+step,cell,180,
                    new Script("rift").At(1,Shot).At(43,Shot).At(85,Shot).At(130,Left),
                    new Script().At(step,Up),f=>
                    {
                        if(f.Tick==118)Require(f.A.Sp==2 && f.A.Stats.Hits==3,"failed to earn rift cost");
                        if(f.Tick==130)Require(f.A.Sp==0 && f.Pending.Count==1 && f.Pending[0].Mask==lockMask,
                            "rift did not lock from pre-input occupancy");
                        if(f.Tick==178)Require(Walls(f,1)==placed,"rift placed on occupied or reserved cell");
                        if(f.Tick==180 && step==179)
                            Require(f.B.Cell==cell && !f.B.Moving && f.A.Fuel==2,"wall did not stop and credit blocked step");
                    },"start");
            }
        }
    }

    static Script Cast(string id)=>new Script(id).At(1,Left);

    static void Reactions()
    {
        Run("multi","arc trade",5,90,Cast("arc"),Cast("arc"),f=>
        {
            if(f.Tick==56)Require(f.A.Hp==94 && f.B.Hp==94 && f.A.Fuel==2,"two arc hits per role");
        });
        foreach(var test in new[]{(19,26,0,0),(20,5,1,0),(31,5,1,0),(32,0,0,1),(43,0,0,1),(44,18,1,0)})
        {
            var (at,loss,blocks,perfect)=test;
            Run("guard","arc guard "+at,5,80,Cast("arc"),new Script().At(at,Guard),f=>
            {
                if(f.Tick==56)Require(f.B.Stats.Lost==loss && f.B.Stats.Blocks==blocks &&
                    f.B.Stats.Perfect==perfect,"guard window or group cancellation");
            });
        }
        Script Drone()=>Cast("drone").At(73,Guard).At(133,Guard).At(193,Guard);
        Run("multi","drone guards",9,205,Drone(),Drone(),f=>
        {
            if(f.Tick==193)Require(f.A.Stats.Perfect==3 && f.B.Stats.Perfect==3 &&
                f.A.Stats.Lost==0 && f.B.Stats.Lost==0,"independent drone groups");
        });
        Run("multi","ember evade",5,120,Cast("ember"),new Script().At(55,Up).At(91,Down),f=>
        {
            if(f.Tick==103)Require(f.B.Stats.Evades==2 && f.B.Hp==120,"two row dodge timings");
        });
        Run("reaction","wave shield",9,90,Cast("wave"),new Script("guard").At(59,Left),f=>
        {
            if(f.Tick==67)Require(f.B.Stats.Lost==18 && f.B.Shield==0 && f.B.Fuel==1,
                "coincident shield should absorb 12 before damage");
        });
        Run("reaction","tag then shot",5,90,Cast("tag").At(55,Shot),new Script().At(55,Shot),f=>
        {
            if(f.Tick==88)Require(f.B.Stats.Lost==19 && f.B.Mark==0 && f.A.Stats.Lost==6,"mark consumption");
        });
        Run("reaction","jolt vs column exit",5,90,Cast("jolt"),new Script().At(49,Forward),f=>
        {
            if(f.Tick==61)Require(f.B.Stats.Evades==1 && f.B.SwapReady==0,"miss cannot delay swap");
        });
        Run("reaction","jolt trade",5,90,Cast("jolt"),Cast("jolt"),f=>
        {
            if(f.Tick==61)Require(f.A.SwapReady==181 && f.B.SwapReady==181,"simultaneous swap delays");
        });
        var finish=new Script().At(1,new Order(Act.Finish));
        Run("multi","double finisher",5,120,finish,finish,f=>
        {
            if(f.Tick==109)Require(f.A.Hp==72 && f.B.Hp==72,"finisher phases");
        },"finish");
        Run("multi","guard then sidestep",9,120,finish,new Script().At(61,Guard).At(97,Forward),f=>
        {
            if(f.Tick==109)Require(f.B.Stats.Perfect==1 && f.B.Stats.Evades==1 && f.B.Hp==120,
                "guard red then evade white");
        },"finish");
        var shot=new Script().At(1,Shot);
        Run("reaction","lethal tie",9,34,shot,shot,f=>
        {
            if(f.Tick==34)Require(f.Winner==2 && !f.A.Alive && !f.B.Alive,"simultaneous lethal shots");
        },"lethal");
    }

    public static int Main(string[] args)
    {
        if(args.Length!=1)return 2;
        SignalDefaults.Populate(book);
        Matrix();Natural();Reactions();
        var summary=new List<string>{
            "# 左右换边检查","",
            $"共 {rows.Count-1} 组，通过 {rows.Count-1-failures.Count} 组，失败 {failures.Count} 组。","",
            "每组在两个座位各执行一次，双方使用相同的本地坐标。每刻比较生命、资源、移动、冷却、牌槽、待结算攻击、地形和胜负等关键状态。角色 A 在第一局坐第 0 侧，第二局坐第 1 侧。","",
            "采用当前源码的 SignalDefaults 和种子 2。矩阵在 5、9 号格分别枚举九种基础指令与全部技能的不同组合，每组 180 刻。定向用例另查关键刻上的预期结果。这里只检查离线模型，未加载编辑器资产或测试网络。","",
            "Cases.csv 中 start 使用标准开局点数与合法主备牌。full 只将初始技能点设为上限，finish 装满终结槽，lethal 将双方初始生命调到一枪伤害。后三种为隔离判定的测试条件。OrdersA / OrdersB 按 1 起算的刻号记录输入，未列出的刻待机。失败时 Tick 为首次报错刻。",""
        };
        foreach(var item in counts)summary.Add($"- {item.Key} 共 {item.Value} 组");
        if(failures.Count>0)
        {
            summary.Add("");summary.Add("## 失败复现");
            foreach(var fault in failures)summary.Add("- "+fault);
        }
        File.WriteAllLines(Path.Combine(args[0],"Cases.csv"),rows,new UTF8Encoding(true));
        File.WriteAllLines(Path.Combine(args[0],"Summary.md"),summary,new UTF8Encoding(false));
        foreach(var failure in failures.Take(12))Console.Error.WriteLine(failure);
        Console.WriteLine($"SEAT_CHECK_{(failures.Count==0?"OK":"FAILED")} total={rows.Count-1} matrix={counts["matrix"]} failures={failures.Count}");
        return failures.Count==0?0:1;
    }
}
