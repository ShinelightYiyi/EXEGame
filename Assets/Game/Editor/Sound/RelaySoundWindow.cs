using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Neon.Editor
{
    public sealed class RelaySoundWindow : EditorWindow
    {
        static readonly string[] Tabs={"全部","提示","战斗","界面"};
        [SerializeField] RelaySoundBank bank;
        [SerializeField] SoundCue selected=SoundCue.WarningBasic;
        [SerializeField] int tab;
        [SerializeField] string search="";
        Vector2 listScroll,detailsScroll;
        AudioClip preview;
        double previewEnd;
        string status="";

        [MenuItem("霓虹断层/音效调音台",false,34)]
        public static void Open()
        {
            GetWindow<RelaySoundWindow>("音效调音台").Show();
        }

        // May also be called from an editor bootstrap. Never replace an asset.
        public static void EnsureDefaults()
        {
            const string path=RelaySoundBank.AssetPath;
            if(AssetDatabase.LoadAssetAtPath<RelaySoundBank>(path))return;
            if(AssetDatabase.LoadMainAssetAtPath(path)||System.IO.File.Exists(path))
                throw new InvalidOperationException("路径已被其他资源占用，请检查 "+path);
            string parent="Assets";
            foreach(string part in new[]{"Game","Resources","Neon"})
            {
                if(!AssetDatabase.IsValidFolder(parent+"/"+part))AssetDatabase.CreateFolder(parent,part);
                parent+="/"+part;
            }
            var profile=CreateInstance<RelaySoundBank>();
            AssetDatabase.CreateAsset(profile,path);
            AssetDatabase.SaveAssetIfDirty(profile);
        }
        void OnEnable()
        {
            minSize=new Vector2(780,490);
            if(!bank)bank=AssetDatabase.LoadAssetAtPath<RelaySoundBank>(RelaySoundBank.AssetPath);
            Undo.undoRedoPerformed+=Repaint;
        }
        void OnDisable()
        {
            Undo.undoRedoPerformed-=Repaint;
            StopPreview();
        }
        void Update()
        {
            if(preview&&EditorApplication.timeSinceStartup>previewEnd)
            {
                DestroyImmediate(preview);preview=null;Repaint();
            }
        }
        void Record()=>Undo.RecordObject(bank,"调整战斗音效");
        void Changed(){EditorUtility.SetDirty(bank);Repaint();}

        void OnGUI()
        {
            using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var next=(RelaySoundBank)EditorGUILayout.ObjectField(bank,typeof(RelaySoundBank),false,GUILayout.Width(245));
                if(bank!=next){StopPreview();bank=next;}
                if(GUILayout.Button("打开默认库",EditorStyles.toolbarButton))
                {
                    EnsureDefaults();
                    bank=AssetDatabase.LoadAssetAtPath<RelaySoundBank>(RelaySoundBank.AssetPath);
                }
                GUILayout.FlexibleSpace();
                if(GUILayout.Button("撤销",EditorStyles.toolbarButton)){Undo.PerformUndo();GUIUtility.ExitGUI();}
                if(GUILayout.Button("重做",EditorStyles.toolbarButton)){Undo.PerformRedo();GUIUtility.ExitGUI();}
                using(new EditorGUI.DisabledScope(!bank))
                    if(GUILayout.Button("保存音效库",EditorStyles.toolbarButton))
                    {
                        string issue=bank.Error();
                        if(issue==null)AssetDatabase.SaveAssetIfDirty(bank);
                        ShowNotification(new GUIContent(issue??"音效库已保存"));
                    }
            }
            if(!bank)
            {
                EditorGUILayout.HelpBox("游戏已经内置全套短音效。创建默认库后可以单独试听、调音或替换音色。",MessageType.Info);
                if(GUILayout.Button("创建或打开默认音效库",GUILayout.Height(32)))
                {
                    EnsureDefaults();
                    bank=AssetDatabase.LoadAssetAtPath<RelaySoundBank>(RelaySoundBank.AssetPath);
                }
                return;
            }
            if(AssetDatabase.GetAssetPath(bank)!=RelaySoundBank.AssetPath)
                EditorGUILayout.HelpBox("正在编辑自定义库。游戏默认读取 "+RelaySoundBank.AssetPath,MessageType.Info);
            string problem=bank.Error();
            if(problem!=null)
            {
                using(new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox(problem,MessageType.Warning);
                    if(GUILayout.Button("整理列表",GUILayout.Width(104),GUILayout.Height(34)))Repair();
                }
            }
            float label=EditorGUIUtility.labelWidth;
            try
            {
                EditorGUIUtility.labelWidth=82;
                GUILayout.Space(6);
                using(new EditorGUILayout.HorizontalScope())
                {
                    Mixer("总音量",ref bank.master);
                    Mixer("提示",ref bank.warning);
                }
                using(new EditorGUILayout.HorizontalScope())
                {
                    Mixer("战斗",ref bank.combat);
                    Mixer("界面",ref bank.ui);
                }
                using(new EditorGUILayout.HorizontalScope())
                {
                    using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox,GUILayout.Width(300),GUILayout.ExpandHeight(true)))ListCues();
                    using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox,GUILayout.ExpandHeight(true)))
                    {
                        detailsScroll=EditorGUILayout.BeginScrollView(detailsScroll);
                        Details();
                        EditorGUILayout.EndScrollView();
                    }
                }
            }
            finally{EditorGUIUtility.labelWidth=label;}
        }
        void Mixer(string name,ref float value)=>Slider(name,ref value,0,1);
        void Slider(string name,ref float value,float min,float max)
        {
            EditorGUI.BeginChangeCheck();
            float shown=float.IsNaN(value)||float.IsInfinity(value)?max:Mathf.Clamp(value,min,max);
            float result=EditorGUILayout.Slider(name,shown,min,max);
            if(EditorGUI.EndChangeCheck()){Record();value=result;Changed();}
        }
        void ListCues()
        {
            tab=GUILayout.Toolbar(tab,Tabs);
            search=EditorGUILayout.TextField(search,EditorStyles.toolbarSearchField);
            listScroll=EditorGUILayout.BeginScrollView(listScroll);
            for(int i=0;i<(int)SoundCue.Count;i++)
            {
                var id=(SoundCue)i;
                var spec=Sounds.Spec(id);
                if(tab!=0&&tab!=(int)spec.Bus+1)continue;
                if(!string.IsNullOrWhiteSpace(search)&&spec.Name.IndexOf(search,StringComparison.OrdinalIgnoreCase)<0&&
                    id.ToString().IndexOf(search,StringComparison.OrdinalIgnoreCase)<0)continue;
                var item=bank.Find(id);
                var area=GUILayoutUtility.GetRect(100,30,GUILayout.ExpandWidth(true));
                if(id==selected)EditorGUI.DrawRect(area,new Color(.17f,.49f,.79f,.38f));
                if(GUI.Button(area,GUIContent.none,GUIStyle.none)){selected=id;detailsScroll=Vector2.zero;}
                GUI.Label(new Rect(area.x+6,area.y+3,160,24),spec.Name,EditorStyles.boldLabel);
                string suffix=item==null?"缺项":!item.enabled?"停用":item.replacement?"自定义":Sounds.BusName(spec.Bus);
                GUI.Label(new Rect(area.xMax-52,area.y+3,50,24),suffix,EditorStyles.miniLabel);
            }
            EditorGUILayout.EndScrollView();
        }
        void Repair()
        {
            if(!EditorUtility.DisplayDialog("整理音效库","保留每个事件的首个配置，移除重复项，补全缺项。操作可以撤销。","整理","取消"))return;
            Record();
            var fixedList=RelaySoundBank.Defaults();
            for(int i=0;i<fixedList.Count;i++)fixedList[i]=bank.Find((SoundCue)i)??fixedList[i];
            bank.entries=fixedList;Changed();
        }
        void Details()
        {
            var entry=bank.Find(selected);
            if(entry==null){EditorGUILayout.HelpBox("此项缺失，可以通过「整理列表」恢复默认值。",MessageType.Info);return;}
            var spec=Sounds.Spec(selected);
            GUILayout.Label(spec.Name,EditorStyles.boldLabel);
            GUILayout.Label("SoundCue."+selected+"    /    "+Sounds.BusName(spec.Bus),EditorStyles.miniLabel);
            if(spec.Bus==SoundBus.Warning)
                EditorGUILayout.HelpBox("白圈单响，红双弧双响，白刃持续擦响。以画面预告为准。请保留三种音色的区别。",MessageType.Info);
            bool enabled=EditorGUILayout.Toggle("启用",entry.enabled);
            if(enabled!=entry.enabled){Record();entry.enabled=enabled;Changed();}
            var clip=(AudioClip)EditorGUILayout.ObjectField("替换音色",entry.replacement,typeof(AudioClip),false);
            if(clip!=entry.replacement){Record();entry.replacement=clip;Changed();}
            Slider("音量倍率",ref entry.gain,0,1.6f);
            Slider("播放速度",ref entry.pitch,.75f,1.25f);
            Slider("间隔 ms",ref entry.gapMs,0,1000);
            float gap=entry.gapMs<=0?spec.GapMs:Mathf.Max(30,entry.gapMs);
            GUILayout.Label($"最短间隔 {gap:0} 毫秒    默认 {spec.GapMs} 毫秒    优先级 {spec.Priority}",EditorStyles.miniLabel);
            EditorGUILayout.HelpBox("间隔填 0 使用默认值。留空音色使用程序合成。技能事件自带音效优先，保留原速。",MessageType.None);
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUI.DisabledScope(!entry.enabled||entry.Error()!=null))
                    if(GUILayout.Button("试听当前音效",GUILayout.Height(31)))Audition(entry,spec);
                using(new EditorGUI.DisabledScope(!preview))
                    if(GUILayout.Button("停止",GUILayout.Height(31),GUILayout.Width(65)))StopPreview();
            }
            if(GUILayout.Button("恢复此项默认值"))
            {
                Record();
                bank.entries[bank.entries.IndexOf(entry)]=new SoundSetting{cue=selected};
                Changed();
            }
            if(!string.IsNullOrEmpty(status))EditorGUILayout.HelpBox(status,MessageType.None);
            GUILayout.Space(6);
            EditorGUILayout.HelpBox("试听采用音效库中的混音值，不修改系统音量或游戏设置。运行中更改音色会在下次触发时生效，音量设置优先使用玩家存档。",MessageType.None);
        }

        // Unity's inspector preview backend is editor-only. Probe its signature so
        // an API change disables audition without affecting the asset or the game.
        const BindingFlags Static=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
        static readonly Type Util=typeof(EditorApplication).Assembly.GetType("UnityEditor.AudioUtil");
        static readonly MethodInfo PlayClip=Util?.GetMethod("PlayPreviewClip",Static,null,new[]{typeof(AudioClip),typeof(int),typeof(bool)},null);
        static readonly MethodInfo StopClip=Util?.GetMethod("StopAllPreviewClips",Static);
        static readonly MethodInfo Playing=Util?.GetMethod("IsPreviewClipPlaying",Static);
        void StopPreview()
        {
            if(!preview)return;
            try
            {
                if(EditorApplication.timeSinceStartup<previewEnd)StopClip?.Invoke(null,null);
            }
            catch(Exception ex){status="停止试听时出错。"+ex.GetBaseException().Message;}
            finally{DestroyImmediate(preview);preview=null;}
        }
        void Audition(SoundSetting entry,SoundSpec spec)
        {
            if(PlayClip==null||StopClip==null||Playing==null){status="当前编辑器没有可用的音频试听接口。";return;}
            StopPreview();
            try
            {
                if((bool)Playing.Invoke(null,null)){status="其他资源正在试听，请待其结束。";return;}
                float bus=spec.Bus==SoundBus.Warning?bank.warning:spec.Bus==SoundBus.Ui?bank.ui:bank.combat;
                float gain=Sounds.Volume(bank.master)*Sounds.Volume(bus)*Mathf.Min(.84f,spec.Gain*entry.gain);
                if(gain<=0){status="当前声道处于静音状态。";return;}
                int rate=RelayAudio.SampleRate,channels=1;
                float[] samples;
                if(entry.replacement)
                {
                    var source=entry.replacement;
                    rate=source.frequency;channels=source.channels;
                    if(source.loadType!=AudioClipLoadType.DecompressOnLoad || source.loadState!=AudioDataLoadState.Loaded)
                    {status="自定义音色试听需要已解压的音频数据。游戏可以直接播放原资源。";return;}
                    samples=new float[Mathf.Min(source.samples,rate*3)*channels];
                    if(!source.GetData(samples,0)){status="无法读取该音色的试听数据。";return;}
                }
                else samples=RelayAudio.Synthesize(entry.cue);
                for(int i=0;i<samples.Length;i++)samples[i]*=gain;
                preview=AudioClip.Create("调音台试听",samples.Length/channels,channels,Mathf.RoundToInt(rate*entry.pitch),false);
                preview.hideFlags=HideFlags.HideAndDontSave;
                preview.SetData(samples,0);
                previewEnd=EditorApplication.timeSinceStartup+preview.length+.08;
                PlayClip.Invoke(null,new object[]{preview,0,false});
                status=spec.Name+"    /    "+Mathf.RoundToInt(preview.length*1000)+" 毫秒";
            }
            catch(Exception ex)
            {
                if(preview){DestroyImmediate(preview);preview=null;}
                status="试听失败。"+ex.GetBaseException().Message;
            }
        }
    }
}
