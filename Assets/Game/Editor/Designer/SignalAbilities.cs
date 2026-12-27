using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Neon.MotionLab;
using SkillFx = Neon.Pulse.SkillFx;
using static Neon.Editor.DesignerUI;

namespace Neon.Editor
{
    public sealed partial class BattleDesignerWindow
    {
        static readonly string[] Sources = { "玩家 · 手牌", "玩家 · 终结技", "浮游哨", "轨道炮", "刃螳", "天枢零式" };
        static readonly string[] Slots = { "普攻", "技能", "轮替技", "大招" };
        static readonly string[] Kinds = { "未设置", "白圈 · 可挡", "红弧 · 可挡", "白刃 · 需移", "蓝色 · 有利", "灰色 · 地形" };
        static readonly string[] Charges = { "无充能", "造成伤害或消耗敌盾", "护盾实际吸收", "强化射击命中", "封格成功阻挡" };
        static readonly string[] Aims2 = { "贯穿同排", "同排首个", "对应格十字", "敌方全场", "自绘 4 × 4", "自身", "上下邻排", "最近目标",
            "对手当前单格", "对手当前行", "对手当前列", "我方对应列", "两条平行行", "另一预告行", "相邻空格" };
        static readonly string[] Effects2 = { "直接伤害", "限时护盾", "旧版回能", "下次增伤", "旧版眩晕", "横向移动", "治疗",
            "旧版灼烧", "封锁地块", "部署浮游炮", "下次射击强化", "延长换牌冷却" };
        static readonly string[] EnemyPrefixes = {"normal_", "special_", "alternate_", "ultimate_"};
        Skill EditedAbility
        {
            get
            {
                if(sourceIndex==0) return Current;
                if(sourceIndex==1) return book.ultimate;
                var e = book.enemies[sourceIndex-2];
                return abilityIndex switch { 0=>e.normal, 1=>e.special, 2=>e.alternate, _=>e.ultimate };
            }
        }
        void ReplaceEnemySkill(Skill value)
        {
            var e=book.enemies[sourceIndex-2];
            switch(abilityIndex)
            {
                case 0: e.normal=value; break;
                case 1: e.special=value; break;
                case 2: e.alternate=value; break;
                default: e.ultimate=value; break;
            }
        }

