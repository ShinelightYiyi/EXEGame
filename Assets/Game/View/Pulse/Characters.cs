using UnityEngine;

namespace Neon.Pulse
{
    /// <summary>Vector actors in final screen space. Local +X faces the opponent and +Y goes up.</summary>
    public sealed class Characters
    {
        readonly Ink ink;
        static readonly Color Black=Ink.Rgb(0x080d18), Coal=Ink.Rgb(0x172032), Steel=Ink.Rgb(0x374356),
            Silver=Ink.Rgb(0x8492a8), Rim=Ink.Rgb(0xc7d7e9), White=Ink.Rgb(0xf5f8ff),
            Blue=Ink.Rgb(0x389eff), Ice=Ink.Rgb(0x81e0ff), Eye=Ink.Rgb(0xff514d);
        Vector2 root;
        float size,side,time,idle,lean,bend,wind,anticipate,attack,hurt,guard,stride;
        float drive,launch,settle,recoil,follow,brace,landing,frontLift,rearLift,deflect,parry,shieldOn;
        int stage;
        bool reduced,blade,shoot,ultimate,downstroke;
        Color accent,armor,under;
        // Only event history lives here. The pose itself is sampled from the
        // simulation clock, so a repeated render during hit-stop cannot drift.
        struct History
        {
            public Unit Owner;
            public Skill Skill;
            public int Tick,Start,Lost,HitAt,PerfectCount,ParryAt,Shield,ShieldAt;
            public float Impact;
        }
        readonly History[] history=new History[32];
        readonly System.Collections.Generic.List<Strike> cancelled=new(4);

        public Characters(Ink ink) { this.ink=ink; }

        static Vector2 V(float x,float y) => new Vector2(x,y);
        static Vector2 Dir(float degrees) => V(Mathf.Cos(degrees*Mathf.Deg2Rad),Mathf.Sin(degrees*Mathf.Deg2Rad));
        static Color Alpha(Color c,float a) {c.a=Mathf.Clamp01(a);return c;}
        static float Ease(float t) { t=Mathf.Clamp01(t);return t*t*(3-2*t); }
        Vector2 P(Vector2 p) => root+V(side*p.x,-p.y)*size;
        void Tri(Vector2 a,Vector2 b,Vector2 c,Color color) => ink.Tri(P(a),P(b),P(c),color);
        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color) => ink.Quad(P(a),P(b),P(c),P(d),color);
        void L(Vector2 a,Vector2 b,float width,Color color) => ink.Line(P(a),P(b),width*size,color);
        void D(Vector2 p,float r,Color c) => ink.Diamond(P(p),size*r,c);
        void Disk(Vector2 p,float r,Color c) => ink.Disc(P(p),size*r,c);
        void Strip(Vector2 a,Vector2 b,float w,float end,Color c)
        {
            var n=Vector2.Perpendicular((b-a).normalized);
            Quad(a+n*w,b+n*end,b-n*end,a-n*w,c);
        }
        void Plate(Vector2 a,Vector2 b,float w,float end,Color c,Color edge)
        {
            Strip(a,b,w+1.4f,end+1.4f,Black);
            Strip(a,b,w,end,c);
            var normal=Vector2.Perpendicular((b-a).normalized);
            L(a+normal*(w-.58f),b+normal*(end-.58f),1.24f,edge);
        }

        public void Draw(Fight f,Unit u,Vector2 feet,bool right,float time,float scale,bool reduced)
        {
            if (u==null || !u.Alive || scale<=0) return;
            root=feet;size=scale;side=right?-1:1;this.reduced=reduced;
            this.time=reduced?0:time+u.Id*.53f;
            idle=reduced?0:Mathf.Sin(this.time*4.2f);
            bool boss=u.Enemy!=null && u.Stage==3;
            float body=boss?1.34f:1;
            Pose(f,u);
            float footprint=1+.1f*landing-.17f*stride;
            ink.Ellipse(feet+V(0,1),31*scale*body*footprint,7*scale*body,Alpha(Black,.45f));
            ink.Ellipse(feet,21*scale*body*footprint,4*scale*body,Alpha(Black,.67f));
            if (u.Moving && u.Dashing && !reduced) Echo(u);
            if (u.Enemy==null) Hero(u,right);
            else switch (u.Stage)
            {
                case 0: Scout(); break;
                case 1: Cannon(); break;
                case 2: Mantis(); break;
                default: Regent(u); break;
            }
            // Recovery still bends the arms, but the blocking surface must
            // vanish on the simulation tick that closes the guard.
            bool shield=history[u.Id&31].Shield>0;
            if(shield||u.Guarding)Barrier(shield,boss,u.Guarding);
        }

