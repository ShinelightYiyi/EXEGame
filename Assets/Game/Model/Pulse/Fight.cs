using System;
using System.Collections.Generic;

namespace Neon.Pulse
{
    // One Step() is one logical instant. No elapsed render time, Unity random
    // numbers, transforms or VFX callbacks are consulted when settling an attack.
    public sealed partial class Fight
    {
        public const int Hz=SignalRules.Hz, RoundTicks=75*Hz;
        public readonly CombatBook Book;
        public readonly SignalRules Rules;
        public readonly bool Duel, Training;
        public readonly List<Unit> Units=new();
        public readonly List<Strike> Pending=new();
        public readonly List<Notice> Events=new(32);
        public readonly List<Obstacle> Walls=new();
        public Unit A=>Units[0];
        public Unit B=>Units[1];
        public int Tick {get;private set;}
        public int Winner {get;private set;}=-1; // 0/1 win, 2 draw
        public bool Ended=>Winner!=-1;
        public bool Overtime=>Duel && Tick>=RoundTicks;
        public int TargetAt {get;private set;}=-1;
        public int TargetCell {get;private set;}
        public int NextId {get;private set;}
        public int Seed {get;private set;}
        int quietSince;
        readonly List<Strike> impacts=new();
        readonly List<Unit> guarded=new();

        public Fight(CombatBook book,int seed=1,bool duel=false,bool practice=false)
        {
            Book=book; Rules=book.rules; Seed=seed; Duel=duel; Training=practice;
        }
        public int Next(int count)
        {
            Seed=unchecked(1664525*Seed+1013904223);
            return (int)(((uint)Seed>>8)%(uint)Math.Max(1,count));
        }
        public Unit AddHero(int side,int cell,IEnumerable<string> deck=null,bool shuffle=false)
        {
            var u=new Unit(side,cell,Book.feel.health){Id=Units.Count,Sp=Rules.startPoints};
            Units.Add(u);
            foreach(var id in deck??Book.deck)
            {
                var s=Book.Find(id);
                if(s!=null)u.Stack.Add(s);
            }
            if(shuffle)
            {
                Shuffle(u.Stack);
                int one=u.Stack.FindIndex(s=>s.cost<=Rules.startPoints);
                if(one>1)
                {
                    int i=Next(2);
                    (u.Stack[i],u.Stack[one])=(u.Stack[one],u.Stack[i]);
                }
            }
            for(int slot=0;slot<2;slot++)Draw(u,slot);
            return u;
        }
        public Unit AddEnemy(int index,int cell,bool elite=false,int offset=0)
        {
            var e=Book.enemies[index];
            var u=new Unit(1,cell,e.hp){Enemy=e,Id=Units.Count,Elite=elite,Stage=index,AiAt=e.delayTicks+offset};
            Units.Add(u);
            return u;
        }
        void Emit(PulseEvent kind,Unit u,int n=0,Unit target=null,Strike hit=null,int mask=0)
            => Events.Add(new Notice(kind,Tick,u,n,target,hit,mask));
        void Shuffle(List<Skill> list)
        {
            for(int n=list.Count-1;n>0;n--)
            {
                int p=Next(n+1);
                (list[p],list[n])=(list[n],list[p]);
            }
        }
        void Draw(Unit u,int index)
        {
            if(u.Stack.Count==0)return;
            u.Hand[index]=u.Stack[0];u.Stack.RemoveAt(0);
            u.Drawn[index]=Tick; u.Refill[index]=0;
            Emit(PulseEvent.Draw,u,index);
        }
        void Deal(Unit u)
        {
            if(u.ShuffleEnd>Tick)return;
            if(u.ShuffleEnd>0)
            {
                u.ShuffleEnd=0;
                u.Stack.AddRange(u.Bin); u.Bin.Clear();
                if(!Duel)Shuffle(u.Stack);
            }
            for(int i=0;i<2;i++)
            {
                if(u.Hand[i]!=null||u.Refill[i]>Tick)continue;
                if(u.Stack.Count==0)
                {
                    if(u.Bin.Count>0){u.ShuffleEnd=Tick+Rules.shuffleTicks;Emit(PulseEvent.Shuffle,u);}
                    return;
                }
                Draw(u,i);
            }
        }
        void Discard(Unit u,int index,int delay)
        {
            var s=u.Hand[index];
            u.Bin.Add(s); u.Hand[index]=null; u.Refill[index]=Tick+delay;
            if(delay==0)Deal(u);
        }

