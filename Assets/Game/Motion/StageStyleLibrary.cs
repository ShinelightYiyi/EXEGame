using System;
using System.Collections.Generic;
using UnityEngine;

namespace Neon.MotionLab
{
    // Saved numeric keys. The first four values match the expedition sectors.
    public enum StageScene { Skyline=0, Platform=1, Overpass=2, Summit=3, Practice=4, Duel=5 }

    [Serializable]
    public sealed class StageBinding
    {
        public string semantic, id;
    }

    [Serializable]
    public sealed class StageStyle
    {
        public const int SceneCount=6;
        public static readonly IReadOnlyList<string> Semantics=Array.AsReadOnly(new[] {
            MotionIds.Board, MotionIds.Opening, MotionIds.Critical, MotionIds.Parry, MotionIds.Point,
            MotionIds.Result, MotionIds.Scene, MotionIds.Deal, MotionIds.Draw, MotionIds.Hover, MotionIds.Confirm
        });
        public static string SceneName(StageScene value)=>value switch
        {
            StageScene.Skyline=>"天际线", StageScene.Platform=>"环线月台", StageScene.Overpass=>"数据高架",
            StageScene.Summit=>"天枢之巅", StageScene.Practice=>"练习", StageScene.Duel=>"对战", _=>"未知场景"
        };

        public StageScene scene;
        public Color heroColor=new Color32(104,195,255,255), enemyColor=new Color32(255,70,88,255);
        public float bobAmplitude=2.2f,bobFrequency=1.45f,entryTravel=28,actorScale=1;
        public float fragmentDensity=1,fragmentLength=1,arcWidth=1,trailSeconds=.19f;
        public float impactGap=.18f,shakeLimit=6,pointHeight=33,pointSide;
        // Optional stage directions. Zero and null keep old six-scene assets valid.
        public float focusPixels,pushPercent,wavePixels;
        public bool skipAutoDirection;
        // Missing fields in existing profiles inherit the bundled examples.
        // A disabled slot is distinct from an unassigned (inherited) one.
        public StageSequenceAsset entrySequence,victorySequence;
        public bool skipEntrySequence,skipVictorySequence;
        public const string BossEntryResource="Neon/BossArrival", VictoryResource="Neon/JourneyClear";
        public const float EntryLimit=.42f,VictoryLimit=.72f;
        public string focusMotion="",pushMotion="",waveMotion="";
        public List<StageBinding> bindings=DefaultBindings();
        [NonSerialized] internal MotionPlayer player;

        public static List<StageBinding> DefaultBindings()
        {
            var entries=new List<StageBinding>(Semantics.Count);
            foreach(string key in Semantics)entries.Add(new StageBinding { semantic=key,id=key });
            return entries;
        }
        public static List<StageStyle> Defaults()
        {
            var list=new List<StageStyle>(SceneCount);
            for(int i=0;i<SceneCount;i++)list.Add(new StageStyle {scene=(StageScene)i});
            return list;
        }

        // Copy into the target object, preserving its scene key, runtime player
        // and any live references held by the view. The lists are independent.
        public void CopyFrom(StageStyle other,bool visuals=true,bool motions=true)
        {
            if(other==null)throw new ArgumentNullException(nameof(other));
            if(ReferenceEquals(this,other))return;
            if(visuals)
            {
                heroColor=other.heroColor;enemyColor=other.enemyColor;
                bobAmplitude=other.bobAmplitude;bobFrequency=other.bobFrequency;
                entryTravel=other.entryTravel;actorScale=other.actorScale;
                fragmentDensity=other.fragmentDensity;fragmentLength=other.fragmentLength;
                arcWidth=other.arcWidth;trailSeconds=other.trailSeconds;
                impactGap=other.impactGap;shakeLimit=other.shakeLimit;
                pointHeight=other.pointHeight;pointSide=other.pointSide;
                focusPixels=other.focusPixels;pushPercent=other.pushPercent;wavePixels=other.wavePixels;
                skipAutoDirection=other.skipAutoDirection;
            }
            if(!motions)return;
            if((uint)scene<4 && (uint)other.scene<4)
            {
                entrySequence=other.entrySequence;victorySequence=other.victorySequence;
                skipEntrySequence=other.skipEntrySequence;skipVictorySequence=other.skipVictorySequence;
            }
            focusMotion=other.focusMotion;pushMotion=other.pushMotion;waveMotion=other.waveMotion;
            bindings=new List<StageBinding>(Semantics.Count);
            if(other.bindings==null)return;
            foreach(var entry in other.bindings)
                bindings.Add(entry==null?null:new StageBinding {semantic=entry.semantic,id=entry.id});
        }