        bool KeyBeat(Unit owner,Beat b,bool summon)
        {
            foreach(var hit in cancelled)if(hit.Owner==owner&&hit.Beat==b)return false;
            return b!=null&&(summon?b.effect==Effect.Summon:b.effect is Effect.Damage or Effect.Shield or Effect.Heal);
        }

        void Observe(Fight f,Unit u,Strike hit,ref History h)
        {
            if(hit==null||hit.Owner!=u||hit.Cast.Start!=u.ActionStart)return;
            h.Skill=hit.Cast.Skill;
            if(hit.Nullified==0||cancelled.Contains(hit))return;
            foreach(var target in f.Units)
                if(target.Alive&&target.Side!=u.Side&&(hit.Nullified&(1<<target.Id))==0)return;
            // Resolved beats vanish from Pending. Retain cancelled follow-ups
            // until the end of this action so the hand does not play a ghost hit.
            cancelled.Add(hit);
        }

        // Each contact borrows part of its following gap for recovery. The next
        // stroke starts from a resting hand even when the two hits are 13 ticks apart.
        void ActionPose(Fight f,Unit u,ref History h)
        {
            int age=f.Tick-u.ActionStart, end=u.ActionEnd-u.ActionStart;
            ultimate=u.Action==Act.Finish;
            downstroke=false;
            blade=u.Action==Act.Blade||ultimate;
            shoot=u.Action==Act.Shot;
            stage=ultimate?2:u.Action==Act.Blade?Mathf.Clamp(u.Variant,0,2):0;
            anticipate=attack=drive=launch=settle=recoil=follow=brace=0;
            if(u.Action==Act.Idle||u.Action==Act.Guard||end<=0)return;
            int begin=0,contact;
            if(u.Action==Act.Blade)contact=f.Rules.bladeTicks[stage];
            else if(shoot)contact=f.Rules.shotTicks;
            else
            {
                foreach(var s in f.Pending)Observe(f,u,s,ref h);
                foreach(var e in f.Events)if(e.Kind==PulseEvent.Strike)Observe(f,u,e.Hit,ref h);
                var list=h.Skill?.beats;
                bool deployed=list!=null&&list.Count>0&&list[0]?.effect==Effect.Summon;
                Beat past=null,next=null;
                if(list!=null)foreach(var b in list)
                {
                    if(!KeyBeat(u,b,deployed))continue;
                    if(b.tick<=age&&(past==null||b.tick>past.tick))past=b;
                    if(b.tick>age&&(next==null||b.tick<next.tick))next=b;
                }
                Beat key=past??next;
                if(past!=null&&next!=null&&age>=past.tick+Mathf.Min(14,(next.tick-past.tick)/2))key=next;
                int fallback=list!=null&&list.Count>0&&list[0]!=null?list[0].tick:end*2/3;
                contact=key==null?Mathf.Clamp(fallback,1,Mathf.Max(1,end-4)):key.tick;
                if(key!=null)
                {
                    int prior=-1,following=end;
                    foreach(var b in list)
                    {
                        if(!KeyBeat(u,b,deployed))continue;
                        if(b.tick<contact)prior=Mathf.Max(prior,b.tick);
                        if(b.tick>contact)following=Mathf.Min(following,b.tick);
                    }
                    if(prior>=0)begin=prior+Mathf.Min(14,(contact-prior)/2);
                    if(following<end)end=contact+Mathf.Min(14,(following-contact)/2);
                    downstroke=ultimate&&prior>=0;
                    blade=ultimate||key.cue==Cue.Slash;
                    shoot=!blade&&key.cue==Cue.Laser;
                    if(!ultimate&&blade)stage=prior>=0?1:0;
                }
            }
            int elapsed=age-contact;
            bool heavy=stage==2||ultimate;
            float lead=Mathf.Min(heavy?9:shoot?4:7,Mathf.Max(1,(contact-begin)*.57f));
            float prep=Ease((age-begin+1)/Mathf.Clamp((contact-begin-lead)*.64f,1,13));
            float load=Ease((elapsed+lead+14)/14f);
            launch=Ease((elapsed+lead)/lead);
            float tail=Mathf.Max(1,end-contact);
            float hold=Mathf.Min(heavy?4:2,tail*.3f);
            settle=Ease((elapsed-hold)/Mathf.Clamp(tail-hold,1,heavy?17:12));
            anticipate=prep*(.58f+.42f*load)*(1-launch);
            brace=prep*load*(1-launch);
            attack=launch*(1-settle);
            drive=prep*(1-settle);
            if(reduced)return;
            recoil=Ease((elapsed+1)/2f)*(1-Ease((elapsed-1)/Mathf.Min(8,tail)));
            follow=Ease((elapsed+1)/3f)*(1-settle);
        }

