using System;
using UnityEngine;

namespace Neon
{
    /// <summary>
    /// Presentation only. Positions, masks, colours and the impulse are captured when a
    /// gameplay event arrives. No simulation state is mutated, even while the clock is frozen.
    /// </summary>
    public sealed class Kinetics
    {
        static readonly Color Navy = Ink.Rgb(0x10213a), Paper = Ink.Rgb(0xfffef5),
            Teal = Ink.Rgb(0x009e8c), Mint = Ink.Rgb(0x29f6be),
            Red = Ink.Rgb(0xe33c2e), Gold = Ink.Rgb(0xffbf1b);

        enum Shape { Trace, Dash, Beam, Arc, Halo, Flash, Thunder, Target, Guard, Stamp }
        struct Mark
        {
            public Shape Kind;
            public Vector2 A, B;
            public Color Color;
            public float Start, Life, Size;
            public int Style;
            public Sprite Image;
        }
        struct Shard
        {
            public Vector2 Pos, Velocity;
            public Color Color;
            public float Start, Life, Size, Spin;
            public bool Shell;
        }
        struct Label
        {
            public Vector2 Pos, Anchor;
            public Color Color;
            public float Start, Life, Drift;
            public string Text;
            public int Key, Amount, Size;
        }

        // Fixed working set. Bursts don't allocate a GameObject or a material per spark.
        readonly Mark[] marks = new Mark[64];
        readonly Shard[] shards = new Shard[112];
        readonly Label[] labels = new Label[22];
        readonly float[] next = new float[96];
        readonly System.Random random = new System.Random(7403);
        int markCount, shardCount, labelCount, markHead, shardHead, labelHead;
        float clock, shakeScale, impulseStart, impulseLength, impulseStrength;
        Vector2 impulseDirection;
        public Vector2 Shake { get; private set; }

        static Color Fade(Color c, float a) { c.a *= Mathf.Clamp01(a); return c; }
        static Vector2 V(float x, float y) => new Vector2(x,y);
        static Vector2 Perp(Vector2 v) => V(-v.y,v.x);
        static Vector2 Axis(float angle) => V(Mathf.Cos(angle),Mathf.Sin(angle));
        static float Out(float t) => 1-(1-t)*(1-t);
        float Between(float lo,float hi) => lo+(hi-lo)*(float)random.NextDouble();
        bool Gate(int key,float delay)
        {
            if (clock < next[key]) return false;
            next[key] = clock+delay;
            return true;
        }

        public void Reset()
        {
            Array.Clear(marks,0,marks.Length);
            Array.Clear(labels,0,labels.Length);
            Array.Clear(next,0,next.Length);
            markCount=shardCount=labelCount=markHead=shardHead=labelHead=0;
            clock=impulseLength=impulseStrength=0;
            Shake=Vector2.zero;
        }

        void Kick(float amount, float sign=1)
        {
            float power=Mathf.Clamp(amount*shakeScale,0,14);
            if (power <= 0 || power < Shake.magnitude) return;
            impulseStrength=power; impulseDirection=V(sign,Between(-.55f,.55f)).normalized;
            impulseStart=clock; impulseLength=.065f+Mathf.Min(.116f,.011f*power);
            Shake=impulseDirection*power;
        }

        void Add(Shape kind,Vector2 a,Vector2 b,Color color,float life,float size,
            int style=0,float delay=0,Sprite image=null)
        {
            int i=markCount<marks.Length ? markCount++ : markHead++ % marks.Length;
            marks[i]=new Mark{Kind=kind,A=a,B=b,Color=color,Start=clock+delay,
                Life=life,Size=size,Style=style,Image=image};
        }