        public StageBinding Find(string semantic)
        {
            if(bindings==null)return null;
            StageBinding result=null;
            foreach(var binding in bindings)
            {
                if(binding==null||binding.semantic!=semantic)continue;
                if(result!=null)return null;
                result=binding;
            }
            return result;
        }
        // The original semantic is itself a built-in ID, so a broken override
        // can fall back independently, without affecting any other event.
        public string Id(string semantic)
        {
            string id=Find(semantic)?.id;
            if(id==semantic || !MotionRules.ValidId(id) || player!=null&&!player.Has(id))return semantic;
            return id;
        }

        public string DirectionId(StageCue cue)=>cue switch
        {
            StageCue.Focus=>focusMotion,StageCue.Push=>pushMotion,StageCue.Wave=>waveMotion,_=>null
        };
        public float DirectionAmount(StageCue cue)=>cue switch
        {
            StageCue.Focus=>MotionRules.In(focusPixels,.001f,18)?focusPixels:14,
            StageCue.Push=>MotionRules.In(pushPercent,.001f,3)?pushPercent:2.2f,
            StageCue.Wave=>MotionRules.In(wavePixels,.001f,8)?wavePixels:6,
            _=>0
        };
        public bool AllowsSequence(bool victory)=>(uint)scene<4 && !skipAutoDirection &&
            !(victory?skipVictorySequence:skipEntrySequence);

        public float SequenceLimit(bool victory,MotionPlayer available)
        {
            if(victory)return VictoryLimit;
            if(available==null)return 0;
            return Mathf.Min(EntryLimit,available.Resolve(Id(MotionIds.Opening))?.Length??0);
        }

        public string SequenceError(StageSequence take,bool victory,MotionPlayer available,out float length)
        {
            length=0;
            if(take==null)return "编排内容为空。";
            var error=take.Error(this,available);
            if(error!=null)return error;
            foreach(var item in take.steps)
                length=Mathf.Max(length,item.at*60/take.bpm+item.Seconds(take.bpm,this,available));
            float cap=SequenceLimit(victory,available);
            return length>cap+.000001f?$"总时长 {length*1000:0.#} 毫秒，超过本槽上限 {cap*1000:0.#} 毫秒。":null;
        }

        public float Lift(float seconds,int row,int side,MotionFrame board,bool reduced)
        {
            if(reduced)return 0;
            float phase=seconds*bobFrequency;
            float wave=bobFrequency<=0?0:bobAmplitude*(Mathf.Sin(phase+side*.52f)
                +.3f*Mathf.Sin(phase*(2.55f/1.45f)+row*.48f));
            return wave-entryTravel*Mathf.Clamp(board.Y/28f,-2,2);
        }
        public int Fragments(int count,bool reduced)
        {
            if(reduced||count<=0)return 0;
            return Mathf.RoundToInt(Mathf.Clamp(count*fragmentDensity,0,64));
        }
        public Vector2 PointPath(Vector2 from,Vector2 to,MotionFrame point,bool reduced)
        {
            if(reduced||point.Done)return to;
            float k=Mathf.Clamp01(point.Progress);
            float x=pointSide*4*k*(1-k)+Mathf.Clamp(point.X,-160,160);
            float y=pointHeight*Mathf.Clamp(point.Y/33f,-2,2);
            return Vector2.Lerp(from,to,k)+new Vector2(x,y);
        }

        static bool ValidColor(Color c)=>MotionRules.In(c.r,0,1)&&MotionRules.In(c.g,0,1)&&
            MotionRules.In(c.b,0,1)&&MotionRules.In(c.a,0,1);
        internal string VisualError()
        {
            if((uint)scene>=SceneCount)return "场景编号超出范围。";
            if(!ValidColor(heroColor)||!ValidColor(enemyColor))return "区域颜色各通道应在 0 到 1 之间。";
            if(!MotionRules.In(bobAmplitude,0,10)||!MotionRules.In(bobFrequency,0,6))return "浮动幅度须在 0 到 10 像素之间，角频率须在 0 到 6 弧度/秒之间。";
            if(!MotionRules.In(entryTravel,0,90)||!MotionRules.In(actorScale,.65f,1.3f))return "入场位移须在 0 到 90 像素之间，角色倍率须在 0.65 到 1.3 之间。";
            if(!MotionRules.In(fragmentDensity,0,2.5f)||!MotionRules.In(fragmentLength,.25f,2))return "碎片密度倍率须在 0 到 2.5 之间，长度倍率须在 0.25 到 2 之间。";
            if(!MotionRules.In(arcWidth,.25f,2)||!MotionRules.In(trailSeconds,.04f,.6f))return "刀弧宽度倍率须在 0.25 到 2 之间，拖尾须在 40 到 600 毫秒之间。";
            if(!MotionRules.In(impactGap,0,.8f)||!MotionRules.In(shakeLimit,0,6))return "镜头间隔须在 0 到 800 毫秒之间，震幅须在 0 到 6 像素之间。";
            if(!MotionRules.In(pointHeight,0,180)||!MotionRules.In(pointSide,-180,180))return "点数弓高须在 0 到 180 像素之间，侧移须在正负 180 像素之间。";
            return null;
        }