        void Pose(Fight f,Unit u)
        {
            int tick=f.Tick;
            for(int n=cancelled.Count-1;n>=0;n--)
            {
                var past=cancelled[n];
                if(past.Owner.ActionStart!=past.Cast.Start||past.Owner.Action==Act.Idle||!past.Owner.Alive||
                    !f.Units.Contains(past.Owner))cancelled.RemoveAt(n);
            }
            int shield=u.Shield;
            ref var h=ref history[u.Id&31];
            if(h.Owner!=u||tick<h.Tick)
                h=new History{Owner=u,Tick=tick,HitAt=-1000,ParryAt=-1000,ShieldAt=-1000,
                    PerfectCount=u.Stats.Perfect,Lost=u.Stats.Lost,Shield=shield};
            if(h.Start!=u.ActionStart){h.Start=u.ActionStart;h.Skill=null;}
            if(u.HitAt!=h.HitAt)
            {
                int damage=Mathf.Max(0,u.Stats.Lost-h.Lost);
                h.Impact=u.LastHit!=u.HitAt?.21f:Mathf.Clamp(.49f+damage*.035f,.68f,1.38f);
                h.HitAt=u.HitAt;
            }
            if(u.Stats.Perfect>h.PerfectCount)h.ParryAt=u.Action==Act.Guard?u.ActionEnd-f.Rules.perfectRecovery:tick;
            if(shield>h.Shield)h.ShieldAt=tick;
            h.PerfectCount=u.Stats.Perfect;h.Shield=shield;h.Tick=tick;h.Lost=u.Stats.Lost;
            ActionPose(f,u,ref h);

            float since=tick-u.HitAt;
            hurt=h.Impact*(1-Ease(since/(10+7*h.Impact)))*(reduced?.18f:1);
            deflect=reduced||u.HitAt==u.LastHit?0:1-Ease(since/10);
            parry=reduced?0:1-Ease((tick-h.ParryAt)/9f);
            shieldOn=reduced?0:1-Ease((tick-h.ShieldAt)/10f);
            guard=0;
            if(u.Guarding)guard=.44f+.56f*Ease((tick-u.GuardAt)/3f);
            else if(u.Action==Act.Guard)
            {
                int recovery=u.ActionEnd-tick;
                bool miss=u.ActionEnd==u.LastGuard+f.Rules.guardTicks+f.Rules.missRecovery;
                guard=Ease(recovery/(float)Mathf.Max(1,miss?f.Rules.missRecovery:h.ParryAt>=u.LastGuard?f.Rules.perfectRecovery:f.Rules.guardRecovery));
            }

            float progress=u.Moving&&!reduced?Mathf.Clamp01((tick-u.Depart)/(float)Mathf.Max(1,u.Arrival-u.Depart)):0;
            float push=Ease(progress/.35f)*(1-Ease((progress-.63f)/.37f));
            stride=push;
            float braking=Mathf.Max(Ease((progress-.69f)/.31f),(1-Ease((tick-u.MovedAt)/8f))*(1-push));
            landing=reduced?0:braking;
            int dx=u.Moving?Board.X(u.Destination)-Board.X(u.Cell):Board.X(u.Cell)-Board.X(u.From);
            float direction=dx==0?.34f:Mathf.Sign(dx);
            int previous=Board.X(u.Cell)-Board.X(u.From);
            float stopDirection=progress>.69f?direction:previous==0?.34f:Mathf.Sign(previous);
            float leading=Mathf.Sin(Mathf.PI*Mathf.Clamp01(progress/.7f));
            float trailing=Mathf.Sin(Mathf.PI*Mathf.Clamp01((progress-.23f)/.77f));
            frontLift=dx<0?trailing:leading;rearLift=dx<0?leading:trailing;
            float kinetic=reduced?0:1;
            lean=direction*push*(u.Dashing?13:7)-stopDirection*landing*(u.Dashing?6:3)-hurt*8+guard*2+parry*3;
            bend=push*(u.Dashing?7:2)+landing*(u.Dashing?6:3)+guard*4
                +kinetic*(anticipate*2+brace*(stage==2?5:2)+follow*2)+hurt*3;
            wind=push*(u.Dashing?1.55f:.77f)+landing*.42f+kinetic*(attack*.49f+follow*.49f+anticipate*.27f);
        }

