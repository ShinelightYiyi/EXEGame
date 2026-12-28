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
        readonly Strike[] firstWarning=new Strike[32],secondWarning=new Strike[32];
        int Delay=>Screen?.Mode==Mode.Network?Max(1,Screen.InputDelay):1;
        internal int InputLeft(Strike h)=>h.At-match.Tick-Delay;
        // Earliest possible landing, ignoring terrain and future attacks.
        // A negative margin means even an unobstructed move is already late.
        public static int EscapeMargin(Unit u,SignalRules rules,int now,int delay,int impact)
        {
            int ready=Max(now+Max(1,delay),Max(u.Arrival,u.StunUntil));
            if(u.Guarding)ready=Max(ready,u.GuardAt+rules.guardTicks+rules.missRecovery);
            if(u.Action!=Act.Shot)ready=Max(ready,u.Lock);
            return impact-Min(ready+rules.moveTicks,Max(ready,u.DashReady)+rules.dashTicks);
        }
        internal bool MoveLate(Unit u,Strike h)=>EscapeMargin(u,match.Rules,match.Tick,Delay,h.At)<0;
        internal bool GuardWindow(Strike h)
        {
            int left=InputLeft(h);
            return h.Blockable && left>=0 && left<match.Rules.perfectTicks;
        }
        internal bool CanGuard(Unit u)
        {
            int accepted=match.Tick+Delay;
            if(u.Guarding && accepted<u.GuardAt+match.Rules.guardTicks+match.Rules.missRecovery)return false;
            return accepted>=u.GuardReady && accepted>=u.Arrival && accepted>=u.StunUntil;
        }
        static bool Earlier(Strike a,Strike b)
        {
            if(b==null)return true;
            if(a.Attack!=b.Attack)return a.Attack;
            if(a.At!=b.At)return a.At<b.At;
            if(a.Blockable!=b.Blockable)return !a.Blockable;
            return a.Kind==AttackKind.Red && b.Kind==AttackKind.Basic;
        }
        static int OccupiedAt(Unit u,int tick)=>u.Moving&&u.Arrival<=tick?u.Destination:u.Cell;

        // Keep a whiff visible, but never replay a cancelled follow-up. A first-
        // target projectile stops at the leading body even if a shield absorbs it.
        int VisibleMask(Strike h)
        {
            bool live=false;
            int front=0;
            foreach(var u in match.Units)
            {
                if(u.Side==h.Owner.Side || (!u.Alive&&u.HitAt!=h.At) || (h.Nullified&(1<<u.Id))!=0)continue;
                live=true;
                if(h.Beat.aim!=Aim.First)continue;
                int cell=OccupiedAt(u,h.At);
                if(Board.Has(h.Mask,cell))front=Max(front,Board.X(cell));
            }
            if(!live)return 0;
            return h.Mask & (0x1111*(15 & (15<<front)));
        }
        // Broken corners signal a future destination, never a damage area.
        void EnemyPlans()
        {
            if(match.Duel||match.Training)return;
            foreach(var u in match.Units)
            {
                if(!match.TryEnemyStep(u,out var target,out var begin,out var depart))continue;
                bool right=u.Side!=side;
                float progress=Clamp01((float)(match.Tick-begin)/Max(1,depart-begin));
                Vector2 a=Floor(u.Cell,right),b=Floor(target,right);
                Vector2 dir=(b-a).normalized,normal=Vector2.Perpendicular(dir);
                p.Plane(null);
                for(int i=0;i<3;i++)
                {
                    float phase=Reduced?.5f:Repeat(progress*1.5f+i*.333f,1);
                    Vector2 arrow=Vector2.Lerp(a,b,.37f+i*.17f);
                    Color col=Alpha(Fog,.35f+.55f*(1-phase));
                    p.Line(arrow+normal*6-dir*6,arrow,2.5f,col);
                    p.Line(arrow-normal*6-dir*6,arrow,2.5f,col);
                }
                p.Plane(lens,Lift(target,right)+1);
                Vector2 at=Home(target,right);
                for(int x=-1;x<=1;x+=2)
                for(int y=-1;y<=1;y+=2)
                {
                    float inset=Reduced?0:(1-progress)*7;
                    Vector2 corner=at+new Vector2(x*(51+inset),y*(33+inset));
                    p.Line(corner,corner-Vector2.right*(x*21),3,Fog);
                    p.Line(corner,corner-Vector2.up*(y*15),3,Fog);
                }
                p.Diamond(at,9,Alpha(Dust,.9f));p.Diamond(at,5,Void);
                p.Rect(at.x-25,at.y+20,50,3,Deck);
                p.Rect(at.x-25,at.y+20,50*progress,3,Fog);
            }
            p.Plane(null);
        }
        void Warnings()
        {
            if(match.TargetAt>=0){ClaimTile(0);ClaimTile(1);}
            foreach(var u in match.Units)if(u.Moving&&u.Alive)
            {
                bool right=u.Side!=side;
                var dest=Home(u.Destination,right);
                p.Plane(lens,Lift(u.Destination,right)+2);
                p.Box(dest.x-59,dest.y-41,118,82,2,Dust);
                p.Line(Home(u.Cell,right),dest,3,Alpha(Dust,.46f));
                p.Diamond(dest,7,Snow);
                var origin=Home(u.Cell,right);
                p.Plane(lens,Lift(u.Cell,right)+2);
                p.Ellipse(origin+Vector2.up*16,25,9,Alpha(Void,.8f));
                p.Ellipse(origin+Vector2.up*16,18,5,Alpha(Snow,.7f));
            }
            System.Array.Clear(firstWarning,0,32);
            System.Array.Clear(secondWarning,0,32);
            foreach(var h in match.Pending)
            {
                if(h.Warn>match.Tick||!h.Attack&&h.Beat.effect!=Effect.Fracture)continue;
                int mask=VisibleMask(h),offset=h.Owner.Side==side?16:0;
                for(int cell=0;cell<16;cell++)
                {
                    if(!Board.Has(mask,cell))continue;
                    int i=offset+cell;
                    if(Earlier(h,firstWarning[i]))
                    {
                        secondWarning[i]=firstWarning[i];
                        firstWarning[i]=h;
                    }
                    else if(Earlier(h,secondWarning[i]))secondWarning[i]=h;
                }
            }
            // One countdown per cell. A smaller pip keeps the next beat visible
            // without allowing a later hit to paint over the imminent threat.
            for(int i=0;i<32;i++)
            {
                var h=firstWarning[i];
                if(h==null)continue;
                bool right=i>=16;
                int cell=i&15;
                float phase=1-Clamp01((float)(h.At-match.Tick)/Max(1,h.At-h.Warn));
                Color c=Of(h.Kind);
                bool close=GuardWindow(h);
                float opacity=(right?.67f:1)*(.58f+phase*.42f);
                if(h.Blockable&&InputLeft(h)<0)opacity*=.44f;
                Vector2 at=Home(cell,right);
                p.Plane(lens,Lift(cell,right)+1);
                p.Rect(at.x-72,at.y-50,144,100,Alpha(c,(close?.23f:.066f+.047f*phase)*opacity));
                p.Box(at.x-71,at.y-49,142,98,close?3:1.8f,Alpha(c,opacity));
                if(h.Kind==AttackKind.White||h.Kind==AttackKind.Grey)
                    for(int m=-3;m<=3;m++)p.Line(at+new Vector2(m*15-16,40),at+new Vector2(m*15+16,-40),
                        4,Alpha(c,.14f*opacity));
                p.Rect(at.x-65,at.y+40,130,4,Alpha(Void,.75f));
                p.Rect(at.x-65,at.y+40,130*phase,4,Alpha(c,opacity));
            }
            p.Plane(null);
        }
        void WarningStamps()
        {
            // Billboard the symbols at the outer lower corners. Projecting a
            // circle onto the ground both distorted it and put it under the actor.
            for(int i=0;i<32;i++)
            {
                var h=firstWarning[i];
                if(h==null)continue;
                int cell=i&15;
                bool right=i>=16;
                float sign=right?1:-1;
                var at=Home(cell,right)+new Vector2(sign*55,19);
                float scale=lens.Scale(at.y);
                Vector2 stamp=lens.Ground(at,Lift(cell,right)+1);
                float phase=1-Clamp01((float)(h.At-match.Tick)/Max(1,h.At-h.Warn));
                float opacity=right?.83f:1;
                if(h.Blockable&&InputLeft(h)<0)opacity*=.48f;
                Color c=Of(h.Kind);
                p.Disc(stamp,14*scale,Alpha(Void,.9f));
                Stamp(p,stamp,h.Kind,9.5f*scale,Alpha(c,opacity),Max(.05f,phase));
                var next=secondWarning[i];
                if(next==null)continue;
                var marker=stamp+new Vector2(sign*2,-22)*scale;
                p.Disc(marker,8.5f*scale,Void);
                if(next.Kind==h.Kind)p.Diamond(marker,4*scale,c);
                else Stamp(p,marker,next.Kind,6*scale,Of(next.Kind));
            }
        }
        public Strike Threat(Unit u)
        {
            Strike first=null;
            foreach(var h in match.Pending)
            {
                if(!h.Attack||h.Warn>match.Tick||u.Side==h.Owner.Side||(h.Nullified&(1<<u.Id))!=0)continue;
                if(Board.Has(VisibleMask(h),OccupiedAt(u,h.At))&&Earlier(h,first))first=h;
            }
            return first;
        }
        void ActorReadout(Unit u,Vector2 feet,float scale)
        {
            bool right=u.Side!=side;
            float w=(u.Stage==3?94:65)*scale;
            var at=feet+Vector2.up*(11*scale);
            var h=Threat(u);
            if(h!=null)
            {
                float k=Clamp01((h.At-match.Tick)/(float)Max(1,h.At-h.Warn));
                // Reserve the entire contracting ring, even for a scaled
                // boss on the back row. Never change the contact tick.
                scale=Min(scale,Max(.35f,(feet.y-157)/((u.Stage==3?57:42)*1.95f+18)));
                float r=(u.Stage==3?57:42)*scale;
                var center=feet+Vector2.down*(r*.95f);
                Color c=Of(h.Kind);
                if(h.Blockable)
                {
                    // Rings meet at the first accepted perfect input, not on impact.
                    int start=match.Rules.perfectTicks-1;
                    k=Clamp01((InputLeft(h)-start)/(float)Max(1,h.At-h.Warn-Delay-start));
                    bool hot=GuardWindow(h);
                    float a=InputLeft(h)<0?.24f:hot?.98f:.74f;
                    p.Ring(center,r,1,Alpha(c,a*.46f));
                    p.Ring(center,r+k*18*scale,hot?3:1.7f,Alpha(c,a));
                    if(h.Kind==AttackKind.Red)p.Ring(center,r+k*18*scale+4,1.5f,Alpha(c,a));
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
            p.Rect(at.x-w*.5f-2,at.y-2,w+4,9,Void);
            p.Rect(at.x-w*.5f,at.y,w,5,Rule);
            p.Rect(at.x-w*.5f,at.y,w*u.Hp/u.Max,5,right?Crimson:Snow);
            if(u.Shield>0)p.Rect(at.x-w*.5f,at.y-4,w*Clamp01(u.Shield/24f),3,Ice);
            if(u.Mark>0)p.Diamond(at+new Vector2((right?-1:1)*(w*.5f+9),0),5,Crimson);
            if(u.Enemy!=null)
            {
                for(int i=0;i<u.Enemy.skillCost;i++)
                    p.Diamond(new(at.x-w*.5f+5+10*i,at.y+12),3.5f,i<u.Sp?Crimson:Rule);
                if(u.Enemy.ultEvery>0&&(!u.Enemy.eliteOnly||u.Elite))
                    for(int i=0;i<u.Enemy.ultEvery;i++)
                        p.Diamond(new(at.x+w*.5f-6-10*i,at.y+12),4,i<u.Stacks?Snow:Rule);
            }
            else if(Screen!=null&&(!right||Screen.Mode==Mode.Local)&&
                    Screen.Mode is not (Mode.Drill or Mode.Reading or Mode.Playback))
            {
                var q=new ComboReadout(match,u,Delay);
                if(q.Stage>0)BladeChain(at,scale,q,h==null);
            }
        }

        void BladeChain(Vector2 at,float scale,ComboReadout q,bool lead)
        {
            // A committed cut is solid, a possible input hollow. A buffered
            // cut stays blue until the simulation actually starts it.
            float s=Clamp(scale,.83f,1.18f);
            Vector2 first=at+new Vector2(-29*s,10*s);
            for(int i=0;i<3;i++)
            {
                bool next=i==q.Stage;
                bool open=lead&&next&&q.CanChain;
                Color c=i<q.Stage?Snow:next&&q.Queued?Ice:open?Fog:Rule;
                Vector2 a=first+new Vector2(20*i*s,0),b=a+new Vector2(16*s,0);
                p.Line(a,b,7*s,Void);
                p.Line(a,b,5*s,c);
                if(open)p.Line(a+Vector2.right*2*s,b-Vector2.right*2*s,2*s,Void);
            }
            if(q.Chain>0&&!q.Queued&&lead)
            {
                p.Rect(first.x,first.y+5*s,56*s,2*s,Deep);
                p.Rect(first.x,first.y+5*s,56*s*q.Chain,2*s,q.CanChain?Ice:Dust);
            }
        }
    }
}