        public string Error(MotionPlayer available=null)
        {
            string error=VisualError();
            if(error!=null)return error;
            if(!MotionRules.In(focusPixels,0,18)||!MotionRules.In(pushPercent,0,3)||!MotionRules.In(wavePixels,0,8))
                return "调度参数超出范围。聚焦最多 18 像素，推进最多 3%，升降最多 8 像素。";
            for(int i=0;i<3;i++)
            {
                string id=DirectionId((StageCue)i);
                if(!string.IsNullOrEmpty(id) && (!MotionRules.ValidId(id) || available!=null&&!available.Has(id)))
                    return "战场调度使用的动效无效「"+id+"」。";
            }
            if(bindings==null)return "动效绑定列表丢失。";
            for(int i=0;i<bindings.Count;i++)
            {
                var b=bindings[i];
                if(b==null)return "存在空白动效绑定。";
                bool known=false;
                foreach(string semantic in Semantics)if(semantic==b.semantic){known=true;break;}
                if(!known)return "未知的动效语义「"+b.semantic+"」。";
                for(int j=0;j<i;j++)
                    if(bindings[j].semantic==b.semantic)return "重复的动效语义「"+b.semantic+"」。";
                if(!MotionRules.ValidId(b.id))return "「"+b.semantic+"」的动效 ID 格式错误。";
                if(available!=null&&!available.Has(b.id))return "无法找到动效「"+b.id+"」。";
            }
            if(bindings.Count!=Semantics.Count)return "有动效语义尚未绑定。";
            if(available!=null)
            {
                if(AllowsSequence(false)&&entrySequence)
                {
                    var issue=SequenceError(entrySequence.sequence,false,available,out _);
                    if(issue!=null)return "入场编排无效。"+issue;
                }
                if(AllowsSequence(true)&&victorySequence)
                {
                    var issue=SequenceError(victorySequence.sequence,true,available,out _);
                    if(issue!=null)return "胜利编排无效。"+issue;
                }
            }
            return null;
        }
    }

    /// <summary>Live lookups; duplicate or malformed profiles never shadow a valid fallback.</summary>
    public sealed class StageStyles
    {
        readonly StageStyleLibrary library;
        readonly MotionPlayer player;
        readonly List<StageStyle> defaults=StageStyle.Defaults();

        public StageStyles(StageStyleLibrary source,MotionPlayer motion)
        {
            library=source;player=motion;
        }
        public StageStyle this[StageScene scene]
        {
            get
            {
                int index=(uint)scene<StageStyle.SceneCount?(int)scene:0;
                var current=library?library.Find(scene):null;
                var result=current!=null&&current.VisualError()==null?current:defaults[index];
                result.player=player;
                return result;
            }
        }
    }

    [CreateAssetMenu(menuName="霓虹断层/战斗表现库",fileName="StageStyleLibrary")]
    public sealed class StageStyleLibrary : ScriptableObject
    {
        public const string ResourcePath="Neon/StageStyleLibrary";
        public const string AssetPath="Assets/Game/Motion/Resources/Neon/StageStyleLibrary.asset";
        public List<StageStyle> styles=StageStyle.Defaults();

        public static StageStyles Load(MotionPlayer motion)=>
            new StageStyles(Resources.Load<StageStyleLibrary>(ResourcePath),motion);

        public StageStyle Find(StageScene scene)
        {
            if(styles==null)return null;
            StageStyle found=null;
            foreach(var s in styles)
            {
                if(s==null||s.scene!=scene)continue;
                if(found!=null)return null;
                found=s;
            }
            return found;
        }
        public string Error(MotionPlayer motion=null)
        {
            if(styles==null)return "表现库缺少场景列表。";
            for(int i=0;i<styles.Count;i++)
            {
                var s=styles[i];
                if(s==null)return "表现库含空场景。";
                for(int j=0;j<i;j++)if(styles[j].scene==s.scene)return "重复的场景「"+StageStyle.SceneName(s.scene)+"」。";
                string issue=s.Error(motion);
                if(issue!=null)return "「"+StageStyle.SceneName(s.scene)+"」"+issue;
            }
            return styles.Count==StageStyle.SceneCount?null:"场景不完整，请补齐六个场景。";
        }
    }
}