        void Echo(Unit u)
        {
            var d=V(Board.X(u.Destination)-Board.X(u.Cell),Board.Y(u.Cell)-Board.Y(u.Destination)).normalized;
            for (int j=3;j>0;j--)
            {
                Vector2 p=V(0,31)-d*((14+9*stride)*j);
                float a=(.22f-.05f*j)*stride;
                D(p,19-j,Alpha(side<0?Silver:Blue,a));
                L(p-d*28,p+d*11,2,Alpha(side<0?Rim:Ice,a));
                L(p-d*19+V(0,13),p+V(0,13),1.5f,Alpha(White,a));
            }
        }
        void Barrier(bool shield,bool boss,bool active)
        {
            Vector2 center=V(0,boss?53:39);
            float radius=(boss?51:39)+(active?guard*4:0)-shieldOn*4-deflect*2;
            Color c=shield?Ice:White;
            float opacity=shield?.78f+.2f*deflect:.44f+guard*.49f;
            for (int sideIndex=0;sideIndex<(shield?2:1);sideIndex++)
            {
                float sign=sideIndex==0?1:-1;
                bool braced=active&&sideIndex==0;
                Color rim=braced||deflect>.5f?White:c;
                var a=center+V(sign*radius*.52f,radius*.81f);
                var b=center+V(sign*radius,radius*.35f);
                var d=center+V(sign*radius,-radius*.35f);
                var e=center+V(sign*radius*.52f,-radius*.81f);
                Quad(a,b,d,e,Alpha(c,.06f+guard*.08f));
                L(a,b,2,Alpha(rim,opacity));L(b,d,2+(braced?guard*2:0),Alpha(rim,opacity));L(d,e,2,Alpha(rim,opacity));
                if(braced)
                {
                    var latch=(b+d)*.5f;
                    D(latch,6,Black);
                    D(latch,3.6f,White);
                    L(latch-V(4,0),latch-V(10,0),2,Ice);
                }
            }
        }

        void Boot(Vector2 hip,Vector2 knee,Vector2 ankle,bool near)
        {
            Plate(hip,knee,5.2f,3.5f,near?Steel:Coal,near?Silver:Steel);
            Plate(knee,ankle,4.5f,3,near?Coal:Black,near?armor:Silver);
            D(knee,4.4f,near?under:Steel);
            L(knee+V(0,1),knee+V(3,-1),1.7f,accent);
            Quad(ankle+V(-4,3),ankle+V(3,4),ankle+V(10,-2),ankle+V(-4,-2),Black);
            L(ankle+V(-2,-1),ankle+V(9,-1),1.6f,near?armor:Silver);
        }

        void Scarf(Vector2 collar,int index)
        {
            var p=collar;
            float phase=time*6+index*2;
            Color cloth=index==0?accent:under;
            Vector2 previous=Vector2.zero;
            for (int i=1;i<=5;i++)
            {
                float t=i*.2f;
                var q=collar+V(-t*(36-index*5+wind*12),
                    t*(5-index*17+wind*5+Mathf.Sin(phase-5*t)*5));
                // Both strips share the exact edge, even at title-screen scale.
                var normal=Vector2.Perpendicular((q-p).normalized);
                var next=normal*(3.5f-i*.56f);
                if(i==1)previous=normal*3.5f;
                Quad(p+previous,q+next,q-next,p-previous,cloth);
                previous=next;
                if (index==0 && i==4) L(p+V(0,2.3f),q+V(0,1.4f),1.3f,White);
                p=q;
            }
        }

