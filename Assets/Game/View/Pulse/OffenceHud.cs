using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        string OffenceName()=>d.Offence.Index switch {0=>"枪刀变招",1=>"三连斩",_=>"攒点出牌"};

        void OffenceHud()
        {
            var q=d.Offence;
            var t=q.Timing;
            bool idle=q.Next==Act.Idle;
            bool queued=!idle&&t.Phase==InputPhase.Buffered;
            bool ready=!idle&&t.Phase is InputPhase.Ready or InputPhase.Window;
            Color tone=ready?Snow:queued||q.Success?Ice:Fog;
            string key=q.Next switch
            {
                Act.Blade=>d.Keys[Command.Blade],Act.Shot=>d.Keys[Command.Shot],
                Act.Left=>d.Keys.Skill(0),_=>""
            };
            string action=q.Success?"达成":idle?"稍候":queued?"已缓存":ready?"按 "+key:"准备 "+key;
            Label("命中进度",364,722,17,Fog,L,true);
            for(int i=0;i<q.Required;i++)
            {
                float x=466+38*i;
                p.Diamond(new(x,722),11,i<q.Progress?Ice:Rule);
                if(i>=q.Progress)p.Diamond(new(x,722),7,Void);
            }
            Label(action,840,722,23,tone,R,true);
            Label(q.Hint,364,768,20,q.Success?Ice:Snow,L,true);
            if(q.Success)
            {
                Gauge(365,806,475,5,(d.Fight.Tick-q.SuccessTick)/(float)OffenceTrial.PauseTicks,Ice);
            }
            else if(!idle)
            {
                int span=Max(2*t.Window,Max(1,t.ReadyAt-d.Player.ActionStart));
                float head=Clamp01(1-t.Left/(float)span);
                p.Rect(365,806,475,4,Rule);
                if(t.Window>0&&t.Left>0)
                {
                    float zone=475f*t.Window/span;
                    p.Rect(840-zone,802,zone,12,Blue);
                    p.Rect(839-zone*.5f,797,2,22,Snow);
                }
                p.Rect(365,806,475*head,4,tone);
                p.Diamond(new(365+head*475,808),t.Centre&&!Reduced?9:6,ready?Ice:tone);
            }
            else p.Rect(365,806,475,4,Rule);

            void Pad(int n,Act kind,string button,string label)
            {
                float x=878+220*n;
                bool hover=Hit(x,706,209,119,out _);
                bool target=q.Next==kind;
                bool lit=ready&&target;
                bool disabled=kind==Act.Left&&q.Card==null;
                PanelCut(x,706,209,119,lit?Snow:hover&&!disabled?Deck:Deep);
                p.Rect(x,706,196,3,target?Ice:Rule);
                var labelColor=lit?Void:disabled?Dust:Snow;
                Label(disabled?"—":button,x+23,740,23,labelColor,L,true);
                Label(label,x+23,788,label.Length>7?16:19,labelColor,L,true);
                if(kind==Act.Left)
                {
                    if(q.Card!=null)Emblem(q.Card,x+170,740,48);
                }
                else if(kind==Act.Shot)
                {
                    p.Ring(new(x+162,763),15,2,labelColor);
                    p.Diamond(new(x+162,763),5,labelColor);
                }
                else for(int j=0;j<3;j++)
                {
                    Color ink=q.Index==1&&q.Progress>j?(lit?Blue:Ice):labelColor;
                    p.Line(new(x+138+10*j,779),new(x+158+10*j,747),3,ink);
                }
            }
            Pad(0,Act.Shot,d.Keys[Command.Shot],"点射");
            Pad(1,Act.Blade,d.Keys[Command.Blade],"出刀");
            Pad(2,Act.Left,d.Keys.Skill(0),q.Card==null?"第三课开放":DuelTrim(q.Card.title,8)+"   1 点");
            if(q.Card!=null)ReleasedArt(0,1318);
            field.DrawPointTrails();
            RuleLine(70,840,1460);
            string text=q.FallbackCard?"临时使用练习直射，不改变你的牌库":
                q.Index==0?"点按枪键后松开，亮起时接刀":
                q.Index==1?"每刀按一次，进入蓝区就能提前按":"攒到 1 点后按左槽，命中即通过";
            Label(text,71,869,17,Fog,L,true);
            if(q.Deadline>=t.Submit)
                Label("接招剩余    "+((q.Deadline-d.Fight.Tick)/(float)Fight.Hz).ToString("0.00")+" 秒",765,869,17,Ice,C,true);
            Label(d.Keys.Pad?"START 暂停":"ESC 暂停",1067,869,17,Dust,R,true);
            LabButton(1096,199,d.Keys.Pad?"SELECT 重练":"T    重练");
            LabButton(1308,222,q.Index==2?"ENTER    返回":"ENTER    下一课");
        }
    }
}
