using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Neon.MotionLab.Editor
{
    [CustomEditor(typeof(StageSequenceAsset))]
    sealed class StageSequenceInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var asset=(StageSequenceAsset)target;
            var take=asset.sequence;
            EditorGUILayout.LabelField(take?.title??"空编排",EditorStyles.boldLabel);
            if(take!=null)EditorGUILayout.LabelField($"{take.id}    {take.bpm:0.#} 拍 / 分钟    {take.steps?.Count??0} 个片段");
            if(GUILayout.Button("编辑与预览舞台编排",GUILayout.Height(28)))StageSequenceWindow.Edit(asset);
        }
    }

    public sealed class StageSequenceWindow : EditorWindow
    {
        static readonly string[] Actions={"动效","聚焦格子","推进镜头","逐排升降"};
        static readonly string[] Scenes=Array.ConvertAll((StageScene[])Enum.GetValues(typeof(StageScene)),StageStyle.SceneName);
        static readonly string[] Speeds={"¼速","半速","原速","倍速"};
        static readonly Color Blue=new Color32(80,181,246,255),Red=new Color32(255,85,103,255),
            Ink=new Color32(12,20,33,255),Deck=new Color32(32,48,69,255),Snow=new Color32(238,245,255,255);
        [SerializeField] StageSequenceAsset asset;
        [SerializeField] int selected,scene,cell=6,speed=2;
        [SerializeField] bool right,reduced,loop=true;
        [SerializeField] float cursor;
        readonly List<string> ids=new();
        string[] clips,curves;
        MotionPlayer motion;
        StageDirector director;
        StageSequencePlayer player;
        StageStyles styles;
        StageStyle style;
        StageSequence Take=>asset?asset.sequence:null;
        List<StageStep> Items=>Take?.steps;
        string issue;
        bool running;
        double last;
        Vector2 scroll,settings;
        int drag=-1;
        float dragAt,dragX,dragScale;
        GUIStyle heading;
        float Beat=>60/Clamp(Take.bpm,30,300);

        [MenuItem("霓虹断层/舞台编排",false,35)]
        public static void Open()=>Edit(Selection.activeObject as StageSequenceAsset);
        public static void Edit(StageSequenceAsset value)
        {
            var w=GetWindow<StageSequenceWindow>("舞台编排");
            if(value)w.Select(value);
            w.Show();
        }
        void OnEnable()
        {
            minSize=new Vector2(970,650);
            Undo.undoRedoPerformed+=Rebuild;
            EditorApplication.projectChanged+=Reload;
            Reload();
        }
        void OnDisable()
        {
            Undo.undoRedoPerformed-=Rebuild;
            EditorApplication.projectChanged-=Reload;
        }
        void OnFocus()=>Reload();
        void Reload()
        {
            var lib=AssetDatabase.LoadAssetAtPath<MotionLibrary>(MotionLibrary.AssetPath);
            ids.Clear();
            var names=new List<string>();
            void Register(List<MotionClip> source)
            {
                if(source==null)return;
                foreach(var c in source)
                {
                    if(c==null||c.Error()!=null||ids.Contains(c.id))continue;
                    ids.Add(c.id);names.Add(c.name+"    "+c.id);
                }
            }
            if(lib)Register(lib.clips);
            Register(MotionDefaults.Catalog());
            clips=names.ToArray();
            names.Insert(0,"跟随场景设置");
            curves=names.ToArray();
            motion=new MotionPlayer(lib);
            director=new StageDirector(motion);
            player=new StageSequencePlayer(motion,director);
            styles=new StageStyles(AssetDatabase.LoadAssetAtPath<StageStyleLibrary>(StageStyleLibrary.AssetPath),motion);
            Rebuild();
        }
        void Select(StageSequenceAsset value)
        {
            asset=value;cursor=0;selected=0;drag=-1;running=false;scroll=default;
            Rebuild();
        }
        void Create()
        {
            string path=EditorUtility.SaveFilePanelInProject("创建舞台编排","StageSequence","asset","选择项目中的保存位置");
            if(string.IsNullOrEmpty(path))return;
            path=AssetDatabase.GenerateUniqueAssetPath(path);
            var item=CreateInstance<StageSequenceAsset>();
            AssetDatabase.CreateAsset(item,path);
            Select(item);EditorGUIUtility.PingObject(item);
        }
        void Rebuild()
        {
            if(motion==null)return;
            scene=Clamp(scene,0,Scenes.Length-1);cell=Clamp(cell,0,15);speed=Clamp(speed,0,3);
            motion.ReducedMotion=reduced;style=styles[(StageScene)scene];
            issue=Take==null?"请选择或新建编排。":Take.Error(style,motion);
            selected=Clamp(selected,0,Max(0,(Items?.Count??0)-1));
            if(issue==null)Seek(cursor);
            else{running=false;player.Stop(true);director.Reset(true);}
            Repaint();
        }
        void Change(Action edit)
        {
            Undo.RecordObject(asset,"编辑舞台编排");edit();EditorUtility.SetDirty(asset);Rebuild();
        }
        void Seek(float seconds)
        {
            if(issue!=null)return;
            director.Reset(true);
            player.Play(Take,style,cell,right);
            float goal=Clamp(seconds,0,player.Duration);
            // Replay the same short frame intervals when scrubbing backwards.
            // No playhead, camera or marker in the actual game is touched.
            for(int i=0;i<1801 && player.Time<goal;i++)Step(Min(1/30f,goal-player.Time));
            cursor=player.Time;
        }
        void Step(float dt)
        {
            player.Advance(dt);director.Tick(dt);
        }
        void Update()
        {
            if(!running||issue!=null||!asset)return;
            double now=EditorApplication.timeSinceStartup;
            float dt=Min(.06f,(float)(now-last))*(.25f*(1<<speed));last=now;
            Step(dt);cursor=player.Time;
            if(!player.Active){if(loop)Seek(0);else running=false;}
            Repaint();
        }

        static bool Tool(string title,float width)=>GUILayout.Button(title,EditorStyles.toolbarButton,GUILayout.Width(width));
        void OnGUI()
        {
            using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if(Tool("新建编排",74)){Create();GUIUtility.ExitGUI();}
                var item=(StageSequenceAsset)EditorGUILayout.ObjectField(asset,typeof(StageSequenceAsset),false,GUILayout.MinWidth(160));
                if(item!=asset){Select(item);GUIUtility.ExitGUI();}
                using(new EditorGUI.DisabledScope(!asset||issue!=null))
                    if(Tool("保存",50)){AssetDatabase.SaveAssetIfDirty(asset);ShowNotification(new GUIContent("编排已保存"));}
                if(Tool("撤销",48)){Undo.PerformUndo();GUIUtility.ExitGUI();}
                if(Tool("重做",48)){Undo.PerformRedo();GUIUtility.ExitGUI();}
                GUILayout.FlexibleSpace();
                if(Tool("动效时间轴",90))MotionWindow.Open();
                if(Tool("战斗表现",78))StageStyleWindow.Open();
            }
            if(!asset||Take==null)
            {
                EditorGUILayout.Space(22);
                EditorGUILayout.HelpBox("新建一份编排即可试播开场样例。普通动效按键名采样，镜头和升降由战场调度器播放。",MessageType.Info);
                if(asset&&GUILayout.Button("初始化空资产"))Change(()=>asset.sequence=StageSequence.Intro());
                return;
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUILayout.VerticalScope(GUILayout.Width(position.width-338)))
                {
                    Transport();
                    var stage=GUILayoutUtility.GetRect(100,Max(222,position.height*.42f),GUILayout.ExpandWidth(true));
                    DrawStage(stage);
                    EditorGUILayout.Space(4);
                    using(new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("节拍时间轴    拖动片段以 ⅛ 拍对齐，按住 Alt 自由移动",EditorStyles.boldLabel);
                        if(GUILayout.Button("添加片段",GUILayout.Width(80)))Append(null);
                    }
                    var area=GUILayoutUtility.GetRect(100,164,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
                    Timeline(area);
                }
                using(var panel=new EditorGUILayout.ScrollViewScope(settings,GUILayout.Width(326)))
                {
                    settings=panel.scrollPosition;
                    Inspector();
                }
            }
            EditorGUILayout.HelpBox(issue??"点击刻度定位。点击舞台格子可更换预览目标，选中固定目标片段时将改写该片段的格子。",issue==null?MessageType.Info:MessageType.Warning);
        }
        void Transport()
        {
            using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using(new EditorGUI.DisabledScope(issue!=null))
                {
                    if(Tool(running?"暂停":"播放",46))
                    {
                        if(!player.Active)Seek(0);
                        last=EditorApplication.timeSinceStartup;running=!running;
                    }
                    if(Tool("回到开头",72)){running=false;Seek(0);}
                    loop=GUILayout.Toggle(loop,"循环",EditorStyles.toolbarButton,GUILayout.Width(42));
                    speed=EditorGUILayout.Popup(speed,Speeds,EditorStyles.toolbarPopup,GUILayout.Width(60));
                }
                EditorGUI.BeginChangeCheck();
                scene=EditorGUILayout.Popup(scene,Scenes,EditorStyles.toolbarPopup,GUILayout.Width(112));
                reduced=GUILayout.Toggle(reduced,"减弱动态",EditorStyles.toolbarButton,GUILayout.Width(80));
                if(EditorGUI.EndChangeCheck())Rebuild();
                GUILayout.FlexibleSpace();
                GUILayout.Label(issue==null?$"{cursor/Beat:0.00} 拍     {cursor:0.00} / {player.Duration:0.00} 秒":"待校验",EditorStyles.miniLabel);
            }
        }
        void Append(StageStep old)
        {
            if(Items?.Count>=StageSequence.MaxSteps){ShowNotification(new GUIContent("最多 32 个片段"));return;}
            var next=old==null?new StageStep{motion=MotionIds.Opening}:JsonUtility.FromJson<StageStep>(JsonUtility.ToJson(old));
            int n=0;
            do{next.key="cue."+(++n);}while(Items!=null&&Items.Exists(s=>s?.key==next.key));
            next.at=issue==null?(old==null?Round(cursor/Beat*8)/8:old.at+old.Seconds(Take.bpm,style,motion)/Beat):0;
            Change(()=>{Take.steps??=new();Items.Add(next);selected=Items.Count-1;});
            scroll.y=selected*32;
            GUIUtility.ExitGUI();
        }
        void Inspector()
        {
            float oldWidth=EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth=94;
            try
            {
                EditorGUILayout.Space(7);
                EditorGUILayout.LabelField("编排设置",EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                var name=EditorGUILayout.TextField("名称",Take.title);
                var id=EditorGUILayout.DelayedTextField("编排 ID",Take.id);
                float bpm=EditorGUILayout.DelayedFloatField("每分钟拍数",Take.bpm);
                if(EditorGUI.EndChangeCheck())Change(()=>{Take.title=name;Take.id=id;Take.bpm=bpm;});
                EditorGUILayout.Space(12);
                if(Items==null||Items.Count==0)return;
                var item=Items[selected];
                EditorGUILayout.LabelField($"片段   {selected+1:00}  /  {Items.Count:00}",EditorStyles.boldLabel);
                if(item!=null)StepFields(item);
                using(new EditorGUILayout.HorizontalScope())
                {
                    using(new EditorGUI.DisabledScope(item==null))
                        if(GUILayout.Button("顺接副本"))Append(item);
                    if(GUILayout.Button("删除片段"))
                    {
                        Change(()=>Items.RemoveAt(selected));GUIUtility.ExitGUI();
                    }
                }
                if(item==null||issue!=null)return;
                EditorGUILayout.Space(12);
                float len=item.Seconds(Take.bpm,style,motion);
                EditorGUILayout.LabelField("当前采样",EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"起点 {item.at*Beat:0.000} 秒    长度 {len:0.000} 秒");
                string clip=item.ResolveId(style,motion);
                EditorGUILayout.LabelField("实际动效",string.IsNullOrEmpty(clip)?"内置曲线":clip);
                if(item.action==StageAction.Motion)
                {
                    if(player.TrySample(item.key,out var f))
                    {
                        EditorGUILayout.LabelField($"位移  {f.X:0.0}  /  {f.Y:0.0}     旋转  {f.Angle:0.0}°");
                        EditorGUILayout.LabelField($"缩放  {f.Scale:0.00}      透明度  {f.Alpha:0.00}");
                        EditorGUILayout.LabelField($"行程  {f.Progress:0.00}      高亮  {f.Glow:0.00}");
                        EditorGUILayout.LabelField($"震幅  {f.Shake:0.00}      镜头  {f.Zoom:0.00}");
                    }
                    else EditorGUILayout.LabelField("当前时间在采样区间外。",EditorStyles.miniLabel);
                    EditorGUILayout.HelpBox("动效按片段键采样，由调用方绘制。预览用标题、战斗盘和光点示意。",MessageType.None);
                }
                else
                {
                    var pose=director.Pose;
                    EditorGUILayout.LabelField($"平移  {pose.Pan.x:0.0}  /  {pose.Pan.y:0.0}    推进  {pose.ZoomDelta:P1}");
                    EditorGUILayout.LabelField("选用动效的行程通道控制时间。",EditorStyles.miniLabel);
                }
            }
            finally{EditorGUIUtility.labelWidth=oldWidth;}
        }
        void StepFields(StageStep s)
        {
            EditorGUI.BeginChangeCheck();
            string key=EditorGUILayout.DelayedTextField("片段键",s.key);
            var action=(StageAction)EditorGUILayout.Popup("类型",Clamp((int)s.action,0,3),Actions);
            float at=EditorGUILayout.DelayedFloatField("起拍",s.at);
            float beats=EditorGUILayout.DelayedFloatField("拍长",s.beats);
            EditorGUILayout.LabelField("拍长为 0 时沿用动效或镜头的原时长。",EditorStyles.miniLabel);
            float strength=EditorGUILayout.Slider("强度",s.strength,.001f,2);
            string id=s.motion;
            bool normal=action==StageAction.Motion;
            if(action!=s.action)id=normal?MotionIds.Opening:null;
            int index=ids.IndexOf(id);
            if(normal)
            {
                int chosen=EditorGUILayout.Popup("动效",index,clips);
                if(chosen>=0)id=ids[chosen];
            }
            else
            {
                int selected=EditorGUILayout.Popup("时间曲线",index+1,curves);
                if(selected!=index+1)id=selected==0?null:ids[selected-1];
            }
            id=EditorGUILayout.DelayedTextField("动效 ID",id??"");
            bool follow=s.follow,other=s.right;
            int address=s.cell;
            if(action==StageAction.Focus||action==StageAction.Wave)
            {
                follow=EditorGUILayout.Toggle("跟随调用目标",follow);
                if(!follow)
                {
                    other=EditorGUILayout.Toggle("右侧区域",other);
                    address=EditorGUILayout.IntSlider("格子编号",address,0,15);
                    EditorGUILayout.LabelField("每行四格，两侧均从后排向前编号。",EditorStyles.miniLabel);
                }
            }
            if(EditorGUI.EndChangeCheck())Change(()=>
            {
                s.key=key;s.action=action;s.at=at;s.beats=beats;s.strength=strength;
                s.motion=id;s.follow=follow;s.cell=address;s.right=other;
            });
        }
        void Timeline(Rect area)
        {
            if(Items==null)return;
            const float label=155,row=32,header=25;
            float unit=issue==null?Beat:.5f;
            float span=issue==null?Max(2,Ceil(player.Duration/unit+.25f)):4;
            // Layout can supply a one-pixel placeholder before repaint.
            float width=Max(label+20,area.width-17);
            float scale=drag<0?(width-label-10)/span:dragScale;
            float left=area.x+label;
            EditorGUI.DrawRect(area,Ink);
            int tick=1;
            while(tick<512&&tick*scale<32)tick*=2;
            for(int i=0;i<=span && i*scale<width-label;i+=tick)
                GUI.Label(new Rect(left+i*scale,area.y+3,42,20),i.ToString(),EditorStyles.miniLabel);
            GUI.Label(new Rect(area.x+7,area.y+3,label,20),"片段  /  起拍",EditorStyles.miniBoldLabel);
            var e=Event.current;
            if(e.type==EventType.MouseDown&&e.button==0&&e.mousePosition.x>=left&&area.Contains(e.mousePosition)
                &&e.mousePosition.y<area.y+header)
            {
                running=false;Seek((e.mousePosition.x-left)*unit/scale);e.Use();
            }
            Rect body=new(area.x,area.y+header,area.width,area.height-header);
            scroll=GUI.BeginScrollView(body,scroll,new Rect(0,0,width,Max(1,Items.Count*row)));
            int control=GUIUtility.GetControlID(FocusType.Passive);
            for(int i=0;i<Items.Count;i++)
            {
                var s=Items[i];
                float y=i*row;
                Rect lane=new(0,y,width,row-1);
                EditorGUI.DrawRect(lane,i==selected?new Color32(49,73,96,255):Deck);
                for(float x=label;x<width;x+=tick*scale)EditorGUI.DrawRect(new Rect(x,y,1,row),new Color(1,1,1,.1f));
                string key=s?.key??"空片段";
                GUI.Label(new Rect(6,y+5,label-9,22),$"{i+1:00}   {key}",EditorStyles.whiteLabel);
                if(s==null||issue!=null)
                {
                    if(GUI.Button(new Rect(label,y+3,105,24),"编辑此片段"))selected=i;
                    continue;
                }
                float duration=s.Seconds(Take.bpm,style,motion);
                Rect bar=new(label+s.at*scale,y+4,Max(4,duration/unit*scale),row-9);
                var tint=s.action==StageAction.Motion?Blue:s.action==StageAction.Wave?new Color32(76,220,199,255):Red;
                EditorGUI.DrawRect(bar,Color.Lerp(Deck,tint,i==selected?.81f:.51f));
                EditorGUI.DrawRect(new Rect(bar.x,bar.y,3,bar.height),Snow);
                if(bar.width>42)GUI.Label(new Rect(bar.x+6,bar.y+1,bar.width-8,20),Actions[(int)s.action],EditorStyles.whiteMiniLabel);
                EditorGUIUtility.AddCursorRect(bar,MouseCursor.SlideArrow);
                if(e.type==EventType.MouseDown&&e.button==0&&lane.Contains(e.mousePosition))
                {
                    selected=i;running=false;GUI.FocusControl(null);
                    if(bar.Contains(e.mousePosition))
                    {
                        drag=i;dragAt=s.at;dragX=e.mousePosition.x;dragScale=scale;
                        GUIUtility.hotControl=control;
                    }
                    Seek(s.at*unit);e.Use();
                }
            }
            if(GUIUtility.hotControl==control&&drag>=0)
            {
                if(e.type==EventType.MouseDrag&&drag<Items.Count&&Items[drag]!=null)
                {
                    var step=Items[drag];
                    float value=dragAt+(e.mousePosition.x-dragX)/dragScale;
                    float max=Max(0,(60-step.Seconds(Take.bpm,style,motion))/unit);
                    float next=Clamp(e.alt?value:Round(value*8)/8,0,max);
                    if(next!=step.at){cursor=next*unit;Change(()=>step.at=next);}
                    e.Use();
                }
                if(e.type==EventType.MouseUp){drag=-1;GUIUtility.hotControl=0;e.Use();}
            }
            GUI.EndScrollView();
            if(issue==null)EditorGUI.DrawRect(new Rect(left+cursor/unit*scale,area.y+18,1.5f,area.height-18),Snow);
        }
        static Color Tint(Color c,float alpha){c.a=Clamp01(alpha);return c;}
        static void Box(Vector2 at,float w,float h,Color color)
        {
            if(w>0&&h>0)EditorGUI.DrawRect(new Rect(at.x-w*.5f,at.y-h*.5f,w,h),color);
        }
        void DrawStage(Rect area)
        {
            var e=Event.current;
            if(e.type!=EventType.Repaint && e.type!=EventType.MouseDown)return;
            if(e.type==EventType.MouseDown&&!area.Contains(e.mousePosition))return;
            EditorGUI.DrawRect(area,Ink);
            if(issue!=null)return;
            var pose=director.Pose;
            float s=Min(area.width/610,area.height/256);
            var center=area.center+pose.Pan*(.65f*s);
            float k=s*(1+pose.ZoomDelta);
            bool painting=e.type==EventType.Repaint;
            var selectedStep=Items[selected];
            bool pinned=!selectedStep.follow && selectedStep.action is StageAction.Focus or StageAction.Wave;
            int target=pinned?selectedStep.cell:cell;
            bool far=pinned?selectedStep.right:right;
            string floorKey=null;
            foreach(var step in Items)
                if(step.action==StageAction.Motion&&step.motion==MotionIds.Board&&player.TrySample(step.key,out _))
                    floorKey=step.key;
            Vector2 origin=center;
            for(int team=0;team<2;team++)
            {
                bool other=team!=0;
                Color tone=other?style.enemyColor:style.heroColor;
                int sign=other?1:-1;
                for(int row=0;row<4;row++)
                {
                    var f=player.Sample(floorKey,row);
                    float lift=style.Lift(cursor,row,team,f,reduced)+pose.Lift(row,other);
                    for(int col=0;col<4;col++)
                    {
                        int index=row*4+col;
                        var at=center+new Vector2(sign*(41+(3-col)*65),(row-1.5f)*39+4-lift*.9f)*k;
                        var zone=new Rect(at.x-31*k,at.y-18*k,62*k,36*k);
                        bool marked=index==target&&other==far;
                        if(marked)origin=at;
                        if(!painting)
                        {
                            if(e.button==0&&zone.Contains(e.mousePosition))
                            {
                                if(pinned)Change(()=>{selectedStep.right=other;selectedStep.cell=index;});
                                else{right=other;cell=index;Seek(cursor);}
                                e.Use();return;
                            }
                            continue;
                        }
                        Color panel=Color.Lerp(Deck,tone,(marked?.32f:.065f)+.22f*f.Glow);
                        EditorGUI.DrawRect(zone,Tint(panel,f.Alpha));
                        Box(at+Vector2.up*17*k,62*k,2*k,Tint(tone,f.Alpha*(marked?1:.5f)));
                        if(marked)
                        {
                            Box(at,21*k,2*k,Snow);Box(at,2*k,11*k,Snow);
                        }
                        if(index==6)
                        {
                            var body=at+Vector2.down*6*k;
                            Box(body+Vector2.up*11*k,26*k,4*k,Ink);
                            Box(body,17*k,18*k,other?Ink:Snow);
                            Box(body+new Vector2(-sign*4,-4)*k,14*k,4*k,tone);
                            Box(body+Vector2.down*13*k,12*k,6*k,other?Red:Snow);
                        }
                    }
                }
            }
            if(!painting)return;
            int chips=0;
            foreach(var step in Items)
            {
                if(step.action!=StageAction.Motion||step.key==floorKey||!player.TrySample(step.key,out var f))continue;
                float size=Clamp(f.Scale,.1f,2);
                Vector2 shift=new Vector2(Clamp(f.X,-120,120),Clamp(f.Y,-50,50))*s*.46f;
                if(step.motion==MotionIds.Opening||step.motion==MotionIds.Result)
                {
                    var title=center+shift;
                    Box(title,354*k*size,34*k,Tint(Ink,.95f*f.Alpha));
                    Box(title+Vector2.right*(114*k*size),74*k*size,2*k,Tint(Red,f.Alpha));
                    Box(title-Vector2.right*(114*k*size),74*k*size,2*k,Tint(Blue,f.Alpha));
                    var before=GUI.color;GUI.color=Tint(Snow,f.Alpha);
                    heading??=new GUIStyle(EditorStyles.whiteBoldLabel){alignment=TextAnchor.MiddleCenter};
                    GUI.Label(new Rect(title.x-60,title.y-10,120,21),StageStyle.SceneName(style.scene),heading);
                    GUI.color=before;
                }
                else
                {
                    var end=area.center+new Vector2(-221+32*(chips++%14),104)*s;
                    var point=step.motion==MotionIds.Point?
                        style.PointPath(origin/s,end/s,f,reduced)*s:Vector2.Lerp(origin,end,f.Progress)+shift;
                    var matrix=GUI.matrix;
                    GUIUtility.RotateAroundPivot(45+f.Angle,point);
                    Box(point,17*k*size,17*k*size,Tint(Blue,f.Alpha));
                    Box(point,8*k*size,8*k*size,Tint(Snow,f.Alpha));
                    GUI.matrix=matrix;
                }
            }
            GUI.Label(new Rect(area.x+12,area.y+7,320,21),
                $"{(pinned?"指定":"调用")}目标    {(far?"右侧":"左侧")}  {target:00}",EditorStyles.whiteMiniLabel);
        }
    }
}