        void Sparks(Vector2 pos,Vector2 direction,float spread,int count,Color c,float strength)
        {
            float aim=Mathf.Atan2(direction.y,direction.x);
            for (int i=0;i<count;i++)
            {
                int slot=shardCount<shards.Length?shardCount++:shardHead++%shards.Length;
                Vector2 d=Axis(aim+Between(-spread,spread));
                shards[slot]=new Shard{Pos=pos+d*Between(4,13),Velocity=d*Between(190,610)*strength,
                    Start=clock,Life=Between(.12f,.32f),Size=Between(2.4f,5.7f)*strength,
                    Color=i%4==0?Navy:i%4==1?Gold:c};
            }
        }
        void Shell(Vector2 p)
        {
            int slot=shardCount<shards.Length?shardCount++:shardHead++%shards.Length;
            shards[slot]=new Shard{Pos=p,Velocity=V(Between(-146,-95),Between(-233,-153)),
                Start=clock,Life=.42f,Size=5,Color=Gold,Spin=Between(16,26),Shell=true};
        }

        void Caption(int key,Vector2 origin,Color c,string word,int amount=0)
        {
            int lane=0;
            for (int i=0;i<labelCount;i++)
            {
                ref Label old=ref labels[i];
                if (old.Key!=key) continue;
                float age=clock-old.Start;
                // Same-frame and rapid multi-hits share a damage number without losing damage.
                if (amount>0 && old.Amount>0 && age<.065f)
                {
                    old.Amount+=amount;
                    old.Text=old.Amount.ToString();
                    old.Size=old.Amount>=55?35:27;
                    if (old.Amount>=55) old.Color=Gold;
                    return;
                }
                if (age<.40f) lane++;
            }
            int at=labelCount<labels.Length ? labelCount++ : labelHead++%labels.Length;
            labels[at]=new Label{Start=clock,Life=amount>0?.49f:.58f,Key=key,Amount=amount,
                Anchor=origin,
                Pos=origin+V(lane==0?0:(lane%2==1?49:-49),-39),
                Drift=Between(5,11)*(lane%2==1?1:-1),Color=c,
                Size=amount==0?23:amount>=55?35:amount>=17?27:22,
                Text=amount>0?amount.ToString():word};
        }

