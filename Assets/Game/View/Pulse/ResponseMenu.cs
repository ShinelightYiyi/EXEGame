using UnityEngine;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        const float EffectPitch=246,EffectLeft=70;
        public static int EffectLevel(int i,float x)=>Clamp(RoundToInt(
            (x-EffectLeft-EffectPitch*i-21)/30),0,ImpactMix.Max);

        void ResponseMenu()
        {
            p.Rect(-400,-300,2400,450,Void);
            p.Rect(-400,685,2400,510,Void);
            Mark(new Vector2(101,75),27,Snow);
            Label("打击反馈",154,74,36,Snow,L,true);
            Label("循环演示    /    "+d.Cycles.ToString("00"),800,45,17,Dust,C,true);
            Label(d.ResponseCaption,800,89,26,Snow,C,true);
            Label(d.ReferenceEffects?"正在对照    /    原设置":"实时预览    /    待应用",1530,53,19,Ice,R,true);
            Label(d.Reduced?"减弱动态已开启，部分效果暂停":"对战始终关闭命中停顿",1530,94,17,Fog,R);
            RuleLine(70,148,1460);
            p.Rect(70,148,1460*Clamp01(d.ResponseTick/(float)ResponseLoop.Duration),2,Ice);
            var mix=d.ReferenceEffects?d.Effects:d.DraftEffects;
            for(int i=0;i<ImpactMix.Count;i++)
            {
                float x=EffectLeft+EffectPitch*i;
                bool hover=Hit(x,698,230,85,out _);
                PanelCut(x,698,230,85,hover?Deck:Deep,10);
                int value=mix[i];
                Color tone=hover?Ice:Snow;
                Label(ImpactMix.Names[i],x+16,724,19,tone,L,true);
                Label((value*25)+"%",x+211,724,18,hover?Ice:Fog,R,true);
                for(int j=0;j<=ImpactMix.Max;j++)
                {
                    float px=x+21+30*j;
                    if(j<ImpactMix.Max)p.Rect(px,758,30,4,j<value?Blue:Rule);
                    if(j==value)p.Diamond(new(px,760),8,Ice);
                    else p.Rect(px-1,755,2,10,j==ImpactMix.Unit?Snow:j<value?Blue:Dust);
                }
            }
            Button("平稳",70,800,152,51);
            Button("标准",232,800,152,51);
            Button("强烈",394,800,152,51);
            Button(d.ReferenceEffects?"查看调整":"对照原设置",564,800,284,51,d.Keys.Pad?"SELECT":"TAB");
            Button("放弃改动",903,800,259,51,"ESC");
            Button("应用调整",1178,800,352,51,"SAVE",true);
            Label(d.Keys.Pad?"方向键选择     肩键增减     SELECT 对照":"点选刻度或滚轮调整     方向键选择     PgUp / PgDn 增减     Tab 对照",70,878,16,Fog,L,true);
            Label(d.ReferenceEffects?"应用时保存调整值":"只保存在本机，不影响战斗判定",1530,878,16,Dust,R);
        }
    }
}
