using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        void CollectCard(Skill card,Vector2 from)
        {
            var take=motion.Sample(confirm);
            float t=take.Progress;
            if(card==null||Reduced||t<=0)return;
            var target=new Vector2(1156,84);
            Vector2 pos=Vector2.Lerp(from,target,t)+new Vector2(take.X,take.Y);
            float light=Clamp01(take.Trail);
            var color=Of(card.Category);
            float alpha=SmoothStep(0,1,t*6)*take.Alpha;
            if(light>0)
            {
                var tangent=(target-from).normalized;
                var side=new Vector2(-tangent.y,tangent.x);
                for(int i=-1;i<=1;i++)
                {
                    float length=Min((pos-from).magnitude,(i==0?180:118)*light);
                    var tip=pos+side*(i*13);
                    p.Line(tip-tangent*length,tip,i==0?3:1.5f,Alpha(i==0?color:Snow,light*alpha));
                }
            }
            p.Group(pos,Vector2.zero,Clamp(take.Scale,.29f,1),alpha);
            p.Disc(pos,75,Deep);
            p.Ring(pos,73,2.5f,color);
            p.Arc(pos,79,3,-PI*.5f,2*PI*t-PI*.5f,Snow);
            Emblem(card,pos.x,pos.y,124);
            p.EndGroup();
            if(t>.69f)
            {
                float landing=Clamp01((t-.69f)/.31f);
                p.Diamond(target,5*landing,Alpha(Ice,landing));
                p.Ring(target,8+36*landing,2,Alpha(Ice,Sin(landing*PI)));
            }
        }

        static string RewardType(Skill card)=>card.Category switch
        {
            AttackKind.White=>"白刃  /  不可挡",
            AttackKind.Red=>"红弧  /  可格挡",
            _=>Type(card.Category)
        };

        static string ChargeText(Journey j,Skill s)
        {
            int cap=j.ChargeCeiling(s);
            if(cap==0)return "不为终式蓄能";
            string when=s.charge switch
            {
                ChargeRule.Hit=>"命中",
                ChargeRule.Absorb=>"护盾吸收伤害",
                ChargeRule.Boost=>"增幅射击命中",
                ChargeRule.BlockMove=>"成功阻挡移动",
                _=>"生效"
            };
            return when+"   ·   每次出牌最多蓄 "+cap+" 点";
        }

        static string RewardTip(Journey j,Skill s,DraftProfile current)
        {
            if(s.Category==AttackKind.Red && (j.EquippedCharms&(int)Charm.Echo)!=0)
                return "回声片   ·   完美挡后接红牌命中得盾";
            if(s.Category==AttackKind.White && current.HasFracture)
                return "先封空格，再用白刃逼走位";
            if(s.Category==AttackKind.White && current.White==0)return "补入白刃，迫使对手移格";
            if(s.Category==AttackKind.Red && current.Red==0)return "补入红弧，抓对手收招时机";
            if(s.beats.Exists(b=>b.effect==Effect.Fracture) && current.White>0)
                return "先封住退路，再用白刃逼位";
            int need=s.cost-j.Book.rules.startPoints;
            return (need>0?"开场还需 "+need+" 点":"开场点数足够")+"   ·   首段第 "+s.beats[0].tick+" 刻";
        }

        void RewardCard(Journey j,int index,float x,DraftProfile current,bool full)
        {
            var card=j.Book.Find(j.Offers[index]);
            Color c=Of(card.Category);
            Trio(index,x,209,451,430,out bool active);
            Label(RewardType(card),x+414,245,18,c,R,true);
            p.Disc(new(x+226,306),69,Alpha(c,.05f));
            p.Ring(new(x+226,306),72,1,Alpha(c,.36f));
            Emblem(card,x+226,306,124);
            RewardDiagram(card,x,active);
            Label(DuelTrim(card.title,18),x+32,403,29,Snow,L,true);
            p.Diamond(new(x+385,403),23,Blue);
            Label(card.cost.ToString(),x+385,403,21,Snow,C,true);
            Copy(card.description,x+32,447,20);
            Label(ChargeText(j,card),x+32,530,17,Ice);
            Label(RewardTip(j,card,current),x+32,559,17,Fog);
            RuleLine(x+32,581,385);
            string action=full?"选择要替换的牌":"加入牌组     ·     "+(current.Count+1)+" 张";
            Label(action+(active?"     →":""),x+32,609,19,active?Ice:Snow,L,true);
            p.EndGroup();
        }

        void CompareDraft()
        {
            var j=d.Trip;
            if(j==null || (uint)d.Selection>=(uint)j.Offers.Count)
            {
                Header("奖励已失效","远征    /    选牌");
                Button("返回",650,465,300,60,"ESC");
                Footer();
                return;
            }
            var incoming=j.Book.Find(j.Offers[d.Selection]);
            if(j.Node!=Node.Spoils)
            {
                Label("已换入   "+DuelTrim(incoming.title,20),800,450,30,Ice,C,true);
                return;
            }
            var before=j.Composition;
            int suggested=j.CheaperSlot(d.Selection);
            Header("选择换出的牌","保持 "+before.Count+" 张    /    换牌后 "+(j.Life+j.RewardHealing(false))+" 生命",
                "起手 "+j.Book.rules.startPoints+" 点     ·     选定旧牌后立即替换");
            Emblem(incoming,141,210,91);
            Label("换入   "+DuelTrim(incoming.title,18),214,189,23,Snow,L,true);
            Label(incoming.cost+" 点     /     "+RewardType(incoming),214,232,17,Of(incoming.Category));
            Copy(incoming.description,562,188,49,18);
            for(int i=0;i<before.Count;i++)
            {
                var card=j.Book.Find(j.Deck[i]);
                bool upgraded=j.Enhanced.Contains(card.id);
                float x=86+i%3*484,y=277+i/3*112;
                bool active=Hit(x,y,458,100,out _);
                Color c=Of(card.Category);
                PanelCut(x,y,458,100,active?Rgb(0x293e58):Deep,14);
                p.Rect(x,y,4,100,active?Snow:c);
                Emblem(card,x+57,y+50,74);
                Label(DuelTrim(card.title,18),x+111,y+32,22,Snow,L,true);
                Label(card.cost+" 点    /    "+RewardType(card),x+111,y+71,17,c);
                if(upgraded)Label("已强化",x+423,y+32,16,Rose,R,true);
                else if(i==suggested)Label("可省 "+(card.cost-incoming.cost)+" 点",x+429,y+32,16,Ice,R,true);
                var trade=DraftTrade.Read(j,d.Selection,i);
                if(trade.HasLoss)Label(trade.Label,x+430,y+71,16,Rose,R,true);
                else if(active)p.Diamond(new(x+420,y+71),7,Ice);
            }
            RuleLine(86,622,1426);
            int slot=Selected;
            if(slot>=0 && slot<before.Count && j.PreviewDraft(d.Selection,slot,out var after))
                ShowTrade(j,slot,before,after);
            else Label("指向一张旧牌，比较费用、红白搭配和实际出牌次数。",86,696,20,Fog);
            Button("返回选牌",1233,738,278,60,"ESC");
            Footer("省点提示保留起手可付牌和已有红白种类，留意失去的独有能力    /    ENTER 确认替换");
        }

        void ShowTrade(Journey j,int slot,DraftProfile before,DraftProfile after)
        {
            string id=j.Deck[slot];
            var card=j.Book.Find(id);
            j.Totals.Played.TryGetValue(id,out int played);
            j.Totals.Connected.TryGetValue(id,out int connected);
            int from=0;
            string effect=CardText.Line(card.description,ref from,37,true);
            Label("换出   "+DuelTrim(card.title,16)+"     /     "+effect,86,657,18,Fog);
            Label("本次远征   ·   打出 "+played+" 次"+(j.ChargeCeiling(card)>0?"    触发蓄能条件 "+connected+" 次":""),
                1510,657,17,Dust,R);
            string Delta(string label,int a,int b)=>label+"   "+a+" → "+b;
            Label(Delta("整副总费",before.Cost,after.Cost),86,712,20,Snow,L,true);
            Label(Delta("起手能付",before.Affordable,after.Affordable),394,712,20,after.Affordable==0?Rose:Ice,L,true);
            Label(Delta("红弧",before.Red,after.Red),704,712,20,Rose,L,true);
            Label(Delta("白刃",before.White,after.White),944,712,20,Snow,L,true);
            string risk="";
            if(after.LosesUpgrade)risk+="原强化会消失，费用不退。";
            if(after.Affordable==0)risk+="开场需先攒点。";
            if(before.Red>0 && after.Red==0)risk+="将失去最后一张红弧。";
            if(before.White>0 && after.White==0)risk+="将失去最后一张白刃。";
            string tip=after.Cost<before.Cost?"同样的牌数，打完一轮少花 "+(before.Cost-after.Cost)+" 点。":
                after.Cost>before.Cost?"打完一轮多花 "+(after.Cost-before.Cost)+" 点，可用普攻或完美格挡补点。":
                "总费不变，留意新牌的蓄能条件。";
            Label(risk!=""?risk:tip,86,770,19,risk!=""?Rose:Ice,L,true);
        }
    }
}
