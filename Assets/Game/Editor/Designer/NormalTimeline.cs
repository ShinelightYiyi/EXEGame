using Neon.Pulse;
using UnityEditor;
using UnityEngine;
using static Neon.Editor.DesignerUI;

namespace Neon.Editor
{
    public sealed partial class BattleDesignerWindow
    {
        [SerializeField] int attackSample,pressAt=34;
        static readonly string[] NormalNames={"第一刀","第二刀","第三刀","射击"};
        static readonly string[] NextNames={"出刀","出牌","格挡","射击","移格"};
        static readonly Act[] NextKeys={Act.Blade,Act.Left,Act.Guard,Act.Shot,Act.Step};

        void DrawNormalTimeline()
        {
            // Scrubbing this inspector must not mark the shared book dirty.
            bool changed=GUI.changed;
            try
            {
                Heading("接招时间图","起手记为 0     /     120 刻每秒");
                GUILayout.BeginHorizontal();
                for(int i=0;i<NormalNames.Length;i++)
                    if(Button(NormalNames[i],"只切换观察动作",i==attackSample))attackSample=i;
                GUILayout.EndHorizontal();
                if(!NormalPreview.TryCreate(book,attackSample,out var q))
                {
                    Hint("请检查生命、三段前摇、连射间隔和恢复刻数。填写有效数值后会继续绘制。",true);
                    return;
                }
                GUILayout.Space(6);
                var r=Row();
                pressAt=EditorGUI.IntSlider(new Rect(r.x,r.y,r.width-104,20),Mathf.Clamp(pressAt,1,q.Span),1,q.Span);
                Text(new Rect(r.xMax-100,r.y,100,20),$"+{pressAt*1000f/Fight.Hz:0.#} 毫秒",White,12,true,TextAnchor.MiddleRight);
                foreach(var key in NextKeys)
                {
                    int i=System.Array.IndexOf(NextKeys,key);
                    var row=Row(30);
                    float start=row.x+47;
                    float unit=Mathf.Max(1,row.width-192)/q.Span;
                    float X(int n)=>start+unit*n;
                    int earliest=q.First(key),ready=q.Ready(key);
                    var t=q.At(key,pressAt);
                    bool live=t.Phase==InputPhase.Ready;
                    bool buffer=t.Phase==InputPhase.Window;
                    Color tone=buffer?Teal:live?White:Muted;
                    Text(row,NextNames[i],tone,12,true);
                    float y=row.y+10;
                    Fill(new Rect(start,y,unit*q.Span,10),Field);
                    if(earliest<ready)
                    {
                        Fill(new Rect(X(earliest),y,unit*(ready-earliest),10),Teal);
                        Fill(new Rect(X(q.Centre(key))-1,y,2,10),InkColor);
                    }
                    Fill(new Rect(X(ready),y,unit*(q.Span-ready),10),White);
                    Fill(new Rect(X(q.Impact)-1,y-4,2,18),Gold);
                    Fill(new Rect(X(pressAt)-1,y-6,2,22),Alert);
                    string label=live?"立即":buffer?"已缓存":"过早";
                    Text(new Rect(row.xMax-139,row.y,139,30),$"{earliest} → {ready}    {label}",tone,12,true,TextAnchor.MiddleRight);
                }
                GUILayout.BeginHorizontal();
                if(Button("对齐命中  +"+q.Impact,"金线代表伤害判定"))pressAt=q.Impact;
                if(Button("对齐接刀  +"+q.Centre(Act.Blade),"对齐接刀缓存中心"))pressAt=q.Centre(Act.Blade);
                if(Button("对齐出牌  +"+q.Centre(Act.Left),"对齐出牌缓存中心"))pressAt=q.Centre(Act.Left);
                GUILayout.EndHorizontal();
                Hint("金线是命中刻，红线是试按刻。绿段可提前输入，白段可直接行动。数字为最早按键 → 最早执行，仅检查时序，费用与目标格另计。");
            }
            finally{GUI.changed=changed;}
        }
    }
}