        public void Receive(Feedback f, Battle b)
        {
            if (b==null) return;
            int cell=Mathf.Clamp(f.Cell,0,15);
            Vector2 player=Ink.Pos(cell,false), foe=Ink.Pos(cell,true);
            shakeScale=Mathf.Max(0,b.Tuning.shake);
            switch (f.Kind)
            {
                case Signal.Step:
                case Signal.Dash:
                {
                    bool dash=f.Kind==Signal.Dash;
                    if (!Gate(dash?17:16,dash?.048f:.045f)) break;
                    Vector2 to=Ink.Pos(Mathf.Clamp(f.Value,0,15),false);
                    Vector2 dir=to==player?Vector2.right:(to-player).normalized;
                    if (to!=player) Add(dash?Shape.Dash:Shape.Trace,player,to,Teal,dash?.23f:.14f,dash?21:5);
                    if (dash) Add(Shape.Halo,player,default,Teal,.2f,53);
                    Sparks(player-dir*21,-dir,.53f,dash?7:3,Teal,dash?1:.52f);
                    break;
                }
                case Signal.Shot:
                {
                    bool drone=f.Area==1;
                    if (!Gate(drone?19:18,.034f)) break;
                    Vector2 muzzle=player+(drone?V(-12,-41):V(34,-4));
                    Vector2 target=Ink.Pos(Mathf.Clamp(f.Value,0,15),true);
                    Add(Shape.Beam,muzzle,target,drone?Teal:Gold,.102f,drone?4:6);
                    Add(Shape.Flash,muzzle,default,Gold,.076f,drone?13:22);
                    if (!drone) Shell(muzzle-V(17,4));
                    break;
                }
                case Signal.Blade:
                {
                    if (!Gate(20,.033f)) break;
                    int stage=Mathf.Clamp(f.Value,1,3);
                    Color color=stage==3?Gold:Teal;
                    bool heavy=stage==3;
                    Add(Shape.Arc,player+V(-14,0),player+V(99,0),color,heavy?.2f:.158f,
                        heavy?17:12,stage);
                    Project(f.Area,player,color,stage,heavy?15:10);
                    Sparks(player+V(31,0),V(1,stage==1?-.42f:.42f),.48f,heavy?7:4,color,.91f);
                    break;
                }
                case Signal.Impact:
                {
                    bool heavy=f.Value>=55, small=f.Value<17;
                    Caption(cell,foe,heavy?Gold:Paper,null,f.Value);
                    if (!Gate(cell,.032f)) break;
                    Color c=heavy?Gold:Teal;
                    Add(Shape.Flash,foe,default,c,heavy?.158f:.114f,heavy?49:small?19:33);
                    if (!small) Add(Shape.Halo,foe,default,c,.18f,heavy?67:44);
                    Sparks(foe,V(1,-.14f),1.22f,heavy?14:small?4:8,c,heavy?1.32f:.93f);
                    Kick(heavy?1.54f:small?.18f:.78f);
                    break;
                }
                case Signal.Destroy:
                    Sparks(foe,Vector2.right,3.142f,f.Value==3?30:17,Red,f.Value==3?1.94f:1.39f);
                    Add(Shape.Halo,foe,default,Navy,.29f,f.Value==3?146:82);
                    Add(Shape.Halo,foe,default,Red,.24f,65,0,.042f);
                    Kick(f.Value==3?2.2f:1.16f);
                    break;
                case Signal.Warning:
                    if (Gate(21+cell,.08f)) Add(Shape.Halo,foe,default,Red,.2f,48);
                    break;
                case Signal.Danger:
                    if (Gate(37+cell,.055f)) Danger(f,foe);
                    break;
                case Signal.Hurt:
                    if (f.Value<=0)
                    {
                        Add(Shape.Guard,player,default,Teal,.24f,45);
                        Caption(53,player,Paper,"抵挡");
                    }
                    else
                    {
                        Add(Shape.Flash,player,default,Red,.152f,44);
                        Caption(53,player,Paper,"−"+f.Value);
                        Sparks(player,V(-1,-.14f),1.19f,10,Red,1.22f);
                        Kick(1.68f,-1);
                    }
                    break;
                case Signal.Parry:
                    if (!Gate(54,.065f)) break;
                    Add(Shape.Guard,player,default,Gold,.235f,48);
                    Add(Shape.Halo,player,default,Teal,.32f,88);
                    Sparks(player,Vector2.right,3.14f,12,Mint,1.14f);
                    Caption(54,player,Gold,f.Value>=2?"完美 · 满能":"完美闪避");
                    Kick(.84f);
                    break;
                case Signal.Skill: SkillEffect(f,player,b); break;
                case Signal.Cast:
                    Add(Shape.Halo,player,default,f.Value>0?Gold:Teal,.14f,43,1);
                    break;
                case Signal.Shuffle:
                    if (Gate(55,.25f)) Add(Shape.Halo,player,default,Navy,.25f,51,1);
                    break;
                case Signal.Ready:
                    if (Gate(56,.2f)) Sparks(player+V(0,8),V(0,-1),1.24f,6,Teal,.82f);
                    break;
                case Signal.Invalid:
                    if (Gate(57,.28f)) Caption(57,player,Paper,f.Value==1?"能量不足":f.Value==2?"暂不能洗牌":"等待洗牌");
                    break;
                case Signal.Rage:
                    Add(Shape.Halo,foe,default,Red,.4f,124);
                    Sparks(foe,V(0,-1),2.8f,22,Red,1.5f);
                    Kick(1.28f,-1);
                    break;
                case Signal.Clear:
                    Add(Shape.Halo,player,default,Teal,.38f,86);
                    break;
            }
        }
        // One ribbon per contiguous run of cells. Never imply a hit across a hole in
        // an authored mask or across the missing row of an adjacent-rows attack.
        void Project(int area, Vector2 origin, Color c, int stage,float size)
        {
            bool linked=false;
            for (int i=0;i<16;i++)
            {
                if (!Board.Has(area,i)) continue;
                Vector2 a=Ink.Pos(i,true)-V(64,0);
                while (Board.X(i)<3 && Board.Has(area,i+1)) i++;
                Vector2 b=Ink.Pos(i,true)+V(65,0);
                bool main=Mathf.Abs(a.y-origin.y)<2;
                if (main && !linked)
                {
                    Add(Shape.Beam,origin+V(36,0),a+V(48,0),c,.121f,5,1);
                    linked=true;
                }
                Add(Shape.Arc,a,b,main?c:Fade(c,.72f),stage==3?.23f:.18f,
                    main?size:size*.64f,stage,main?0:.022f);
            }
        }

