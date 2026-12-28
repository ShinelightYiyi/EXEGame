using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        static string DuelLevel(int level) => level switch { 0=>"入门", 1=>"标准", _=>"挑战" };
        static string DuelTrim(string s,int units)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int length=0;
            for (int i=0;i<s.Length;i++)
            {
                length+=s[i]<128?1:2;
                if (length>units) return s.Substring(0,Max(0,i-1))+"…";
            }
            return s;
        }

        void Versus()
        {
            Header("双人对战","DUEL   /   选择对手","先赢两局获胜     ·     每局 75 秒");
            for (int i=0;i<3;i++)
            {
                float x=70+495*i;
                bool hot=Hit(x,190,470,420,out float heat);
                var frame=motion.Sample(deal,i);
                p.Group(new(x+235,400),new(0,frame.Y-(Reduced?0:heat*6)),frame.Scale,frame.Alpha);
                PanelCut(x,190,470,420,hot?Rgb(0x1c334f):Alpha(Deep,.93f),22);
                p.Rect(x,190,hot?470-22:48,4,hot?Ice:Rule);
                Label(i==0?"01    /    CPU":i==1?"02    /    LOCAL":"03    /    LAN",x+27,226,16,hot?Ice:Dust,L,true);
                var center=new Vector2(x+235,353);
                p.Ring(center,100,1.2f,Alpha(Ice,.17f+.25f*heat));
                p.Disc(center,88,Alpha(Blue,.05f+.09f*heat));
                for(int j=0;j<24;j++)
                {
                    float a=j*PI/12+Time*.13f;
                    p.Line(center+Polar(a,94),center+Polar(a,j%3==0?85:91),j%3==0?2:1,Alpha(Fog,.44f));
                }
                if (i==0)
                {
                    // A split-shutter opponent with a central tracking eye.
                    for (int s=-1;s<=1;s+=2)
                    {
                        p.Tri(center+new Vector2(-77,15*s),center+new Vector2(-31,63*s),center+new Vector2(42,19*s),Fog);
                        p.Tri(center+new Vector2(69,41*s),center+new Vector2(31,18*s),center+new Vector2(46,5*s),Rule);
                    }
                    p.Diamond(center,52,Void);p.Diamond(center,37,Rule);p.Diamond(center,29,Deep);
                    p.Diamond(center,15+2*Sin(Time*3),Crimson);
                    p.Line(center,center+Vector2.left*35,3,Rose);
                    p.Diamond(center,6,Snow);
                }
                else if (i==1)
                {
                    portrait.Draw(poster,poster.A,center+new Vector2(-61,69),false,Time,1.56f,Reduced);
                    portrait.Draw(poster,poster.A,center+new Vector2(61,69),true,Time+.4f,1.56f,Reduced);
                    p.Line(center+new Vector2(-16,58),center+new Vector2(16,-58),2,Alpha(Snow,.7f));
                }
                else LinkMap(center,true);
                if (hot)
                {
                    p.Line(new(x+406,227),new(x+432,227),2.5f,Ice);
                    p.Line(new(x+423,219),new(x+432,227),2.5f,Ice);
                    p.Line(new(x+423,235),new(x+432,227),2.5f,Ice);
                }
                RuleLine(x+25,477,420);
                Label(i==0?"人机对战":i==1?"同机对战":"局域网对战",x+28,521,31,Snow,L,true);
                Label(i==0?"与电脑交手，试验牌序与反击。":i==1?"两名玩家共用一台设备。":"创建房间，或输入好友的房间码。",x+28,569,20,Fog);
                p.EndGroup();
            }
            Button("人机难度",70,661,470,65,DuelLevel(d.Level)+"   ›");
            Label("主牌 6 张    /    备牌 2 张",572,676,21,Snow,L,true);
            Label("局间有 15 秒，可交换一张主牌与一张备牌。",572,711,18,Fog);
            Button("返回",1304,661,226,65,"ESC");
            Footer();
        }

        void LinkMap(Vector2 center,bool linked)
        {
            float phase=Reduced?.5f:Repeat(Time*.55f,1);
            for (int s=-1;s<=1;s+=2)
            {
                var node=center+new Vector2(71*s,29*s);
                p.Line(center,node,3,Alpha(Ice,linked?.75f:.32f));
                p.Diamond(node,22,linked?Ice:Dust);p.Diamond(node,16,Void);p.Diamond(node,8,linked?Blue:Rule);
                p.Diamond(Vector2.Lerp(center,node,phase),4,Alpha(Snow,.8f));
                p.Line(node+new Vector2(-18*s,0),center+new Vector2(18*s,29*s),1,Rule);
                p.Line(center+new Vector2(18*s,29*s),center+new Vector2(-4*s,5*s),1,Rule);
            }
            p.Diamond(center,32,Deep);
            Mark(center,26,Snow);
        }

        // An on-screen packaging hint only. No build identifiers are added
        // to room invites or sent over the network.
        static string LocalBuild()
        {
            string id=Application.buildGUID;
            return Application.isEditor||string.IsNullOrEmpty(id)?"编辑器":id.Substring(0,Min(8,id.Length)).ToUpperInvariant();
        }
        void Room()
        {
            bool connect=d.Page==Panel.Connect;
            bool resuming=!connect&&!d.Rejoin&&d.Countdown>0;
            string role=d.Host?"房主":"访客";
            Header(connect?"局域网对战":d.Rejoin?"重新连接":"对战房间",
                "LAN   /   "+(connect?"建立连接":role)+"     ·     构建 "+LocalBuild(),
                connect?"加入前核对双方构建号和对战规则。":DuelTrim(d.NetworkLabel,78));
            PanelCut(70,192,755,448,Alpha(Deep,.94f),18);
            PanelCut(848,192,682,448,Alpha(Deck,.9f),18);
            if (connect)
            {
                Label("连接信息",107,237,27,Snow,L,true);
                Label("房主地址仅在加入时使用",785,237,17,Dust,R);
                RoomField(0,274,"房主 IPv4 地址",d.Address,104,436);
                RoomField(1,410,"六位房间码",d.RoomCode,104,436);
                Label("连接步骤",888,239,27,Snow,L,true);
                RuleLine(888,274,598);
                RoomHint(319,"01","房主","保留随机码或自定六位数字，选择创建房间。");
                RoomHint(430,"02","分享","建房后复制邀请，只发给受邀的对手。");
                RoomHint(541,"03","加入","粘贴邀请或手动填写，核对地址后再加入。");
                Button(d.LocalOnly?"建立本机房":"建立局域网房",70,676,362,64,"HOST",true);
                Button("加入房间",448,676,377,64,"JOIN");
                Button("返回",1304,676,226,64,"ESC");
                RoomField(2,274,"TCP 端口",d.PortText,563,228);
                Button("换一个码",563,450,228,69,"随机");
                Button("粘贴邀请",104,554,315,56,"CTRL + V");
                Button(d.LocalOnly?"建房范围    仅本机":"建房范围    局域网",435,554,356,56,d.PinLocal?"固定":"切换");
                Footer("输入数字或小数点     TAB 切栏     DEL 清空     ENTER 确认     ESC 返回");
            }
            else
            {
                Label(role+"   /   房间码",107,238,20,Ice,L,true);
                string code=string.IsNullOrEmpty(d.RoomCode)?"—":d.RoomCode;
                Label(code,105,319,Clamp(1010/Max(1,code.Length),15,63),Snow,L,true);
                RuleLine(106,378,678);
                bool loopback=d.RoomAddress.StartsWith("127.");
                Label(loopback?"房主地址   /   仅同机":"房主局域网地址",107,421,17,Dust,L,true);
                Label(DuelTrim(d.RoomAddress,42)+"  :  "+d.PortText,107,463,26,Snow,L,true);
                bool more=d.Host&&!string.IsNullOrEmpty(d.Peers);
                Label(more?"其他局域网地址":d.Host&&!loopback?"同机测试地址":"连接范围",107,535,17,Dust,L,true);
                Label(more?DuelTrim(d.Peers,62):loopback?"仅限本机":d.Host?"127.0.0.1   /   仅同机":"局域网直连",107,578,19,Fog);
                Vector2 at=new(1189,353);
                for (int i=0;i<3;i++)
                {
                    float k=Reduced?.24f+i*.27f:Repeat(Time*.28f+i/3f,1);
                    p.Ring(at,59+85*k,1.6f,Alpha(Ice,.45f*(1-k)));
                }
                LinkMap(at,d.Rtt>=0&&!d.Rejoin);
                string state=resuming?((d.Countdown+Fight.Hz-1)/Fight.Hz)+" 秒后继续换牌":
                    d.Rejoin?"连接中断，正在重连":d.Rtt>=0?"已连接":d.Host?"等待好友加入":"正在连接房主";
                Label(state,1189,527,29,Snow,C,true);
                Label(d.Rtt>=0?"往返延迟   "+d.Rtt+" ms":"往返延迟   —",1189,583,19,Ice,C,true);
                string hint=resuming?"连接已恢复，保留原先的换牌剩余时间。":d.Rejoin?"连接恢复后继续。":
                    loopback?"当前地址仅用于本机测试。":d.Host?"把与对手在同一网段的地址和房间码发给对手。":"连接完成后进入赛前配牌。";
                Button("返回",1304,676,226,64,"ESC");
                if(d.Host&&!d.Rejoin&&!resuming)
                {
                    Button("复制邀请",70,676,249,64,"",true);
                    if(more)Button("切换地址",342,676,226,64);
                    Label(more?"选择与对方同一网段的地址后复制。":hint,more?605:355,706,19,Fog);
                }
                else Label(hint,70,705,20,Fog);
                Footer("ESC  离开房间");
            }
            if (d.NoticeTime<=0&&!string.IsNullOrEmpty(d.Status)) Label(DuelTrim(d.Status,121),70,781,18,Ice);
        }

        void RoomHint(float y,string number,string title,string note)
        {
            Label(number,890,y,17,Ice,L,true);
            Label(title,939,y,23,Snow,L,true);
            Label(note,939,y+37,19,Fog);
        }

        void RoomField(int slot,float y,string title,string value,float x,float width)
        {
            bool hot=Hit(x,y,width,116,out float amount);
            bool edit=d.Edit==slot;
            Label(title,x+2,y+14,19,hot||edit?Ice:Fog,L,true);
            Label(edit?"编辑中":"编辑",x+width-8,y+14,16,hot||edit?Ice:Dust,R);
            PanelCut(x,y+40,width,69,Color.Lerp(Void,Deck,amount));
            p.Rect(x,y+40,4,69,hot||edit?Ice:Rule);
            string contents=value??"";
            if (edit && (Reduced || Sin(6*Time)>0)) contents+="|";
            int font=Clamp(960/Max(1,contents.Length),14,29);
            Label(contents.Length>0?contents:"点击输入",x+22,y+74,font,contents.Length>0?Snow:Dust,L,true);
        }

        Skill DuelSlot(int i)
        {
            if (i<0 || i>=8) return null;
            var list=i<6?d.Main:d.Spare;
            int offset=i<6?i:i-6;
            return offset<list.Count?d.Book.Find(list[offset]):null;
        }

        static string SlotName(int i) => i<0||i>=8?"未选牌位":i<6?"主牌 0"+(i+1):"备牌 0"+(i-5);

        string EquippedAt(Skill item)
        {
            if (item==null) return "";
            int main=d.Main.IndexOf(item.id);
            if (main>=0) return SlotName(main);
            int spare=d.Spare.IndexOf(item.id);
            return spare>=0?SlotName(spare+6):"";
        }

        void DuelCard(int i,Skill skill,float x,float y,float w,float h,bool pool)
        {
            bool active=Hit(x,y,w,h,out float heat);
            bool picked=!pool && i==d.Selection;
            float lift=Reduced?0:Max(picked?5:0,heat*7);
            Color tint=skill==null?Dust:Of(skill.Category);
            string badge=pool?EquippedAt(skill):i<2?"起手 0"+(i+1):SlotName(i);
            float cx=x+w*.5f;
            y-=lift;
            PanelCut(x,y,w,h,Color.Lerp(i>=6 && !pool?Rgb(0x192738):Deep,Deck,heat),13);
            if (picked || active)
            {
                Color edge=picked?Ice:Snow;
                p.Rect(x,y,w-13,3,edge);
                p.Line(new(x+w-13,y+1),new(x+w-1,y+13),3,edge);
                p.Rect(x,y,3,h,edge);p.Rect(x,y+h-3,w,3,edge);p.Rect(x+w-3,y+13,3,h-13,edge);
            }
            else p.Rect(x,y,4,h,Alpha(tint,.84f));
            if (skill==null)
            {
                Label("空槽",cx,y+h/2,22,Fog,C,true);
                return;
            }
            Label(badge,x+15,y+23,15,picked?Ice:Dust,L,true);
            Label(skill.cost.ToString(),x+w-16,y+23,22,tint,R,true);
            float r=Min(w*.56f,h*.45f);
            float art=y+h*.438f;
            p.Disc(new(cx,art),r*.56f,Alpha(tint,.042f+.065f*heat));
            if(pool||!Crossing(i))Emblem(skill,cx,art,r);
            Label(DuelTrim(skill.title,13),cx,y+h*.762f,22,Snow,C,true);
            string type=skill.Category switch
            {
                AttackKind.White=>"白刃 · 移位", AttackKind.Red=>"红弧 · 可挡",
                AttackKind.Blue=>"增益",AttackKind.Basic=>"白圈 · 可挡",_=>"地形"
            };
            Label(type,cx,y+h*.9f,16,tint,C,true);
        }

        void Loadout()
        {
            if (d.Page==Panel.Loadout) { DuelPool(); return; }
            bool interval=d.Page==Panel.Interval, local=d.Mode==Mode.Local;
            string who=local?"玩家 "+(d.Side+1):"我方";
            string mode=local?"同机对战":d.Mode==Mode.Cpu?"人机对战   /   "+DuelLevel(d.Level):"局域网对战";
            string score="第 "+Max(1,d.Round)+" 局    ·    "+who+"   "+d.ScoreA+"  /  "+d.ScoreB+"   对方";
            Header(interval?"局间换牌":"赛前配牌",mode,score);
            Label("主牌   /   06",70,191,23,Snow,L,true);
            Label(interval?local?"每人 15 秒，可交换一组主备牌。超时保留原组。":"局间最多交换一组主备牌，也可保留原组。":"前两张为起手，其余按排列顺序进入抽牌队列。",250,191,18,Fog);
            Label("备牌   /   02",1184,191,23,Snow,L,true);
            if (interval)
            {
                int seconds=Clamp(d.Seconds,0,15);
                Label(seconds+" 秒",1530,191,25,seconds<=5?Rose:Ice,R,true);
                p.Rect(70,215,1460,3,Rule);p.Rect(70,215,1460*seconds/15f,3,Ice);
            }
            int total=0,low=0,utility=0;
            bool red=false,white=false,open=false;
            for (int i=0;i<8;i++)
            {
                float x=LoadoutX(i);
                Skill card=DuelSlot(i);
                DuelCard(i,card,x,236,166,214,false);
                if (i>=6 || card==null) continue;
                total+=card.cost;
                if (card.cost==1) {low++;open|=i<2;}
                red|=card.Category==AttackKind.Red;
                white|=card.Category==AttackKind.White;
                if (card.Category==AttackKind.Blue || card.Category==AttackKind.Grey) utility++;
            }
            TradeArt();
            PanelCut(70,476,893,166,Alpha(Deep,.94f));
            PanelCut(982,476,548,166,Alpha(Deck,.94f));
            int focus=Selected>=0 && Selected<8?Selected:d.Selection;
            var item=DuelSlot(focus);
            if (item!=null)
            {
                Label(SlotName(focus)+"    /    "+item.title,96,512,22,Snow,L,true);
                Label(DuelTrim(item.description,63),96,555,19,Fog);
                var hint=Footprint(item,799,503,130,true);
                if(hint.Valid)Label(PatternLabel(hint),863,609,17,Fog,C,true);
            }
            else
            {
                Label("六张主牌，两张备牌",96,512,22,Snow,L,true);
                Label(interval?"选中一张主牌，再选备牌完成交换。":"选择一个牌位后，可以交换顺序或从牌池替换。",96,555,19,Fog);
            }
            string help=interval?"可保持当前牌组直接准备。":"选中两个牌位交换，或选中一个牌位后打开牌池。";
            if (d.Selection>=0) help="已选 "+SlotName(d.Selection)+(interval?"   /   再选另一组的牌位对换。":"   /   选择另一牌位对换，或打开牌池。");
            if (d.Ready) help="已提交牌组，等待对方准备。";
            Label(help,96,607,18,Ice);
            DuelCheck(1009,511,"总费 "+total+" / 12",total<=12);
            DuelCheck(1250,511,"1 费牌 "+low+" / 至少 2 张",low>=2);
            DuelCheck(1009,552,"起手有 1 费",open);
            DuelCheck(1250,552,"红弧、白刃各至少 1 张",red&&white);
            DuelCheck(1009,594,"蓝灰合计 "+utility+" / 2",utility<=2);
            Label(d.PeerReady?"对方已准备":"对方未准备",1250,594,18,d.PeerReady?Ice:Dust,L,true);
            bool problem=!string.IsNullOrEmpty(d.Detail);
            Button(d.Ready?"已准备":"确认准备",70,682,330,63,who,!problem&&!d.Ready,problem||d.Ready);
            Button(interval?"还原牌组":"系统预设",415,682,226,63,"",false,d.Ready);
            Button(interval?"退出对战":"返回",1304,682,226,63,"ESC");
            if (!interval)
            {
                Button("打开牌池",656,682,304,63,SlotName(d.Selection),false,d.Ready||d.Selection<0);
                Button("我的牌组",975,682,314,63,"本机收藏",false,d.Ready);
            }
            if (problem) Label(DuelTrim(d.Detail,126),70,781,19,Rose,L,true);
            else if (interval) Label("倒计时结束时，未确认的改动不会带入下一局。",70,781,17,Fog);
            else Label("主牌和备牌均不可重复。",70,781,17,Fog);
            Footer("方向键选择牌位     ENTER 确认     ESC 返回");
        }

        void DuelCheck(float x,float y,string title,bool ok)
        {
            p.Diamond(new(x+6,y),6,ok?Ice:Rose);
            if (!ok) p.Diamond(new(x+6,y),3,Deep);
            Label(title,x+22,y,18,ok?Fog:Rose,L,!ok);
        }

        void DuelPool()
        {
            var current=DuelSlot(d.Replacing);
            string note="替换 "+SlotName(d.Replacing)+(current==null?"":"  ·  "+current.title);
            Header("标准牌池","LOADOUT   /   "+d.Book.skills.Count+" 张",note);
            var page=d.Catalog;
            int n=page.Visible;
            const int columns=6;
            float w=(1460-(columns-1)*14)/columns;
            for(int i=0;i<n;i++)
                DuelCard(i,d.Book.skills[page.Start+i],70+i%columns*(w+14),190+i/columns*235,w,216,true);
            int focus=Selected>=0 && Selected<n?Selected:-1;
            var item=focus>=0?d.Book.skills[page.Start+focus]:null;
            RuleLine(70,666,1460);
            if (item!=null)
            {
                Label(DuelTrim(item.title,36)+"    /    "+item.cost+" 点",70,701,23,Snow,L,true);
                Label(DuelTrim(item.description,85),70,742,20,Fog);
                var hint=Footprint(item,1080,688,128,true);
                if(hint.Valid)Label(PatternLabel(hint),1040,726,17,Fog,R,true);
            }
            else Label("选择要放入「"+SlotName(d.Replacing)+"」的技能。",70,718,22,Snow,L,true);
            Button("返回配牌",1304,690,226,63,"ESC");
            CatalogNav();
            Footer(page.Pages>1?"滚轮或 PGUP / PGDN 翻页     ENTER 选择     ESC 返回配牌":"卡面左上角提示已有牌位     ENTER 选择     ESC 返回配牌");
        }
    }
}
