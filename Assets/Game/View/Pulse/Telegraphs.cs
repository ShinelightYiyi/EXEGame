using UnityEngine;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class Playfield
    {
        public static void Stamp(Ink p,Vector2 c,AttackKind kind,float r,Color color,float progress=1)
        {
            float a=-PI*.5f, end=a+PI*2*Clamp01(progress);
            switch(kind)
            {
                case AttackKind.Basic:
                    p.Ring(c,r,1.4f,Alpha(color,.4f*color.a));p.Arc(c,r,3,a,end,color);
                    p.Disc(c+Polar(end,r),2.6f,color);
                    break;
                case AttackKind.Red:
                    p.Arc(c,r+3,2.5f,a,end,color);p.Arc(c,r-3,3,a,end,color);
                    p.Diamond(c,3.5f,color);break;
                case AttackKind.White:
                    p.Diamond(c,r+1,color);
                    p.Line(c+new Vector2(-r*.56f,r*.72f),c+new Vector2(r*.56f,-r*.72f),3.4f,Void);
                    break;
                case AttackKind.Blue:
                    p.Diamond(c,r+1,color);p.Diamond(c,r*.72f,Void);
                    p.Rect(c.x-r*.47f,c.y-1,r*.94f,2,color);p.Rect(c.x-1,c.y-r*.47f,2,r*.94f,color);
                    break;
                default:p.Box(c.x-r*.77f,c.y-r*.77f,r*1.54f,r*1.54f,2,color);break;
            }
        }
        void Warnings()
        {
            if(match.TargetAt>=0)
            {
                for(int i=0;i<2;i++)
                {
                    bool right=i==1;
                    var hero=match.Units[right?1-side:side];
                    var at=Home(match.TargetCell,right);
                    p.Plane(lens,Lift(match.TargetCell,right)+2);
                    p.Box(at.x-66,at.y-46,132,92,3,hero.Claimed?Ice:Dust);
                    p.Ring(at,34,3,Dust);
                    p.Arc(at,34,6,-PI*.5f,-PI*.5f+hero.GroundTicks*PI/48,Ice);
                }
            }
            foreach(var u in match.Units)if(u.Moving)
            {
                bool right=u.Side!=side;
                var dest=Home(u.Destination,right);
                p.Plane(lens,Lift(u.Destination,right)+2);
                p.Box(dest.x-59,dest.y-41,118,82,2,Dust);
                p.Line(Home(u.Cell,right),dest,3,Alpha(Dust,.46f));
                p.Diamond(dest,7,Snow);
            }
            for(int i=match.Pending.Count-1;i>=0;i--)
            {
                var h=match.Pending[i];
                if(h.Warn>match.Tick||!h.Attack&&h.Beat.effect!=Effect.Fracture)continue;
                bool right=h.Owner.Side==side;
                int left=h.At-match.Tick;
                float phase=1-Clamp01((float)left/Max(1,h.At-h.Warn));
                bool cancelled=true;
                foreach(var u in match.Units)if(u.Alive&&u.Side!=h.Owner.Side&&(h.Nullified&(1<<u.Id))==0)
                    cancelled=false;
                if(cancelled)continue;
                int count=1;bool skip=false;
                foreach(var prev in match.Pending)
                {
                    if(prev==h||prev.Cast!=h.Cast||prev.Beat.group!=h.Beat.group||!prev.Attack)continue;
                    if(prev.At<h.At)skip=true;
                    if(prev.At>h.At)count++;
                }
                if(skip)continue;
                Color c=Of(h.Kind);
                bool unguardable=h.Kind==AttackKind.White;
                bool close=left<=match.Rules.perfectTicks && h.Blockable;
                float opacity=(right?.57f:1)*(.55f+phase*.45f);
                for(int k=0;k<16;k++)
                {
                    if(!Board.Has(h.Mask,k))continue;
                    Vector2 at=Home(k,right);
                    p.Plane(lens,Lift(k,right)+1);
                    p.Rect(at.x-72,at.y-50,144,100,Alpha(c,(close?.23f:.066f+.047f*phase)*opacity));
                    p.Box(at.x-71,at.y-49,142,98,close?3:1.8f,Alpha(c,opacity));
                    if(unguardable||h.Kind==AttackKind.Grey)
                    {
                        for(int m=-3;m<=3;m++)p.Line(at+new Vector2(m*15-16,40),at+new Vector2(m*15+16,-40),
                            4,Alpha(c,.14f*opacity));
                    }
                    p.Rect(at.x-65,at.y+40,130,4,Alpha(Void,.75f));
                    p.Rect(at.x-65,at.y+40,130*phase,4,Alpha(c,opacity));
                    Vector2 stamp=at+new Vector2(right?50:-50,-28);
                    p.Disc(stamp,16,Alpha(Void,.76f));
                    Stamp(p,stamp,h.Kind,11,Alpha(c,opacity),Max(.05f,phase));
                    if(count>1)p.Diamond(stamp+new Vector2(right?-22:22,0),4,c);
                }
            }
            p.Plane(null);
        }
        public Strike Threat(Unit u)
        {
            Strike first=null;
            foreach(var h in match.Pending)
            {
                if(!h.Attack||h.Warn>match.Tick||!h.Hits(u))continue;
                if(first==null||h.At<first.At||h.At==first.At&&!h.Blockable)first=h;
            }
            return first;
        }
        void ActorReadout(Unit u,Vector2 feet,float scale)
        {
            bool right=u.Side!=side;
            float w=(u.Stage==3?94:65)*scale;
            var at=feet+Vector2.up*(11*scale);
            p.Rect(at.x-w*.5f-2,at.y-2,w+4,9,Void);
            p.Rect(at.x-w*.5f,at.y,w,5,Rule);
            p.Rect(at.x-w*.5f,at.y,w*u.Hp/u.Max,5,right?Crimson:Snow);
            if(u.Shield>0)p.Rect(at.x-w*.5f,at.y-4,w*Clamp01(u.Shield/24f),3,Ice);
            if(u.Mark>0)p.Diamond(at+new Vector2(w*.5f+9,0),5,Crimson);
            var h=Threat(u);
            if(h!=null)
            {
                float k=Clamp01((h.At-match.Tick)/(float)Max(1,h.At-h.Warn));
                float r=(u.Stage==3?57:42)*scale;
                var center=feet+Vector2.down*(r*.85f);
                Color c=Of(h.Kind);
                if(h.Blockable)
                {
                    bool hot=h.At-match.Tick<=match.Rules.perfectTicks;
                    p.Ring(center,r,1,Alpha(c,.38f));
                    p.Ring(center,r+k*18,hot?3:1.7f,Alpha(c,hot?.97f:.7f));
                    if(h.Kind==AttackKind.Red)p.Ring(center,r+k*18+4,1.5f,c);
                }
                else
                {
                    for(int i=-1;i<=1;i+=2)
                    {
                        var origin=center+new Vector2((r+9+k*10)*i,0);
                        p.Line(origin+new Vector2(-7,10),origin+new Vector2(7,-10),5,Snow);
                    }
                }
            }
            if(u.Enemy!=null)
            {
                for(int i=0;i<u.Enemy.skillCost;i++)
                    p.Diamond(new(at.x-w*.5f+5+10*i,at.y+12),3.5f,i<u.Sp?Crimson:Rule);
                if(u.Enemy.ultEvery>0&&(!u.Enemy.eliteOnly||u.Elite))
                    for(int i=0;i<u.Enemy.ultEvery;i++)
                        p.Diamond(new(at.x+w*.5f-6-10*i,at.y+12),4,i<u.Stacks?Snow:Rule);
            }
        }
    }
}