        void Danger(Feedback f,Vector2 origin)
        {
            Add(Shape.Flash,origin-V(24,0),default,Red,.108f,25);
            for (int i=0;i<16;i++)
            {
                if (!Board.Has(f.Area,i)) continue;
                Vector2 center=Ink.Pos(i,false);
                if (Board.X(i)==0 && (f.Area&Board.Row(i))==Board.Row(i))
                {
                    Vector2 end=center-V(60,0);
                    Vector2 start=f.Value==0 ? origin-V(26,0) : Ink.Pos(i+3,false)+V(62,0);
                    // A projectile that tracks another row bends first at the board edge.
                    if (Mathf.Abs(start.y-end.y)>2)
                    {
                        Vector2 corner=Ink.Pos(i+3,false)+V(62,0);
                        Add(Shape.Beam,start,corner,Red,.114f,5);
                        start=corner;
                    }
                    Add(Shape.Beam,start,end,Red,.155f,11);
                    i+=3;
                }
                else if (f.Value==1)
                {
                    Add(Shape.Thunder,center-V(0,59),center,Red,.14f,7);
                    Add(Shape.Halo,center,default,Red,.196f,38);
                }
                else Add(Shape.Target,center,default,Red,.182f,43,f.Value==2?1:0);
            }
        }

