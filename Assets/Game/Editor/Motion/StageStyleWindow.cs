using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Neon.MotionLab.Editor
{
    public sealed class StageStyleWindow : EditorWindow
    {
        const int All=(1<<StageStyle.SceneCount)-1;
        static readonly string[] Events={"连播","战斗盘入场","开场标题","命中","完美格挡","技能点","结算","场景切换","候选牌飞入","手牌补入","悬停","选中确认","聚焦格子","推进镜头","逐排升降"};
        static readonly string[] Pages={"画面参数","动效绑定","战场调度"};
        static int FirstDirection=>StageStyle.Semantics.Count+1;
        static readonly string[] CopyModes={"参数及动效","仅画面参数","仅动效绑定"};
        static readonly string[] SpeedLabels={"0.25×","0.5×","1×","2×"};
        static readonly float[] Speeds={.25f,.5f,1,2};

        [SerializeField] StageStyleLibrary library;
        [SerializeField] int scene,page,eventIndex,copyMode,targets,speed=2;
        [SerializeField] bool reduced,repeat=true;
        [SerializeField] float time;
        readonly StageStylePreview reel=new StageStylePreview();
        readonly Dictionary<string,MotionClip> clips=new Dictionary<string,MotionClip>(StringComparer.Ordinal);
        readonly List<string> ids=new List<string>();
        MotionPlayer player;
        MotionLibrary motions;
        StageSequenceAsset bossArrival,journeyClear;
        string[] clipNames,directionNames;
        string issue,motionIssue;
        Vector2 scroll,sceneScroll;
        bool playing;
        int motionRevision;
        double last,inspectAt;
        StageStyle Current=>library?library.Find((StageScene)scene):null;

        [MenuItem("霓虹断层/战斗表现",false,33)]
        public static void Open()=>Edit(null);
        public static void Edit(StageStyleLibrary selected)
        {
            var window=GetWindow<StageStyleWindow>("战斗表现");
            if(selected)window.Select(selected);
            window.Show();
        }
        void OnEnable()
        {
            minSize=new Vector2(1040,620);
            if(!library)library=AssetDatabase.LoadAssetAtPath<StageStyleLibrary>(StageStyleLibrary.AssetPath);
            Undo.undoRedoPerformed+=UndoChanged;
            RefreshMotions();
            Play();
        }
        void OnDisable()=>Undo.undoRedoPerformed-=UndoChanged;
        void OnFocus()=>RefreshMotions();
        void UndoChanged(){RefreshMotions();Repaint();}
        void RefreshMotions()
        {
            const string folder="Assets/Game/Motion/Resources/";
            bossArrival=AssetDatabase.LoadAssetAtPath<StageSequenceAsset>(folder+StageStyle.BossEntryResource+".asset");
            journeyClear=AssetDatabase.LoadAssetAtPath<StageSequenceAsset>(folder+StageStyle.VictoryResource+".asset");
            motions=AssetDatabase.LoadAssetAtPath<MotionLibrary>(MotionLibrary.AssetPath);
            motionRevision=motions?EditorUtility.GetDirtyCount(motions):0;
            motionIssue=motions?motions.Error():null;
            clips.Clear();ids.Clear();
            if(motions&&motions.clips!=null)Register(motions.clips);
            Register(MotionDefaults.Catalog());
            player=new MotionPlayer(clips.Values,false);
            clipNames=new string[ids.Count];
            for(int i=0;i<ids.Count;i++)clipNames[i]=clips[ids[i]].name+"    "+ids[i];
            directionNames=new string[clipNames.Length+1];
            directionNames[0]="内置曲线";Array.Copy(clipNames,0,directionNames,1,clipNames.Length);
            Validate();
        }
        void Register(IEnumerable<MotionClip> list)
        {
            foreach(var clip in list)
            {
                if(clip==null||clip.Error()!=null||clips.ContainsKey(clip.id))continue;
                clips.Add(clip.id,clip);ids.Add(clip.id);
            }
        }
        void Validate()
        {
            issue=library?library.Error(player):null;
            var s=Current;
            if(s==null)return;
            // Invalid values stay visible to the author, but never reach GUI geometry.
            if(s.Error()!=null)s=new StageStyle {scene=(StageScene)scene};
            eventIndex=Clamp(eventIndex,0,Events.Length-1);
            reel.Configure(s,clips,eventIndex-1,reduced,player);
            time=Clamp(time,0,reel.Duration);
        }
        void Select(StageStyleLibrary value)
        {
            library=value;targets=0;Choose(0);
        }
        void Choose(int index)
        {
            scene=index;targets&=~(1<<scene);scroll=Vector2.zero;
            if(Event.current!=null)GUI.FocusControl(null);
            Seek(0);
        }
        void Seek(int index)
        {
            eventIndex=index;time=0;Validate();Play();
        }
        void Play()
        {
            if(time>=reel.Duration)time=0;
            playing=true;last=EditorApplication.timeSinceStartup;
        }
        void Update()
        {
            double now=EditorApplication.timeSinceStartup;
            if(now>=inspectAt)
            {
                inspectAt=now+.4;
                if(motions&&EditorUtility.GetDirtyCount(motions)!=motionRevision){RefreshMotions();Repaint();}
            }
            if(!playing||Current==null||reel.Duration<=0)return;
            time+=(float)Math.Min(.1,now-last)*Speeds[speed];last=now;
            if(time>=reel.Duration)
            {
                if(repeat)time%=reel.Duration;
                else{playing=false;time=reel.Duration;}
            }
            Repaint();
        }
        void Record(string name)=>Undo.RecordObject(library,name);
        void Dirty()
        {
            EditorUtility.SetDirty(library);
            Validate();Repaint();
        }
        static bool Tool(string name,int width)=>GUILayout.Button(name,EditorStyles.toolbarButton,GUILayout.Width(width));
        void OnGUI()
        {
            using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var chosen=(StageStyleLibrary)EditorGUILayout.ObjectField(library,typeof(StageStyleLibrary),false,GUILayout.Width(219));
                if(chosen!=library)Select(chosen);
                if(Tool("默认库",62))
                {
                    StageStyleTools.EnsureDefaults();
                    Select(AssetDatabase.LoadAssetAtPath<StageStyleLibrary>(StageStyleLibrary.AssetPath));
                }
                if(Tool("刷新动效",72))RefreshMotions();
                if(Tool("动效时间轴",88))MotionWindow.Open();
                GUILayout.FlexibleSpace();
                if(Tool("撤销",46)){Undo.PerformUndo();GUIUtility.ExitGUI();}
                if(Tool("重做",46)){Undo.PerformRedo();GUIUtility.ExitGUI();}
                using(new EditorGUI.DisabledScope(!library))
                if(Tool("保存表现库",96))
                {
                    RefreshMotions();
                    if(issue!=null)ShowNotification(new GUIContent("请先修正表现库提示"));
                    else{AssetDatabase.SaveAssetIfDirty(library);ShowNotification(new GUIContent("表现库已保存"));}
                }
            }
            if(!library)
            {
                EditorGUILayout.HelpBox("点击「默认库」创建或加载六场景配置。已有表现库和动效库都会保留。",MessageType.Info);
                return;
            }
            if(issue!=null)
            {
                using(new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox(issue,MessageType.Warning);
                    if(GUILayout.Button("整理缺项与重复项",GUILayout.Width(139),GUILayout.Height(34)))Repair();
                }
            }
            if(motionIssue!=null)EditorGUILayout.HelpBox("动效时间轴待检查。"+motionIssue+" 预览采用首个有效 ID。",MessageType.Warning);
            if(AssetDatabase.GetAssetPath(library)!=StageStyleLibrary.AssetPath)
                EditorGUILayout.HelpBox("当前编辑自定义副本。默认运行时加载 Resources/Neon/StageStyleLibrary。",MessageType.Info);
            using(new EditorGUILayout.HorizontalScope())
            {
                Scenes();
                var selected=Current;
                if(selected==null)
                {
                    EditorGUILayout.HelpBox("此场景缺失或重复。请先整理表现库。",MessageType.Info);
                    return;
                }
                Preview(selected);
                using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox,GUILayout.Width(358),GUILayout.ExpandHeight(true)))
                {
                    int next=GUILayout.Toolbar(page,Pages);
                    if(next!=page)
                    {
                        page=next;scroll=Vector2.zero;GUI.FocusControl(null);
                        if(page==2 && eventIndex<FirstDirection)Seek(FirstDirection);
                    }
                    scroll=EditorGUILayout.BeginScrollView(scroll);
                    float saved=EditorGUIUtility.labelWidth;
                    try
                    {
                        EditorGUIUtility.labelWidth=143;
                        if(page==0)Appearance(selected);
                        else if(page==1)Bindings(selected);
                        else Directions(selected);
                    }
                    finally{EditorGUIUtility.labelWidth=saved;EditorGUILayout.EndScrollView();}
                    if(GUILayout.Button("恢复本场景全部默认值"))
                    {
                        Record("恢复本场景默认配置");
                        selected.CopyFrom(new StageStyle());Dirty();
                    }
                }
            }
        }
        void Scenes()
        {
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox,GUILayout.Width(184),GUILayout.ExpandHeight(true)))
            {
                sceneScroll=EditorGUILayout.BeginScrollView(sceneScroll);
                GUILayout.Label("场景",EditorStyles.boldLabel);
                for(int i=0;i<StageStyle.SceneCount;i++)
                {
                    var id=(StageScene)i;
                    var item=library.Find(id);
                    var r=GUILayoutUtility.GetRect(144,39,GUILayout.ExpandWidth(true));
                    if(GUI.Button(r,GUIContent.none,GUIStyle.none))Choose(i);
                    if(scene==i)EditorGUI.DrawRect(r,new Color(.18f,.56f,.88f,.36f));
                    GUI.Label(new Rect(r.x+6,r.y+3,112,17),StageStyle.SceneName(id),EditorStyles.boldLabel);
                    GUI.Label(new Rect(r.x+6,r.y+19,118,17),i<4?"远征  /  0"+(i+1):i==4?"训练与教学":"所有对战",EditorStyles.miniLabel);
                    if(item==null||item.Error(player)!=null)GUI.Label(new Rect(r.xMax-23,r.y+8,20,20),"!");
                    else
                    {
                        EditorGUI.DrawRect(new Rect(r.xMax-28,r.y+14,10,10),item.heroColor);
                        EditorGUI.DrawRect(new Rect(r.xMax-15,r.y+14,10,10),item.enemyColor);
                    }
                }
                GUILayout.Space(9);GUILayout.Label("从当前场景同步到",EditorStyles.boldLabel);
                for(int i=0;i<StageStyle.SceneCount;i++)
                {
                    if(i==scene)continue;
                    int flag=1<<i;
                    bool mark=EditorGUILayout.ToggleLeft(StageStyle.SceneName((StageScene)i),(targets&flag)!=0);
                    targets=mark?targets|flag:targets&~flag;
                }
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Button("全选"))targets=All&~(1<<scene);
                    if(GUILayout.Button("清空"))targets=0;
                }
                copyMode=EditorGUILayout.Popup(copyMode,CopyModes);
                using(new EditorGUI.DisabledScope(targets==0||issue!=null))
                    if(GUILayout.Button("同步到选中场景",GUILayout.Height(26)))Sync();
                EditorGUILayout.HelpBox("同步会覆盖目标中选定的内容，可撤销。动效同步包含远征编排引用，共用同一资产的场景会一起更新。",MessageType.None);
                EditorGUILayout.EndScrollView();
            }
        }
        void Sync()
        {
            var source=Current;
            Record("同步多个场景的表现");
            foreach(var target in library.styles)
                if(target!=source&&(targets&(1<<(int)target.scene))!=0)
                    target.CopyFrom(source,copyMode!=2,copyMode!=1);
            targets=0;Dirty();ShowNotification(new GUIContent("已同步，可撤销"));
        }
        void Repair()
        {
            if(!EditorUtility.DisplayDialog("整理结构","保留每个场景和语义的第一条有效配置，补齐缺失项，移除重复与未知条目。无效数值需单独修正。可撤销。","整理","取消"))return;
            Record("整理表现库结构");
            var cleaned=StageStyle.Defaults();
            for(int i=0;i<cleaned.Count;i++)
            {
                var old=library.styles?.Find(s=>s!=null&&(int)s.scene==i);
                if(old==null)continue;
                var restored=cleaned[i].bindings;
                foreach(var key in restored)
                {
                    var match=old.bindings?.Find(b=>b!=null&&b.semantic==key.semantic&&MotionRules.ValidId(b.id)&&player.Has(b.id));
                    if(match!=null)key.id=match.id;
                }
                old.bindings=restored;cleaned[i]=old;
            }
            library.styles=cleaned;Dirty();GUIUtility.ExitGUI();
        }
        void Preview(StageStyle selected)
        {
            using(new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
            {
                using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                {
                    if(Tool("重播",44))Seek(eventIndex);
                    if(Tool(playing?"暂停":"播放",44)){if(playing)playing=false;else Play();}
                    repeat=GUILayout.Toggle(repeat,"循环",EditorStyles.toolbarButton,GUILayout.Width(43));
                    bool low=GUILayout.Toggle(reduced,"减弱",EditorStyles.toolbarButton,GUILayout.Width(43));
                    if(low!=reduced){reduced=low;Seek(eventIndex);}
                    speed=EditorGUILayout.Popup(speed,SpeedLabels,EditorStyles.toolbarPopup,GUILayout.Width(57));
                    GUILayout.FlexibleSpace();
                    int index=EditorGUILayout.Popup(eventIndex,Events,EditorStyles.toolbarPopup,GUILayout.Width(116));
                    if(index!=eventIndex)Seek(index);
                }
                GUILayout.Space(6);
                var area=GUILayoutUtility.GetRect(240,Clamp(position.height*.48f,233,415),GUILayout.ExpandWidth(true));
                reel.Paint(area,time);
                using(new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label($"{time*1000:0} / {reel.Duration*1000:0} ms",EditorStyles.miniLabel,GUILayout.Width(121));
                    EditorGUI.BeginChangeCheck();
                    float t=GUILayout.HorizontalSlider(time,0,reel.Duration);
                    if(EditorGUI.EndChangeCheck()){time=t;playing=false;}
                }
                GUILayout.Label(StageStyle.SceneName(selected.scene)+"   /   "+reel.ClipName,EditorStyles.boldLabel);
                if(eventIndex!=0)GUILayout.Label(reel.Id,EditorStyles.miniLabel);
                EditorGUILayout.HelpBox(eventIndex==0?"连播演示入场、两次命中、完美格挡、获得技能点及结算。拖动时间尺可暂停检查。":
                    eventIndex>=FirstDirection?"聚焦和升降时，白色菱形表示目标格。拖动时间尺检查起动和复位。预览采用满强度，自动演出会降低幅度。":
                    eventIndex==3?"两击间隔 115 毫秒。镜头间隔大于这个值时，第二击保留刀弧与碎片，不再启动镜头冲击。":
                    "在「动效绑定」中修改所用时间轴。预览使用同一采样器，末尾短暂停留便于观察。",MessageType.None);
                if(reduced)EditorGUILayout.HelpBox("减弱模式关闭浮动、位移、碎片和镜头震动，点数直接入槽。每段时间轴最多播放 80 毫秒。",MessageType.Info);
                if(selected.Error()!=null)EditorGUILayout.HelpBox("当前值无效，预览临时采用默认参数。",MessageType.Warning);
                GUILayout.FlexibleSpace();
                EditorGUILayout.LabelField("预览为缩放示意，不影响正在进行的战斗判定。",EditorStyles.miniLabel);
            }
        }
        void Slider(string label,ref float value,float min,float max,float units=1)
        {
            float shown=MotionRules.In(value,min,max)?value:min;
            EditorGUI.BeginChangeCheck();
            float next=EditorGUILayout.Slider(label,shown*units,min*units,max*units)/units;
            if(!EditorGUI.EndChangeCheck()||!MotionRules.In(next,min,max))return;
            Record("调整"+label);value=next;Dirty();
        }
        void Tint(string label,ref Color color)
        {
            EditorGUI.BeginChangeCheck();
            Color next=EditorGUILayout.ColorField(new GUIContent(label),color,true,false,false);
            if(!EditorGUI.EndChangeCheck())return;
            Record("修改"+label);color=next;Dirty();
        }
        void Group(string title,int preview)
        {
            GUILayout.Space(5);
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(title,EditorStyles.boldLabel);
                if(GUILayout.Button("预览",EditorStyles.miniButton,GUILayout.Width(50)))Seek(preview);
            }
        }
        void Appearance(StageStyle s)
        {
            Group("战斗盘与角色",1);
            Tint("我方场地",ref s.heroColor);Tint("对方场地",ref s.enemyColor);
            Slider("浮动幅度  px",ref s.bobAmplitude,0,10);
            Slider("角频率  rad/s",ref s.bobFrequency,0,6);
            Slider("入场位移  px",ref s.entryTravel,0,90);
            Slider("角色大小  ×",ref s.actorScale,.65f,1.3f);
            Group("命中与刀弧",3);
            Slider("碎片密度  ×",ref s.fragmentDensity,0,2.5f);
            Slider("碎片长度  ×",ref s.fragmentLength,.25f,2);
            Slider("刀弧宽度  ×",ref s.arcWidth,.25f,2);
            Slider("拖尾时长  ms",ref s.trailSeconds,.04f,.6f,1000);
            Group("镜头冲击",3);
            Slider("最短间隔  ms",ref s.impactGap,0,.8f,1000);
            Slider("震幅上限  px",ref s.shakeLimit,0,6);
            Group("技能点轨迹",5);
            Slider("弓高  px",ref s.pointHeight,0,180);
            Slider("侧移  px",ref s.pointSide,-180,180);
            EditorGUILayout.HelpBox("弓高缩放点数动效的 Y 轨道。负侧移向左，正侧移向右。",MessageType.None);
        }
        void Directions(StageStyle s)
        {
            EditorGUI.BeginChangeCheck();
            bool skip=EditorGUILayout.Toggle("关闭自动演出",s.skipAutoDirection);
            if(EditorGUI.EndChangeCheck())
            {
                Record("调整战场自动演出");s.skipAutoDirection=skip;Dirty();
            }
            EditorGUILayout.HelpBox("自动演出用于远征入场、胜利结算和非对战大招。关闭后仍可手动调用。减弱动态时停用自动编排。",MessageType.None);
            if((uint)s.scene<4)
            {
                SequenceSlot(s,false,ref s.entrySequence,ref s.skipEntrySequence,bossArrival);
                SequenceSlot(s,true,ref s.victorySequence,ref s.skipVictorySequence,journeyClear);
            }
            GUILayout.Label("预览目标",EditorStyles.boldLabel);
            reel.Right=EditorGUILayout.Toggle("站在右侧",reel.Right);
            reel.Cell=EditorGUILayout.IntSlider("队内格号",reel.Cell,0,15);
            EditorGUILayout.HelpBox("格号按行从 0 至 15，每行第四格靠近中线。预览目标不会写入场景。",MessageType.None);

            Direction("聚焦格子",StageCue.Focus,s,ref s.focusPixels,18,"横移  px",ref s.focusMotion);
            Direction("推进镜头",StageCue.Push,s,ref s.pushPercent,3,"放大  %",ref s.pushMotion);
            Direction("逐排升降",StageCue.Wave,s,ref s.wavePixels,8,"波幅  px",ref s.waveMotion);
            EditorGUILayout.HelpBox("数值 0 采用默认值。可以绑定动效的「行程」轨道调整节奏，忽略震动、位移和标记。",MessageType.None);
        }
        void SequenceSlot(StageStyle style,bool victory,ref StageSequenceAsset value,ref bool disabled,StageSequenceAsset sample)
        {
            GUILayout.Space(6);
            string title=victory?"远征胜利":"远征入场";
            float cap=style.SequenceLimit(victory,player);
            GUILayout.Label($"{title}    /    上限 {cap*1000:0} ms",EditorStyles.boldLabel);
            var chosen=(StageSequenceAsset)EditorGUILayout.ObjectField("自定义编排",value,typeof(StageSequenceAsset),false);
            if(chosen!=value)
            {
                Record("切换"+title+"编排");value=chosen;disabled=false;Dirty();
            }
            var resolved=value?value:sample;
            string status=disabled?"已停用":value?"使用指定资产":victory?"默认 · 每次远征胜利":"默认 · 仅首领入场，普通战为短波";
            if(style.skipAutoDirection)status+="  /  自动演出已关闭";
            GUILayout.Label(status,EditorStyles.miniLabel);
            if(resolved&&!disabled)
            {
                var problem=style.SequenceError(resolved.sequence,victory,player,out var seconds);
                if(problem!=null)EditorGUILayout.HelpBox(problem+" 运行时会跳过该编排。",MessageType.Warning);
                else GUILayout.Label($"{resolved.sequence.title}    {seconds*1000:0} ms",EditorStyles.miniLabel);
            }
            else if(!disabled)EditorGUILayout.HelpBox("示例资产缺失，请指定自定义编排。",MessageType.Warning);
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUI.DisabledScope(!resolved))
                    if(GUILayout.Button("编辑与预览"))StageSequenceWindow.Edit(resolved);
                using(new EditorGUI.DisabledScope(disabled))
                    if(GUILayout.Button("清除并停用"))
                    {
                        Record("清除"+title+"编排");value=null;disabled=true;Dirty();
                    }
                using(new EditorGUI.DisabledScope(!disabled&&!value))
                    if(GUILayout.Button("恢复默认"))
                    {
                        Record("恢复"+title+"编排");value=null;disabled=false;Dirty();
                    }
            }
            GUILayout.Space(4);
        }
        void Direction(string name,StageCue cue,StageStyle style,ref float value,float max,string label,ref string id)
        {
            int index=FirstDirection+(int)cue;
            Group(name,index);
            Slider(label,ref value,0,max);
            GUILayout.Label($"生效值 {style.DirectionAmount(cue):0.##}    默认时长 {StageDirector.Duration(cue)*1000:0} ms",EditorStyles.miniLabel);
            int current=string.IsNullOrEmpty(id)?0:ids.IndexOf(id)+1;
            if(current==0&&!string.IsNullOrEmpty(id))
            {
                EditorGUILayout.HelpBox("无法找到「"+id+"」，将使用内置曲线。",MessageType.Warning);
                current=-1;
            }
            int next=EditorGUILayout.Popup("行程曲线",current,directionNames);
            if(next<0 || next==current)return;
            Record("调整战场调度曲线");
            id=next==0?"":ids[next-1];Dirty();Seek(index);
        }
        void Bindings(StageStyle s)
        {
            EditorGUILayout.HelpBox("为本场景指定每个事件使用的时间轴。多个事件可以共用一个动效。",MessageType.None);
            for(int i=0;i<StageStyle.Semantics.Count;i++)
            {
                string key=StageStyle.Semantics[i];
                var entry=s.Find(key);
                using(new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(Events[i+1],EditorStyles.boldLabel);
                    if(GUILayout.Button("预览",EditorStyles.miniButton,GUILayout.Width(50)))Seek(i+1);
                    if(entry!=null&&GUILayout.Button("默认",EditorStyles.miniButton,GUILayout.Width(50)))
                    {
                        Record("恢复动效绑定");entry.id=key;Dirty();
                    }
                }
                if(entry==null){EditorGUILayout.HelpBox("语义缺失或重复，请整理。",MessageType.Warning);continue;}
                int current=ids.IndexOf(entry.id);
                int next=EditorGUILayout.Popup(current,clipNames);
                if(next>=0&&next<ids.Count&&next!=current)
                {
                    Record("修改动效绑定");entry.id=ids[next];Dirty();Seek(i+1);
                }
                if(key==MotionIds.Scene&&current>=0&&!clips[ids[current]].markers.Exists(m=>m.id=="cover"))
                    EditorGUILayout.HelpBox("换场动效缺少 cover 标记，将在播放结束时切换。",MessageType.Warning);
                GUILayout.Space(5);
            }
        }
    }
}