        void Hero(Unit u,bool right)
        {
            accent=right?Eye:Blue;armor=right?Steel:White;under=right?Coal:Rim;
            bool heavy=stage==2;
            float reach=(blade?1:shoot?-.19f:.42f)*attack;
            float load=brace*(heavy?6:3);
            float footwork=reduced?0:1;
            // Shift the hips before the shoulder. The front sole comes down at
            // contact while the trailing foot and its heel stay planted.
            float weight=footwork*(reach*6-load-hurt*2+parry*2);
            var hip=V(weight,31-bend);
            var chest=hip+V(lean+3+footwork*(reach*7-anticipate*4-recoil*(shoot?4:0)),19+idle*1.2f);
            var head=chest+V(1+.26f*lean,16-guard*2-footwork*(brace+hurt));
            float step=blade?footwork*Mathf.Sin(Mathf.PI*launch)*4:0;
            float reset=blade?footwork*Mathf.Sin(Mathf.PI*settle)*2:0;
            var rear=V(-18-stride*8,2+rearLift*(u.Dashing?12:8));
            var front=V(13+footwork*reach*7+stride*5,2+frontLift*8+step+reset);
            Boot(hip-V(4,0),V(-10+weight*.46f-stride*7,17-bend*.42f+rearLift*4),rear,false);
            Boot(hip+V(3,0),V(14+weight*.65f+footwork*reach*3+stride*4,18-bend*.26f+frontLift*5),front,true);
            Scarf(chest+V(-4,7),1);
            // A hard shoulder line contrasts with the split, wind-blown coat.
            var hipTail=hip+V(-21-wind*9,-11+wind*9);
            Tri(chest-V(8,0),hip+V(1,-3),hipTail,under);
            Tri(chest+V(-6,-4),hip-V(3,2),hipTail+V(5,3),Coal);
            L(hipTail,hip-V(4,3),1.7f,accent);
            var off=chest+V(11-attack*22+brace*3,guard*15-11+brace*5+parry*3);
            Plate(chest+V(4,1),off,5,3.5f,Steel,Silver);
            D(off,4,Black);
            Plate(hip,chest,8,11,Coal,under);
            Quad(chest+V(-9,3),chest+V(9,4),chest+V(6,-4),hip+V(-1,3),armor);
            Tri(hip+V(-7,1),chest+V(-6,-1),hip+V(3,2),under);
            L(hip+V(-9,1),hip+V(8,2),4,Black);
            L(hip+V(2,2),hip+V(7,2),2,accent);
            D(chest+V(4,-1),5,Black);D(chest+V(4,-1),3,accent);
            if(ultimate)D(chest+V(4,-1),1.5f+brace*1.4f,White);
            // Angular helmet with a swept white crest and narrow visor.
            var h=head;
            Quad(h+V(-12,2),h+V(4,11),h+V(14,5),h+V(8,-10),Black);
            Tri(h+V(-12,2),h+V(8,-10),h+V(-9,-8),Steel);
            Quad(h+V(-14,1),h+V(-3,12),h+V(6,11),h+V(15,4),armor);
            Tri(h+V(-14,1),h+V(5,8),h+V(-5,-6),under);
            Tri(h+V(-16,11),h+V(7,6),h+V(-5,4),armor);
            Tri(h+V(-18,-6),h+V(-10,6),h+V(-2,-1),armor);
            Tri(h+V(1,4),h+V(8,4),h+V(2,-3),armor);
            Tri(h+V(4,-4),h+V(13,-2),h+V(7,-10),under);
            L(h+V(5,-1),h+V(13,1),2.8f,right?Eye:Ice);
            D(h+V(-6,-2),5,Black);D(h+V(-6,-2),3,accent);
            Scarf(chest+V(-4,6),0);
            Strip(chest+V(-10,7),chest+V(10,6),3,4,accent);
            L(chest+V(-2,4),chest+V(6,4),1.3f,right?Silver:Ice);

            var wrist=chest+V(10,-16);
            float angle=-147;
            if(blade)
            {
                var ready=downstroke?V(7,9):stage==0?V(-9,-8):stage==1?V(-4,10):V(-14,-4);
                var end=downstroke?V(21,-12):stage==0?V(25,3):stage==1?V(24,-15):V(29,-5);
                float raised=downstroke?-260:stage==0?-118:stage==1?-236:-169;
                float contact=downstroke?-389:stage==0?29:stage==1?-381:0;
                float sweep=Mathf.Sin(launch*Mathf.PI);
                float turn=downstroke||stage==1?-1:1;
                float release=follow*turn*(heavy?9:6);
                if(reduced)
                {
                    wrist=Vector2.Lerp(wrist,chest+V(10,1),anticipate);
                    wrist=Vector2.Lerp(wrist,chest+end*.87f,attack);
                    angle=Mathf.Lerp(17,downstroke||stage==1?-19:7,attack);
                }
                else
                {
                    // Move the wrist along a lifted arc through the cut. At
                    // recovery, rotate by the shortest path back to the hip.
                    var start=Vector2.Lerp(wrist,chest+ready,drive);
                    var contactHand=chest+end+V(2*follow,turn*follow*2);
                    wrist=Vector2.Lerp(start,contactHand,attack)+V(sweep*5,sweep*(stage==1||downstroke?1:12));
                    angle=launch<1?Mathf.Lerp(Mathf.Lerp(-147,raised,drive),contact,launch)
                        :Mathf.Lerp(-147,(contact<-300?contact+360:contact)+release,attack);
                }
            }
            else if(shoot)
                wrist=Vector2.Lerp(wrist,chest+V(24-5*recoil,1+4*recoil),drive);
            else if(u.Action==Act.Left||u.Action==Act.Right)
                wrist=Vector2.Lerp(wrist,chest+V(13+10*attack,-4+10*anticipate+9*attack),drive);
            wrist=Vector2.Lerp(wrist,chest+V(13,4),guard);
            angle=Mathf.Lerp(angle,-278,guard);
            if (shoot)
            {
                var muzzle=wrist+V(17+4*drive-recoil*4,3+recoil*3);
                if(drive>.5f)L(wrist-V(2,6),wrist+V(8,1),3,Black);
                Plate(wrist+V(-2,3),muzzle,4.5f,3,Steel,White);
                L(wrist+V(6,2),muzzle-V(3,0),1.65f,accent);
                L(muzzle+V(0,3),muzzle-V(0,3),2.4f,White);
            }
            else if (blade || u.Action==Act.Idle || u.Action==Act.Guard)
            {
                var d=Dir(angle);var normal=Vector2.Perpendicular(d);
                // Foreshorten a low cut instead of letting the blade cross the
                // ground or enter the HUD in the upper row.
                float length=34+attack*(ultimate?12:10);
                if(d.y<-.01f)length=Mathf.Min(length,(wrist.y-3)/-d.y);
                if(d.y>.01f)length=Mathf.Min(length,(95-wrist.y)/d.y);
                var tip=wrist+d*Mathf.Max(8,length);
                if(!reduced&&blade&&launch>0&&launch<1)
                {
                    float k=Mathf.Sin(launch*Mathf.PI);
                    float sign=stage==1||downstroke?1:-1;
                    var prev=wrist+Dir(angle+sign*17)*Mathf.Max(8,length*.92f);
                    prev.y=Mathf.Clamp(prev.y,3,95);
                    Tri(wrist+d*8,tip,prev,Alpha(accent,k*.37f));
                }
                Strip(wrist-d*7,wrist+d*7,2,2,Black);
                L(wrist+d*5-normal*5,wrist+d*5+normal*5,2,Silver);
                Strip(wrist+d*6,tip,3.2f,.3f,White);
                L(wrist+d*6+normal*2,tip,1.5f,right?Silver:Ice);
                if(ultimate||parry>0)L(wrist+d*9,tip,1.6f,Alpha(accent,ultimate?.38f+.55f*brace:parry));
            }
            else D(wrist,5+4*attack,White);
            var elbow=(chest+wrist)*.5f+V(-8,-6);
            Plate(chest+V(-5,0),elbow,5,6,Steel,armor);
            Plate(elbow,wrist,7,4,armor,under);
            L(elbow+V(0,3),wrist+V(-3,1),2,Coal);
            D(elbow,4,Black);D(elbow,2,accent);D(wrist,4.7f,Black);
            if(hurt>.1f)L(hip-V(1,0),chest+V(7,0),3,Alpha(White,hurt));
        }