        void SkillEffect(Feedback f,Vector2 player,Battle b)
        {
            Beat beat=f.Beat;
            if (beat==null) return;
            Color color=f.Skill!=null?f.Skill.tint:Teal;
            bool self=beat.aim==Aim.Self || beat.effect==Effect.Heal || beat.effect==Effect.Shield ||
                beat.effect==Effect.Charge || beat.effect==Effect.Summon || beat.effect==Effect.Move;
            int first=-1,occupied=0;
            if (!self)
            {
                foreach (var e in b.Foes)
                {
                    if (!Board.Has(f.Area,e.Cell)) continue;
                    occupied|=1<<e.Cell;
                    if (first<0 || Board.X(e.Cell)<Board.X(first)) first=e.Cell;
                }
                if (first<0) for (int j=0;j<16;j++)
                    if (Board.Has(f.Area,j)) {first=j;break;}
            }
            Vector2 center=first>=0?Ink.Pos(first,true):player;
            if (beat.sprite)
            {
                Add(Shape.Stamp,center,default,Color.white,.274f,93,0,0,beat.sprite);
            }
            if (!Gate(58+Mathf.Clamp((int)beat.cue,0,7),.027f)) return;
            if (self)
            {
                if (beat.effect==Effect.Move) return; // Travel emits Dash separately.
                if (beat.effect==Effect.Shield)
                    Add(Shape.Guard,player,default,color,.291f,46);
                else
                    Add(Shape.Halo,player,default,color,.22f,50);
                Sparks(player,V(0,-1),1.25f,7,color,.91f);
                return;
            }
            switch (beat.cue)
            {
                case Cue.Slash:
                    Project(f.Area,player,color,f.Value>=68?3:1,13);
                    Add(Shape.Arc,player-V(9,0),player+V(91,0),color,.17f,12,1);
                    break;
                case Cue.Laser:
                case Cue.Drone:
                    if (first<0)
                    {
                        Add(Shape.Beam,player+V(30,0),Ink.Pos(Board.At(3,Board.Y(f.Cell)),true),color,.15f,5);
                        break;
                    }
                    for (int i=0;i<16;i++)
                    {
                        if (!Board.Has(f.Area,i)) continue;
                        Vector2 a=Ink.Pos(i,true)-V(61,0);
                        while (Board.X(i)<3 && Board.Has(f.Area,i+1)) i++;
                        Vector2 end=Ink.Pos(i,true);
                        bool aligned=Mathf.Abs(player.y-a.y)<2;
                        Vector2 start=aligned||beat.cue==Cue.Drone?player+V(29,-5):a;
                        Add(Shape.Beam,start,end,color,.17f,beat.cue==Cue.Drone?6:11);
                        Add(Shape.Flash,end,default,color,.12f,24);
                    }
                    break;
                case Cue.Ward:
                    Add(Shape.Guard,center,default,color,.28f,49); break;
                case Cue.Dash:
                    Add(Shape.Dash,player,center,color,.19f,18); break;
                default:
                    for (int i=0;i<16;i++)
                    {
                        if (!Board.Has(f.Area,i)) continue;
                        Vector2 p=Ink.Pos(i,true);
                        bool hit=Board.Has(occupied,i) || i==first;
                        float delay=hit?0:.008f*Board.X(i);
                        if (beat.cue==Cue.Thunder && hit)
                        {
                            Add(Shape.Thunder,p-V(0,97),p,color,.19f,11);
                            Sparks(p,V(0,-1),1.43f,6,color,.8f);
                        }
                        if (beat.cue==Cue.Ember)
                        {
                            Sparks(p+V(0,24),V(0,-1),.58f,hit?6:2,Red,.84f);
                        }
                        Add(hit?Shape.Halo:Shape.Target,p,default,hit?color:Fade(color,.62f),
                            hit?.23f:.143f,hit?53:19,0,delay);
                    }
                    break;
            }
        }

        static void Light(Ink pen,Vector2 a,Vector2 b,float w,Color c,float fade)
        {
            pen.Line(a,b,w+4,Fade(Navy,.7f*fade));
            pen.Line(a,b,w+1,Fade(c,fade));
            if (w>3) pen.Line(a,b,w*.32f,Fade(Paper,.92f*fade));
        }

        // The arc is a narrowing ribbon following a quadratic curve. A second short
        // slice on the leading edge keeps the direction legible during hit stop.
        static void Ribbon(Ink pen,Mark m,float t,float alpha)
        {
            float length=m.B.x-m.A.x;
            bool local=length<120;
            float sign=m.Style==2?-1:1;
            float r=local?48:Mathf.Min(40,length*.21f);
            Vector2 a=m.A+V(0,r*sign), b=m.B-V(0,r*sign);
            Vector2 control=(a+b)*.5f+V(0,-r*sign*1.46f);
            if (local) control=a+V(length*1.6f,0);
            if (m.Style==3)
            {
                a=m.A-V(0,r*.13f); b=m.B+V(0,r*.22f);
                control=V(a.x+length*.51f,a.y-r*1.53f);
            }
            float lo=.69f*t*t, hi=Mathf.Min(1,.67f+t*3);
            float width=m.Size*(1-.73f*t);
            Color fill=Fade(m.Color,alpha),edge=Fade(Navy,.91f*alpha);
            Vector2 last=default,upper=default,lower=default;
            int n=local?13:17;
            for (int i=0;i<=n;i++)
            {
                float k=(float)i/n, u=Mathf.Lerp(lo,hi,k),v=1-u;
                var point=v*v*a+2*u*v*control+u*u*b;
                var normal=Perp((v*(control-a)+u*(b-control)).normalized);
                float weight=Mathf.Sin(k*Mathf.PI)*width*(.35f+.42f*k);
                Vector2 top=point-normal*weight,bot=point+normal*weight;
                if (i>0)
                {
                    pen.Tri(upper,top,bot,fill); pen.Tri(upper,bot,lower,fill);
                    pen.Line(upper,top,1.8f,edge);
                    if (k>.22f && k<.88f) pen.Line(last,point,2.1f,Fade(Paper,.93f*alpha));
                    if (k>.48f && k<.94f)
                        pen.Line(lower+normal*5,bot+normal*5,1.7f,Fade(m.Color,alpha*.82f));
                }
                last=point; upper=top; lower=bot;
            }
        }

