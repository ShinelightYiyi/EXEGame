using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Neon.MotionLab.Editor
{
    public sealed class MotionWindow : EditorWindow
    {
        static readonly string[] ChannelNames={"横移 X","纵移 Y","旋转角","缩放","透明度","行程","高亮","震幅","镜头倍率","拖尾"};
        static readonly string[] EaseNames={"线性","平滑起止","快速到位","加速进入","回弹","自定义曲线"};
        [SerializeField] MotionLibrary library;
        [SerializeField] int selected,segment,marker=-1;
        [SerializeField] float time,previewSpeed=1,strength=1;
        [SerializeField] bool repeat=true,reduced,snap=true;
        [SerializeField] string search="";
        Vector2 libraryScroll,timelineScroll,detailScroll;
        int drag,dragIndex;
        float grabX,original,span;
        bool playing;
        double last;
        string issue;
        MotionClip Clip => library && library.clips!=null && selected>=0 && selected<library.clips.Count ? library.clips[selected] : null;

        [MenuItem("霓虹断层/动效时间轴", false, 31)]
        public static void Open()
        {
            var w=GetWindow<MotionWindow>("动效时间轴");
            w.minSize=new Vector2(980,610);
            w.Show();
        }
        void OnEnable()
        {
            minSize=new Vector2(980,610);
            if (!library) library=AssetDatabase.LoadAssetAtPath<MotionLibrary>(MotionLibrary.AssetPath);
            Undo.undoRedoPerformed+=UndoChanged;
            Check();
        }
        void OnDisable() { Undo.undoRedoPerformed-=UndoChanged; }
        void UndoChanged()
        {
            if (library) selected=Mathf.Clamp(selected,0,Mathf.Max(0,library.clips.Count-1));
            playing=false; Check(); Repaint();
        }
        void Check() { issue=library?library.Error():null; }
        void Record() { Undo.RecordObject(library,"编辑动效时间轴"); }
        void Dirty() { EditorUtility.SetDirty(library); Check(); Repaint(); }
        void Set<T>(ref T destination,T value)
        {
            if (EqualityComparer<T>.Default.Equals(destination,value)) return;
            Record(); destination=value; Dirty();
        }
        void Choose(int i)
        {
            selected=i;segment=0;marker=-1;time=0;playing=false;
            detailScroll=timelineScroll=Vector2.zero;
            GUI.FocusControl(null); Check(); Repaint();
        }
        void StartPreview()
        {
            if (Clip==null) return;
            if (time>=Clip.Length) time=0;
            playing=true;last=EditorApplication.timeSinceStartup;
        }
        void Update()
        {
            if (!playing || Clip==null) return;
            var now=EditorApplication.timeSinceStartup;
            float speed=reduced?Mathf.Max(1,Clip.Length/.08f):1;
            time+=(float)Math.Min(.1,now-last)*previewSpeed*speed;
            last=now;
            if (time>Clip.Length)
            {
                if (repeat && Clip.Length>0) time%=Clip.Length;
                else { time=Clip.Length; playing=false; }
            }
            Repaint();
        }
        static bool Button(string text,float width) => GUILayout.Button(text,EditorStyles.toolbarButton,GUILayout.Width(width));
        void Save()
        {
            Check();
            if (issue!=null) { ShowNotification(new GUIContent("请先修正顶部提示")); return; }
            AssetDatabase.SaveAssetIfDirty(library);
            ShowNotification(new GUIContent("已保存动效库"));
        }
        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var other=(MotionLibrary)EditorGUILayout.ObjectField(library,typeof(MotionLibrary),false,GUILayout.Width(207));
                if (other!=library) { library=other; Choose(0); }
                if (Button("默认库",63)) { MotionLibraryTools.EnsureDefaults();library=AssetDatabase.LoadAssetAtPath<MotionLibrary>(MotionLibrary.AssetPath);Choose(0); }
                GUILayout.FlexibleSpace();
                GUILayout.Label("时间单位  毫秒",EditorStyles.miniLabel);
                if (Button("撤销",45)) { Undo.PerformUndo();GUIUtility.ExitGUI(); }
                if (Button("重做",45)) { Undo.PerformRedo();GUIUtility.ExitGUI(); }
                using (new EditorGUI.DisabledScope(!library))
                    if (Button("保存动效库",90)) Save();
            }
            if (!library)
            {
                EditorGUILayout.HelpBox("点击「默认库」创建或加载项目预设，也可以拖入自定义动效库。已有资产不会被替换。",MessageType.Info);
                return;
            }
            if (!string.IsNullOrEmpty(issue)) EditorGUILayout.HelpBox(issue,MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                ListPanel();
                if (Clip!=null)
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                    {
                        Transport();
                        MotionStage.Paint(GUILayoutUtility.GetRect(200,Mathf.Clamp(position.height*.31f,175,315),GUILayout.ExpandWidth(true)),Clip,time,strength,reduced);
                        FrameReadout();
                        Timeline();
                    }
                    Inspector();
                }
                else EditorGUILayout.HelpBox("添加一个命名动效，或补充缺少的默认条目。",MessageType.Info);
            }
        }
        void ListPanel()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox,GUILayout.Width(207),GUILayout.ExpandHeight(true)))
            {
                GUILayout.Label("动效库   "+library.clips.Count,EditorStyles.boldLabel);
                search=EditorGUILayout.TextField(search,EditorStyles.toolbarSearchField);
                libraryScroll=EditorGUILayout.BeginScrollView(libraryScroll);
                for (int i=0;i<library.clips.Count;i++)
                {
                    var c=library.clips[i];
                    if (c==null) continue;
                    if ((c.name+" "+c.id).IndexOf(search??"",StringComparison.OrdinalIgnoreCase)<0) continue;
                    var r=GUILayoutUtility.GetRect(155,42,GUILayout.ExpandWidth(true));
                    if (GUI.Button(r,GUIContent.none,GUIStyle.none)) Choose(i);
                    if (selected==i) EditorGUI.DrawRect(r,new Color(.18f,.56f,.88f,.36f));
                    GUI.Label(new Rect(r.x+6,r.y+2,r.width-11,21),c.name,EditorStyles.boldLabel);
                    GUI.Label(new Rect(r.x+6,r.y+21,r.width-11,18),c.id,EditorStyles.miniLabel);
                }
                EditorGUILayout.EndScrollView();
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("新建")) AddClip(new MotionClip(),"new.motion");
                    using (new EditorGUI.DisabledScope(Clip==null))
                    {
                        if (GUILayout.Button("复制"))
                        {
                            var copy=JsonUtility.FromJson<MotionClip>(JsonUtility.ToJson(Clip));
                            copy.name+=" 副本"; AddClip(copy,Clip.id+".copy");
                        }
                        if (GUILayout.Button("删除") && EditorUtility.DisplayDialog("删除动效","确认删除「"+Clip.name+"」？可撤销此操作。","删除","取消"))
                        {
                            Record();library.clips.RemoveAt(selected);Choose(Mathf.Max(0,selected-1));Dirty();GUIUtility.ExitGUI();
                        }
                    }
                }
                if (GUILayout.Button("补齐缺少的默认 ID"))
                {
                    Record();
                    foreach (var c in MotionDefaults.Catalog())
                        if (!library.clips.Exists(item=>item!=null && item.id==c.id)) library.clips.Add(c);
                    Dirty();
                }
            }
        }
        void AddClip(MotionClip c,string root)
        {
            Record(); c.id=root;
            int n=2;
            while (library.clips.Exists(item=>item!=null && item.id==c.id)) c.id=root+n++;
            library.clips.Add(c); search=""; Choose(library.clips.Count-1);
            libraryScroll.y=100000;Dirty();GUIUtility.ExitGUI();
        }
        void Transport()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (Button("归零",44)) { time=0;playing=false; }
                if (Button(playing?"暂停":"播放",44))
                {
                    if (playing) playing=false; else StartPreview();
                }
                if (Button("尾帧",44)) { time=Clip.Length;playing=false; }
                repeat=GUILayout.Toggle(repeat,"循环",EditorStyles.toolbarButton,GUILayout.Width(42));
                reduced=GUILayout.Toggle(reduced,"减弱",EditorStyles.toolbarButton,GUILayout.Width(42));
                snap=GUILayout.Toggle(snap,"吸附 5 ms",EditorStyles.toolbarButton,GUILayout.Width(76));
                GUILayout.FlexibleSpace();
                int index=EditorGUILayout.Popup(previewSpeed==.25f?0:previewSpeed==.5f?1:previewSpeed==2?3:2,
                    new[]{"0.25×","0.5×","1×","2×"},EditorStyles.toolbarPopup,GUILayout.Width(54));
                previewSpeed=new[]{.25f,.5f,1f,2f}[index];
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{time*1000:0} / {Clip.Length*1000:0} ms",EditorStyles.miniLabel,GUILayout.Width(111));
                EditorGUI.BeginChangeCheck();
                float nextTime=GUILayout.HorizontalSlider(time,0,Mathf.Max(.001f,Clip.Length));
                if (EditorGUI.EndChangeCheck()) { playing=false;time=nextTime; }
                GUILayout.Label("强度",GUILayout.Width(30));
                strength=EditorGUILayout.Slider(strength,0,2,GUILayout.Width(124));
            }
        }
        void FrameReadout()
        {
            var p=MotionSampler.Sample(Clip,time,0,strength,reduced);
            GUILayout.Label($"首件   X {p.X:0.#}    Y {p.Y:0.#}    角度 {p.Angle:0.#}°    缩放 {p.Scale:0.00}    透明 {p.Alpha:0.00}    行程 {p.Progress:0.00}",EditorStyles.miniLabel);
            GUILayout.Label($"高亮 {p.Glow:0.00}    拖尾 {p.Trail:0.00}    震幅 {p.Shake:0.0}    镜头 {p.Zoom:0.000}",EditorStyles.miniLabel);
        }
        void Timeline()
        {
            var clip=Clip;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("时间轴",EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (Button("＋片段",64)) AddSegment(false);
                if (Button("顺接",52)) AddSegment(true);
                if (Button("＋标记",62)) AddMarker();
            }
            var view=GUILayoutUtility.GetRect(260,114,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
            float width=Mathf.Max(160,view.width-18), height=Mathf.Max(view.height-1,49+clip.tracks.Count*29);
            timelineScroll=GUI.BeginScrollView(view,timelineScroll,new Rect(0,0,width,height));
            const float margin=89;
            float length=Mathf.Max(.001f,clip.Length),pixels=(width-margin-7)/length;
            var ev=Event.current;
            int control=GUIUtility.GetControlID(FocusType.Passive);
            bool down=ev.type==EventType.MouseDown && ev.button==0 && ev.mousePosition.y>=0 && ev.mousePosition.y<height &&
                ev.mousePosition.x>=0 && ev.mousePosition.x<=width;
            EditorGUI.DrawRect(new Rect(margin,0,width-margin,height),new Color(0,0,0,.11f));
            for (int k=0;k<=5;k++)
            {
                float x=margin+(width-margin-7)*k/5;
                EditorGUI.DrawRect(new Rect(x,19,1,height-19),new Color(.63f,.72f,.8f,.23f));
                GUI.Label(new Rect(x-(k==5?30:0),0,55,19),$"{length*k*200:0}",EditorStyles.miniLabel);
            }
            GUI.Label(new Rect(4,19,81,18),"标记",EditorStyles.miniBoldLabel);
            for (int i=0;i<clip.markers.Count;i++)
            {
                var m=clip.markers[i];
                if (m==null) continue;
                float x=margin+m.time*pixels;
                var hit=new Rect(x-6,18,13,22);
                EditorGUI.DrawRect(new Rect(x,19,1,height-19),new Color(.97f,.72f,.24f,.36f));
                EditorGUI.DrawRect(new Rect(x-4,24,9,9),marker==i?Color.white:new Color(1,.73f,.18f));
                GUI.Label(new Rect(x+5,18,73,20),new GUIContent(m.name,m.id),EditorStyles.miniLabel);
                EditorGUIUtility.AddCursorRect(hit,MouseCursor.SlideArrow);
                if (down && hit.Contains(ev.mousePosition))
                {
                    marker=i; BeginDrag(control,4,i,m.time,0);down=false;
                }
            }
            for (int i=0;i<clip.tracks.Count;i++)
            {
                MotionTrack t=clip.tracks[i]; if (t==null) continue;
                float y=43+i*29;
                bool active=i==segment && marker<0;
                var row=new Rect(0,y,width,26);
                if (active) EditorGUI.DrawRect(row,new Color(.18f,.51f,.83f,.23f));
                var bar=new Rect(margin+t.start*pixels,y+2,Mathf.Max(5,t.duration*pixels),22);
                var title=ChannelNames[Mathf.Clamp((int)t.channel,0,ChannelNames.Length-1)];
                GUI.Label(new Rect(4,y+3,83,22),title,active?EditorStyles.boldLabel:EditorStyles.label);
                EditorGUI.DrawRect(bar,t.enabled?new Color(.08f,.42f,.63f,active?1:.72f):new Color(.43f,.46f,.48f));
                if (bar.width>24)
                {
                    for (int j=0;j<=28;j++)
                    {
                        float a=j/28f;
                        EditorGUI.DrawRect(new Rect(bar.x+a*(bar.width-3),bar.y+18-14*MotionSampler.Ease(t,a),2,2),new Color(.69f,.98f,1,.5f));
                    }
                    GUI.Label(new Rect(bar.x+4,bar.y,bar.width-9,21),t.name,EditorStyles.whiteMiniLabel);
                }
                EditorGUI.DrawRect(new Rect(bar.xMax-3,bar.y+2,2,18),Color.white);
                EditorGUIUtility.AddCursorRect(bar,MouseCursor.Pan);
                EditorGUIUtility.AddCursorRect(new Rect(bar.xMax-5,bar.y,6,22),MouseCursor.ResizeHorizontal);
                if (down && row.Contains(ev.mousePosition))
                {
                    segment=i;marker=-1;detailScroll=Vector2.zero;
                    if (bar.Contains(ev.mousePosition))
                    {
                        BeginDrag(control,ev.mousePosition.x>bar.xMax-5?3:2,i,t.start,t.duration);down=false;
                    }
                    else if (ev.mousePosition.x<margin) { ev.Use();down=false; }
                }
            }
            if (down && ev.mousePosition.x>=margin)
            {
                time=Mathf.Clamp((ev.mousePosition.x-margin)/pixels,0,length);
                BeginDrag(control,1,0,0,0);
            }
            if (GUIUtility.hotControl==control && drag!=0)
            {
                if (ev.type==EventType.MouseDrag)
                {
                    float delta=(ev.mousePosition.x-grabX)/pixels;
                    if (drag==1) time=Mathf.Clamp((ev.mousePosition.x-margin)/pixels,0,length);
                    if (drag==4 && dragIndex<clip.markers.Count) clip.markers[dragIndex].time=Mathf.Clamp(Snap(original+delta),0,length);
                    if (dragIndex<clip.tracks.Count && (drag==2 || drag==3))
                    {
                        var t=clip.tracks[dragIndex];
                        if (drag==2) t.start=Mathf.Clamp(Snap(original+delta),0,Mathf.Max(0,clip.duration-span));
                        else t.duration=Mathf.Clamp(Snap(span+delta),.001f,Mathf.Max(.001f,clip.duration-original));
                    }
                    if (drag!=1) Dirty();
                    ev.Use();Repaint();
                }
                if (ev.type==EventType.MouseUp) {drag=0;GUIUtility.hotControl=0;ev.Use();}
            }
            EditorGUI.DrawRect(new Rect(margin+time*pixels,0,2,height),new Color(.3f,.98f,.77f));
            GUI.EndScrollView();
            GUILayout.Label("拖动片段移动，拖右缘调长短。点击空白定位，按住 Alt 暂停吸附。",EditorStyles.miniLabel);
        }
        void BeginDrag(int control,int mode,int index,float origin,float duration)
        {
            playing=false;GUI.FocusControl(null);GUIUtility.hotControl=control;drag=mode;dragIndex=index;
            grabX=Event.current.mousePosition.x;original=origin;span=duration;
            if (mode!=1) Undo.RegisterCompleteObjectUndo(library,"移动时间轴");
            Event.current.Use();
        }
        float Snap(float value) => snap && !Event.current.alt?Mathf.Round(value*200)/200:value;
        void AddSegment(bool chain)
        {
            var c=Clip;
            var prev=segment>=0 && segment<c.tracks.Count?c.tracks[segment]:null;
            var item=new MotionTrack();
            if (chain && prev!=null)
            {
                item.channel=prev.channel;item.name="顺接";item.start=prev.End;
                item.from=prev.to;item.to=prev.from;item.duration=prev.duration;
            }
            else
            {
                item.start=Mathf.Min(time,c.duration-.001f);
                item.duration=Mathf.Max(.001f,Mathf.Min(.12f,c.duration-item.start));
                foreach (Channel channel in Enum.GetValues(typeof(Channel)))
                    if (!c.tracks.Exists(t=>t!=null && t.channel==channel)) {item.channel=channel;break;}
            }
            Record();
            c.duration=Mathf.Max(c.duration,item.End);
            c.tracks.Add(item);segment=c.tracks.Count-1;marker=-1;timelineScroll.y=100000;
            Dirty();GUIUtility.ExitGUI();
        }
        void AddMarker()
        {
            var c=Clip;var m=new MotionMarker{time=time};int n=1;
            while (c.markers.Exists(p=>p.id==m.id)) m.id="cue"+n++;
            Record();c.markers.Add(m);marker=c.markers.Count-1;timelineScroll.y=0;Dirty();GUIUtility.ExitGUI();
        }
        static float Ms(string name,float seconds) => EditorGUILayout.FloatField(name,seconds*1000)/1000;
        void Inspector()
        {
            float previous=EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth=83;
            var c=Clip;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox,GUILayout.Width(246),GUILayout.ExpandHeight(true)))
            {
                detailScroll=EditorGUILayout.BeginScrollView(detailScroll);
                GUILayout.Label("动效属性",EditorStyles.boldLabel);
                Set(ref c.name,EditorGUILayout.TextField("显示名",c.name));
                Set(ref c.id,EditorGUILayout.TextField("调用 ID",c.id));
                Set(ref c.duration,Mathf.Clamp(Ms("单件时长",c.duration),.001f,60));
                Set(ref c.parts,EditorGUILayout.IntSlider("分件数量",c.parts,1,64));
                Set(ref c.stagger,Mathf.Clamp(Ms("分件间隔",c.stagger),0,10));
                Set(ref c.intensity,EditorGUILayout.Slider("动效强度",c.intensity,0,2));
                if (GUILayout.Button("复制调用代码"))
                {
                    EditorGUIUtility.systemCopyBuffer="int handle = player.Play(\""+c.id+"\");";
                    ShowNotification(new GUIContent("调用代码已复制"));
                }
                GUILayout.Space(10);
                if (marker>=0 && marker<c.markers.Count)
                {
                    var m=c.markers[marker];
                    GUILayout.Label("标记 · 全段只触发一次",EditorStyles.boldLabel);
                    Set(ref m.name,EditorGUILayout.TextField("显示名",m.name));
                    Set(ref m.id,EditorGUILayout.TextField("标记 ID",m.id));
                    Set(ref m.time,Mathf.Clamp(Ms("所在时刻",m.time),0,c.Length));
                    EditorGUILayout.HelpBox("通过 Consume 读取一次。跳至尾帧仍可读取，预览不会触发逻辑。",MessageType.Info);
                    if (GUILayout.Button("移除标记")) {Record();c.markers.RemoveAt(marker);marker=-1;Dirty();GUIUtility.ExitGUI();}
                }
                else if (segment>=0 && segment<c.tracks.Count)
                {
                    var t=c.tracks[segment];
                    GUILayout.Label("片段属性",EditorStyles.boldLabel);
                    Set(ref t.enabled,EditorGUILayout.Toggle("启用",t.enabled));
                    Set(ref t.name,EditorGUILayout.TextField("名称",t.name));
                    Set(ref t.channel,(Channel)EditorGUILayout.Popup("通道",(int)t.channel,ChannelNames));
                    Set(ref t.start,Mathf.Max(0,Ms("开始延迟",t.start)));
                    Set(ref t.duration,Mathf.Max(.001f,Ms("持续时长",t.duration)));
                    Set(ref t.from,EditorGUILayout.FloatField("起值",t.from));
                    Set(ref t.to,EditorGUILayout.FloatField("终值",t.to));
                    Set(ref t.intensity,EditorGUILayout.Slider("片段强度",t.intensity,0,2));
                    Set(ref t.easing,(Easing)EditorGUILayout.Popup("缓动",(int)t.easing,EaseNames));
                    if (t.easing==Easing.Custom)
                    {
                        if (t.curve==null || t.curve.length==0) Set(ref t.curve,AnimationCurve.Linear(0,0,1,1));
                        EditorGUI.BeginChangeCheck();
                        var value=EditorGUILayout.CurveField("归一化曲线",t.curve);
                        if (EditorGUI.EndChangeCheck()) {Record();t.curve=value;Dirty();}
                    }
                    if (t.End>c.duration && GUILayout.Button("延长动效至片段末尾")) Set(ref c.duration,t.End);
                    if (GUILayout.Button("删除片段")) { Record();c.tracks.RemoveAt(segment);segment=Mathf.Max(0,segment-1);Dirty();GUIUtility.ExitGUI(); }
                }
                else EditorGUILayout.HelpBox("添加片段后可以编辑通道、缓动和强度。",MessageType.Info);
                EditorGUILayout.EndScrollView();
            }
            EditorGUIUtility.labelWidth=previous;
        }
    }
}