        void Iris(Vector2 c,float r)
        {
            D(c,r+3,Black); D(c,r,Silver); D(c,r-2,Coal);
            D(c,r*.62f,Eye);D(c+V(1,0),r*.28f,White);
            L(c+V(1,0),c+V(r+5,0),1.35f,Eye);
        }

        void Thruster(Vector2 p,float length)
        {
            float j=reduced?0:Mathf.Sin(time*30+p.x)*2;
            Tri(p-V(4,0),p+V(4,0),p-V(0,length+j),Alpha(Silver,.54f));
            Tri(p-V(2,0),p+V(2,0),p-V(0,length*.56f+j),Rim);
            L(p-V(5,0),p+V(5,0),3,Black);
        }

        void Scout()
        {
            Vector2 c=V(-hurt*6-3*attack-5*recoil+brace*3,40+idle*3+anticipate*3-recoil*3-hurt*3);
            Thruster(c+V(-12,-12),15+recoil*4); Thruster(c+V(6,-13),11+follow*3);
            float open=anticipate*6+brace*3-attack*3-recoil*3;
            for(int s=-1;s<=1;s+=2)
            {
                var tip=c+V(-33+attack*5-brace*4,s*(22+open+idle*2)+hurt*4);
                Tri(c+V(-11,1),tip,c+V(-30,6*s),Steel);
                L(c+V(-11,1),tip,2,Silver);
                L(tip+V(5,-s*3),tip+V(2,-s*9),1.7f,White);
            }
            D(c,25,Black);
            Quad(c+V(-22,5),c+V(-3,20),c+V(21,10),c+V(29,0),Steel);
            Tri(c+V(-22,5),c+V(0,13),c+V(24,6),Silver);
            Tri(c+V(-21,-5),c+V(16,-15),c+V(25,2),Coal);
            L(c+V(-6,18),c+V(16,12),1.7f,Rim);
            L(c+V(-13,-12),c+V(4,-19),1.9f,Silver);
            Disk(c+V(5,0),14,Black);
            Disk(c+V(5,0),11,Steel);
            Iris(c+V(8+anticipate,0),8+2*anticipate);
            L(c+V(-21,-3),c+V(-13,-3),2,Rim);
            L(c+V(-21,1),c+V(-14,1),2,Silver);
            if (hurt>.1f) ink.Ring(P(c),size*20,size*2,Alpha(White,hurt));
        }

