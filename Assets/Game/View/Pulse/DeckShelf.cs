using System.Collections.Generic;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed class DeckShelfView
    {
        public int Profile,Confirm=-1;
        public string DraftIssue="";
        public readonly DuelDeckRecord[] Entries=new DuelDeckRecord[DuelDeckRecord.Slots];
        public readonly string[] Issues=new string[DuelDeckRecord.Slots];
    }

    public sealed partial class PulseUI
    {
        void SavedDecks()
        {
            var shelf=d.DeckShelf;
            bool confirm=shelf.Confirm>=0;
            string profile=d.Mode==Mode.Local?"玩家 "+(shelf.Profile+1):"个人收藏";
            string note=d.Mode==Mode.Network?(d.PeerReady?"对方已准备    ·    ":"对方配牌中    ·    "):"";
            Header(confirm?"覆盖牌组 0"+(shelf.Confirm+1):"我的牌组","本机收藏   /   "+profile,
                note+"仅保存牌序和备牌，装配后仍需确认准备。");
            Label("主牌   /   前两张为起手",245,185,17,Fog,L,true);
            Label("备牌",907,185,17,Fog,L,true);
            if(confirm)
            {
                int slot=shelf.Confirm;
                var old=shelf.Entries[slot];
                SavedRow(212,"原牌组",old?.main,old?.reserve,shelf.Issues[slot]);
                SavedRow(380,"当前配牌",d.Main,d.Spare,"");
                Label("确定要用当前配牌覆盖原记录吗？",70,578,27,Snow,L,true);
                Label("覆盖后无法还原。其他牌组和系统预设不受影响。",70,626,20,Fog);
                Button("取消",70,690,265,64,"ESC");
                Button("确认覆盖",355,690,290,64,"",true);
                Footer("方向键选择     确认键执行     返回键取消");
                return;
            }
            bool canSave=string.IsNullOrEmpty(shelf.DraftIssue);
            for(int i=0;i<DuelDeckRecord.Slots;i++)
            {
                float y=209+i*150;
                var deck=shelf.Entries[i];
                bool occupied=deck!=null||!string.IsNullOrEmpty(shelf.Issues[i]);
                SavedRow(y,"牌组 0"+(i+1),deck?.main,deck?.reserve,shelf.Issues[i]);
                Button("装配",1146,y+33,174,64,"",deck!=null,deck==null);
                Button(occupied?"覆盖保存":"保存",1336,y+33,194,64,"",false,!canSave);
            }
            Label(canSave?"选「保存」收藏当前配牌，选「装配」带回赛前编辑。":
                DuelTrim("当前配牌无法保存    /    "+shelf.DraftIssue,96),
                70,701,20,canSave?Snow:Rose,L,true);
            Label(d.Mode==Mode.Local?"同机两名玩家各有三组收藏，玩家 1 与个人收藏共用。":
                "人机与联机共用个人收藏。回到配牌页可随时装配系统预设。",70,741,18,Fog);
            Button("返回配牌",1304,684,226,64,"ESC");
            Footer("方向键选择     确认键执行     返回键回到配牌");
        }

        void SavedRow(float y,string title,IList<string> main,IList<string> reserve,string issue)
        {
            PanelCut(70,y,1052,130,Alpha(Deep,.96f),14);
            Label(title,94,y+42,23,Snow,L,true);
            if(main==null||reserve==null)
            {
                bool empty=string.IsNullOrEmpty(issue);
                Label(empty?"空位":"不可装配",94,y+89,16,empty?Dust:Rose,L,true);
                Label(empty?"保存当前 6 张主牌和 2 张备牌":DuelTrim(issue,78),246,y+64,19,empty?Dust:Fog);
                return;
            }
            int total=0;
            p.Rect(219,y+18,1,94,Alpha(Fog,.22f));
            p.Rect(880,y+18,1,94,Alpha(Fog,.30f));
            for(int i=0;i<8;i++)
            {
                var card=d.Book.Find(i<6?main[i]:reserve[i-6]);
                if(card==null)continue;
                if(i<6)total+=card.cost;
                float x=i<6?283+106*i:951+106*(i-6);
                var tint=Of(card.Category);
                PanelCut(x-48,y+12,96,106,i<2?Rgb(0x203c56):Deck,7);
                p.Rect(x-48,y+12,22,2,i<2?Ice:tint);
                Emblem(card,x-5,y+52,50);
                Label(card.cost.ToString(),x+36,y+31,16,tint,R,true);
                Label(DuelTrim(card.title,10),x,y+94,16,Snow,C,true);
            }
            Label("总费 "+total+" / 12",94,y+89,16,Fog,L,true);
        }
    }
}
