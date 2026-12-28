using System;
using UnityEngine;

namespace Neon.Pulse
{
    // Per-device presentation multipliers. They never change the rule book,
    // the combat log or an attack's warning/lock/impact ticks.
    public sealed class ImpactMix
    {
        public const int Count=6,Unit=4,Max=6;
        public static readonly string[] Names={"震屏","镜头推进","光效","碎片","命中停顿","受击位移"};
        readonly int[] levels={4,4,4,4,4,4};
        static readonly int[,] presets={
            {0,1,2,2,2,3},
            {4,4,4,4,4,4},
            {5,5,4,6,5,5}
        };
        public int this[int i]
        {
            get=>levels[i];
            set=>levels[i]=Mathf.Clamp(value,0,Max);
        }
        public float Shake=>levels[0]*.25f;
        public float Zoom=>levels[1]*.25f;
        public float Light=>levels[2]*.25f;
        public float Debris=>levels[3]*.25f;
        public float Hold=>levels[4]*.25f;
        public float Recoil=>levels[5]*.25f;
        public void CopyFrom(ImpactMix other)=>Array.Copy(other.levels,levels,Count);
        public void Preset(int index)
        {
            if((uint)index>=presets.GetLength(0))return;
            for(int i=0;i<Count;i++)levels[i]=presets[index,i];
        }
        public int Fragments(int authored)=>Mathf.Clamp(Mathf.RoundToInt(authored*Debris),0,64);
        public float Pause(Notice e,Fight fight,bool reduced)
        {
            if(reduced||fight.Duel||Hold<=0||
                !(e.Kind==PulseEvent.Perfect||e.Kind==PulseEvent.Damage&&e.Value>=12))return 0;
            return Mathf.Clamp(fight.Book.feel.hitStop*Hold,0,.065f);
        }
    }
}
