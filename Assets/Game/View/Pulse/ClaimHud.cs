using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        static string Tenths(int ticks)=>(CeilToInt(ticks*10f/Fight.Hz)*.1f).ToString("0.0")+" 秒";
        void ClaimHeader()
        {
            var q=new ClaimStatus(d.Fight,d.Player);
            if(!q.Active)return;
            string time=q.Preview?Tenths(q.StartsIn)+" 后开启":"剩 "+Tenths(q.Remaining);
            Label("灰格    第 "+q.Row+" 行     /     "+time,800,127,18,Fog,C,true);
            Gauge(670,146,260,3,q.Window,q.Preview?Dust:Fog);
        }

        void ClaimSeat(Unit u,float x,bool right,ClaimStatus q)
        {
            string info=right?"技能点   "+u.Sp+"     终式   "+u.Fuel+" / "+d.Book.rules.ultMax:
                "胜场   "+d.ScoreA+"    /    2";
            Label(info,x,127,17,Fog,L,true);
            // The claim tick itself can arrive between render frames. Keep a
            // brief notice while the newly restarted hold already accrues.
            bool broken=q.OnCell&&!q.Claimed&&!q.Preview&&u.HitAt>=d.Fight.TargetAt&&d.Fight.Tick-u.HitAt<21;
            string note=q.Claimed?"本轮已结算":q.TooLate?"时间不足":broken?"受击重计":
                q.Full?"点数已满":q.Preview?"前排灰格":q.Holding?"还需 "+Tenths(q.Need):"站稳 0.8 秒  +1";
            Color tint=q.Claimed||q.Holding&&!q.Full?Ice:q.TooLate?Dust:Snow;
            float px=x+214;
            Gauge(px,124,126,7,q.Progress,q.Full?Fog:Ice);
            for(int i=1;i<4;i++)p.Rect(px+31.5f*i,124,2,7,Void);
            Label(note,x+501,127,17,tint,R,true);
        }
    }

    public sealed partial class Playfield
    {
        void ClaimTile(int player)
        {
            bool right=player!=side;
            var q=new ClaimStatus(match,match.Units[player]);
            if(!q.Active)return;
            Vector2 at=Home(q.Cell,right);
            p.Plane(lens,Lift(q.Cell,right)+2);
            float slide=q.Preview&&!Reduced?7*q.Window:0;
            Color tint=q.Claimed||q.Holding&&!q.Full?Ice:q.TooLate?Dust:Fog;
            p.Rect(at.x-66,at.y-48,132,96,Alpha(tint,.08f));
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
            {
                var corner=at+new Vector2(i*(63+slide),j*(43+slide));
                p.Line(corner,corner-new Vector2(i*24,0),3,tint);
                p.Line(corner,corner-new Vector2(0,j*17),3,tint);
            }
            // A diamond stays distinct from the normal-attack ring and the
            // double arcs for a blockable skill. Warnings draw over the tile.
            if(!q.OnCell)
            {
                p.Diamond(at,23,Alpha(Void,.85f));
                p.Diamond(at,17,tint);p.Diamond(at,13,Deep);
                if(q.Claimed)p.Diamond(at,7,Ice);
                else if(!q.Full&&!q.TooLate)
                {
                    p.Rect(at.x-7,at.y-1.5f,14,3,tint);
                    p.Rect(at.x-1.5f,at.y-7,3,14,tint);
                }
            }
            // Keep the progress bar outside the footprint of the overhead HP strip.
            // On both halves the lane beside the central gap is free of attack stamps.
            float edge=at.x+(right?-53:53);
            float rate=q.Preview?1-q.Window:q.Progress;
            p.Rect(edge-4,at.y-32,8,64,Void);
            p.Rect(edge-2,at.y-30,4,60,Rule);
            p.Rect(edge-2,at.y+30-60*rate,4,60*rate,tint);
        }
    }
}
