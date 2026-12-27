using System.Collections.Generic;
using static Neon.MotionLab.Channel;
using static Neon.MotionLab.Easing;

namespace Neon.MotionLab
{
    public static class MotionIds
    {
        public const string Board="board.enter", Scene="scene.wipe", Opening="battle.open",
            Result="battle.result", Point="point.gain", Critical="hit.critical", Parry="guard.perfect",
            Deal="card.deal", Draw="card.draw", Hover="card.hover", Confirm="card.confirm";
        public const string Panel="menu.enter", Focus="menu.focus", Trade="deck.trade",
            Spend="card.spend", Denied="card.denied", Tally="report.tally";
    }

    /// <summary>Authored in milliseconds for easy comparison with Docs/CombatDesign.md.</summary>
    public static class MotionDefaults
    {
        sealed class Builder
        {
            public readonly List<MotionClip> All=new List<MotionClip>();
            MotionClip clip;
            public Builder Add(string id,string name,int length,int parts=1,int interval=0)
            {
                clip=new MotionClip { id=id,name=name,duration=length/1000f,parts=parts,stagger=interval/1000f };
                All.Add(clip); return this;
            }
            public Builder Track(Channel channel,string name,int start,int end,float from,float to,Easing ease=OutCubic)
            {
                clip.tracks.Add(new MotionTrack { name=name,channel=channel,start=start/1000f,
                    duration=(end-start)/1000f,from=from,to=to,easing=ease });
                return this;
            }
            public Builder Mark(int ms,string id,string name)
            {
                clip.markers.Add(new MotionMarker { id=id, name=name, time=ms/1000f }); return this;
            }
        }