        void DrawSignalSkill(float width)
        {
            GUILayout.Space(6);
            int next=EditorGUI.Popup(ValueRow("招式来源","右上角的预览会播放此处选中的招式"),sourceIndex,Sources);
            if(next!=sourceIndex) {sourceIndex=next;abilityIndex=beatIndex=0;Navigate(0);}
            if(sourceIndex>=2)
            {
                GUILayout.BeginHorizontal();
                for(int i=0;i<Slots.Length;i++)
                    if(Button(Slots[i],"选择单位能力栏",i==abilityIndex)){abilityIndex=i;beatIndex=0;Navigate(0);}
                GUILayout.EndHorizontal();
            }
            var s=EditedAbility;
            if(sourceIndex>=2 && (s?.beats==null || s.beats.Count==0))
            {
                Hint("此栏未装配。轮替技能与大招为可选项。装配大招后，还需在「敌方行为」设置大招周期。");
                if(Button("装配招式","建立一份独立的单位能力配置"))
                    Apply("装配敌方招式",()=>{
                        string id=EnemyPrefixes[abilityIndex]+(sourceIndex-2);
                        var slot=abilityIndex==3 ? SignalDefaults.Finisher(id,false) : SignalDefaults.NewCard();
                        slot.id=id;slot.charge=ChargeRule.None;slot.cost=0;
                        if(abilityIndex==0)slot.beats[0].kind=AttackKind.Basic;
                        ReplaceEnemySkill(slot);
                    },0);
                return;
            }
            if(s==null) { Hint("从左侧新建一张技能牌。"); return; }
            bool card=sourceIndex==0;
            Heading(s.title,$"承诺 {s.commit}  /  恢复 {s.EndTick} 刻");
            s.title=Input("名称",s.title,"战斗预告与牌面所用标题");
            if(card)
            {
                string id=EditorGUI.DelayedTextField(ValueRow("唯一标识","回车后同步远征、标准赛和反击教学引用"),s.id);
                if(id!=s.id && !DesignerChecks.Rename(book,s,id)) ShowNotification(new GUIContent("标识为空或发生冲突"));
            }
            else Text(Row(), "固定标识   "+s.id,Muted,11);
            s.description=Input("说明",s.description,"描述效果及可用反制");
            if(card)
            {
                s.cost=Integer("技能点消耗",s.cost,"出牌扣费，零费牌不充能");
                s.upgradeHaste=Integer("远征强化提速 %",s.upgradeHaste,"0 关闭，1 至 40。仅用于起手锁定、无附带效果的纯白刃牌。按 6 刻向上对齐，预留至少 36 刻移位。");
                if(s.upgradeHaste!=0)
                {
                    var tuned=Neon.Pulse.UpgradeTempo.Apply(s);
                    if(tuned==s)Hint("当前时序不支持提速，或对齐后无变化。请设为 0 或调整事件。",true);
                    else Hint("强化命中刻    "+string.Join(" / ",tuned.beats.Select(x=>x.tick))+
                        "    ·    收招 "+s.EndTick+" → "+tuned.EndTick+" 刻。标准对战不变。");
                }
                s.charge=(ChargeRule)EditorGUI.Popup(ValueRow("终结槽充能","每次施放最多结算一次"),(int)s.charge,Charges);
                s.icon=(Sprite)EditorGUI.ObjectField(ValueRow("可选图标","图标不能改变攻击规则"),s.icon,typeof(Sprite),false);
            }
            GUILayout.BeginHorizontal();
            s.commit=Integer("承诺刻",s.commit,"从启动计算，承诺后不可提前撤销");
            s.after=Integer("末段后摇",s.after,"最后主动段后恢复，部署类以部署事件为准");
            GUILayout.EndHorizontal();
            using(new EditorGUI.DisabledScope(!s.CanReleaseEarly && s.releaseTick==0))
                s.releaseTick=Integer("独立收招刻",s.releaseTick,"0 自动。仅纯封格、先部署后自动射击可提前恢复。已排队的事件保持原刻。");
            if(!s.CanReleaseEarly)
                Hint(s.releaseTick==0 ? "主动招式按末段与后摇恢复。独立收招仅适用于纯灰色封格或蓝色部署。"
                    : "这组事件不再支持独立收招，请将数值改回 0。",s.releaseTick!=0);
            else
            {
                var timing=s.releaseTick==0 ? $"自动收招 {s.AutomaticEndTick} 刻" : s.ValidRelease
                    ? $"手动收招 {s.EndTick} 刻，自动值 {s.AutomaticEndTick} 刻" : "超出范围，已回退自动收招";
                Hint($"{timing}。可填 0 或 {s.MinimumReleaseTick}–{s.AutomaticEndTick}。命中与落地时间独立。",!s.ValidRelease);
            }
            Heading("事件时间轴", "全部相对起手刻   /   120 刻 = 1 秒");
            beatIndex=Mathf.Clamp(beatIndex,0,Mathf.Max(0,s.beats.Count-1));
            if(s.beats.Any(x=>x==null)){ Hint("存在空事件，请在 Inspector 修复。",true);return; }
            DrawSignalTracks(s);
            GUILayout.BeginHorizontal();
            if(Button("＋ 添加","追加独立攻击组"))
            {
                int at=s.beats.Count==0 ? 42 : s.beats.Max(x=>x.tick)+18;
                int group=s.beats.Count==0 ? 1 : s.beats.Max(x=>x.group)+1;
                beatIndex=s.beats.Count;
                Apply("新增第二版事件",()=>s.beats.Add(new Beat { kind=sourceIndex>=2 && abilityIndex==0 ? AttackKind.Basic : AttackKind.Red,
                    tick=at,group=group,power=10 }),0);
            }
            using(new EditorGUI.DisabledScope(s.beats.Count==0))
                if(Button("复制事件","复制会保留攻击组号，同一组的红弧可同时消解"))
                {
                    var c=JsonUtility.FromJson<Beat>(JsonUtility.ToJson(s.beats[beatIndex]));
                    beatIndex++;
                    Apply("复制第二版事件",()=>s.beats.Insert(beatIndex,c),0);
                }
            using(new EditorGUI.DisabledScope(s.beats.Count<2))
            {
                if(Button("按时间排序","保持同刻事件顺序"))
                    Apply("排序第二版事件",()=>{
                        Beat old=s.beats[beatIndex];
                        s.beats=s.beats.OrderBy(x=>x.tick).ToList();
                        beatIndex=s.beats.IndexOf(old);
                    },0);
                if(Button("删除事件","移除选中段",false,true))
                    Apply("删除第二版事件",()=>s.beats.RemoveAt(beatIndex),0);
            }
            GUILayout.EndHorizontal();
            if(s.beats.Count==0) return;
            Beat b=s.beats[beatIndex];
            Heading($"事件 {beatIndex+1:00}",b.Blockable ? "可格挡" : b.kind==AttackKind.White ? "无法格挡，移出预告格" : "非攻击");
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(width-215));
            b.kind=(AttackKind)EditorGUI.Popup(ValueRow("行为类型","攻击形状与可挡性由此决定"),(int)b.kind,Kinds);
            b.group=Integer("攻击组",b.group,"同次施放内，同号追击共享防御结果");
            b.warn=Integer("预告刻",b.warn,"开始显示地面提示的时刻");
            b.lockAt=Integer("锁定刻",b.lockAt,"白刃在伤害前至少 36 刻锁定目标");
            b.tick=Integer("命中刻",b.tick,"与出手刻的时间差");
            b.effect=(Effect)EditorGUI.Popup(ValueRow("效果","标记和附加冷却需有同刻同组基础伤害"),(int)b.effect,Effects2);
            b.aim=(Aim)EditorGUI.Popup(ValueRow("目标形状","自绘模式下位置固定"),(int)b.aim,Aims2);
            b.power=Integer("效果数值",b.power,"横移以格为单位，增伤为固定值");
            b.durationTicks=Integer("持续刻数",b.durationTicks,"临时效果的持续时间。120 刻为 1 秒");
            b.sound=(AudioClip)EditorGUI.ObjectField(ValueRow("可选音效","仅表现层"),b.sound,typeof(AudioClip),false);
            GUILayout.EndVertical();
            GUILayout.Space(10);
            GUILayout.BeginVertical(GUILayout.Width(196));
            DrawMask(b);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            DrawBeatFx(b);
            DrawResponse(s,b);
            GUILayout.Space(8);
            if(card)
            {
                string usedBy=DesignerChecks.OpeningReferences(book,s.id);
                if(usedBy.Length>0)Hint("删除前请先在以下位置换掉这张牌："+usedBy,true);
                using(new EditorGUI.DisabledScope(usedBy.Length>0))
                    if(Button("删除当前技能","移除当前技能及其时间轴",false,true) &&
                        EditorUtility.DisplayDialog("删除技能","移除「"+s.title+"」及其时间轴？","删除","取消"))
                        Apply("删除第二版技能",()=>book.skills.RemoveAt(selected),0,Mathf.Max(0,selected-1));
            }
            if(sourceIndex>=2 && abilityIndex>=2 && Button("卸下招式","仅卸下轮替技或大招",false,true) &&
                EditorUtility.DisplayDialog("卸下招式","清空该能力栏的所有事件？","卸下","取消"))
                Apply("卸下招式",()=>{
                    s.beats.Clear();
                    s.releaseTick=0;
                    if(abilityIndex==3)book.enemies[sourceIndex-2].ultEvery=0;
                },0);
        }