        public void Step(Order a=default,Order b=default)
        {
            Events.Clear();
            if(Ended)return;
            Tick++;
            for(int i=Walls.Count-1;i>=0;i--)if(Walls[i].Until<=Tick)Walls.RemoveAt(i);
            foreach(var u in Units)if(u.Alive)Recover(u);
            foreach(var u in Units)if(u.Alive)
            {
                if(u.Enemy==null)Input(u,u.Side==0?a:b);
                else if(!Training)EnemyTurn(u);
            }
            Resolve();
            FinishTick();
        }
        void Recover(Unit u)
        {
            if(u.Moving && u.Arrival<=Tick)
            {
                u.From=u.Cell;
                u.Cell=u.Destination; u.Arrival=0; u.MovedAt=Tick;
            }
            if(u.Guarding && Tick-u.GuardAt>=Rules.guardTicks)
            {
                u.GuardAt=-1000;
                Hold(u,Rules.missRecovery);
                Emit(PulseEvent.Miss,u);
            }
            if(u.ActionEnd<=Tick)u.Action=Act.Idle;
            if(u.MarkUntil<=Tick)u.Mark=0;
            if(u.BoostUntil<=Tick){u.Boost=null;u.ShotBonus=0;}
            for(int i=u.Shields.Count-1;i>=0;i--)if(u.Shields[i].Until<=Tick)u.Shields.RemoveAt(i);
            if(u.Enemy==null)Deal(u);
        }
        void Hold(Unit u,int duration)
        {
            u.Lock=u.CastReady=u.GuardReady=u.ActionEnd=Tick+duration;
        }
        void Input(Unit u,Order order)
        {
            if(order.Key==Act.Guard)
            {
                u.Buffer=default; // Guard is an edge, never queue it for the first free tick.
                if(u.GuardReady>Tick||u.Moving||u.Guarding||u.StunUntil>Tick)return;
                u.Action=Act.Guard;
                u.GuardAt=u.LastGuard=u.ActionStart=Tick;
                Hold(u,Rules.guardTicks);
                Emit(PulseEvent.Guard,u);
                return;
            }
            bool queued=u.Buffer.Key!=Act.Idle && Tick<=u.BufferedUntil;
            if(queued && (order.Key==Act.Idle||order.Key==Act.Shot))order=u.Buffer;
            if(order.Key==Act.Idle)return;
            bool skill=order.Key==Act.Left||order.Key==Act.Right||order.Key==Act.Finish;
            bool move=order.Key==Act.Step||order.Key==Act.Dash;
            bool denied=u.StunUntil>Tick||u.Guarding||u.Moving||(skill?u.CastReady:u.Lock)>Tick;
            if(move && u.Action==Act.Shot && !u.Moving && u.StunUntil<=Tick && !u.Guarding)denied=false;
            if(denied)
            {
                if(order.Key!=Act.Shot && (!queued||order.Code!=u.Buffer.Code))
                {
                    u.Buffer=order;u.BufferedUntil=Tick+Rules.bufferTicks;
                }
                return;
            }
            u.Buffer=default;
            if(move){Move(u,order);return;}
            if(order.Key==Act.Shot||order.Key==Act.Blade){Normal(u,order.Key);return;}
            if(order.Key==Act.Finish)
            {
                if(u.Fuel<Rules.ultMax){Emit(PulseEvent.Invalid,u,-1);return;}
                u.Fuel=0;u.Stats.Finishes++;
                Use(u,Book.ultimate,Act.Finish);
                return;
            }
            int slot=order.Key==Act.Left||order.Key==Act.SwapLeft?0:1;
            var s=u.Hand[slot];
            if(s==null)return;
            if(!skill)
            {
                if(u.SwapReady>Tick){Emit(PulseEvent.Invalid,u,-2);return;}
                Discard(u,slot,u.QuickSwap?0:Rules.swapTicks);
                u.QuickSwap=false;u.SwapReady=Tick+Rules.swapCooldown;
                Emit(PulseEvent.Shuffle,u,slot);return;
            }
            if(u.Sp<s.cost){Emit(PulseEvent.Invalid,u,slot);return;}
            foreach(var beat in s.beats)
            {
                if(beat.effect!=Effect.Move||beat.power>=0)continue;
                if(!SkillPath(u,beat.power,true,out _)){Emit(PulseEvent.Invalid,u,-3);return;}
            }
            u.Sp-=s.cost; u.Stats.Paid+=s.cost;u.Stats.Skills++;
            Stats.Count(u.Stats.Played,s.id);
            Stats.Count(u.Stats.Held,s.id,Tick-u.Drawn[slot]);
            Discard(u,slot,Rules.refillTicks);
            Use(u,s,order.Key,slot);
        }
        // Skill moves require the entire path. Previewing the route must never
        // credit a wall owner or mutate any other combat state.
        internal bool SkillPath(Unit u,int delta,bool attempt,out int destination)
        {
            destination=u.Cell;
            if(delta==0 || delta< -3 || delta>3)return false;
            int step=Math.Sign(delta);
            for(int n=Math.Abs(delta);n>0;n--)
            {
                int next=Board.Step(destination,step,0);
                if(next==destination || Blocked(u,next,attempt))return false;
                destination=next;
            }
            return true;
        }

        bool Blocked(Unit u,int cell,bool attempt)
        {
            foreach(var other in Units)if(other!=u && other.Alive && other.Side==u.Side &&
                (other.Cell==cell||other.Moving&&other.Destination==cell))return true;
            foreach(var wall in Walls)if(wall.Side==u.Side && wall.Cell==cell)
            {
                if(attempt)Credit(wall.Owner,wall.From,ChargeRule.BlockMove);
                return true;
            }
            return false;
        }
        void Move(Unit u,Order order)
        {
            bool dash=order.Key==Act.Dash;
            if(dash && u.DashReady>Tick)return;
            int x=order.X,y=order.Y;
            if(dash && x==0 && y==0)x=Board.X(u.Cell)==3?-1:1;
            int cell=u.Cell;
            for(int i=0;i<(dash?Rules.dashDistance:1);i++)
            {
                int next=Board.Step(cell,x,y);
                if(next==cell||Blocked(u,next,true))break;
                cell=next;
            }
            if(cell==u.Cell)return;
            if(dash)u.DashReady=Tick+Rules.dashCooldown;
            u.Dashing=dash; u.Destination=cell; u.Depart=Tick;
            u.Arrival=Tick+(dash?Rules.dashTicks:Rules.moveTicks);
            Emit(dash?PulseEvent.Dash:PulseEvent.Step,u,cell);
        }
    }
}
