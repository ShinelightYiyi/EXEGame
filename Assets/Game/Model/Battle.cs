using System;
using System.Collections.Generic;
using static Neon.Board;

namespace Neon
{
    public sealed partial class Battle
    {
        public readonly Run Run;
        public Feel Tuning=>Run.Book.feel;
        public readonly List<Enemy> Foes = new();
        public readonly List<Feedback> Events = new();
        public readonly Card[] Hand = new Card[2];
        public readonly List<Card> Queue = new();
        public readonly float[] Broken = new float[16];
        public readonly float[] HostileFloor = new float[16];
        public int Player {get;private set;}=9;
        public int Previous {get;private set;}=9;
        public float Slide,SlideDuration,DashLeft,Invincible,Energy,ShuffleLeft,Clock,Freeze,PlayerFlash;
        public float SummonLeft,ActionAge,ActionLength;
        public int Shield, Combo, Spent, Flow;
        public Motion Pose {get;private set;}
        public float PoseTime=>Math.Min(1,ActionAge/Math.Max(.001f,ActionLength));
        public bool Ready=>Flow>=2;
        public bool Cleared {get;private set;}
        public int EnergyLimit=>Math.Max(1,Tuning.maxEnergy);
        public bool Front=>X(Player)>=2;
        public bool Training=>Run.Training;
        float nextShot,unlock,bladeAt=-1,comboLeft,bufferLeft,finishDelay,droneTick;
        int bufferX,bufferY,dronePower,bladeCell,bladeStage;
        ActionKey pending;
        Skill casting;
        bool[] triggers;
        bool boosted;
        Card activeCard;
        public Skill Casting=>casting;
        const float Substep=1f/120;
        public Battle(Run run)
        {
            Run=run; Energy=EnergyLimit;
            Refill(run.Index>0);
            if(run.Training){Spawn(0,9,0);Spawn(2,2,0);return;}
            switch(run.Index)
            {
                case 0:Spawn(0,9,0);Spawn(1,3,1.15f);break;
                case 1:Spawn(2,5,0); Spawn(0,14,.78f);if(run.Elite)Spawn(1,3,1.64f);break;
                case 2:Spawn(1,2,0); Spawn(2,8,.8f);Spawn(run.Elite?2:0,15,1.6f); break;
                default:Spawn(3,5,0);break;
            }
        }
        void Spawn(int kind,int cell,float delay)
        {
            var spec=Run.Book.enemies[kind];
            Foes.Add(new Enemy(kind,cell,Training?9999:(int)(spec.hp*(Run.Elite?1.17f:1)),spec.delay+delay));
        }
        void Emit(Signal kind,int cell,int value=0,int area=0,Beat beat=null,Skill skill=null)
            =>Events.Add(new Feedback(kind,cell,value,area,beat,skill));
        void Animate(Motion pose,float length)
        {
            Pose=pose;ActionAge=0;ActionLength=Math.Max(.001f,length);
        }
        static float Dec(float v,float dt)=>Math.Max(0,v-dt);
        // Auto-repeat is intentionally lower priority than an explicit press.
        // Do not queue it, or releasing a held direction can cause one more step.
        public bool RepeatMove(int dx,int dy)
        {
            if(Run.Stage!=Stage.Battle||Cleared||pending!=ActionKey.None||Math.Abs(dx)+Math.Abs(dy)!=1)return false;
            return Attempt(ActionKey.Move,dx,dy);
        }
        public void Input(ActionKey command,int dx=0,int dy=0)
        {
            if(Run.Stage!=Stage.Battle||Cleared||command==ActionKey.None)return;
            if(Math.Abs(dx)+Math.Abs(dy)>1)return;
            if(command==ActionKey.Fire)
            {
                if(unlock<=0&&nextShot<=0&&Freeze<=0)Fire();
                return;
            }
            if(Attempt(command,dx,dy)){pending=ActionKey.None;return;}
            pending=command;bufferX=dx;bufferY=dy;bufferLeft=Math.Max(.001f,Tuning.buffer);
        }
        bool Attempt(ActionKey key,int dx,int dy)
        {
            if(Freeze>0||unlock>0)return false;
            if(key==ActionKey.Move||key==ActionKey.Dash)
            {
                bool dash=key==ActionKey.Dash;
                if((dash&&DashLeft>0)||(!dash&&Slide>0))return false;
                if(dash&&dx==0&&dy==0)dx=X(Player)==3?-1:1;
                int target=Player;
                for(int j=0;j<(dash?Math.Clamp(Tuning.dashDistance,1,3):1);j++)
                {
                    int next=Step(target,dx,dy);
                    if(next==target||(!dash&&HostileFloor[next]>0))break;
                    target=next;
                }
                if(target==Player)
                {
                    if(!dash)return true;
                    // Dashing into a wall is a stationary dodge, with the normal cooldown.
                }
                StopAction();
                if(dash)
                {
                    DashLeft=Math.Max(.05f,Tuning.dashCooldown);
                    Invincible=Math.Max(Invincible,Tuning.invincible);
                    foreach(var e in Foes)
                        if(Has(e.Mask,Player)&&e.Left<=Tuning.perfect&&e.Left>0)e.Evaded=true;
                    unlock=Math.Max(0,Tuning.dashDuration);
                }
                Travel(target,dash);return true;
            }
            if(key==ActionKey.Blade)
            {
                StopAction();
                Combo=comboLeft>0?Combo%3+1:1;
                comboLeft=Math.Max(.05f,Tuning.comboWindow);bladeStage=Combo;bladeCell=Player;
                bladeAt=Math.Max(0,Tuning.windup)*(Combo==3?1.22f:1);
                Animate((Motion)((int)Motion.Slash1+Combo-1),Math.Max(bladeAt+.02f,Tuning.recovery)*(Combo==3?1.16f:1));
                unlock=Math.Clamp(Tuning.cancel,bladeAt+.001f,ActionLength);
                if(Combo==3)unlock=Math.Max(unlock,ActionLength*.78f);
                return true;
            }
            if(key==ActionKey.Shuffle)
            {
                if(ShuffleLeft<=0&&Spent>0)Shuffle();
                else Emit(Signal.Invalid,Player,2);
                return true;
            }
            if(key==ActionKey.CastA||key==ActionKey.CastB)
            {
                int i=key==ActionKey.CastA?0:1;
                var card=Hand[i];
                if(card==null||ShuffleLeft>0){Emit(Signal.Invalid,Player,3);return true;}
                int cost=Cost(card);
                if(Energy+.0001f<cost){Emit(Signal.Invalid,Player,1);return true;}
                Energy=Math.Max(0,Energy-cost);
                Hand[i]=Draw();Spent++;Run.Casts++;
                Cast(card);
                if(Hand[0]==null&&Hand[1]==null)Shuffle();
                return true;
            }
            return true;
        }
        void Travel(int target,bool dash)
        {
            Previous=Player;Player=target;
            Slide=SlideDuration=Math.Max(.01f,dash?Tuning.dashDuration:Tuning.move);
            Animate(dash?Motion.Dash:Motion.Step,SlideDuration);
            Emit(dash?Signal.Dash:Signal.Step,Previous,target);
        }
        void StopAction(){casting=null;bladeAt=-1;unlock=0;}
        void Fire()
        {
            StopAction();
            nextShot=Math.Max(.05f,Tuning.shotInterval);
            Animate(Motion.Fire,Math.Min(.21f,nextShot));
            var e=First(Row(Player));
            Emit(Signal.Shot,Player,e?.Cell??At(3,Y(Player)));
            if(e!=null)Damage(e,Tuning.bullet+(Run.Has(Relic.Reticle)?4:0));
        }
        void Strike()
        {
            bladeAt=-1;
            int row=Row(bladeCell);
            bool front=X(bladeCell)>=2;
            int area=front?row:(row&0x3333);
            if(bladeStage==3&&front)area|=((row<<4)|(row>>4))&65535;
            int power=(int)(Tuning.blade*(front?1.55f:1)*(bladeStage==3?1.9f:1)*(Run.Has(Relic.Edge)?1.4f:1));
            Emit(Signal.Blade,bladeCell,bladeStage,area);Run.Slashes++;
            bool hit=false;
            foreach(var e in Foes)if(e.Alive&&Has(area,e.Cell)){Damage(e,power);hit=true;}
            if(hit)
            {
                Energy=Math.Min(EnergyLimit,Energy+(bladeStage==3?.85f:.35f));
                Freeze=Math.Max(Freeze,Tuning.hitStop*(bladeStage==3?1.65f:1));
            }
        }
        void Damage(Enemy e,int amount)
        {
            if(!e.Alive)return;
            int n=Math.Max(1,(int)Math.Round(amount*(e.Mark>0?1+e.MarkPercent*.01f:1)));
            Run.TotalDamage+=Math.Min(n,e.Hp);e.Hp=Math.Max(0,e.Hp-n);
            if(Training&&e.Hp==0)e.Hp=e.MaxHp;
            e.Flash=Math.Max(.01f,Tuning.flash);Emit(Signal.Impact,e.Cell,n);
            if(!e.Alive)
            {
                Run.Kills++;e.Mask=0;Emit(Signal.Destroy,e.Cell,e.Kind);
                if(Run.Has(Relic.Nanite))Run.Hp=Math.Min(Run.MaxHp,Run.Hp+10);
            }
        }
        public void Tick(float dt)
        {
            if(!(dt>0)||float.IsInfinity(dt)||Run.Stage!=Stage.Battle)return;
            while(dt>0&&Run.Stage==Stage.Battle)
            {
                float step=Math.Min(dt,Substep);dt-=step;
                StepTime(step);
            }
        }
        void StepTime(float dt)
        {
            if(Cleared)
            {
                finishDelay-=dt;
                if(finishDelay<=0)Run.Resolve(true);
                return;
            }
            if(Freeze>0){Freeze=Dec(Freeze,dt);return;}
            Clock+=dt;Run.Elapsed+=dt;
            Energy=Math.Clamp(Energy+dt*Tuning.energyRegen*(Run.Has(Relic.Capacitor)?1.4f:1),0,EnergyLimit);
            Slide=Dec(Slide,dt); DashLeft=Dec(DashLeft,dt);Invincible=Dec(Invincible,dt);
            PlayerFlash=Dec(PlayerFlash,dt);
            nextShot=Dec(nextShot,dt);unlock=Dec(unlock,dt);comboLeft=Dec(comboLeft,dt);
            if(comboLeft<=0)Combo=0;
            for(int j=0;j<16;j++){Broken[j]=Dec(Broken[j],dt);HostileFloor[j]=Dec(HostileFloor[j],dt);}
            ActionAge+=dt;
            if(bladeAt>=0&&ActionAge>=bladeAt)Strike();
            if(casting!=null)ExecuteTimeline();
            if(ActionAge>=ActionLength){Pose=Motion.Idle;casting=null;}
            if(ShuffleLeft>0)
            {
                ShuffleLeft=Dec(ShuffleLeft,dt);
                if(ShuffleLeft<=0){Refill(true);Emit(Signal.Ready,Player);}
            }
            if(pending!=ActionKey.None)
            {
                bufferLeft-=dt;
                if(bufferLeft<0||Attempt(pending,bufferX,bufferY))pending=ActionKey.None;
            }
            if(SummonLeft>0)
            {
                SummonLeft=Dec(SummonLeft,dt);droneTick-=dt;
                if(droneTick<=0)
                {
                    var e=Nearest();
                    if(e!=null){Emit(Signal.Shot,Player,e.Cell,1);Damage(e,dronePower);}
                    droneTick+=1;
                }
            }
            bool alive=false;
            foreach(var e in Foes)
            {
                if(!e.Alive)continue;
                UpdateEnemy(e,dt);
                alive|=e.Alive;
            }
            if(Run.Hp<=0&&!Training){Run.Resolve(false);return;}
            if(!alive&&!Training){Cleared=true;finishDelay=.72f;Emit(Signal.Clear,Player);}
        }
    }
}