        static List<MotionClip> defaultFxClips;
        static IEnumerable<MotionClip> FxClips()
        {
            var lib=AssetDatabase.LoadAssetAtPath<MotionLibrary>(MotionLibrary.AssetPath);
            if(lib!=null && lib.clips!=null)
                foreach(var clip in lib.clips)if(clip!=null && clip.Error()==null)yield return clip;
            defaultFxClips??=MotionDefaults.Create();
            foreach(var clip in defaultFxClips)yield return clip;
        }
        void ChooseFxMotion(Beat beat)
        {
            var target=book;
            void Bind(string id)
            {
                if(!target || target!=book)return;
                Undo.RecordObject(target,"绑定分段动效");
                beat.fxMotion=id;
                EditorUtility.SetDirty(target);
                Repaint();
            }
            var menu=new GenericMenu();
            menu.AddItem(new GUIContent("仅用内置形态"),string.IsNullOrEmpty(beat.fxMotion),()=>Bind(""));
            menu.AddSeparator("");
            var ids=new HashSet<string>();
            foreach(var clip in FxClips())
            {
                string id=clip.id;
                if(!ids.Add(id))continue;
                menu.AddItem(new GUIContent(clip.name.Replace('/','·')+"   ·   "+id),beat.fxMotion==id,()=>Bind(id));
            }
            menu.ShowAsContext();
        }
        void DrawBeatFx(Beat b)
        {
            Heading("分段特效","仅改变画面  /  数值 0 继承默认");
            GUILayout.BeginHorizontal();
            b.cue=(Cue)EditorGUI.Popup(ValueRow("几何形态","伤害段沿攻击范围绘制。支援段锚定实际生效的位置"),(int)b.cue,Cues);
            b.sprite=(Sprite)EditorGUI.ObjectField(ValueRow("叠加贴图","实际命中或效果成立时叠加。推荐透明底白色 Sprite，运行时乘以行为色"),b.sprite,typeof(Sprite),false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            b.fxIntensity=Number("强度 ×",b.fxIntensity,"0 默认 1，正值限制在 0.25 至 1.6");
            b.fxWidth=Number("宽度 ×",b.fxWidth,"0 默认 1，正值限制在 0.4 至 2");
            b.fxLife=Number("寿命 / 秒",b.fxLife,"0 继承场景拖尾，正值限制在 0.04 至 0.60 秒。与状态持续刻数无关");
            GUILayout.EndHorizontal();
            b.fxMotion=Input("动效 ID",b.fxMotion??"","留空只播放几何形态。使用透明度、缩放、辉光与拖尾轨道，时长匹配本段寿命");
            GUILayout.BeginHorizontal();
            if(Button("从动效库选择","可选用自定义或内置动效"))ChooseFxMotion(b);
            if(Button("恢复默认","清除本段的动效、贴图和三个倍率，保留几何形态及音效"))
                Apply("恢复分段特效",()=>{
                    b.fxWidth=b.fxLife=b.fxIntensity=0;b.fxMotion="";b.sprite=null;
                },0);
            GUILayout.EndHorizontal();
            var fx=new SkillFx(b);
            bool valid=string.IsNullOrEmpty(b.fxMotion) || fx.Motion!=null && FxClips().Any(c=>c.id==fx.Motion);
            string life=b.fxLife>0 && !float.IsInfinity(b.fxLife)?$"{fx.Life:0.00} 秒":"场景拖尾";
            string status=valid?"":"未找到有效动效，使用几何形态。";
            Hint($"生效值    强度 ×{fx.Intensity:0.##}    宽度 ×{fx.Width:0.##}    寿命 {life}。{status}",!valid);
        }

        void DrawSignalTracks(Skill s)
        {
            int end=Mathf.Max(1,s.EndTick);
            foreach(var beat in s.beats) end=Mathf.Max(end,beat.tick);
            Rect r=Row(28+s.beats.Count*30);
            Fill(r,Panel);
            float left=r.x+116, span=r.width-180;
            float X(int n)=>left+span*Mathf.Clamp01((float)n/end);
            Text(new Rect(r.x+5,r.y,108,22),"事件   /   攻击组",Muted,11);
            for(int k=0;k<=4;k++)
            {
                int t=Mathf.RoundToInt((float)end*k/4);
                Text(new Rect(X(t)-28,r.y,56,22),t.ToString(),Muted,11,false,TextAnchor.MiddleCenter);
                Fill(new Rect(X(t),r.y+21,1,r.height-24),Line);
            }
            for(int i=0;i<s.beats.Count;i++)
            {
                Beat b=s.beats[i];
                float y=r.y+24+i*30;
                Color color=SignalDefaults.ColorFor(b.kind);
                if(Press(new Rect(r.x+5,y,100,24),$"{i+1:00}   ·   组 {b.group}","选中这一段编辑详细规则",i==beatIndex))
                { beatIndex=i;GUI.FocusControl(null);GUIUtility.ExitGUI(); }
                Fill(new Rect(X(b.warn),y+8,Mathf.Max(1,X(b.tick)-X(b.warn)),8),Color.Lerp(Panel,color,.28f));
                Fill(new Rect(X(b.lockAt),y+10,Mathf.Max(1,X(b.tick)-X(b.lockAt)),4),color);
                Fill(new Rect(X(b.tick)-4,y+5,8,14),color);
                Text(new Rect(r.xMax-59,y,54,24),b.Blockable?"挡":b.kind==AttackKind.White?"移":"—",color,12,true,TextAnchor.MiddleCenter);
                int id=GUIUtility.GetControlID(FocusType.Passive);
                var lane=new Rect(left-5,y,span+10,24);
                EditorGUIUtility.AddCursorRect(lane,MouseCursor.SlideArrow);
                var ev=Event.current;
                if(ev.type==EventType.MouseDown && ev.button==0 && lane.Contains(ev.mousePosition))
                {
                    beatIndex=i;
                    GUI.FocusControl(null);
                    dragLength=end;
                    GUIUtility.hotControl=id;
                    ev.Use();
                }
                if(GUIUtility.hotControl==id && ev.type==EventType.MouseDrag)
                {
                    b.tick=Mathf.Max(1,Mathf.RoundToInt((ev.mousePosition.x-left)/span*dragLength));
                    GUI.changed=true;
                    ev.Use();
                }
                if(GUIUtility.hotControl==id && ev.type==EventType.MouseUp){GUIUtility.hotControl=0;ev.Use();}
            }
            Fill(new Rect(X(s.commit),r.y+22,1,r.height-24),Gold);
            Fill(new Rect(X(s.EndTick),r.y+22,2,r.height-24),Teal);
            Hint("浅带为预告，实线为已锁定，方块为命中。金线承诺，青线收招。拖动轨道调整命中刻。");
            if(end>s.EndTick && s.ValidRelease && s.CanReleaseEarly)
                Hint($"第 {s.EndTick} 刻可以行动。已安排的末段在第 {end} 刻生效，晚 {end-s.EndTick} 刻。");
        }
        int dragLength;
        int response;
        static readonly string[] Responses={"原地承受","提前格挡","完美格挡","移出范围"};
        void DrawResponse(Skill skill,Beat b)
        {
            if(b.effect!=Effect.Damage) return;
            Heading("单段防御推演","无护盾、无增伤、回点冷却就绪");
            GUILayout.BeginHorizontal();
            for(int i=0;i<Responses.Length;i++)
                if(Button(Responses[i],"只推演选中伤害段，实战请用右上角预览",i==response)) response=i;
            GUILayout.EndHorizontal();
            var rules=book.rules;
            bool guard=response==1 && b.Blockable, perfect=response==2 && b.Blockable;
            int damage=response==3 || perfect ? 0 : guard ? (b.power*(100-rules.reduction)+50)/100 : b.power;
            string result=response==3 ? "假定已离开目标区域" : perfect ? "S 时按下，完美挡" :
                guard ? $"S−{rules.perfectTicks} 时按下，普通挡" : response>0 ? "白刃穿过防御" : "未格挡";
            int fuel=sourceIndex==0 && response==0 && skill.charge==ChargeRule.Hit ? Mathf.Min(skill.cost,rules.chargeCap) : 0;
            int cost=sourceIndex==0 ? skill.cost : 0;
            Hint($"{result}   /   预计失血 {damage}   /   防守方回点 +{(perfect?1:0)}。");
            Hint($"出手扣费 {cost}   /   首次有效命中预计蓄能 +{fuel}。多段、剩余容量与地形请以实战为准。");
        }
    }
}
