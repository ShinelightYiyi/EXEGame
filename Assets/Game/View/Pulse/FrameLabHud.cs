using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        static string LabCommand(Order order)=>order.Key switch
        {
            Act.Step or Act.Dash=>(order.Key==Act.Step?"移位":"冲刺")+
                (order.Y<0?" ↑":order.Y>0?" ↓":order.X<0?" ←":" →"),
            Act.Guard=>"格挡",Act.Shot=>"射击",Act.Blade=>"刀击",
            Act.Left=>"左牌",Act.Right=>"右牌",Act.Finish=>"终式",
            Act.SwapLeft=>"换左牌",Act.SwapRight=>"换右牌",_=>"空"
        };

        void LabButton(float x,float width,string text,bool lit=false,bool dim=false)
        {
            bool active=Hit(x,849,width,40,out _);
            PanelCut(x,849,width,40,active?Snow:lit?Blue:dim?Deep:Deck,8);
            Label(text,x+width*.5f,869,17,active?Void:dim?Dust:Snow,C,true);
        }
        void FrameLabHud()
        {
            var f=d.Fight;
            var u=d.Player;
            bool pending=d.LabPending.Key!=Act.Idle;
            if(d.NoticeTime<=0)
            {
                p.Rect(70,635,454,44,Alpha(Void,.97f));
                p.Rect(70,635,4,44,d.FrameHold?Ice:Rule);
                string detail=d.LastTiming!=999?d.Status:u.Guarding?"起挡中   /   等待判定":
                    u.Action==Act.Blade?"第 "+(u.Variant+1)+" 刀    /    起手后 "+(f.Tick-u.ActionStart)+" 刻":
                    "提前输入    /    亮线中心接刀";
                Label(detail,89,657,17,d.LastTiming!=999?Ice:Fog,L,true);
                int blade=f.Tick+1<=u.ComboUntil?u.Combo:0;
                TimingTrack(535,"刀 "+(blade+1),new Order(Act.Blade),true);
                var key=u.Buffer.Key is Act.Right or Act.Finish&&u.BufferedUntil>f.Tick?u.Buffer.Key:Act.Left;
                TimingTrack(870,key==Act.Finish?"终式":"出牌",new Order(key),false);
                TimingTrack(1205,"起挡",new Order(Act.Guard),false);
            }

            Label("T 重置     1 白圈     2 白刃     3 红弧     4 大招     TAB 试牌",71,869,17,Fog,L,true);
            Label("第 "+f.Tick+" 刻",735,869,17,d.FrameHold?Ice:Fog,R,true);
            Label(d.FrameHold?"待发    "+LabCommand(d.LabPending):"120 刻 / 秒",768,869,17,d.FrameHold&&pending?Ice:Dust,L,true);
            LabButton(947,200,d.FrameHold?"ENTER    继续":"ENTER    停格",d.FrameHold);
            LabButton(1159,163,d.StepKey?".    单刻":"单刻推进");
            LabButton(1334,196,d.ClearKey?"退格    清待发":"清除待发",false,!d.FrameHold||!pending);
        }

        void TimingTrack(float x,string title,Order order,bool blade)
        {
            var f=d.Fight;var u=f.A;
            var data=new ActionTiming(f,u,order);
            bool locked=data.Phase==InputPhase.Locked;
            bool stale=data.Phase==InputPhase.Stale;
            bool buffer=data.Phase==InputPhase.Buffered;
            bool guard=u.Guarding;
            bool hot=data.Phase==InputPhase.Window;
            bool payment=!blade&&order.Key!=Act.Guard;
            bool enough=!payment||(order.Key==Act.Finish?u.Fuel>=f.Rules.ultMax:
                (u.Hand[0]!=null&&u.Sp>=u.Hand[0].cost||u.Hand[1]!=null&&u.Sp>=u.Hand[1].cost));
            Color tone=guard||!enough?Dust:stale?Rose:locked?Fog:hot||buffer?Ice:Snow;
            string state=guard?"待判定":!enough?"待资源":stale?"过早":buffer?"已缓存":locked?"恢复":hot?"可缓存":"就绪";
            p.Rect(x,635,325,44,Alpha(Void,.97f));
            Label(title,x+16,657,17,Fog,L,true);
            Label(state,x+307,657,17,tone,R,true);
            if(data.Left>0&&!guard)Label(data.Left.ToString(),x+230,657,17,tone,R,true);
            float a=x+72,w=115;
            int window=data.Window;
            int span=Max(window*2,Min(120,Max(1,data.ReadyAt-u.ActionStart)));
            if(guard){span=Max(1,f.Rules.guardTicks);window=0;}
            float head=guard?Clamp01((float)(f.Tick-u.GuardAt)/span):Clamp01(1-data.Left/(float)span);
            p.Rect(a,655,w,4,Rule);
            if(window>0&&data.Left>0)
            {
                float zone=w*window/span;
                p.Rect(a+w-zone,652,zone,10,Alpha(Blue,.65f));
                p.Rect(a+w-zone*.5f-1,648,2,18,hot?Snow:Fog);
            }
            p.Rect(a,655,w*head,4,tone);
            if(head<1)p.Diamond(new(a+head*w,657),data.Centre&&!Reduced?7:4,tone);
        }
    }
}
