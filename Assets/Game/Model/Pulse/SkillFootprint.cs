using System;

namespace Neon.Pulse
{
    // Read through the combat resolver without casting or advancing a fight.
    // Bit positions remain local to the affected side, just like Strike.Mask.
    public readonly struct SkillFootprint
    {
        public readonly Beat Event;
        public readonly bool Friendly,Combined;
        public readonly int Mask,Index,Count,Focus;
        public bool Valid=>Event!=null;
        SkillFootprint(Beat beat,int mask,int index,int count,int focus,bool friendly,bool combined)
        { Event=beat;Mask=mask;Index=index;Count=count;Focus=focus;Friendly=friendly;Combined=combined; }

        static bool Offensive(Beat b)=>b?.effect is Effect.Damage or Effect.Fracture;
        public static SkillFootprint Read(Fight f,Unit caster,Skill skill,int phase=0,bool combined=false)
        {
            if(f==null||caster==null||skill?.beats==null||skill.beats.Count==0)return default;
            int n=0,focus=-1;
            Beat first=null;
            foreach(var b in skill.beats)
            {
                if(b==null)continue;
                first??=b;
                if(Offensive(b))n++;
            }
            if(first==null)return default;
            if(n==0)
            {
                // Support cards are shown on the caster's own four columns.
                int own=caster.Cell;
                if(first.effect==Effect.Move&&f.SkillPath(caster,first.power,false,out int dest))own=dest;
                return new SkillFootprint(first,1<<own,0,1,caster.Cell,true,false);
            }
            int i=0,index=combined?0:Math.Max(0,phase)%n,mask=0;
            Beat current=null;
            foreach(var b in skill.beats)
            {
                if(!Offensive(b))continue;
                if(i==index)current=b;
                if(combined||i==index)mask|=f.PreviewArea(caster,b,out focus);
                i++;
            }
            return new SkillFootprint(current,mask,index,n,focus,false,combined&&n>1);
        }
    }
}