        static void Paint(Ink pen,Mark m,float t)
        {
            Vector2 a=m.A,b=m.B;
            // The ground trace follows perspective. Floating accents stay upright at the unit's depth.
            switch(m.Kind)
            {
                case Shape.Flash: case Shape.Guard: case Shape.Stamp: pen.Actor(a);break;
                case Shape.Halo: case Shape.Target: pen.Height(3);break;
                case Shape.Thunder: pen.Actor(b);break;
                default: pen.Height(24);break;
            }
            float e=Out(t),fade=Mathf.Clamp01((1-t)*1.52f),size=m.Size;
            Color color=Fade(m.Color,fade);
            switch (m.Kind)
            {
                case Shape.Arc: Ribbon(pen,m,t,fade);break;
                case Shape.Dash:
                case Shape.Trace:
                {
                    Vector2 d=b-a,n=Perp(d.normalized);
                    Vector2 start=a+d*e*.74f,end=a+d*Mathf.Min(1,.37f+e);
                    pen.Tri(start-n*size,start+n*size,end,Fade(m.Color,.19f*fade));
                    for (int s=-1;s<=1;s+=2)
                        pen.Line(start+n*size*s,end+n*size*.56f*s,2.8f,Fade(m.Color,.63f*fade));
                    if (m.Kind==Shape.Dash)
                    {
                        pen.Line(start,end,4,Fade(Mint,.88f*fade));
                        for (int j=1;j<=3;j++)
                        {
                            var anchor=a+d*(.19f*j+.26f*e);
                            var tip=anchor+d.normalized*13;
                            pen.Line(anchor-n*13,tip,3,color); pen.Line(anchor+n*13,tip,3,color);
                        }
                    }
                    break;
                }
                case Shape.Beam:
                    Light(pen,Vector2.Lerp(a,b,t*t*.62f),b,size*(1-e),m.Color,fade);
                    break;
                case Shape.Halo:
                {
                    float radius=size*(m.Style==1?1-.74f*e:.23f+.77f*e);
                    pen.Ring(a,radius,Mathf.Lerp(5,1,t),color);
                    if (t<.41f) pen.Ring(a,radius*.76f,1.7f,Fade(Navy,fade*.5f));
                    break;
                }
                case Shape.Flash:
                {
                    float r=size*(1-.71f*t);
                    for (int i=0;i<6;i++)
                    {
                        var d=Axis(i*1.047198f+.13f+t*.21f);
                        var v=Perp(d);
                        pen.Tri(a+v*r*.22f,a-v*r*.22f,a+d*r*(i%3==0?1.38f:.86f),color);
                    }
                    pen.Disc(a,r*.28f,Fade(Paper,fade));
                    break;
                }
                case Shape.Thunder:
                {
                    Vector2 d=b-a,n=Perp(d.normalized);
                    Vector2 k=a+d*.43f+n*15,l=a+d*.56f-n*9;
                    float w=size*(1-.88f*t);
                    Light(pen,a,k,w,m.Color,fade); Light(pen,k,l,w,m.Color,fade); Light(pen,l,b,w,m.Color,fade);
                    break;
                }
                case Shape.Target:
                {
                    float r=size*(.55f+.45f*e);
                    for (int s=-1;s<=1;s+=2)
                    {
                        var d=V(r,r*s);
                        pen.Line(a-d,a+d,m.Style==1?6:3,color);
                    }
                    break;
                }
                case Shape.Guard:
                {
                    Vector2 prev=a+V(0,-size);
                    for (int j=1;j<=6;j++)
                    {
                        Vector2 vertex=a+Axis(j*1.047198f-1.570796f)*size;
                        pen.Tri(a,prev,vertex,Fade(m.Color,.11f*fade));
                        pen.Line(prev,vertex,4,color);
                        prev=vertex;
                    }
                    break;
                }
                case Shape.Stamp:
                    if (m.Image) pen.Sprite(m.Image,a,size*(.78f+.3f*e),Fade(Color.white,fade));
                    break;
            }
        }