        void Cannon()
        {
            var hub=V(-5-hurt*5-attack*2-recoil*5,32-anticipate*3-brace*3-follow*5-hurt*2);
            for (int s=-1;s<=1;s+=2)
            {
                Vector2 ankle=V(s*23,5), knee=hub+V(s*(17+brace*4+follow*3),-9);
                Plate(hub,knee,7,7,Steel,Silver);
                Plate(knee,ankle,7,4,Coal,Rim);
                D(knee,6,Black);D(knee,4,Silver);
                Plate(ankle-V(8,0),ankle+V(10,0),4,4,Steel,Silver);
            }
            Vector2 basePt=hub+V(-5,10);
            var barrel=Dir(26+anticipate*9-brace*12-attack*14+recoil*7+hurt*8+idle*1.7f);
            var normal=Vector2.Perpendicular(barrel);
            Vector2 tip=basePt+barrel*(49+anticipate*4-recoil*8);
            Plate(basePt,tip,11,8,Steel,Rim);
            L(basePt+normal*4,tip+normal*4,3,Black);
            for(int j=0;j<3;j++)
            {
                Vector2 p=basePt+barrel*(16+j*6);
                L(p-normal*9,p+normal*9,3,Black);
                L(p+normal*4,p+normal*8,2,Silver);
            }
            Plate(tip-barrel*9,tip+barrel*2,10,10,Coal,Silver);
            L(tip+barrel*2-normal*7,tip+barrel*2+normal*7,3,Black);
            L(tip+barrel*2-normal*4,tip+barrel*2+normal*4,1.9f,Alpha(White,.27f+anticipate+recoil));
            Quad(hub+V(-24,-7),hub+V(-20,13),hub+V(20,11),hub+V(31,-8),Steel);
            L(hub+V(-20,13),hub+V(20,11),2,Silver);
            Plate(hub-V(22,0),hub+V(28,0),11,7,Coal,Silver);
            Disk(hub,13,Black);Disk(hub,10,Steel);D(hub,7,Silver);D(hub,4,Coal);
            L(hub+V(13,1),hub+V(27,2),6,Black);
            L(hub+V(14,1),hub+V(26,2),3,Eye);
            L(hub+V(20,1),hub+V(25,2),1.1f,White);
            for(int j=0;j<3;j++) L(hub+V(-20+4*j,-3),hub+V(-22+4*j,3),1.5f,Rim);
        }

        void Mantis()
        {
            var hip=V(-3+attack*5-3*brace,28-bend);
            var chest=hip+V(7+lean+attack*7-anticipate*6,21+idle*1.8f-follow*3);
            for (int s=-1;s<=1;s+=2)
            {
                var foot=V(24*s,1);
                var knee=hip+V(16*s,s*8-1);
                Plate(hip,knee,4,4,Steel,Silver);
                Plate(knee,foot,4,1.3f,Coal,Silver);
                D(knee,5,Silver);D(knee,3,Black);
                Tri(foot+V(-3,0),foot+V(3,5),foot+V(11,-1),Rim);
                Vector2 fin=chest+V(-34+s*6,21+s*11+anticipate*7-attack*20);
                Tri(chest-V(8,10),chest+V(-5,6),fin,Steel);
                L(chest+V(-6,4),fin,1.65f,Silver);
            }
            Plate(hip,chest,6,10,Coal,Silver);
            D(chest,10,Black);D(chest,7,Rim);D(chest,6,Steel);
            Vector2 head=chest+V(7,11);
            Tri(head+V(-11,9),head+V(22,-3),head-V(6,10),Coal);
            Tri(head+V(-11,9),head+V(22,-3),head-V(1,-1),Silver);
            L(head+V(-9,8),head+V(3,18),2,Rim);
            L(head+V(3,-3),head+V(14,-2),2.8f,Eye);
            for (int s=-1;s<=1;s+=2)
            {
                float cut=attack*(s==1?1:launch);
                var elbow=chest+V(s*9-7*anticipate,-7+s*3-follow*2);
                var wrist=elbow+V(19+cut*5,6+s*6+anticipate*(13+s*4)+cut*5);
                Plate(elbow,wrist,5,3,Steel,Silver);
                D(elbow,5,Black);D(elbow,3,Rim);
                float sweep=s==1?49:33;
                Vector2 claw=Dir(-78+anticipate*(64+s*11)+cut*sweep-follow*17-s*14);
                Vector2 tip=wrist+claw*(28+s*5+cut*3);
                tip.y=Mathf.Max(3,tip.y);
                Strip(wrist,tip,5,0,s==1?Rim:Silver);
                Tri(wrist-claw*8,wrist+V(-7,1),tip,Coal);
                L(wrist+V(3,0),tip,1.6f,White);
                D(wrist,4.2f,Black);D(wrist,2.6f,Silver);
            }
        }

