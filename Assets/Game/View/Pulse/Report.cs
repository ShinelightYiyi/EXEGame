using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        void Sheet(int column,Color c)
        {
            var a=motion.Sample(deal,column);
            float x=column==0?76:779,w=column==0?665:743;
            float arrive=Reduced?1:a.Progress;
            p.Group(new(x+w/2,441),new((1-arrive)*(column==0?-32:32),a.Y),1+(a.Scale-1)*.18f,a.Alpha);
            PanelCut(x,194,w,498,Deep);
            p.Rect(x,194,(w-13)*arrive,3,c);
            p.Rect(x,220,4,39,c);
        }
        static readonly string[] fields={"有效伤害","损失生命","完美格挡","普攻命中","变招奖励","使用技能","释放终式"};
        static int Value(Stats s,int field)=>field switch
        {
            0=>s.Damage,1=>s.Lost,2=>s.Perfect,3=>s.Hits,4=>s.Links,5=>s.Skills,_=>s.Finishes
        };
        void Breakdown(Stats stats,bool full)
        {
            bool duel=d.PlayingDuel;
            Sheet(0,Ice);
            Label(duel?"末局数据":full?"本次远征":"本场数据",113,240,24,Snow,L,true);
            if(duel)
            {
                Label(d.Mode==Mode.Local?"玩家 1":"我方",534,242,18,Ice,R,true);
                Label(d.Mode==Mode.Local?"玩家 2":"对方",694,242,18,Rose,R,true);
            }
            else Label("技能点    获得 "+stats.Earned+"    /    消耗 "+stats.Paid,694,242,17,Ice,R,true);
            for(int i=0;i<fields.Length;i++)
            {
                float y=300+54*i;
                var count=motion.IsPlaying(tally)?motion.Sample(tally,i):Neon.MotionLab.MotionFrame.Rest;
                float enter=Reduced?1:count.Progress;
                RuleLine(113,y+27,580);
                Label(fields[i],113,y,20,Color.Lerp(Fog,Ice,count.Glow));
                int n=Value(stats,i);
                Label(RoundToInt(n*enter).ToString(),duel?534:694,y,22,i==2?Ice:Snow,R,true);
                if(duel)
                {
                    int other=Value(d.Fight.Units[1-d.Side].Stats,i);
                    Label(RoundToInt(other*enter).ToString(),694,y,22,i==2?Rose:Fog,R,true);
                    float sum=Max(1,n+other);
                    if(n+other>0)
                    {
                        p.Rect(264,y-2,155*n/sum*enter,4,Ice);
                        p.Rect(421-155*other/sum*enter,y-2,155*other/sum*enter,4,Crimson);
                    }
                }
            }
            p.EndGroup();
        }
        void CardBreakdown(Stats stats)
        {
            Sheet(1,Fog);
            Label(d.PlayingDuel?(d.Mode==Mode.Local?"双方技能":"我方技能"):"技能表现",816,240,24,Snow,L,true);
            if(d.Mode==Mode.Local)
            {
                for(int side=0;side<2;side++)
                {
                    float x=816+side*337;
                    var u=d.Fight.Units[side];
                    Label("P"+(side+1)+"     成功触发 / 使用",x,291,17,side==0?Ice:Rose,L,true);
                    CardRows(u.Stats,x,339,true);
                }
            }
            else
            {
                Label("成功触发 / 使用        平均持有",1478,242,17,Dust,R,true);
                CardRows(stats,816,299,false);
            }
            p.EndGroup();
        }
        void CardRows(Stats stats,float x,float start,bool compact)
        {
            int row=0;
            foreach(var kv in stats.Played)
            {
                var skill=d.Book.Find(kv.Key);
                float y=start+(compact?53:43)*row;
                stats.Connected.TryGetValue(kv.Key,out int success);
                stats.Held.TryGetValue(kv.Key,out int time);
                Emblem(skill,x+21,y,39);
                Label(DuelTrim(skill?.title??kv.Key,compact?12:21),x+59,y,19,Snow,L,true);
                Label(success+"  /  "+kv.Value,x+(compact?294:516),y,18,Ice,R,true);
                if(!compact)
                {
                    float bar=Clamp01(success/(float)Max(1,kv.Value));
                    Gauge(x+267,y-2,131,4,bar,Ice);
                    Label((time/(120f*Max(1,kv.Value))).ToString("0.0")+" 秒",1476,y,17,Fog,R);
                }
                if(++row==(compact?6:9))break;
            }
            if(row==0)Label("未使用技能",x,start,19,Dust);
        }
        void LinkReport()
        {
            Sheet(1,Ice);
            var round=d.LinkRound;var match=d.LinkMatch;
            Label("本机联机记录",816,240,24,Snow,L,true);
            Label("末局",1230,240,18,Ice,R,true);
            Label("整场",1476,240,18,Snow,R,true);
            void Row(int i,string title,int a,int b,string suffix="")
            {
                float y=292+i*44;
                Label(title,816,y,18,Fog);
                Label(a<0?"—":a+suffix,1230,y,19,Ice,R,true);
                Label(b<0?"—":b+suffix,1476,y,19,Snow,R,true);
                RuleLine(816,y+21,660);
            }
            Row(0,"往返延迟中位数",round.MedianMs,match.MedianMs," ms");
            Row(1,"往返延迟 P95",round.P95Ms,match.P95Ms," ms");
            Row(2,"最大输入缓冲",round.BufferMs,match.BufferMs," ms");
            Row(3,"未采纳操作",round.MissedEdges,match.MissedEdges);
            Row(4,"迟到连射",round.LateShots,match.LateShots);
            Row(5,"停顿 ≥ 100 ms",round.Stalls,match.Stalls);
            Row(6,"一次推进 ≥ 6 刻",round.Bursts,match.Bursts);
            Row(7,"中断连接",round.Disconnects,match.Disconnects);
            Label("延迟采样 "+match.RttSamples+" 次。停顿和未采纳操作也可能源于本机或同刻输入。",816,649,16,Dust);
            p.EndGroup();
        }
        string Cause()
        {
            foreach(var e in d.Fight.Events)
            {
                if(e.Source!=d.Side||e.Kind!=PulseEvent.Damage||e.Value<=0||e.Hit==null)continue;
                var hit=e.Hit;
                string name=hit.Cast.Skill?.title??"普攻";
                string remedy=hit.Kind==AttackKind.Basic?"白圈合拢时格挡":
                    hit.Blockable?"红弧可格挡或离开目标行":"白刃无法格挡，离开预警格";
                return "最后一击    "+DuelTrim(name,20)+"    /    "+remedy;
            }
            return "";
        }
        void Summary()
        {
            bool duel=d.PlayingDuel,full=d.Page==Panel.Result;
            var j=d.Trip;
            bool win=duel?d.Winner==d.Side:full?j.Node==Node.Complete:d.Fight.Winner==0;
            bool tie=duel&&d.Winner==2;
            string headline=duel?(tie?"平局":d.Mode==Mode.Local?"P"+(d.Winner+1)+" 获胜":win?"对战胜利":"对战结束")
                :full?(win?"远征完成":"远征中止"):"区域肃清";
            string context=duel?"对战结算":full?"远征结算":"战斗结算";
            if(d.Mode==Mode.Network&&d.CanRematch)
                context=d.VoteLocked?"正在确认复赛":d.PeerVoted?"对方希望复赛":d.Voted?"已邀请对方复赛":"对战结算";
            Header(headline,context,duel?d.ScoreA+"   /   "+d.ScoreB:(j.Battles+" 战    ·    "+j.Money+" 信用点"));
            if(!duel&&!win)Label(Cause(),606,90,19,Fog,L,true);
            else if(!duel&&!full&&j.Contract!=JourneyContract.None)
            {
                string reward=j.ContractWon?"已装配 "+Journey.Label(Journey.ContractPrize(j.Contract)):"未达成，保留战后奖励";
                Label("委托   "+JobName(j.Contract)+"      /      "+reward,608,90,20,j.ContractWon?Ice:Fog,L,true);
            }
            var stats=!duel&&full?j.Totals:d.Player.Stats;
            Breakdown(stats,full);
            if(d.Mode==Mode.Network&&d.ShowLink)LinkReport();
            else CardBreakdown(stats);
            if(!full)
            {
                Button("领取奖励",1135,737,381,61,"ENTER",true);
                Button("回看最后 3 秒",78,737,298,61);
                Button("回看本场",392,737,239,61);
            }
            else
            {
                Button(duel?"返回对战大厅":"再来一局",78,736,291,62,"ENTER",true);
                Button("返回主菜单",384,736,230,62);
                bool wait=!d.CanReplay||d.Voted||d.VoteLocked;
                Button("回看最后 3 秒",660,736,260,62,"",false,wait);
                Button("回看整局",935,736,212,62,"",false,wait);
                if(d.Mode==Mode.Network)
                    Button(d.VoteLocked?"确认复赛中":!d.CanRematch?"复赛不可用":d.Voted?"取消复赛":d.PeerVoted?"接受复赛":"发起复赛",
                        1190,736,332,62,"",d.CanRematch&&!d.Voted,!d.CanRematch||d.VoteLocked);
                else if(!duel)Button("重玩同一种子",1190,736,332,62);
            }
            if(d.Mode==Mode.Network)
            {
                Button(d.ShowLink?"技能表现":"联机记录",689,61,244,56,d.Keys.Pad?"Y":"TAB",d.ShowLink);
                if(!d.ShowLink&&d.LinkMatch.MissedEdges>0)
                    Label("未采纳操作 "+d.LinkMatch.MissedEdges,963,89,17,Rose,L,true);
            }
            Footer(full?(duel?d.Detail:"种子    "+j.Seed+"       战斗用时    "+(j.Ticks/120f).ToString("0.0")+" 秒"):"ENTER 确认");
        }
    }
}
