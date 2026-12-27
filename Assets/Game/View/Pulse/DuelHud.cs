using UnityEngine;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        // In a shared-screen duel both players need their own spans, costs,
        // hands and timing feedback. No private information can be guaranteed.
        void SharedPanel()
        {
            if(d.Fight.TargetAt>=0)Label("争夺灰格    /    +1 点",800,130,17,Fog,C,true);
            else Label("双人共屏    /    双方明牌",800,130,17,Dust,C,true);
            p.Rect(-300,685,2200,400,Void);RuleLine(70,684,1460);
            p.Rect(799,697,2,144,Rule);
            SharedStatus(d.Fight.A,70,false);SharedStatus(d.Fight.B,830,true);
            field.DrawPointTrails();
            if(d.Reviewing){ReviewStrip();return;}
            RuleLine(70,850,1460);
            Label("P1     "+d.Keys.Compact,70,876,d.Keys.Compact.Length>68?13:15,Fog,L,true);
            Label("P2     "+d.Buttons.Two.Compact,830,876,d.Buttons.Two.Compact.Length>68?13:15,Fog,L,true);
            if(d.Countdown>0||motion.IsPlaying(field.Ready))Opening();
            if(field.Result>0)Closing();
        }
        void SharedStatus(Unit u,float x,bool right)
        {
            var f=d.Fight;var r=f.Rules;var h=field.Threat(u);
            var keys=right?d.Buttons.Two:d.Keys;
            Label("P"+(u.Id+1)+"     "+u.Sp+"/"+r.maxPoints,x,711,18,Ice,L,true);
            for(int i=0;i<r.maxPoints;i++)
            {
                float w=147f/r.maxPoints;float at=x+107+i*w;
                p.Rect(at,705,w-4,12,i<u.Sp?Blue:Rule);
                if(i==u.Sp)
                    for(int j=0;j<r.hitsPerPoint;j++)
                        p.Rect(at+j*(w-4)/r.hitsPerPoint,720,(w-4)/r.hitsPerPoint-2,3,j<u.Meter?Ice:Deck);
            }
            Label("冲刺",x+267,711,15,Fog);
            Gauge(x+309,708,57,5,1-(u.DashReady-f.Tick)/(float)Max(1,r.dashCooldown),Ice);
            if(h!=null)
            {
                bool hot=field.GuardWindow(h)&&field.CanGuard(u);
                Color tint=Of(h.Kind);
                p.Rect(x+406,694,292,34,hot?tint:Deep);
                Label(!h.Blockable?field.MoveLate(u,h)?"白刃    移位已迟":"白刃    移位":field.InputLeft(h)<0?"已过窗口":hot?
                    "现在格挡    "+keys.Guard:u.Guarding?"格挡中":h.Kind==AttackKind.Red?"红弧    可挡":"白圈    合环格挡",
                    x+552,711,18,hot?Void:tint,C,true);
                Gauge(x+406,727,292,2,1-(float)(h.At-f.Tick)/Max(1,h.At-h.Warn),tint);
            }
            else
            {
                var upcoming=u.Stack.Count>0?u.Stack[0]:null;
                Label(upcoming==null?"等待重洗":"下一张    "+upcoming.title+"    "+upcoming.cost+" 点",x+696,711,16,Dust,R,true);
            }
            for(int i=0;i<2;i++)
            {
                float start=x+i*209;
                Skill s=u.Hand[i];
                bool focus=!right&&Hit(start,741,201,92,out _)&&d.Mouse;
                Color c=s==null?Rule:Of(s.Category);
                bool ready=s!=null&&u.Sp>=s.cost;
                PanelCut(start,741,201,92,focus?Rule:ready?Deck:Deep);
                p.Rect(start,741,188,3,ready?c:Rule);
                if(s!=null)
                {
                    Emblem(s,start+39,790,61);
                    Label(keys.Skill(i),start+83,767,17,ready?Snow:Dust,L,true);
                    Label(s.cost+" 点",start+180,767,16,Ice,R,true);
                    Label(s.title,start+82,804,20,ready?Snow:Dust,L,true);
                }
                else Label("补牌中",start+100,787,17,Dust,C,true);
            }
            bool swap=!right&&Hit(x+418,741,102,92,out _)&&d.Mouse;
            bool ult=!right&&Hit(x+527,741,172,92,out _)&&d.Mouse;
            PanelCut(x+418,741,102,92,swap?Rule:Deep);
            Label(keys.Swap,x+468,767,18,Fog,C,true);
            Label(u.SwapReady>f.Tick?((u.SwapReady-f.Tick)/120f).ToString("0.0")+" s":
                (right?d.Swap2:d.Swap)?"指定槽":"换牌",x+468,804,17,Ice,C,true);
            bool full=u.Fuel>=r.ultMax;
            PanelCut(x+527,741,172,92,full?Blue:ult?Rule:Deck);
            Label(keys.Ult+"    终式   "+u.Fuel+"/"+r.ultMax,x+613,775,18,Snow,C,true);
            Gauge(x+544,802,138,7,(float)u.Fuel/r.ultMax,full?Snow:Ice);
        }
        void PublicPanel()
        {
            Label("对方构筑",71,726,22,Snow,L,true);
            Label("公开主牌",71,762,16,Dust);
            Label("对局继续",71,798,16,Ice,L,true);
            for(int i=0;i<d.PublicCards.Count;i++)
            {
                var card=d.Book.Find(d.PublicCards[i]);
                float x=221+i*219;
                PanelCut(x,704,208,117,Deep);
                Color hue=Of(card.Category);
                p.Rect(x,704,196,3,hue);
                Emblem(card,x+49,757,76);
                Label(card.title,x+94,746,20,Snow,L,true);
                Label(card.cost+" 点",x+94,778,17,Ice);
                Label(card.Category switch{AttackKind.Red=>"可挡",AttackKind.White=>"移位",AttackKind.Blue=>"增益",_=>"地形"},x+187,778,16,hue,R);
            }
            RuleLine(70,840,1460);Label("松开 TAB 返回手牌      /      仅展示公开主牌，顺序与手牌无关",70,870,17,Fog,L,true);
        }
    }
}