        // Interface clips are independent of the six environment profiles.
        // Old stage assets keep all eleven semantic bindings intact.
        public static List<MotionClip> Catalog()
        {
            var all=Create();
            all.AddRange(Interface());
            return all;
        }
        public static List<MotionClip> Interface()
        {
            var b=new Builder();
            b.Add(MotionIds.Panel,"界面 · 面板入场",216)
                .Track(Y,"落位",0,174,26,-1)
                .Track(Y,"贴合",174,216,-1,0,Smooth)
                .Track(Alpha,"显现",0,139,.15f,1)
                .Track(Progress,"展开分隔线",0,216,0,1)
                .Track(Glow,"引导点",48,216,.75f,0)
                .Mark(139,"clear","文字显现");
            b.Add(MotionIds.Focus,"界面 · 选择指示",124)
                .Track(Progress,"滑动",0,104,0,1)
                .Track(Glow,"点亮",0,38,0,.84f)
                .Track(Glow,"收光",38,124,.84f,0)
                .Track(Scale,"压缩",0,53,.76f,1.13f)
                .Track(Scale,"复原",53,124,1.13f,1,Smooth);
            b.Add(MotionIds.Trade,"配牌 · 两槽交换",245)
                .Track(Progress,"两牌交错",0,225,0,1,Smooth)
                .Track(Y,"错层",0,110,0,-27)
                .Track(Y,"合拢",110,228,-27,0,InCubic)
                .Track(Scale,"缩小",0,104,1,.85f)
                .Track(Scale,"归位",104,245,.85f,1,BackOut)
                .Track(Glow,"对接",118,212,0,.85f)
                .Track(Glow,"熄灭",212,245,.85f,0)
                .Mark(225,"land","落入新牌位");
            b.Add(MotionIds.Spend,"手牌 · 出牌上提",133)
                .Track(Y,"抬手",0,62,0,-16)
                .Track(Y,"离场",62,133,-16,-48,InCubic)
                .Track(Scale,"放大",0,47,1,1.08f)
                .Track(Scale,"收束",47,133,1.08f,.75f,Smooth)
                .Track(Alpha,"消隐",34,110,1,0,Smooth)
                .Track(Trail,"光带",0,121,1,0)
                .Mark(63,"release","牌面消隐");
            b.Add(MotionIds.Denied,"手牌 · 费用不足",172)
                .Track(X,"推开",0,32,0,-6)
                .Track(X,"轻弹",32,79,-6,4,Smooth)
                .Track(X,"复位",79,172,4,0)
                .Track(Glow,"费用提示",0,172,1,0,Smooth);
            b.Add(MotionIds.Tally,"结算 · 逐项计数",360,7,18)
                .Track(Progress,"计数",0,360,0,1)
                .Track(Glow,"落笔",94,221,0,.6f)
                .Track(Glow,"淡出",221,360,.6f,0,Smooth)
                .Mark(468,"total","统计完成");
            return b.All;
        }
        public static List<MotionClip> Create()
        {
            var b=new Builder();
            b.Add(MotionIds.Board,"战斗盘 · 逐排扣合",120,4,40)
                .Track(Y,"升起",0,91,28,-2)
                .Track(Y,"落入卡槽",91,120,-2,0,Smooth)
                .Track(Alpha,"露出轮廓",0,71,0,1)
                .Track(Glow,"接缝亮起",45,84,0,.55f)
                .Track(Glow,"接缝冷却",84,120,.55f,0)
                .Mark(240,"land","四排落定");
            b.Add(MotionIds.Scene,"场景 · 中线擦幕",280)
                .Track(Alpha,"两侧合拢",0,100,0,1,Smooth)
                .Track(Alpha,"沿中线展开",140,280,1,0,Smooth)
                .Track(Progress,"切面穿行",0,280,0,1,Linear)
                .Track(Trail,"拉长切线",0,100,0,1)
                .Track(Trail,"隐去切线",138,280,1,0)
                .Mark(100,"cover","遮片完全覆盖").Mark(140,"reveal","展示下一场");
            b.Add(MotionIds.Opening,"战斗 · 区域名就位",470)
                .Track(Y,"落位",0,245,-28,0)
                .Track(Alpha,"显现",0,108,0,1)
                .Track(Scale,"标题归位",188,470,1.12f,1,Smooth)
                .Track(Glow,"轨迹聚拢",15,203,0,.85f,Smooth)
                .Track(Glow,"线条收束",203,470,.85f,0)
                .Mark(240,"focus","战斗盘可见");
            b.Add(MotionIds.Result,"结算 · 回收碎片",440)
                .Track(Alpha,"面板显现",180,440,0,1,Smooth)
                .Track(Zoom,"退回原机位",18,370,1.015f,1,Smooth)
                .Track(Progress,"碎片汇聚",150,440,0,1,Smooth)
                .Track(Trail,"碎裂",0,116,0,.86f)
                .Track(Trail,"收拢",116,440,.86f,0)
                .Mark(180,"gather","开始汇聚").Mark(440,"deal","开始发牌");
            b.Add(MotionIds.Point,"技能点 · 沿弧入槽",160)
                .Track(Progress,"飞向余额",0,160,0,1,Smooth)
                .Track(Y,"抛起",0,67,0,-33)
                .Track(Y,"落入槽位",67,160,-33,0,InCubic)
                .Track(Scale,"凝结",0,48,.57f,1.23f)
                .Track(Scale,"还原",48,160,1.23f,1,Smooth)
                .Track(Glow,"点亮槽位",64,132,0,1)
                .Track(Glow,"收光",132,160,1,0)
                .Mark(132,"touch","点亮技能槽");
            b.Add(MotionIds.Critical,"暴击 · 接触与回弹",220)
                .Track(Zoom,"压近",0,50,1,1.025f)
                .Track(Zoom,"复位",50,220,1.025f,1)
                .Track(Shake,"方向震幅",0,168,6,0)
                .Track(Trail,"切面拖影",0,177,1,0)
                .Track(Glow,"局部亮边",0,94,.82f,0)
                .Mark(50,"release","接触回收");
            b.Add(MotionIds.Parry,"完美格挡 · 蓝弧外弹",190)
                .Track(Scale,"推开盾弧",0,190,.68f,1.15f)
                .Track(Alpha,"弧面消隐",38,190,1,0,Smooth)
                .Track(Glow,"盾心合拢",0,32,.12f,1)
                .Track(Glow,"余光",32,170,1,0)
                .Track(Trail,"碎片飞离",0,190,1,0,Smooth)
                .Mark(33,"release","碎片侧飞");
            b.Add(MotionIds.Deal,"三选一 · 卡牌飞入",180,3,55)
                .Track(Progress,"散开",0,180,0,1)
                .Track(Y,"轻抛",0,86,0,-15)
                .Track(Y,"贴合",86,180,-15,0,Smooth)
                .Track(Scale,"翻正",0,180,.73f,1,BackOut)
                .Track(Alpha,"露出牌面",0,96,0,1)
                .Track(Trail,"残影收拢",0,154,.58f,0)
                .Mark(180,"first","首张落定").Mark(290,"all","三张落定");
            b.Add(MotionIds.Draw,"手牌 · 单槽补牌",100)
                .Track(X,"从牌库侧滑入",0,100,96,0)
                .Track(Scale,"扣入卡槽",0,100,.89f,1,BackOut)
                .Track(Angle,"转正",0,100,5,0)
                .Track(Alpha,"显示新费用",0,61,0,1)
                .Mark(100,"land","补牌就位");
            b.Add(MotionIds.Hover,"卡牌 · 聚焦抬起",90)
                .Track(Y,"抬起",0,90,0,-10)
                .Track(Scale,"靠近",0,90,1,1.019f)
                .Track(Glow,"边线加亮",0,90,0,.62f,Smooth);
            b.Add(MotionIds.Confirm,"三选一 · 确认入组",230)
                .Track(Scale,"按下",0,70,1,.96f,Smooth)
                .Track(Scale,"收纳",70,230,.96f,.24f,InCubic)
                .Track(Progress,"飞向牌组",70,230,0,1,Smooth)
                .Track(Y,"抛出弧线",70,144,0,-49)
                .Track(Y,"落到角标",144,230,-49,0,InCubic)
                .Track(Alpha,"隐藏牌面",186,230,1,0,Smooth)
                .Track(Trail,"拖尾",60,153,0,.77f)
                .Track(Trail,"收尾",153,230,.77f,0)
                .Mark(70,"fly","离开候选位").Mark(230,"badge","角标轻亮");
            return b.All;
        }
    }
}