        void Regent(Unit u)
        {
            bool awakened=u.Hp*2<=u.Max;
            var core=V(-hurt*6+attack*4-brace*3,53+idle*2-anticipate*3-3*brace-3*follow-hurt*2);
            var mask=core+V(4,24);
            // Hinged lamellae open in a fan. Negative space separates the six blades.
            for(int s=-1;s<=1;s+=2)
            {
                for (int j=0;j<3;j++)
                {
                    var hinge=core+V(13*s,7-j*9);
                    float fan=anticipate+brace*(.5f-.13f*j);
                    float angle=45-j*34+fan*(10-j*3)-attack*(14-j*3)+follow*(4-j*3)+idle*2;
                    var d=Dir(angle); d.x*=s;
                    var tip=hinge+d*(46+7*(2-j)+anticipate*5+(awakened?5:0)+(ultimate?brace*4:0));
                    var edge=tip+V(-12*s,-16);
                    var baseEdge=hinge-V(0,10);
                    Quad(hinge,tip,edge,baseEdge,Black);
                    Tri(hinge,tip,edge,Steel);
                    L(hinge,tip,1.6f,Silver);
                    L(tip,edge,1.8f,Rim);
                    L(Vector2.Lerp(hinge,edge,.4f),edge,2.2f,awakened?Rim:Silver);
                    var inset=Vector2.Lerp(hinge,tip,.57f);
                    L(inset-V(0,3),Vector2.Lerp(hinge,tip,.87f)-V(0,3),2,awakened?Eye:Coal);
                    if(awakened)L(inset,tip,2.3f,White);
                    if(ultimate)L(hinge,inset,2,Alpha(Eye,Mathf.Clamp01(brace*(1.6f-j*.3f))));
                }
                var shin=V(s*13,9);
                Plate(core+V(6*s,-6),shin,9,3,Black,Steel);
                Tri(shin+V(4*s,4),shin+V(-5*s,1),shin+V(3*s,-8),Silver);
                Quad(core,core+V(18*s,0),core+V(30*s,-29),core+V(11*s,-36),Coal);
                L(core+V(11*s,-34),core+V(28*s,-28),2,Silver);
                L(core+V(12*s,-27),core+V(25*s,-22),2,Steel);
            }
            D(core,26,Black);D(core,21,Steel);D(core,15,Coal);D(core,10,Silver);D(core,7,Black);
            D(core,3+3*anticipate,White);
            Quad(mask+V(-16,11),mask+V(11,13),mask+V(17,-2),mask+V(2,-18),Black);
            Tri(mask+V(-16,11),mask+V(2,-18),mask+V(-13,-7),Coal);
            for (int s=-1;s<=1;s+=2)
            {
                Vector2 horn=mask+V(29*s,33+anticipate*5);
                Tri(mask+V(0,1),mask+V(18*s,6),horn+V(2*s,2),Black);
                Tri(mask+V(0,2),mask+V(15*s,8),horn,Silver);
                L(mask+V(3*s,5),horn,1.9f,White);
                L(mask+V(13*s,9),mask+V(22*s,22),1.8f,awakened?Eye:Steel);
                L(mask+V(4*s,-12),mask+V(13*s,-6),2,Silver);
                Tri(mask+V(3,-3),mask+V(11*s+3,1),mask+V(10*s+3,-4),Eye);
            }
            D(mask+V(2,9),9,Rim);D(mask+V(2,9),6,Steel);D(mask+V(2,9),3,White);
            var fist=core+V(18+attack*10-brace*7,-11+anticipate*6+(downstroke?brace*8:0));
            Plate(core-V(12,-8),fist,10,6,Coal,Silver);
            D(core-V(12,-8),9,Black);D(core-V(12,-8),5,Silver);
            Vector2 blade=Dir(70+anticipate*(downstroke?32:59)-attack*(downstroke?99:78)-follow*5);
            var n=Vector2.Perpendicular(blade);
            Strip(fist,fist+blade*57,6,0,Black);
            Strip(fist,fist+blade*57,3.7f,0,Rim);
            L(fist-n*3,fist+blade*57,1.7f,White);
            if(awakened||anticipate>.4f)L(fist+blade*8,fist+blade*45,1.65f,Eye);
            L(fist-n*10,fist+n*10,3,Silver);
            D(fist,7,Coal);D(fist,3,White);
        }
    }
}
