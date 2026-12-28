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
        bool reduced,blade,shoot,ultimate,downstroke,carryIn,carryOut;
        float bridge,repel;
        float aimLoad,railLoad,splitLoad,compression;
        bool CloseUp=>size>=1.4f;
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

        internal void Prime(Fight f)
        {
            cancelled.Clear();
            System.Array.Clear(history,0,history.Length);
            foreach(var u in f.Units)
                history[u.Id&31]=new History{Owner=u,Tick=f.Tick,HitAt=-1000,ParryAt=-1000,
                    ShieldAt=-1000,PerfectCount=u.Stats.Perfect,Lost=u.Stats.Lost,Shield=u.Shield};
        }

        // Incoming ticks may be batched by a recovering connection or a
        // replay seek. Observe impacts even if this tick has no rendered frame.
        internal void ObserveContact(Unit u,Notice e)
        {
            ref var h=ref history[u.Id&31];
            if(h.Owner!=u)return;
            if(e.Kind==PulseEvent.Perfect){h.PerfectCount=u.Stats.Perfect;h.ParryAt=e.Tick;}
            if(e.Kind==PulseEvent.Shield){h.Shield=u.Shield;h.ShieldAt=e.Tick;}
            if(e.Kind!=PulseEvent.Damage||h.HitAt==e.Tick)return;
            int lost=Mathf.Max(0,u.Stats.Lost-h.Lost);
            h.HitAt=e.Tick;h.Lost=u.Stats.Lost;
            h.Impact=u.LastHit!=e.Tick?.21f:Mathf.Clamp(.49f+lost*.035f,.68f,1.38f);
        }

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

        float hitLight;
        public void Draw(Fight f,Unit u,Vector2 feet,bool right,float time,float scale,bool reduced,ImpactMix mix=null)
        {
            if (u==null || !u.Alive || scale<=0) return;
            root=feet;size=scale;side=right?-1:1;this.reduced=reduced;
            this.time=reduced?0:time+u.Id*.53f;
            idle=reduced?0:Mathf.Sin(this.time*4.2f);
            bool boss=u.Enemy!=null && u.Stage==3;
            float body=boss?1.34f:1;
            Pose(f,u,mix);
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

        // Each contact borrows part of its following gap for recovery. Consecutive
        // cuts meet at one ready pose instead of sheathing between the two.
        void ActionPose(Fight f,Unit u,ref History h)
        {
            int age=f.Tick-u.ActionStart, end=u.ActionEnd-u.ActionStart;
            ultimate=u.Action==Act.Finish;
            downstroke=carryIn=carryOut=false;
            bridge=0;
            aimLoad=railLoad=splitLoad=0;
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
                    if(!reduced && u.Enemy!=null && key.effect==Effect.Damage && age>=key.warn && age<contact)
                    {
                        // Preparations depend on the live beat, never the unit's
                        // skill name or slot. Wait for its actual warning tick.
                        float window=Mathf.Max(1,contact-key.warn);
                        float elapsedWarn=age-key.warn;
                        float set=Ease(elapsedWarn/Mathf.Min(15,window*.5f));
                        float tension=set*(.68f+.32f*Ease(elapsedWarn/window));
                        if(key.kind==AttackKind.Basic)aimLoad=tension;
                        else if(key.kind==AttackKind.Red)railLoad=tension;
                        else if(key.kind==AttackKind.White)splitLoad=tension;
                    }
                    if(blade&&!reduced)
                    {
                        carryIn=prior>=0 && (ultimate||past?.cue==Cue.Slash);
                        carryOut=following<u.ActionEnd-u.ActionStart && (ultimate||next?.cue==Cue.Slash);
                    }
                }
            }
            int elapsed=age-contact;
            bool heavy=stage==2||ultimate;
            float lead=Mathf.Min(heavy?9:shoot?4:7,Mathf.Max(1,(contact-begin)*.57f));
            float prep=Ease((age-begin+1)/Mathf.Clamp((contact-begin-lead)*.64f,1,13));
            float load=Ease((elapsed+lead+14)/14f);
            launch=Ease((elapsed+lead)/lead);
            aimLoad*=1-launch;railLoad*=1-launch;splitLoad*=1-launch;
            float tail=Mathf.Max(1,end-contact);
            float hold=Mathf.Min(heavy?4:2,tail*.3f);
            settle=Ease((elapsed-hold)/Mathf.Clamp(tail-hold,1,heavy?17:12));
            anticipate=prep*(.58f+.42f*load)*(1-launch);
            brace=prep*load*(1-launch);
            attack=launch*(1-settle);
            drive=prep*(1-settle);
            if(reduced)return;
            if(ultimate)
            {
                // Continue coiling through a long telegraph. The pressure peaks
                // before launch, so the strike still lands at its authored tick.
                float coil=Ease((age-begin)/Mathf.Max(1,contact-begin-lead));
                drive*=.52f+.48f*coil;
                brace=prep*(.46f*coil+.54f*load)*(1-launch);
                anticipate=prep*(.34f+.28f*coil+.38f*load)*(1-launch);
            }
            bridge=carryOut&&elapsed>=0?settle:carryIn&&elapsed<0?1-drive:0;
            recoil=Ease((elapsed+1)/2f)*(1-Ease((elapsed-1)/Mathf.Min(8,tail)));
            follow=Ease((elapsed+1)/3f)*(1-settle);
        }

        void Pose(Fight f,Unit u,ImpactMix mix)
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
            float length=Mathf.Clamp(f.Book.feel.flash,0,.28f)*Fight.Hz;
            hitLight=length<=0||reduced?0:Mathf.Clamp01(h.Impact*(1-Ease(since/length))*(mix?.Light??1));
            float amplitude=Mathf.Clamp(f.Book.feel.knockback*.2f*(mix?.Recoil??1),0,1.5f);
            hurt=h.Impact*(1-Ease(since/(10+7*h.Impact)))*(reduced?.18f:1)*amplitude;
            compression=0;
            if(!reduced && u.Enemy!=null)
            {
                // Armor recoils before the undercarriage or wings take the load.
                hurt*=.65f+.35f*Ease(since/2.6f);
                compression=amplitude*h.Impact*Ease(since/5f)*(1-Ease((since-5)/(6+7*h.Impact)));
            }
            deflect=reduced||u.HitAt==u.LastHit?0:1-Ease(since/10);
            parry=reduced?0:1-Ease((tick-h.ParryAt)/9f);
            int parryAge=tick-h.ParryAt;
            repel=reduced || (u.Action!=Act.Guard&&u.Action!=Act.Idle) || u.Moving?0:
                Ease((parryAge+1)/4f)*(1-Ease((parryAge-3)/9f));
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
            lean+=bridge*3+repel*2;
            bend+=bridge*1.8f+parry*2.1f+repel*1.2f;
            wind=bridge*.54f+repel*.71f+push*(u.Dashing?1.55f:.77f)+landing*.42f+kinetic*(attack*.49f+follow*.49f+anticipate*.27f);
            Playfield.ShapeBladeMotion(f,u,reduced,ref lean,ref bend,ref wind,ref recoil);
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
            if(CloseUp)
            {
                Quad(ankle+V(-3,2),ankle+V(2,3),ankle+V(6,.5f),ankle+V(-3,.5f),near?Steel:Coal);
                L(ankle+V(-3,3),ankle+V(2,3.7f),1,Silver);
                L(ankle+V(4,2),ankle+V(7,0),1,accent);
                L(Vector2.Lerp(knee,ankle,.29f)-V(1,0),Vector2.Lerp(knee,ankle,.64f)-V(1,0),.8f,Steel);
                L(knee+V(-2,2.6f),knee+V(1,3),.8f,near?armor:Silver);
            }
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
                if(index==0 && i==4)
                    L(p-previous*.46f,q-next*.46f,CloseUp?.82f:1.05f,White);
                if(CloseUp && index==0 && i<=3)
                    Quad(p+previous*.49f,q+next*.49f,q+next,p+previous,Alpha(Black,.18f));
                previous=next;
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
            float rest=footwork*(1-Mathf.Clamp01(drive+bridge+guard+stride+parry+repel+hurt));
            float breath=rest*Mathf.Sin(time*4.2f-.73f);
            bool low=downstroke||stage==1;
            float cut=blade?footwork*attack:0;
            float weight=footwork*(reach*6-load-hurt*2-parry*1.5f+repel*3+bridge*2+cut*(heavy?2:0));
            var hip=V(weight,31-bend+cut*(low?-3:heavy?-1:1.5f));
            var chest=hip+V(lean+3+footwork*(reach*7-anticipate*4-recoil*(shoot?4:0))+breath*.45f,
                19+idle*1.2f+cut*(low?-1.5f:heavy?-1:1));
            var head=chest+V(1+.26f*lean+cut*1.7f,16-guard*2-footwork*(brace+hurt)-breath*.49f);
            float step=blade?footwork*Mathf.Sin(Mathf.PI*launch)*4:0;
            float reset=blade?footwork*Mathf.Sin(Mathf.PI*settle)*2:0;
            var rear=V(-18-stride*8,2+rearLift*(u.Dashing?12:8));
            var front=V(13+footwork*reach*7+cut*(heavy?3:0)+stride*5+bridge*4,2+frontLift*8+step+reset);
            Boot(hip-V(4,0),V(-10+weight*.46f-stride*7,17-bend*.42f+rearLift*4),rear,false);
            Boot(hip+V(3,0),V(14+weight*.65f+footwork*reach*3+stride*4,18-bend*.26f+frontLift*5),front,true);
            Scarf(chest+V(-4,7),1);
            // A hard shoulder line contrasts with the split, wind-blown coat.
            var hipTail=hip+V(-21-wind*9,-11+wind*9);
            Tri(chest-V(8,0),hip+V(1,-3),hipTail,under);
            Tri(chest+V(-6,-4),hip-V(3,2),hipTail+V(5,3),Coal);
            L(hipTail,hip-V(4,3),1.7f,accent);
            var off=chest+V(11-attack*22+brace*3-cut*12+repel*3,guard*15-11+brace*5+parry*3-cut*(low?3:6));
            Plate(chest+V(4,1),off,5,3.5f,Steel,Silver);
            D(off,4,Black);
            if(CloseUp||cut>.35f)D(off,2,Steel);
            Plate(hip,chest,8,11,Coal,under);
            Quad(chest+V(-9,3),chest+V(9,4),chest+V(6,-4),hip+V(-1,3),armor);
            Tri(hip+V(-7,1),chest+V(-6,-1),hip+V(3,2),under);
            L(hip+V(-9,1),hip+V(8,2),4,Black);
            L(hip+V(2,2),hip+V(7,2),2,accent);
            if(CloseUp)
            {
                var clasp=hip+V(-5,2);
                Quad(clasp+V(-2,1),clasp+V(4,2),clasp+V(3,-2),clasp+V(-3,-2),Steel);
                L(clasp+V(0,-.4f),clasp+V(2,.2f),.9f,Silver);
                L(hipTail+V(4,1),hip-V(7,2),.85f,Silver);
                Tri(chest+V(-1,-3),chest+V(7,-6),hip+V(3,3),Steel);
                L(chest+V(4,-6),hip+V(4,4),.95f,Silver);
            }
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
            if(CloseUp)
            {
                // Facets of the ceramic brow and the inset visor recess.
                Tri(h+V(-13,2),h+V(-3,12),h+V(-6,6),under);
                Tri(h+V(-12,6),h+V(-6,4),h+V(-10,7),armor);
                Quad(h+V(7,9),h+V(14,4),h+V(8,4),h+V(3,6),under);
                L(h+V(-3,7),h+V(3,8.5f),.75f,right?Silver:Rim);
                Tri(h+V(-11,-1),h+V(-15,-5),h+V(-9,-4),under);
                Quad(h+V(4,0),h+V(14,3),h+V(12,-1),h+V(4,-4),Black);
                L(h+V(7,-5),h+V(9,-4.5f),.75f,Steel);
            }
            L(h+V(5,-1),h+V(13,1),2.8f,right?Eye:Ice);
            D(h+V(-6,-2),5,Black);D(h+V(-6,-2),3,accent);
            if(CloseUp)
            {
                L(h+V(6,-.2f),h+V(12,1.3f),.74f,White);
                D(h+V(-6,-2),1.8f,Coal);
                D(h+V(-6,-2),.97f,right?Eye:Ice);
                L(h+V(-10,-.3f),h+V(-7,2.7f),.9f,Silver);
            }
            Scarf(chest+V(-4,6),0);
            Strip(chest+V(-10,7),chest+V(10,6),3,4,accent);
            if(CloseUp)
            {
                Tri(chest+V(-9,7.2f),chest+V(9,2.8f),chest+V(-9,4.3f),Alpha(Black,.2f));
                L(chest+V(-8,9),chest+V(-2,8.6f),1,Alpha(White,.65f));
                L(chest+V(6,7.8f),chest+V(8,7.8f),.8f,White);
            }
            L(chest+V(-2,4),chest+V(6,4),1.3f,right?Silver:Ice);

            var wrist=chest+V(10,-16+breath*.7f);
            float angle=-147+breath*2.6f;
            if(blade)
            {
                var ready=downstroke?V(21,7):stage==0?V(-9,-8):stage==1?V(-10,11):V(-14,-4);
                var end=downstroke?V(24,-15):stage==0?V(25,3):stage==1?V(24,-15):V(29,-5);
                float raised=downstroke?-278:stage==0?-118:stage==1?-228:-169;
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
                    // Both adjoining beats pass through this same orientation.
                    // Keep the blade clear of the face between consecutive strokes.
                    var relay=chest+V(22,3);
                    const float relayAngle=54;
                    var start=Vector2.Lerp(carryIn&&launch<1?relay:wrist,chest+ready,drive);
                    var contactHand=chest+end+V(2*follow,turn*follow*2);
                    float target=contact<-300?contact+360:contact;
                    if(carryOut && launch>=1)
                    {
                        wrist=Vector2.Lerp(contactHand,relay,settle);
                        angle=Mathf.Lerp(target+release,relayAngle,settle);
                    }
                    else
                    {
                        wrist=Vector2.Lerp(start,contactHand,attack)+V(sweep*5,sweep*(low?1:heavy?8:11));
                        float from=carryIn?relayAngle-360:-147;
                        angle=launch<1?Mathf.Lerp(Mathf.Lerp(from,raised,drive),contact,launch)
                            :Mathf.Lerp(-147,target+release,attack);
                    }
                }
            }
            else if(shoot)
                wrist=Vector2.Lerp(wrist,chest+V(24-5*recoil,1+4*recoil),drive);
            else if(u.Action==Act.Left||u.Action==Act.Right)
                wrist=Vector2.Lerp(wrist,chest+V(13+10*attack,-4+10*anticipate+9*attack),drive);
            if(repel>0)
            {
                // The counterturn can overlap idle, but never extends the guard
                // surface. A fresh attack cancels this gesture in Pose().
                float cover=1-(1-guard)*(1-repel);
                wrist=Vector2.Lerp(wrist,chest+V(16+repel*8,2-8*repel),cover);
                angle=Mathf.Lerp(angle,72-repel*46,cover);
            }
            else
            {
                wrist=Vector2.Lerp(wrist,chest+V(16,2),guard);
                angle=Mathf.Lerp(angle,-288,guard);
            }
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
                if(guard>0 && repel==0 && !reduced)
                    length*=1-.7f*Mathf.Sin(guard*Mathf.PI);
                if(d.y<-.01f)length=Mathf.Min(length,(wrist.y-3)/-d.y);
                if(d.y>.01f)length=Mathf.Min(length,(95-wrist.y)/d.y);
                var tip=wrist+d*Mathf.Max(8,length);
                if(!reduced&&blade&&d.x>-.32f)
                {
                    float sweep=Mathf.Sin(launch*Mathf.PI);
                    float glint=.83f*sweep+.34f*recoil+.15f*follow;
                    if(glint>.12f)EdgeTrail(wrist,tip,angle,low?1:-1,glint,right?Rim:accent);
                }
                else if(repel>.05f)
                    EdgeTrail(wrist,tip,angle,1,repel*.66f,right?Rim:accent);
                Strip(wrist-d*7,wrist+d*7,2,2,Black);
                L(wrist+d*5-normal*5,wrist+d*5+normal*5,2,Silver);
                Strip(wrist+d*6,tip,3.2f,.3f,White);
                L(wrist+d*6+normal*2,tip,1.5f,right?Silver:Ice);
                if(ultimate||parry>0)L(wrist+d*9,tip,1.6f,Alpha(accent,ultimate?.38f+.55f*brace:parry));
                if(CloseUp)
                {
                    L(wrist+d*5-normal*4,wrist+d*5+normal*4,1,accent);
                    Tri(wrist+d*9-normal*2,wrist+d*10,tip,under);
                    L(wrist+d*9+normal*.3f,Vector2.Lerp(wrist,tip,.68f),.75f,accent);
                    L(wrist-d*7-normal*1.3f,wrist-d*7+normal*1.3f,1,Silver);
                }
            }
            else D(wrist,5+4*attack,White);
            var elbow=(chest+wrist)*.5f+V(-8+cut*3+repel*2,-6-cut*2-brace*2);
            Plate(chest+V(-5,0),elbow,5,6,Steel,armor);
            Plate(elbow,wrist,7,4,armor,under);
            var forearm=(wrist-elbow).normalized;
            var rail=Vector2.Perpendicular(forearm);
            L(elbow+rail*3,wrist+rail-forearm*3,2,Coal);
            D(elbow,4,Black);D(elbow,2,accent);D(wrist,4.7f,Black);
            if(CloseUp)
            {
                var cuff=wrist-forearm*5;
                L(cuff-rail*2.7f,cuff+rail*2.7f,1.55f,Steel);
                L(cuff-rail*1.8f,cuff+rail*.75f,1,accent);
                L(elbow+rail*4,Vector2.Lerp(elbow,wrist,.47f)+rail*3,1.15f,Silver);
                D(wrist,2.5f,Steel);D(wrist,1,accent);
                var shoulder=chest+V(-5,0);
                var mark=Vector2.Lerp(shoulder,elbow,.38f);
                L(mark-V(2,0),mark+V(1,1),.9f,Silver);
                L(mark-V(2,2),mark+V(1,-1),.9f,accent);
            }
            if(hitLight>.01f)L(hip-V(1,0),chest+V(7,0),3,Alpha(White,hitLight));
        }

        // A short tapered arc at the weapon edge. This never reaches beyond
        // the weapon's radius and is independent of the hit-path renderer.
        void EdgeTrail(Vector2 wrist,Vector2 tip,float angle,int sign,float strength,Color tint)
        {
            var last=tip;
            var inside=Vector2.Lerp(wrist,tip,.65f);
            float reach=(tip-wrist).magnitude;
            for(int i=1;i<=5;i++)
            {
                float t=i*.2f;
                var d=Dir(angle+sign*t*(19+strength*27));
                var next=wrist+d*(reach*(1-.15f*t));
                next.y=Mathf.Clamp(next.y,3,95);
                var inner=Vector2.Lerp(wrist,next,.65f+.35f*t);
                float a=(1.15f-t)*strength;
                Quad(last,next,inner,inside,Alpha(tint,.37f*a));
                L(last,next,1.1f,Alpha(tint,.93f*a));
                last=next;inside=inner;
            }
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
            float plume=Mathf.Min(p.y-3,length+j);
            Tri(p-V(4,0),p+V(4,0),p-V(0,plume),Alpha(Silver,.54f));
            Tri(p-V(2,0),p+V(2,0),p-V(0,Mathf.Min(plume*.82f,length*.56f+j)),Rim);
            L(p-V(5,0),p+V(5,0),3,Black);
        }

        void Scout()
        {
            Vector2 c=V(-hurt*6-3*attack-5*recoil+brace*3+3*aimLoad-3*railLoad,
                40+idle*3+anticipate*3-recoil*3+hurt*3-compression*6+splitLoad*4);
            Thruster(c+V(-12,-12),15+recoil*4+compression*3);
            Thruster(c+V(6,-13),11+follow*3);
            float open=anticipate*6+brace*3-attack*3-recoil*3-12*aimLoad+6*splitLoad;
            for(int s=-1;s<=1;s+=2)
            {
                // Swept stabilizers tuck into line for a shot and stand upright
                // for a ground strike. The two halves counter-rotate on recoil.
                var hinge=c+V(-14,8*s);
                var tip=c+V(-35+attack*5-brace*3+splitLoad*15+compression*4,
                    s*(22+open+idle*2)+hurt*6-compression*3);
                tip.y=Mathf.Max(4,tip.y);
                var heel=tip+V(3,-10*s);
                Quad(hinge,tip,heel,hinge-V(2,6*s),Black);
                Tri(hinge,tip,heel,Steel);
                L(hinge,tip,1.6f,Silver);
                L(tip,Vector2.Lerp(tip,heel,.6f),2.3f,White);
                if(CloseUp)
                {
                    L(Vector2.Lerp(hinge,tip,.32f),Vector2.Lerp(hinge,tip,.64f),1.6f,Rim);
                    Tri(heel,Vector2.Lerp(heel,tip,.48f),Vector2.Lerp(hinge,heel,.55f),Coal);
                }
            }
            D(c,25,Black);
            Quad(c+V(-22,5),c+V(-3,20),c+V(21,10),c+V(29,0),Steel);
            Tri(c+V(-22,5),c+V(0,13),c+V(24,6),Silver);
            Tri(c+V(-21,-5),c+V(16,-15),c+V(25,2),Coal);
            L(c+V(-6,18),c+V(16,12),1.7f,Rim);
            L(c+V(-13,-12),c+V(4,-19),1.9f,Silver);
            Disk(c+V(5,0),14,Black);
            Disk(c+V(5,0),11,Steel);
            Iris(c+V(8+anticipate+aimLoad*2,0),9+anticipate+splitLoad);
            for(int s=-1;s<=1;s+=2)
            {
                var leading=c+V(26+aimLoad*4,6*s);
                var hood=c+V(8,(13+railLoad*4+splitLoad*3)*s);
                Tri(hood,leading,c+V(11,6*s),Coal);
                L(hood,leading,3.2f,Black);
                L(hood,leading,1.55f,Silver);
                if(railLoad>0)L(hood,Vector2.Lerp(hood,leading,.66f),2,Alpha(Eye,railLoad));
            }
            if(CloseUp)
            {
                Tri(c+V(-14,6),c+V(-4,13),c+V(1,9),Coal);
                L(c+V(-16,-7),c+V(-9,-12),1.4f,Rim);
                D(c+V(-10,2),3,Black);D(c+V(-10,2),1.6f,Silver);
                L(c+V(-8,-4),c+V(-5,-6),1,Silver);
            }
            L(c+V(-21,-3),c+V(-13,-3),2,Rim);
            L(c+V(-21,1),c+V(-14,1),2,Silver);
            if(hitLight>.01f)L(c+V(-6,18),c+V(16,12),2.2f,Alpha(White,hitLight));
        }

        void Cannon()
        {
            var hub=V(-5-hurt*5-attack*2-recoil*5-railLoad*3+aimLoad*2,
                32-anticipate*3-brace*3-follow*5-railLoad*4-compression*5);
            for (int s=-1;s<=1;s+=2)
            {
                Vector2 ankle=V(s*23,5), knee=hub+V(s*(17+brace*4+follow*3+railLoad*4+compression*3),-9);
                knee.y=Mathf.Max(11,knee.y);
                Plate(hub,knee,7,7,Steel,Silver);
                Plate(knee,ankle,7,4,Coal,Rim);
                D(knee,6,Black);D(knee,4,Silver);
                Plate(ankle-V(8,0),ankle+V(10,0),4,4,Steel,Silver);
                L(ankle+V(-7,-2),ankle+V(10,-2),1.6f,Black);
                if(CloseUp)
                {
                    L(ankle-V(5,-2),ankle+V(-1,2),1,Rim);
                    L(ankle+V(4,2),ankle+V(6,0),1.4f,Coal);
                }
            }
            Vector2 basePt=hub+V(-5,11+2*railLoad);
            var barrel=Dir(26+anticipate*9-brace*12-attack*14+recoil*7+hurt*11-compression*7+
                idle*1.7f-19*aimLoad+12*railLoad+20*splitLoad);
            var normal=Vector2.Perpendicular(barrel);
            Vector2 tip=basePt+barrel*(49+anticipate*4-recoil*8+aimLoad*5-railLoad*7-hurt*3);
            Plate(basePt,tip,11,8,Steel,Rim);
            L(basePt+normal*4,tip+normal*4,3,Black);
            for(int j=0;j<3;j++)
            {
                Vector2 p=basePt+barrel*(16+j*6);
                L(p-normal*9,p+normal*9,3,Black);
                L(p+normal*4,p+normal*8,2,Silver);
            }
            Plate(tip-barrel*9,tip+barrel*2,10,10,Coal,Silver);
            // The heavy shot opens two independent rails while the telescoping
            // inner barrel retracts. The pointed muzzle stays inside the cell.
            for(int s=-1;s<=1;s+=2)
            {
                var a=tip-barrel*18+normal*(s*8);
                var b=tip+barrel*(4+railLoad*8)+normal*(s*(8+railLoad*6));
                L(a,b,4.2f,Black);
                L(a,b,2.1f,Silver);
                if(railLoad>0)L(Vector2.Lerp(a,b,.25f),b,2.3f,Alpha(Eye,railLoad));
                if(CloseUp)
                {
                    L(a-barrel*7,a-barrel,1.7f,Rim);
                    L(b-barrel*4,b,1.2f,White);
                }
            }
            L(tip+barrel*2-normal*7,tip+barrel*2+normal*7,3,Black);
            L(tip+barrel*2-normal*4,tip+barrel*2+normal*4,1.9f,Alpha(White,.27f+anticipate+recoil));
            Quad(hub+V(-24,-7),hub+V(-20,13),hub+V(20,11),hub+V(31,-8),Steel);
            L(hub+V(-20,13),hub+V(20,11),2,Silver);
            Plate(hub-V(22,0),hub+V(28,0),11,7,Coal,Silver);
            Disk(hub,13,Black);Disk(hub,10,Steel);D(hub,7,Silver);D(hub,4,Coal);
            var key=barrel*(5+railLoad*2);
            L(hub-key,hub+key,1.8f,Rim);
            if(CloseUp)
            {
                L(hub+V(-18,8),hub+V(-8,9),1,White);
                L(hub+V(16,-4),hub+V(25,-5),1,Silver);
                D(hub,2,Black);
                L(tip-barrel*6-normal*4,tip-barrel*6+normal*4,1.4f,Steel);
            }
            L(hub+V(13,1),hub+V(27,2),6,Black);
            L(hub+V(14,1),hub+V(26,2),3,Eye);
            L(hub+V(20,1),hub+V(25,2),1.1f,White);
            for(int j=0;j<3;j++) L(hub+V(-20+4*j,-3),hub+V(-22+4*j,3),1.5f,Rim);
            if(hitLight>.01f)L(hub+V(-20,13),hub+V(20,11),3,Alpha(White,hitLight));
        }

        void Mantis()
        {
            var hip=V(-3+attack*5-3*brace-4*aimLoad-4*railLoad-2*hurt,28-bend-3*aimLoad-2*railLoad-4*compression);
            var chest=hip+V(7+lean+attack*7-anticipate*6+aimLoad*4,21+idle*1.8f-follow*3+3*splitLoad);
            for (int s=-1;s<=1;s+=2)
            {
                var foot=V(24*s,1);
                var knee=hip+V((16+compression*3+railLoad*3)*s,s*8-1+compression*3);
                Plate(hip,knee,4,4,Steel,Silver);
                Plate(knee,foot,4,1.3f,Coal,Silver);
                D(knee,5,Silver);D(knee,3,Black);
                Tri(foot+V(-3,0),foot+V(3,5),foot+V(11,-1),Rim);
                if(CloseUp)
                {
                    D(knee,1.6f,Silver);
                    var bracePt=Vector2.Lerp(knee,foot,.55f);
                    L(knee+V(2,0),bracePt+V(1,0),1.1f,Steel);
                    L(foot+V(1,2),foot+V(6,1),1.2f,Silver);
                }
                Vector2 fin=chest+V(-34+s*6-compression*3,21+s*11+anticipate*7-attack*20-
                    aimLoad*12-splitLoad*19-hurt*7+compression*4);
                Tri(chest-V(8,10),chest+V(-5,6),fin,Steel);
                L(chest+V(-6,4),fin,1.65f,Silver);
                if(CloseUp)L(Vector2.Lerp(chest,fin,.46f),Vector2.Lerp(chest,fin,.69f),1.8f,Rim);
            }
            Plate(hip,chest,6,10,Coal,Silver);
            D(chest,10,Black);D(chest,7,Rim);D(chest,6,Steel);
            // The far sickle folds across the hip for a basic cut. A locked
            // column raises both blades. Paint the head last to retain the eye.
            for(int s=-1;s<=1;s+=2)
            {
                bool near=s==1;
                float cut=attack*(near?1:launch);
                var elbow=chest+V(10*s-7*anticipate-aimLoad*4-hurt*4,-9+s*3-follow*2+splitLoad*8-railLoad*3);
                var wrist=elbow+V(20+cut*4+aimLoad*(near?0:-3)-splitLoad*(near?7:13),
                    5+s*4+anticipate*(10+s*3)+cut*5+aimLoad*(near?3:-15)+splitLoad*10+railLoad*s*9);
                var shoulder=chest+V(s*4,-1);
                L(shoulder,elbow,6,Black);
                L(shoulder,elbow,3,Steel);
                Plate(elbow,wrist,5,3,Steel,Silver);
                D(elbow,5,Black);D(elbow,2.7f,Rim);
                float sweep=near?49:33;
                float angle=-78+anticipate*(64+s*11)+cut*sweep-follow*17-s*14+
                    aimLoad*(near?14:-73)+splitLoad*(near?72:144)+railLoad*(near?18:-9)+compression*12;
                var d=Dir(angle);
                var n=Vector2.Perpendicular(d);
                float length=near?34:27;
                var hook=wrist+d*(length*.64f)+n*3;
                var tip=wrist+d*length-n*4;
                hook.y=Mathf.Clamp(hook.y,5,89);
                tip.y=Mathf.Clamp(tip.y,3,93);
                tip.x=Mathf.Min(65,tip.x);
                var spine=hook+n*3;
                var edge=hook-n*3;
                Quad(wrist+n*5,spine,edge,wrist-n*3,Coal);
                Tri(spine,tip,edge,near?Rim:Silver);
                L(wrist+n*4,spine,2.4f,near?Rim:Silver);
                L(spine,tip,1.65f,White);
                if(railLoad>0)L(wrist,hook,1.9f,Alpha(Eye,railLoad));
                D(wrist,5,Black);D(wrist,2.8f,Silver);
                if(CloseUp)
                {
                    D(wrist,1.4f,Coal);
                    L(Vector2.Lerp(elbow,wrist,.27f),Vector2.Lerp(elbow,wrist,.64f),1.35f,Rim);
                    L(spine,edge,1.1f,Steel);
                }
            }
            Vector2 head=chest+V(7+aimLoad*3-hurt*3,11+splitLoad*3-compression*2);
            Tri(head+V(-11,9),head+V(22,-3),head-V(6,10),Coal);
            Tri(head+V(-11,9),head+V(22,-3),head-V(1,-1),Silver);
            Tri(head+V(-9,8),head+V(7,3),head+V(13,-1),Steel);
            L(head+V(-9,8),head+V(3,18),2,Rim);
            L(head+V(1,-3),head+V(16,-2),5,Black);
            L(head+V(2,-3),head+V(15,-2),2.9f,Eye);
            if(hitLight>.01f)L(head+V(-11,9),head+V(22,-3),2.8f,Alpha(White,hitLight));
            if(CloseUp)
            {
                D(head+V(-4,-1),2,Steel);
                L(head+V(10,-2),head+V(14,-1.7f),1,Rim);
                L(head+V(-4,-7),head+V(1,-6),1,Silver);
            }
        }

        void Regent(Unit u)
        {
            bool awakened=u.Hp*2<=u.Max;
            var core=V(-hurt*6+attack*4-brace*3+aimLoad*2,53+idle*2-anticipate*3-3*brace-3*follow-hurt*2-compression*3);
            var mask=core+V(4+attack*1.7f-hurt*2,24-2*brace+bridge*1.5f-compression);
            // Hinged lamellae open in a fan. Negative space separates the six blades.
            for(int s=-1;s<=1;s+=2)
            {
                for (int j=0;j<3;j++)
                {
                    var hinge=core+V(13*s,7-j*9);
                    float hingeLoad=Ease((brace-.11f*j)/.78f);
                    float fan=anticipate+hingeLoad*(.5f-.13f*j)+bridge*.32f;
                    float release=attack*Ease((launch-.14f*j)/.65f);
                    float flutter=reduced?0:Mathf.Sin(time*3.1f-.85f*j)*1.6f;
                    float angle=45-j*34+fan*(10-j*3)-release*(14-j*3)+follow*(4-j*3)+flutter
                        +railLoad*(j==0?7:j==1?-15:-9)+aimLoad*(j-1)*9+splitLoad*7
                        +s*(hurt*5-compression*6);
                    var d=Dir(angle); d.x*=s;
                    var tip=hinge+d*(46+7*(2-j)+anticipate*5+(awakened?5:0)+(ultimate?hingeLoad*4:0)-release*3);
                    tip.y=Mathf.Min(116,tip.y);
                    var edge=tip+V(-12*s,-16);
                    edge.y=Mathf.Max(4,edge.y);
                    var baseEdge=hinge-V(0,10);
                    Quad(hinge,tip,edge,baseEdge,Black);
                    Tri(hinge,tip,edge,Steel);
                    L(hinge,tip,1.6f,Silver);
                    L(tip,edge,1.8f,Rim);
                    L(Vector2.Lerp(hinge,edge,.4f),edge,2.2f,awakened?Rim:Silver);
                    var inset=Vector2.Lerp(hinge,tip,.57f);
                    L(inset-V(0,3),Vector2.Lerp(hinge,tip,.87f)-V(0,3),2,awakened?Eye:Coal);
                    if(awakened)L(inset,tip,2.3f,White);
                    if(ultimate)L(hinge,inset,2,Alpha(Eye,hingeLoad));
                    if(j==1&&railLoad>0)
                    {
                        var rail=Vector2.Lerp(hinge,tip,.9f);
                        L(inset,rail,4,Black);
                        L(inset,rail,2.2f,Alpha(Eye,railLoad));
                    }
                    if(CloseUp)
                    {
                        var insetEdge=Vector2.Lerp(tip,edge,.49f);
                        Tri(Vector2.Lerp(hinge,tip,.53f),insetEdge,edge,Coal);
                        L(Vector2.Lerp(insetEdge,edge,.16f),Vector2.Lerp(insetEdge,edge,.7f),1,Silver);
                        D(Vector2.Lerp(hinge,tip,.34f),2.8f,Black);
                        D(Vector2.Lerp(hinge,tip,.34f),1.45f,Silver);
                    }
                }
                var shin=V(s*13,9);
                Plate(core+V(6*s,-6),shin,9,3,Black,Steel);
                Tri(shin+V(4*s,4),shin+V(-5*s,1),shin+V(3*s,-8),Silver);
                Quad(core,core+V(18*s,0),core+V(30*s,-29),core+V(11*s,-36),Coal);
                L(core+V(11*s,-34),core+V(28*s,-28),2,Silver);
                L(core+V(12*s,-27),core+V(25*s,-22),2,Steel);
                if(CloseUp)
                {
                    L(core+V(13*s,-29),core+V(18*s,-27),1.5f,Silver);
                    Tri(core+V(13*s,-20),core+V(26*s,-26),core+V(19*s,-10),Steel);
                }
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
                if(hitLight>.01f)L(mask+V(2,-17),mask+V(14*s,-5),2.9f,Alpha(White,hitLight));
                Tri(mask+V(3,-3),mask+V(11*s+3,1),mask+V(10*s+3,-4),Eye);
            }
            D(mask+V(2,9),9,Rim);D(mask+V(2,9),6,Steel);D(mask+V(2,9),3,White);
            if(CloseUp)
            {
                D(mask+V(2,9),1.45f,Black);
                L(mask+V(-6,-2),mask+V(-1,-3),.94f,White);
                L(mask+V(7,-2),mask+V(12,-1),.94f,White);
                Tri(mask+V(3,-4),mask+V(7,-6),mask+V(3,-11),Steel);
            }
            var fist=core+V(18+attack*10+brace*4+bridge*5+aimLoad*4,
                -11+anticipate*6+(downstroke?brace*6:0)+bridge*5-railLoad*5-compression*3);
            Plate(core-V(12,-8),fist,10,6,Coal,Silver);
            D(core-V(12,-8),9,Black);D(core-V(12,-8),5,Silver);
            Vector2 blade=Dir(70+anticipate*(downstroke?16:31)-attack*(downstroke?99:78)-follow*5-bridge*24-
                aimLoad*43-railLoad*11+compression*6);
            var n=Vector2.Perpendicular(blade);
            Strip(fist,fist+blade*57,6,0,Black);
            Strip(fist,fist+blade*57,3.7f,0,Rim);
            L(fist-n*3,fist+blade*57,1.7f,White);
            if(awakened||anticipate>.2f)
            {
                var lit=awakened||reduced?Eye:Color.Lerp(White,Eye,railLoad*2);
                L(fist+blade*8,fist+blade*45,1.65f,Alpha(lit,awakened?1:Ease((anticipate-.2f)/.46f)));
            }
            L(fist-n*10,fist+n*10,3,Silver);
            D(fist,7,Coal);D(fist,3,White);
            if(CloseUp)
            {
                D(fist,1.5f,Eye);
                L(fist+n*7,fist+n*9,1.4f,Rim);
                L(fist-n*7,fist-n*9,1.4f,Rim);
                L(fist+blade*9+n*1.5f,fist+blade*26+n,1,Silver);
            }
        }
    }
}
