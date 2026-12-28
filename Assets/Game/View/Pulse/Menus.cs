using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        Skill tempoSource,tempoResult;
        void UpgradePreview(Journey j,Skill s)
        {
            if(tempoSource!=s)
            {
                tempoSource=s;
                tempoResult=UpgradeTempo.Apply(s);
            }
            bool owned=j.Enhanced.Contains(s.id);
            string status=owned?"已强化":j.Settings.upgradeCost+" 信用点";
            string benefit="";
            bool hit=false,barrier=false,block=false;
            foreach(var beat in s.beats)
            {
                hit|=beat.effect==Effect.Damage;
                barrier|=beat.effect==Effect.Shield||beat.effect==Effect.BoostShot;
                block|=beat.effect==Effect.Fracture;
            }
            if(hit)benefit+="每段伤害 +2    ";
            if(barrier)benefit+="护盾或增幅 +3    ";
            if(block)benefit+="封格 +0.5 秒    ";
            if(tempoResult!=s)
            {
                string before="",after="";
                for(int i=0;i<Min(s.beats.Count,3);i++)
                {
                    before+=(i==0?"":"/")+s.beats[i].tick;
                    after+=(i==0?"":"/")+tempoResult.beats[i].tick;
                }
                benefit+="命中 "+before+" → "+after+" 刻    收招 "+s.EndTick+" → "+tempoResult.EndTick+" 刻";
            }
            PanelCut(75,600,1448,72,Deep);
            Label(owned?"现有强化":"强化预览",103,636,20,Snow,L,true);
            Label(benefit,250,636,19,Ice,L,true);
            Label(status,1490,636,19,owned?Dust:Snow,R,true);
        }
        void Library()
        {
            var j=d.Trip;
            bool lab=d.Mode==Mode.Training;
            var page=d.Catalog;
            int n=lab?page.Visible:j.Deck.Count;
            string title=lab?"选择测试技能":d.Shelf switch
            {
                Shelf.Remove=>"精简一张",Shelf.Upgrade=>"选择强化目标",Shelf.Replace=>"选择被替换牌",_=>"当前牌组"
            };
            Header(title,lab?"技能工坊":"远征    /    "+n+" 张",
                lab?"选中后自动试放":j.Money+" 信用点");
            for(int index=0;index<n;index++)
            {
                float x=75+491*(index%3),y=180+130*(index/3);
                var card=lab?d.Book.skills[page.Start+index]:d.Book.Find(j.Deck[index]);
                bool active=Hit(x,y,466,115,out _);
                Color c=Of(card.Category);
                PanelCut(x,y,466,115,active?Deck:Deep);
                p.Rect(x,y,4,115,active?Snow:c);
                Emblem(card,x+61,y+58,85);
                Label(DuelTrim(card.title,21)+(j!=null&&j.Enhanced.Contains(card.id)?"  +":""),x+121,y+38,24,Snow,L,true);
                Label(card.cost+" 点     /     "+Type(card.Category),x+121,y+78,17,c);
                if(active)p.Diamond(new(x+429,y+56),8,Ice);
            }
            if(Selected>=0&&Selected<n)
            {
                var s=lab?d.Book.skills[page.Start+Selected]:d.Book.Find(j.Deck[Selected]);
                if(!lab&&(d.Shelf==Shelf.Upgrade||d.Shelf==Shelf.Browse&&j.Enhanced.Contains(s.id)))UpgradePreview(j,s);
                Copy(s.description,79,742,43,19);
                var hint=Footprint(s,1047,722,127,true);
                if(hint.Valid)Label(PatternLabel(hint),1015,762,17,Fog,R,true);
            }
            Button("返回",1233,738,285,62,"ESC");
            if(lab&&page.Pages>1){CatalogNav();Footer("滚轮或 PGUP / PGDN 翻页     ENTER 试放     ESC 返回");}
            else Footer();
        }

        void Practice()
        {
            Header("训练场","P R A C T I C E","免伤练习    /    可重复挑战");
            string[] lesson={"白圈  ·  完美格挡","白刃  ·  换格躲避","红弧  ·  格挡反击","自由训练","混合判读    /    20 招","进攻训练    /    3 课"};
            string[] key={"看白圈合拢，在最后 "+RoundToInt(d.Book.rules.perfectTicks*1000f/Fight.Hz)+" 毫秒按 "+d.Keys.Guard+"。","白色实心刃会穿过格挡，用方向键离开。","挡住红色重炮赚到技能点，按 "+d.Keys.Skill(0)+" 反击。","试放任意卡牌、大招，随时叫出预警。","随机出招，白圈和红弧用格挡，白刃要移位。","从零点开始，练习枪刀变招、三连斩和出牌。"};
            for(int i=0;i<lesson.Length;i++)
            {
                float y=175+i*93;
                bool active=Hit(101,y,1398,81,out float f);
                PanelCut(101,y,1398,81,active?Deck:Deep);
                p.Rect(101,y,4,81,active?Ice:Rule);
                var kind=i switch{0=>AttackKind.Basic,1=>AttackKind.White,2=>AttackKind.Red,_=>AttackKind.Blue};
                if(i==5)
                {
                    for(int k=-1;k<=1;k++)p.Line(new(153+12*k,y+56),new(173+12*k,y+24),3,k==1?Ice:Snow);
                }
                else if(i==4)Mark(new(163,y+40),22,Snow);
                else Playfield.Stamp(p,new(163,y+40),kind,22,Of(kind));
                Label(lesson[i],229+f*6,y+40,25,active?Ice:Snow,L,true); Label(key[i],639,y+40,20,Fog);
                if(active)Label("进入     →",1446,y+40,18,Ice,R,true);
            }
            Button("返回",101,747,233);Footer();
        }
        void Guide()
        {
            Header("操作指南","120 Hz    /    防守时机","格挡只在按下的瞬间启动");
            string[] name={"白圈    普通攻击","白刃    无法格挡","红弧    可挡技能","蓝色    增益","灰色    中立"};
            string[] tip={"合环前 "+RoundToInt(d.Book.rules.perfectTicks*1000f/Fight.Hz)+" 毫秒内按 "+d.Keys.Guard,"锁定后离开高亮格","可格挡，先看清后续段","护盾、蓄能、后撤增幅","地形、争夺与移动方向"};
            AttackKind[] kinds={AttackKind.Basic,AttackKind.White,AttackKind.Red,AttackKind.Blue,AttackKind.Grey};
            for(int i=0;i<5;i++)
            {
                float y=187+i*105;
                p.Rect(78,y,716,95,Deep);
                Playfield.Stamp(p,new(123,y+48),kinds[i],20,Of(kinds[i]),i==0?.83f:1);
                Label(name[i],175,y+47,22,Of(kinds[i]),L,true);Label(tip[i],414,y+47,18,Fog);
            }
            var k=d.Keys;
            string[] keys={k.Move+"  /  "+k[Command.Dash],k[Command.Blade]+"  /  "+k[Command.Shot],
                k.Guard+"  /  中键",k.Skill(0)+"  /  "+k.Skill(1),k.Swap+(k.Toggle?" 再选槽":" + 槽位"),k.Ult,"TAB  /  ESC"};
            string[] desc={"移动一格  /  冲刺 "+d.Book.rules.dashDistance+" 格","三段刀击  /  按住连射","格挡，长按不重复","消耗技能点打出对应牌","指定弃牌，冷却 "+(d.Book.rules.swapCooldown/(float)Fight.Hz).ToString("0.##")+" 秒","终式，蓄满 "+d.Book.rules.ultMax+" 格后释放","牌组  /  暂停或退出"};
            for(int i=0;i<keys.Length;i++)
            {
                float y=225+i*71;
                Label(keys[i],849,y,keys[i].Length>12?15:20,Ice,L,true);Label(desc[i],1075,y,19,Snow);RuleLine(849,y+35,660);
            }
            Label("每 "+d.Book.rules.hitsPerPoint+" 次有效普攻 +1 点，刀枪换手额外 +1 段。技能生效才为终式蓄能。",80,763,20,Snow);
            Button("返回",1250,735,258,61,"ESC");Footer();
        }
        void Options()
        {
            bool settings=d.Page==Panel.Settings;
            bool pause=d.Page==Panel.Pause;
            string title=settings?"设置":pause?"已暂停":d.Page==Panel.Exit?"退出游戏":"离开对局";
            Header(title,"N E O N    /    R E L A Y");
            float x=449;
            if(settings)
            {
                Button("声音",x,185,702,66,d.Muted?"静音":"开启");
                Button("减弱动态效果",x,266,702,66,d.Reduced?"已开启":"关闭");
                Button("动效强度",x,347,702,66,RoundToInt(d.Power*100)+"%");
                Button("战斗按键",x,428,702,66,"P1   /   P2     键盘与手柄");
                Button("返回",x,671,702,66,"ESC");
                Button("声音设置",x,509,702,66,"调节音量     试听预警");
                Button("打击反馈",x,590,702,66,"实战预览     镜头与顿帧");
                Label("减弱模式停用震屏、镜头推进和大幅位移，保留所有攻击预警。",x,778,19,Dust);
            }
            else if(pause)
            {
                Button("继续",x,199,702,66,"ESC",true);
                Button("操作指南",x,281,702,66);
                if(d.Mode==Mode.Cpu)
                {
                    Button("设置",x,363,702,66);
                    Button("结束对战并返回主菜单",x,445,702,66);
                    Label("人机对战已暂停，倒计时和双方动作均已冻结。",800,596,19,Fog,C);
                    Footer();return;
                }
                Button("慢速练习",x,363,702,66,d.Slow?"75%":"关闭");
                Button("设置",x,445,702,66);
                Button("重新开始本场",x,527,702,66);
                Button("返回主菜单",x,609,702,66);
                if(d.Trip!=null)Label(d.SlotIssue!=""?d.SlotIssue:"已保存战前进度。返回后将从本场开头继续。",800,732,18,d.SlotIssue!=""?Rose:Fog,C);
            }
            else
            {
                Label(d.Page==Panel.Exit?"关闭霓虹断层？":d.Mode==Mode.Network?"联机仍在继续，离开将断开连接。":d.Mode==Mode.Local?"同机对战仍在继续。确定结束对战？":d.Trip!=null?(d.SlotIssue!=""?d.SlotIssue:"当前进度已保存，返回主菜单？"):"离开会清除当前对局。",800,342,31,Snow,C,true);
                Button("取消",x,445,340,68,"ESC",true);
                Button("确定离开",x+362,445,340,68);
            }
            Footer();
        }
    }
}
