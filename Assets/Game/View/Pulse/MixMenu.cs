using UnityEngine;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        static readonly string[] Groups={"总音量","攻击预警","战斗动作","菜单与结算"};
        static readonly string[] Explain={"所有音效的共同音量","白圈、红双弧与白刃","移格、挥刀、受击与完美格挡","发牌、选牌、转场与结算"};
        void Mixer()
        {
            Header("声音设置","M I X E R     /     04",d.Muted?"已静音    /    按 M 恢复":"点选音量条，或按左右键调整");
            for(int i=0;i<4;i++)
            {
                float y=185+i*88;
                bool focus=Hit(93,y,1414,76,out float m);
                PanelCut(93,y,1414,76,focus?Deck:Deep);
                if(focus)p.Rect(93,y,4,76,Ice);
                int count=RoundToInt(d.Mix[i]*20);
                Label(Groups[i],141+m*3,y+38,23,Snow,L,true);
                for(int n=0;n<20;n++)
                    p.Rect(369+n*30.75f,y+26,27,24,n<count?d.Muted?Dust:Color.Lerp(Blue,Ice,n/23f):Rule);
                Label(RoundToInt(d.Mix[i]*100)+"%",1092,y+38,22,focus?Ice:Snow,R,true);
                Label(Explain[i],1161,y+38,18,Fog);
            }
            Label("试听预警",94,580,20,Snow,L,true);
            Label("白圈和红双弧可格挡，白刃要移格。",1507,580,18,Fog,R);
            for(int i=0;i<3;i++)
            {
                var kind=i==0?AttackKind.Basic:i==1?AttackKind.Red:AttackKind.White;
                float x=93+i*479;
                bool focus=Hit(x,610,456,72,out _);
                PanelCut(x,610,456,72,focus?Rule:Deck);
                Playfield.Stamp(p,new Vector2(x+47,646),kind,18,Of(kind),i==0?.86f:1);
                Label(i==0?"白圈    普攻":i==1?"红双弧    可挡":"白刃    移位",x+104,646,21,Of(kind),L,true);
                Label("试听",x+421,646,16,Ice,R,true);
            }
            Button("恢复预设",93,734,393,60);
            Button("放弃改动",508,734,441,60,"ESC");
            Button("应用并返回",971,734,536,60,"SAVE",true);
            Footer("上下键选音轨     左右键每次调整 5%     M 静音     ESC 放弃");
        }
    }
}
