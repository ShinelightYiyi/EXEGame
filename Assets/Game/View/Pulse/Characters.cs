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
        bool reduced,cutting;
        Color accent,armor,under;
        // The model removes resolved attacks on the contact tick. Retain the last
        // scheduled tick, including when one render frame spans several logic steps.
        readonly Unit[] owners=new Unit[32];
        readonly int[] scheduled=new int[32],lastContact=new int[32],castStart=new int[32];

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
            ink.Ellipse(feet+V(0,1),31*scale*body,7*scale*body,Alpha(Black,.45f));
            ink.Ellipse(feet,21*scale*body,4*scale*body,Alpha(Black,.67f));
            Pose(f,u);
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
            if (u.Shield>0 || u.Guarding) Barrier(u.Shield>0,boss,u.Guarding);
        }

        void Pose(Fight f,Unit u)
        {
            int tick=f.Tick, i=u.Id&31;
            if (owners[i]!=u || castStart[i]!=u.ActionStart)
            {
                owners[i]=u;castStart[i]=u.ActionStart;
                scheduled[i]=lastContact[i]=-10000;
            }
            if (scheduled[i]>lastContact[i] && scheduled[i]<=tick) lastContact[i]=scheduled[i];
            int nearest=int.MaxValue;
            foreach (var h in f.Pending)
            {
                if (h.Owner!=u || h.Cast.Start!=u.ActionStart || h.At>=nearest) continue;
                // Once deployed, the floating gun performs its own attacks.
                if (h.Attack && h.Cast.Skill?.beats[0].effect==Effect.Summon) continue;
                if (h.Attack || h.Beat.effect==Effect.Shield || h.Beat.effect==Effect.Summon)
                    nearest=h.At;
            }
            if (nearest!=int.MaxValue) scheduled[i]=nearest;
            int contact=scheduled[i];
            bool blade=u.Action==Act.Blade;
            if (blade) contact=u.ActionStart+f.Rules.bladeTicks[Mathf.Clamp(u.Variant,0,2)];
            if (u.Action==Act.Shot) contact=u.ActionStart+f.Rules.shotTicks;
            if (u.Action==Act.Idle || u.Action==Act.Guard) contact=-10000;
            if (contact<0 && (u.Action==Act.Left || u.Action==Act.Right || u.Action==Act.Finish))
                contact=u.ActionStart+Mathf.Max(2,(u.ActionEnd-u.ActionStart)*2/3);
            int since=tick-contact;
            if (since<0 && tick-lastContact[i]<9) since=tick-lastContact[i];
            cutting=since<0;
            float hold=blade && u.Variant==2?5:2;
            float recovery=Mathf.Clamp(u.ActionEnd-tick+since-hold,4,14);
            anticipate=contact<0?0:Ease((tick-u.ActionStart+1)/6f)*(1-Ease((since+5)/5f));
            attack=contact<0?0:Ease((since+5)/5f)*(1-Ease((since-hold)/recovery));
            hurt=(1-Ease((tick-u.HitAt)/15f))*(reduced?.24f:1);
            guard=u.Guarding?Ease((tick-u.GuardAt+1)/4f):u.Action==Act.Guard?Ease((u.ActionEnd-tick)/6f):0;
            float movement=u.Moving?Mathf.Sin(Mathf.PI*Mathf.Clamp01((tick-u.Depart)/(float)Mathf.Max(1,u.Arrival-u.Depart))):0;
            stride=reduced?0:movement;
            float direction=Mathf.Sign(Board.X(u.Destination)-Board.X(u.Cell));
            if (Board.X(u.Destination)==Board.X(u.Cell)) direction=.36f;
            lean=stride*direction*(u.Dashing?13:6)-hurt*8+guard*2;
            bend=stride*(u.Dashing?6:3)+anticipate*3+guard*4+hurt*3;
            wind=stride*(u.Dashing?1.6f:.82f)+attack*.65f+anticipate*.3f;
        }

        void Echo(Unit u)
        {
            var d=V(Board.X(u.Destination)-Board.X(u.Cell),Board.Y(u.Cell)-Board.Y(u.Destination)).normalized;
            for (int j=3;j>0;j--)
            {
                Vector2 p=V(0,31)-d*((14+9*stride)*j);
                float a=(.22f-.05f*j)*stride;
                D(p,19-j,Alpha(Blue,a));
                L(p-d*28,p+d*11,2,Alpha(Ice,a));
                L(p-d*19+V(0,13),p+V(0,13),1.5f,Alpha(White,a));
            }
        }
        void Barrier(bool shield,bool boss,bool active)
        {
            Vector2 center=V(0,boss?53:39);
            float radius=(boss?51:39)+(active?guard*4:0);
            Color c=shield?Ice:White;
            float opacity=shield?.78f:.44f+guard*.49f;
            for (int sideIndex=0;sideIndex<(shield?2:1);sideIndex++)
            {
                float sign=sideIndex==0?1:-1;
                var a=center+V(sign*radius*.52f,radius*.81f);
                var b=center+V(sign*radius,radius*.35f);
                var d=center+V(sign*radius,-radius*.35f);
                var e=center+V(sign*radius*.52f,-radius*.81f);
                Quad(a,b,d,e,Alpha(c,.06f+guard*.08f));
                L(a,b,2,Alpha(c,opacity));L(b,d,2+guard*2,Alpha(c,opacity));L(d,e,2,Alpha(c,opacity));
                if (active) D((b+d)*.5f,5*guard,Black);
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
            bool shoot=u.Action==Act.Shot;
            bool sword=u.Action==Act.Blade || u.Action==Act.Finish;
            int stage=u.Action==Act.Finish?2:u.Variant;
            float reach=(sword?1:shoot?-.39f:.42f)*attack;
            var hip=V(reach*6,31-bend);
            var chest=hip+V(lean+3+reach*7-anticipate*4,19+idle*1.2f);
            var head=chest+V(1+.32f*lean,16-guard*2);
            var rear=V(-18-stride*9,2+stride*8);
            var front=V(13+reach*7+stride*5,2);
            Boot(hip-V(4,0),V(-10+reach*3-stride*7,17-bend*.42f),rear,false);
            Boot(hip+V(3,0),V(14+reach*7+stride*4,18-bend*.26f),front,true);
            Scarf(chest+V(-4,7),1);
            // A hard shoulder line contrasts with the split, wind-blown coat.
            var hipTail=hip+V(-21-wind*9,-11+wind*9);
            Tri(chest-V(8,0),hip+V(1,-3),hipTail,under);
            Tri(chest+V(-6,-4),hip-V(3,2),hipTail+V(5,3),Coal);
            L(hipTail,hip-V(4,3),1.7f,accent);
            var off=chest+V(11-attack*22,guard*15-11);
            Plate(chest+V(4,1),off,5,3.5f,Steel,Silver);
            D(off,4,Black);
            Plate(hip,chest,8,11,Coal,under);
            Quad(chest+V(-9,3),chest+V(9,4),chest+V(6,-4),hip+V(-1,3),armor);
            Tri(hip+V(-7,1),chest+V(-6,-1),hip+V(3,2),under);
            L(hip+V(-9,1),hip+V(8,2),4,Black);
            L(hip+V(2,2),hip+V(7,2),2,accent);
            D(chest+V(4,-1),5,Black);D(chest+V(4,-1),3,accent);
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
            if (sword)
            {
                // Alternate the leading shoulder and cutting plane for the three strikes.
                var ready=stage==0?V(-9,-10):stage==1?V(-4,11):V(-14,-6);
                var end=stage==0?V(25,3):stage==1?V(24,-15):V(29,-5);
                float raised=stage==0?-118:stage==1?-236:-169;
                float contact=stage==0?29:stage==1?-381:0;
                wrist=Vector2.Lerp(wrist,chest+ready,cutting?Mathf.Clamp01(anticipate+attack):0);
                wrist=Vector2.Lerp(wrist,chest+end,attack);
                // Keep the wind-up steady through the cutting stroke. On the
                // return, take the short way around instead of rewinding 234°.
                angle=cutting?Mathf.Lerp(Mathf.Lerp(-147,raised,Mathf.Clamp01(anticipate+attack)),contact,attack)
                    :Mathf.LerpAngle(-147,contact,attack);
            }
            else if (shoot || u.Action==Act.Left || u.Action==Act.Right)
                wrist=chest+V(11+9*anticipate+12*attack,-12+13*anticipate+17*attack);
            wrist=Vector2.Lerp(wrist,chest+V(13,4),guard);
            angle=Mathf.Lerp(angle,-278,guard);
            if (shoot)
            {
                var muzzle=wrist+V(21-attack*4,3+attack*2);
                Plate(wrist+V(-2,3),muzzle,4.5f,3,Steel,White);
                L(wrist+V(6,2),muzzle-V(3,0),1.65f,accent);
                L(muzzle+V(0,3),muzzle-V(0,3),2.4f,White);
            }
            else if (sword || u.Action==Act.Idle || u.Action==Act.Guard)
            {
                var d=Dir(angle);var normal=Vector2.Perpendicular(d);
                var tip=wrist+d*(34+attack*10);
                Strip(wrist-d*7,wrist+d*7,2,2,Black);
                L(wrist+d*5-normal*5,wrist+d*5+normal*5,2,Silver);
                Strip(wrist+d*6,tip,3.2f,.3f,White);
                L(wrist+d*6+normal*2,tip,1.5f,right?Silver:Ice);
            }
            else D(wrist,5+4*attack,White);
            var elbow=(chest+wrist)*.5f+V(-8,-6);
            Plate(chest+V(-5,0),elbow,5,6,Steel,armor);
            Plate(elbow,wrist,7,4,armor,under);
            L(elbow+V(0,3),wrist+V(-3,1),2,Coal);
            D(elbow,4,Black);D(elbow,2,accent);D(wrist,4.7f,Black);
            if (hurt>.1f) L(hip-V(1,0),chest+V(7,0),3,Alpha(White,hurt));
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
            Vector2 c=V(-hurt*6-5*attack,40+idle*3+anticipate*3);
            Thruster(c+V(-12,-12),15); Thruster(c+V(6,-13),11);
            float open=anticipate*7-attack*3;
            for(int s=-1;s<=1;s+=2)
            {
                var tip=c+V(-33+attack*5,s*(22+open+idle*2));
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
            var hub=V(-5-hurt*5-attack*4,32-anticipate*4-attack*3);
            for (int s=-1;s<=1;s+=2)
            {
                Vector2 ankle=V(s*23,5), knee=hub+V(s*17,-9);
                Plate(hub,knee,7,7,Steel,Silver);
                Plate(knee,ankle,7,4,Coal,Rim);
                D(knee,6,Black);D(knee,4,Silver);
                Plate(ankle-V(8,0),ankle+V(10,0),4,4,Steel,Silver);
            }
            Vector2 basePt=hub+V(-5,10);
            var barrel=Dir(26+anticipate*10-attack*11+idle*1.7f);
            var normal=Vector2.Perpendicular(barrel);
            Vector2 tip=basePt+barrel*(49+anticipate*3-attack*8);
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
            L(tip+barrel*2-normal*4,tip+barrel*2+normal*4,1.9f,Alpha(White,.27f+anticipate));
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
            var hip=V(-3+attack*5,28-bend);
            var chest=hip+V(7+lean+attack*7-anticipate*7,21+idle*1.8f);
            for (int s=-1;s<=1;s+=2)
            {
                var foot=V(24*s,2);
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
                var elbow=chest+V(s*9-7*anticipate,-7+s*3);
                var wrist=elbow+V(19+attack*7,6+s*6+anticipate*16);
                Plate(elbow,wrist,5,3,Steel,Silver);
                D(elbow,5,Black);D(elbow,3,Rim);
                Vector2 claw=Dir(-78+anticipate*55-attack*39-s*14);
                Vector2 tip=wrist+claw*(28+s*5+attack*6);
                Strip(wrist,tip,5,0,s==1?Rim:Silver);
                Tri(wrist-claw*8,wrist+V(-7,1),tip,Coal);
                L(wrist+V(3,0),tip,1.6f,White);
                D(wrist,4.2f,Black);D(wrist,2.6f,Silver);
            }
        }

        void Regent(Unit u)
        {
            bool awakened=u.Hp*2<=u.Max;
            var core=V(-hurt*6+attack*3,53+idle*2-anticipate*4);
            var mask=core+V(4,24);
            // Hinged lamellae open in a fan. Negative space separates the six blades.
            for(int s=-1;s<=1;s+=2)
            {
                for (int j=0;j<3;j++)
                {
                    var hinge=core+V(13*s,7-j*9);
                    float angle=45-j*34+anticipate*12-attack*13+idle*2;
                    var d=Dir(angle); d.x*=s;
                    var tip=hinge+d*(46+7*(2-j)+anticipate*7+(awakened?5:0));
                    var edge=tip+V(-12*s,-16);
                    var baseEdge=hinge-V(0,10);
                    Quad(hinge,tip,edge,baseEdge,Black);
                    Tri(hinge,tip,edge,Steel);
                    L(hinge,tip,1.6f,Silver);
                    L(tip,edge,1.8f,Rim);
                    L(Vector2.Lerp(hinge,edge,.4f),edge,2.2f,awakened?Rim:Silver);
                    var inset=Vector2.Lerp(hinge,tip,.57f);
                    L(inset-V(0,3),Vector2.Lerp(hinge,tip,.87f)-V(0,3),2,awakened?Eye:Coal);
                    if (awakened) L(inset,tip,2.3f,White);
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
            var fist=core+V(18+attack*14,-11+anticipate*7);
            Plate(core-V(12,-8),fist,10,6,Coal,Silver);
            D(core-V(12,-8),9,Black);D(core-V(12,-8),5,Silver);
            Vector2 blade=Dir(70+anticipate*59-attack*89);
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