        public void Draw(Ink pen,float dt)
        {
            // Stable compaction preserves alpha blending order and reuses the same buffers.
            int active=0;
            for (int i=0;i<markCount;i++)
            {
                var m=marks[i]; float t=(clock-m.Start)/m.Life;
                if (t>=1) continue;
                marks[active++]=m;
                if (t>=0) Paint(pen,m,t);
            }
            if (active<markCount) Array.Clear(marks,active,markCount-active);
            markCount=active;active=0;
            for (int i=0;i<shardCount;i++)
            {
                var s=shards[i];
                float age=clock-s.Start, t=age/s.Life;
                if (t>=1) continue;
                shards[active++]=s;
                pen.Actor(s.Pos);
                Color color=Fade(s.Color,1-t*t);
                if (s.Shell)
                {
                    var p=s.Pos+s.Velocity*age+V(0,690*age*age);
                    var u=Axis(s.Spin*age)*s.Size;
                    pen.Line(p-u,p+u,5.5f,Fade(Navy,1-t*t));
                    pen.Line(p-u*.78f,p+u*.78f,3,color);
                }
                else
                {
                    var p=s.Pos+s.Velocity*(age*(1-.47f*t))+V(0,126*age*age);
                    var d=s.Velocity.normalized; var n=Perp(d)*s.Size*(1-.76f*t);
                    pen.Tri(p+n*.66f,p-n*.66f,p+d*s.Size*(3-1.46f*t),color);
                }
            }
            shardCount=active;active=0;
            for (int i=0;i<labelCount;i++)
            {
                Label l=labels[i];float t=(clock-l.Start)/l.Life;
                if (t>=1) continue;
                labels[active++]=l;
                pen.Actor(l.Anchor);
                float alpha=Mathf.Clamp01((1-t)*3.1f);
                float rise=Mathf.Min(44,Mathf.Max(6,l.Pos.y-216));
                Vector2 point=l.Pos+V(l.Drift*t,-rise*Out(t)+rise*.27f*t*t*t*t);
                // Keep the back row clear of the fixed boss health bar at peak zoom.
                if(l.Anchor.y<280)point.y=Mathf.Max(point.y,l.Anchor.y-32);
                int size=l.Size+(t<.108f?3:0);
                // Contrasting outline survives both a white board and a dark enemy.
                for (int s=-1;s<=1;s+=2)
                {
                    pen.Text(l.Text,point.x+s*2,point.y,size,Fade(Navy,alpha),TextAnchor.MiddleCenter,true);
                    pen.Text(l.Text,point.x,point.y+s*2,size,Fade(Navy,alpha),TextAnchor.MiddleCenter,true);
                }
                pen.Text(l.Text,point.x,point.y,size,Fade(l.Color,alpha),TextAnchor.MiddleCenter,true);
            }
            if (active<labelCount) Array.Clear(labels,active,labelCount-active);
            labelCount=active;
            if (!(dt>0)) return;
            clock+=Mathf.Min(.16f,dt);
            float elapsed=clock-impulseStart;
            if (elapsed>=impulseLength) {Shake=Vector2.zero;return;}
            float remain=1-elapsed/impulseLength;
            Shake=(impulseDirection*Mathf.Cos(elapsed*138f)+Perp(impulseDirection)*(.43f*Mathf.Sin(elapsed*198f)))
                *(impulseStrength*remain*remain);
        }
    }
}

