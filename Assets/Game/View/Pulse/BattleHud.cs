using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        void Gauge(float x,float y,float w,float h,float value,Color ink)
        {
            p.Rect(x,y,w,h,Rule);
            p.Rect(x,y,w*Clamp01(value),h,ink);
        }
        string UnitName(Unit u)
        {
            if(d.Mode==Mode.Offence&&u!=d.Player)return "固定靶";
            if(d.Mode==Mode.Reading&&u.Enemy!=null)return "训练投影";
            if(u.Enemy!=null)return u.Enemy.title+(d.Fight.SecondPhase(u)?"   /   二阶段":u.Elite?"   /   强化":"");
            if(d.Mode==Mode.Local)return u.Side==0?"P1    破晓":"P2    逆光";
            return u.Side==d.Side?"破晓":d.Mode==Mode.Cpu?"训练机":"逆光";
        }
        void StatusBar(Unit u,bool right)
        {
            float x=right?1027:70;
            Color main=right?Crimson:Ice;
            Label(right?"02":"01",x,58,19,main,L,true);
            Label(UnitName(u),x+48,56,26,Snow,L,true);
            Label(u.Hp+"  /  "+u.Max,x+501,57,23,Snow,R,true);
            Gauge(x,87,501,10,(float)u.Hp/u.Max,right?Crimson:Snow);
            for(int j=1;j<10;j++)p.Rect(x+j*50.1f,87,1,10,Deep);
            if(u.Shield>0)
            {
                p.Rect(x,99,501*Clamp01((float)u.Shield/u.Max),4,Ice);
                Label("盾 "+u.Shield,x+297,56,18,Ice,L,true);
            }
            if(d.PlayingDuel&&d.Fight.TargetAt>=0)
            {
                var claim=new ClaimStatus(d.Fight,u);
                if(claim.Active){ClaimSeat(u,x,right,claim);return;}
            }
            if(!right)
            {
                if(d.Mode==Mode.Offence)
                    Label("累计命中    "+d.Offence.Hits+"      变招    "+d.Offence.Links+"      产点    "+d.Offence.Earned,x,127,17,Ice,L,true);
                else if(d.Mode==Mode.Reading)
                    Label("当前连对    "+d.Reading.Chain+"      最高    "+d.Reading.BestChain,x,127,17,Ice,L,true);
                else if(d.PlayingDuel)
                    Label("胜场   "+d.ScoreA+"    /    2",x,127,17,Fog,L,true);
                else if(d.Rehearsing)
                    Label("临时练习    /    原战绩已保留",x,127,17,Ice,L,true);
                else if(d.Mode==Mode.Training)
                    Label("累计伤害   "+u.Stats.Damage+"      完美挡   "+u.Stats.Perfect,x,127,17,Fog,L,true);
                else if(d.Trip!=null&&d.Trip.Contract!=JourneyContract.None&&!d.Reviewing)ContractLine(d.Trip);
                else if(d.Trip!=null)Label("信用点    "+d.Trip.Money+"     /     "+(d.Trip.Danger?"危险路线":"常规路线"),x,127,17,Fog,L,true);
                Label(Board.X(u.Cell)>=2?"前排    /    贯穿":"后排    /    短斩",x+501,127,17,Dust,R);
            }
            else if(d.Mode==Mode.Offence)
            {
                Label("累计伤害    "+d.Offence.Damage,x,127,17,Fog,L,true);
                Label("同排    /    静止",x+501,127,17,Dust,R);
            }
            else if(u.Enemy!=null)
            {
                if(d.Mode==Mode.Reading)
                    Label("阶段     "+(d.Reading.Done<6?"观察":d.Reading.Done<14?"加速":"实战"),x,127,17,Fog,L,true);
                else if(d.Fight.Units.Count>2)
                {
                    var v=d.Fight.Units[2];
                    Label(v.Enemy.title,x,128,18,Fog,L,true);
                    Gauge(x+118,123,235,6,(float)v.Hp/v.Max,Crimson);
                    Label(v.Hp+"  /  "+v.Max,x+501,127,17,Snow,R,true);
                }
                else
                {
                    Label("行动     "+u.Sp+" / "+u.Enemy.skillCost,x,127,17,Fog,L,true);
                    if(u.Enemy.ultEvery>0&&(!u.Enemy.eliteOnly||u.Elite))
                        Label("终式蓄势   "+u.Stacks+" / "+u.Enemy.ultEvery,x+501,127,17,Rose,R,true);
                }
            }
            else
            {
                Label("技能点   "+u.Sp+"      终式   "+u.Fuel+" / "+d.Book.rules.ultMax,x,127,17,Fog,L,true);
                Label("胜场   "+d.ScoreB+"    /    2",x+501,127,17,Fog,R,true);
            }
        }

        void AttackOpportunity(Fight f,Unit me)
        {
            if(d.Mode is Mode.Journey or Mode.Network or Mode.Cpu or Mode.Training)
            {
                var q=new ComboReadout(f,me,d.Mode==Mode.Network?d.InputDelay:1);
                if(q.DodgeReady)
                {
                    Label("精闪    /    普攻命中加速攒点",800,128,17,Ice,C,true);
                    return;
                }
                if(q.SwitchTo!=Act.Idle)
                {
                    bool blade=q.SwitchTo==Act.Blade;
                    string key=d.Keys[blade?Command.Blade:Command.Shot];
                    Label("变招机会    /    "+key+(blade?"  接刀":"  接枪"),800,128,key.Length>6?15:18,Ice,C,true);
                    return;
                }
            }
            Label(d.Keys.Guard+"   格挡     /     白刃需移位",800,128,17,Dust,C);
        }

        void BattleHud()
        {
            var f=d.Fight;var me=d.Player;var foe=f.Units[1-d.Side];var r=f.Rules;
            p.Gradient(-300,-4,2200,171,Void,Alpha(Void,.65f));
            StatusBar(me,false);StatusBar(foe,true);
            string header=d.Mode switch
            {
                Mode.Journey=>d.Trip.Zone, Mode.Training=>"自由训练", Mode.Drill=>"防守训练",
                Mode.Offence=>OffenceName(), Mode.Reading=>"混合判读", Mode.Playback=>"战斗回放", Mode.Rehearsal=>"接手练习",_=>"第 "+d.Round+" 局"
            };
            string sub=d.Mode==Mode.Network?"联机     "+(d.Rtt<0?"--":d.Rtt.ToString())+" ms":d.Mode==Mode.Local?"同机对战":
                d.Mode==Mode.Cpu?"人机对战":d.Mode==Mode.Journey?"0"+(1+d.Sector)+"    /    04":"P R A C T I C E";
            if(d.Mode==Mode.Network&&d.InputDelay>8)sub+="   /   缓冲 "+CeilToInt(d.InputDelay*1000f/Fight.Hz)+" ms";
            if(d.Mode==Mode.Reading)sub="第    "+Max(1,d.Reading.Number).ToString("00")+"    /    20    招";
            if(d.Mode==Mode.Offence)sub="进攻训练    /    0"+(d.Offence.Index+1)+"    /    03";
            if(d.Rehearsing)sub=d.Trip.Zone+"    /    "+(d.Slow?"慢速":"原速");
            if(d.Reviewing)sub="回看中    /    "+(d.FreezeReplay?"暂停":d.ReplayRate.ToString("0.0")+" 倍速");
            Label(sub,800,39,16,d.Mode==Mode.Network&&(d.Rtt>=60||d.InputDelay>=14)?Rose:Ice,C,true);
            if(d.PlayingDuel)
            {
                int sec=Max(0,((f.Overtime?Fight.RoundTicks+1200:Fight.RoundTicks)-f.Tick+119)/120);
                header=(f.Overtime?"加时   ":header+"     ")+(sec/60).ToString("00")+" : "+(sec%60).ToString("00");
            }
            Label(header,800,78,28,Snow,C,true);
            if(d.Mode==Mode.Local)
            {
                SharedPanel();
                return;
            }
            var threat=field.Threat(me);
            if(threat!=null)
            {
                bool guard=threat.Blockable;
                bool late=guard?field.InputLeft(threat)<0:field.MoveLate(me,threat);
                bool hot=field.GuardWindow(threat)&&field.CanGuard(me);
                bool held=guard&&me.Guarding&&threat.At-me.GuardAt<r.guardTicks;
                string name=threat.Kind==AttackKind.Basic?"白圈":guard?"红弧":"白刃";
                string action=!guard?late?"移位已迟":"立即移位":held?"格挡中":late?"已过窗口":hot?d.Keys.Guard+"  现在格挡":
                    field.GuardWindow(threat)?"动作未结束":d.Keys.Guard+"  合环格挡";
                string message=name+"    "+action;
                Color hue=late&&!held?Dust:Of(threat.Kind);
                p.Rect(663,108,274,39,hot?hue:Deep);
                Label(message,800,127,19,hot?Void:hue,C,true);
                Gauge(663,147,274,3,1-(float)(threat.At-f.Tick)/Max(1,threat.At-threat.Warn),hue);
            }
            else if(f.TargetAt>=0)ClaimHeader();
            else if(d.Mode==Mode.Offence)Label(d.Offence.Goal,800,128,18,Snow,C,true);
            else if(d.Tip!="")Label(d.Tip,800,129,17,Fog,C);
            else AttackOpportunity(f,me);

            p.Rect(-300,685,2200,400,Void);
            p.Rect(70,683,1460,1,Rule);
            if(d.Mode==Mode.Reading)
            {
                ReadingHud();
                if(motion.IsPlaying(field.Ready))Opening();
                return;
            }
            if(d.Inspect)
            {
                PublicPanel();
                return;
            }
            Label("技能点",74,724,23,Snow,L,true);
            Label(me.Sp+"   /   "+r.maxPoints,323,724,23,Ice,R,true);
            float step=255f/r.maxPoints;
            for(int i=0;i<r.maxPoints;i++)
            {
                float x=74+i*step;
                p.Rect(x,755,step-6,22,i<me.Sp?Blue:Deck);
                p.Rect(x,755,step-6,3,i<me.Sp?Ice:Rule);
                if(i==me.Sp)
                    for(int m=0;m<r.hitsPerPoint;m++)
                    {
                        float w=(step-6)/r.hitsPerPoint;
                        p.Rect(x+w*m,781,w-2,5,m<me.Meter?Ice:Rule);
                    }
            }
            bool full=me.Sp>=r.maxPoints;
            Label(full?"点数已满":"普攻    "+me.Meter+" / "+r.hitsPerPoint,74,809,16,full?Ice:Dust,L,true);
            if(d.Mode==Mode.Offence)
            {
                OffenceHud();
                if(motion.IsPlaying(field.Ready))Opening();
                return;
            }
            Label("冲刺",193,809,16,Fog);
            Gauge(240,806,82,5,1-(me.DashReady-f.Tick)/(float)Max(1,r.dashCooldown),Ice);
            Hand(me,0,362);Hand(me,1,682);

            var next=me.Stack.Count>0?me.Stack[0]:null;
            Label("下一张",1019,716,16,Dust,L,true);
            if(next!=null)
            {
                Emblem(next,1048,764,54);
                Label(next.title,1093,749,19,Snow,L,true);
                Label(next.cost+" 点",1093,779,17,Ice);
            }
            else Label(me.ShuffleEnd>0?"重洗中":"待重洗",1020,755,18,Fog);
            bool swap=Hit(1010,790,181,33,out _);
            p.Rect(1010,790,181,33,swap?Rule:Deck);
            Label(d.Swap?"选择换牌槽":me.SwapReady>f.Tick?"换牌 "+((me.SwapReady-f.Tick)/120f).ToString("0.0")+"s":d.Keys.Swap+"    换牌",1100,806,17,d.Swap?Ice:Snow,C,true);
            bool can=me.Fuel>=r.ultMax;
            bool focus=Hit(1212,706,316,118,out _);
            PanelCut(1212,706,316,118,can?Blue:focus?Rule:Deep);
            Emblem(d.Book.ultimate,1264,761,80);
            Label(d.Keys.Ult+"    断层终式",1319,742,d.Keys.Ult.Length>1?18:22,can?Snow:Fog,L,true);
            if(can)Label("已满",1511,742,16,Snow,R,true);
            for(int i=0;i<r.ultMax;i++)
            {
                float stride=179f/r.ultMax;
                p.Rect(1320+i*stride,779,stride-4,10,i<me.Fuel?Snow:Rule);
            }
            field.DrawPointTrails();
            RuleLine(70,840,1460);
            string help=d.Mode switch
            {
                Mode.Drill=>d.Keys.Guard+" 合环格挡      "+d.Keys.Move+" 移位      "+d.Keys.Skill(0)+" 出牌      T 重试      ENTER 跳过",
                Mode.Playback=>"致死前的最后 3 秒     /     ENTER 跳过",
                Mode.Network or Mode.Cpu=>d.Keys.Guide+(d.Keys.Pad?"    按住 SELECT 查看对方构筑":"    按住 TAB 查看对方构筑"),
                _=>d.Keys.Guide
            };
            if(d.Reviewing){ReviewStrip();return;}
            if(d.Rehearsing){PracticeStrip();return;}
            if(d.Mode==Mode.Training)FrameLabHud();
            else Label(help,72,870,help.Length>115?15:17,Fog,L,true);
            if(d.Mode!=Mode.Training&&d.Mode!=Mode.Local&&d.Mode!=Mode.Drill)
                Label(d.Mode==Mode.Network?"ESC 离开":"ESC 暂停",1528,870,17,Dust,R,true);
            if(d.Mode==Mode.Drill&&d.NoticeTime<=0)
            {
                p.Rect(416,639,768,39,Deep);Label(d.Status,800,658,20,Snow,C,true);
            }
            if(d.Paused||d.Countdown>0||motion.IsPlaying(field.Ready))Opening();
            if(field.Result>0)Closing();
        }

        static Color Marker(ReplayMoment m)=>m.Kind switch
        {
            PulseEvent.Perfect=>Ice,PulseEvent.Drop=>Snow,PulseEvent.Cast=>Blue,
            _=>m.IsLocal?Crimson:Dust
        };
        void ReviewStrip()
        {
            var timeline=d.Moments;
            int tick=d.Fight.Tick;
            float span=1460f/Max(1,d.ReplayEnd);
            p.Rect(70,840,1460,3,Rule);
            p.Rect(70,840,span*tick,3,Ice);
            for(int i=0;i<timeline.Count;i++)
            {
                var m=timeline[i];
                var tone=Marker(m);
                float x=70+m.Tick*span;
                if(m.Kind==PulseEvent.Damage)p.Rect(x-1,835,2,13,tone);
                else if(m.Kind==PulseEvent.Perfect)p.Ring(new(x,841),6,2,tone);
                else p.Diamond(new(x,841),6,tone);
            }
            p.Rect(68+span*tick,831,4,21,Snow);
            if(d.NoticeTime<=0)
            {
                PanelCut(70,638,1460,40,Alpha(Void,.95f));
                bool hover=d.Mouse&&p.Pointer.x>=54&&p.Pointer.x<=1546&&p.Pointer.y>=827&&p.Pointer.y<=859;
                int seek=hover?RoundToInt(Clamp(p.Pointer.x-70,0,1460)/span):tick;
                if(hover)p.Rect(69+seek*span,831,2,21,Fog);
                if(timeline.TryAtOrBefore(seek,out var at)&&seek-at.Tick<=Fight.Hz*2)
                {
                    Color accent=Marker(at);
                    p.Rect(70,638,5,40,accent);
                    Label((at.Tick/120f).ToString("0.00")+" s",93,658,17,Fog,L,true);
                    Label(at.Label,202,658,19,accent==Dust?Snow:accent,L,true);
                    Label(DuelTrim(at.Hint,70),457,658,17,Fog);
                }
                else Label(timeline.Truncated?"仅标记最近的关键时刻":"受击    /    完美格挡    /    终式    /    击败",93,658,17,Fog);
                Label("第 "+seek+" 刻",1509,658,17,Ice,R,true);
            }
            Label("空格 暂停     ← / → 1 秒     PgUp / PgDn 关键时刻     点击时间轴定位     TAB 倍速     ENTER 返回",70,874,16,Fog,L,true);
            if(d.CanPractise)LabButton(1050,250,d.Keys.Pad?"X      回退 1 秒接手":"G     回退 1 秒接手",true);
            Label((tick/120f).ToString("0.0")+" / "+(d.ReplayEnd/120f).ToString("0.0")+" 秒",1529,874,17,Ice,R,true);
        }
        void Hand(Unit u,int slot,float x)
        {
            bool focus=Hit(x,705,305,120,out float m);
            var card=u.Hand[slot];
            var frame=motion.Sample(draws[slot]);
            float k=Reduced?0:m;
            p.Group(new(x+152,765),new Vector2(frame.X,frame.Y-k*6),frame.Scale,frame.Alpha);
            Color tone=card==null?Dust:Of(card.Category);
            bool afford=card!=null&&u.Sp>=card.cost;
            bool target=d.Swap&&card!=null;
            bool lit=target||afford;
            PanelCut(x,705,305,119,focus?Rule:lit?Deck:Deep);
            p.Rect(x,705,292,3,target?Ice:afford?tone:Rule);
            p.Rect(x+7,717,38,27,target?Ice:afford?Snow:Rule);
            Label(d.Keys.Skill(slot),x+26,730,d.Keys.Skill(slot).Length>2?13:16,lit?Void:Snow,C,true);
            if(card!=null)
            {
                Emblem(card,x+78,766,79);
                Label(card.title+(u.Upgrades.Contains(card.id)?" +":""),x+134,747,23,lit?Snow:Dust,L,true);
                Label(Type(card.Category),x+134,786,16,tone);
                var reject=motion.IsPlaying(denied[slot])?motion.Sample(denied[slot]):Neon.MotionLab.MotionFrame.Rest;
                float price=x+274+Clamp(reject.X,-10,10);
                p.Diamond(new(price,739),19,Color.Lerp(afford?Blue:Rule,Crimson,reject.Glow));
                Label(card.cost.ToString(),price,739,19,Snow,C,true);
                if(target)Label("换牌",x+270,786,16,Ice,C,true);
                else if(!afford)Label("差"+(card.cost-u.Sp)+"点",x+270,786,15,Fog,C);
            }
            else
            {
                bool shuffle=u.ShuffleEnd>0;
                int remaining=Max(u.ShuffleEnd,u.Refill[slot])-d.Fight.Tick;
                int duration=shuffle?d.Fight.Rules.shuffleTicks:d.Fight.Rules.refillTicks;
                Label(shuffle?"重洗中":"补牌中",x+152,754,19,Dust,C);
                Gauge(x+77,779,150,4,1-(float)remaining/Max(1,duration),Ice);
            }
            p.EndGroup();
            ReleasedArt(slot,x);
        }

    }
}
