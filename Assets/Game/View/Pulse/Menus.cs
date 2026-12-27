using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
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
                Copy(s.description,79,742,48,19);
            }
            Button("返回",1233,738,285,62,"ESC");
            if(lab&&page.Pages>1){CatalogNav();Footer("滚轮或 PGUP / PGDN 翻页     ENTER 试放     ESC 返回");}
            else Footer();
        }

        void Summary()
        {
            bool duel=d.PlayingDuel;
            bool full=d.Page==Panel.Result;
            var j=d.Trip;
            var f=d.Fight;
            bool win=duel?d.Winner==d.Side:full?j.Node==Node.Complete:f.Winner==0;
            bool tie=duel&&d.Winner==2;
            string headline=duel?(tie?"平局":d.Mode==Mode.Local?"P"+(d.Winner+1)+" 获胜":win?"对战胜利":"对战结束")
                :full?(win?"远征完成":"远征中止"):"区域肃清";
            Header(headline,duel?"对战结算":full?"远征结算":"战斗结算",
                duel?d.ScoreA+"   /   "+d.ScoreB:(j.Battles+" 战    ·    "+j.Money+" 信用点"));
            var stats=!duel&&full?j.Totals:d.Player.Stats;
            var enter=Reduced?1:1-Pow(1-Clamp01(d.Age/.47f),3);
            string[] keys={"有效伤害","完美格挡","主动命中","变招奖励","使用技能","释放终式"};
            int[] values={stats.Damage,stats.Perfect,stats.Hits,stats.Links,stats.Skills,stats.Finishes};
            PanelCut(76,204,665,483,Deep);
            Label(duel?"末局数据":full?"本次远征":"本场数据",113,252,24,Snow,L,true);
            for(int i=0;i<keys.Length;i++)
            {
                float y=324+56*i;
                RuleLine(113,y+27,580);
                Label(keys[i],113,y,20,Fog);
                Label(RoundToInt(values[i]*enter).ToString(),692,y,23,i==1?Ice:Snow,R,true);
            }
            PanelCut(779,204,743,483,Deep);
            Label("技能表现",816,252,24,Snow,L,true);
            Label("生效 / 使用        平均持有",1478,252,17,Dust,R,true);
            int row=0;
            foreach(var kv in stats.Played)
            {
                var skill=d.Book.Find(kv.Key);
                float y=314+45*row;
                stats.Connected.TryGetValue(kv.Key,out int success);
                stats.Held.TryGetValue(kv.Key,out int time);
                Emblem(skill,840,y,41);
                Label(skill.title,884,y,19,Snow,L,true);
                Label(success+"  /  "+kv.Value,1332,y,18,Ice,R,true);
                Label((time/(120f*Max(1,kv.Value))).ToString("0.0")+" 秒",1476,y,17,Dust,R);
                if(++row==8)break;
            }
            if(row==0)Label("未使用技能",816,320,19,Dust);
            if(!full)Button("领取奖励",1135,737,381,61,"ENTER",true);
            else
            {
                Button(duel?"返回对战大厅":"再来一局",79,736,352,62,"ENTER",true);
                Button("返回主菜单",445,736,269,62);
                if(!duel&&!win)Button("复盘致死前 3 秒",1187,736,330,62);
            }
            Footer(full?(duel?d.Detail:"种子    "+j.Seed+"       逻辑用时    "+(j.Ticks/120f).ToString("0.0")+" 秒"):"ENTER 确认");
        }

        void Practice()
        {
            Header("训练场","P R A C T I C E","免伤练习    /    可重复挑战");
            string[] lesson={"白圈  ·  完美格挡","白刃  ·  换格躲避","红弧  ·  格挡反击","自由训练"};
            string[] key={"看白圈合拢，在最后 100 毫秒按 F。","白色实心刃会穿过格挡，用方向键离开。","挡住红色重炮赚到技能点，按 U 反击。","试放任意卡牌、大招，随时叫出预警。"};
            for(int i=0;i<4;i++)
            {
                float y=198+i*129;
                bool active=Hit(101,y,1398,112,out _);
                PanelCut(101,y,1398,112,active?Deck:Deep);
                var kind=i switch{0=>AttackKind.Basic,1=>AttackKind.White,2=>AttackKind.Red,_=>AttackKind.Blue};
                Playfield.Stamp(p,new(163,y+56),kind,22,Of(kind));
                Label(lesson[i],229,y+56,25,Snow,L,true); Label(key[i],639,y+56,20,Fog);
                if(active)Label("进入     →",1446,y+56,18,Ice,R,true);
            }
            Button("返回",101,747,233);Footer();
        }
        void Guide()
        {
            Header("操作指南","120 Hz    /    防守时机","格挡只在按下的瞬间启动");
            string[] name={"白圈    普通攻击","白刃    无法格挡","红弧    可挡技能","蓝色    增益","灰色    中立"};
            string[] tip={"白圈闭合前 100 毫秒内按 F","锁定后离开高亮格","可格挡，先看清后续段","护盾、蓄能、后撤增幅","地形、争夺与移动方向"};
            AttackKind[] kinds={AttackKind.Basic,AttackKind.White,AttackKind.Red,AttackKind.Blue,AttackKind.Grey};
            for(int i=0;i<5;i++)
            {
                float y=187+i*105;
                p.Rect(78,y,716,95,Deep);
                Playfield.Stamp(p,new(123,y+48),kinds[i],20,Of(kinds[i]),i==0?.83f:1);
                Label(name[i],175,y+47,22,Of(kinds[i]),L,true);Label(tip[i],414,y+47,18,Fog);
            }
            string[] keys={"WASD  /  空格","J  /  K","F  /  中键","U  /  I","R + U 或 I","Q","TAB  /  ESC"};
            string[] desc={"移动一格  /  冲刺两格","三段刀击  /  按住连射","格挡，长按不重复","消耗技能点打出对应牌","指定弃牌，冷却 3 秒","终式，先红横斩再白纵切","牌组  /  暂停或退出"};
            for(int i=0;i<keys.Length;i++)
            {
                float y=225+i*71;
                Label(keys[i],849,y,20,Ice,L,true);Label(desc[i],1075,y,19,Snow);RuleLine(849,y+35,660);
            }
            Label("每 3 次有效普攻 +1 点，刀枪换手额外 +1 段。技能生效才为终式蓄能。",80,763,20,Snow);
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
                Button("声音",x,232,702,70,d.Muted?"静音":"开启");
                Button("减弱动态效果",x,322,702,70,d.Reduced?"已开启":"关闭");
                Button("动效强度",x,412,702,70,RoundToInt(d.Power*100)+"%");
                Button("返回",x,502,702,70,"ESC");
                Label("减弱模式会停用震屏、镜头推进和大幅位移，保留所有攻击预警。",x,636,19,Dust);
            }
            else if(pause)
            {
                Button("继续",x,199,702,66,"ESC",true);
                Button("操作指南",x,281,702,66);
                Button("慢速练习",x,363,702,66,d.Slow?"75%":"关闭");
                Button("设置",x,445,702,66);
                Button("重新开始本场",x,527,702,66);
                Button("返回主菜单",x,609,702,66);
            }
            else
            {
                Label(d.Page==Panel.Exit?"关闭霓虹断层？":d.Mode==Mode.Network?"联机仍在继续，离开将断开连接。":"离开会清除当前进度。",800,342,31,Snow,C,true);
                Button("取消",x,445,340,68,"ESC",true);
                Button("确定离开",x+362,445,340,68);
            }
            Footer();
        }
    }
}
