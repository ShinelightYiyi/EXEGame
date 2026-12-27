using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Neon.Editor.DesignerUI;

namespace Neon.Editor
{
    public sealed partial class BattleDesignerWindow
    {
        [SerializeField] int openingTab;
        static readonly string[] Groups={"远征 01","远征 02","远征 03","标准赛","反击教学"};

        void DrawOpenings()
        {
            var sets=book.openings;
            if(sets==null||sets.tempo==null||sets.trap==null||sets.standard==null||
               sets.names?.Length!=3||sets.tips?.Length!=3)
            {
                Hint("缺少构筑信息，恢复后请逐一检查技能 ID。原首套远征和备牌会保留。",true);
                if(Button("补入默认构筑","可通过撤销恢复"))Apply("补入构筑",()=>book.openings=new OpeningSets(),1);
                return;
            }
            openingTab=Mathf.Clamp(openingTab,0,Groups.Length-1);
            GUILayout.BeginHorizontal();
            for(int i=0;i<Groups.Length;i++)
                if(Button(Groups[i],"切换独立牌组",openingTab==i)){openingTab=i;Navigate(1);}
            GUILayout.EndHorizontal();
            if(openingTab<3)
            {
                int i=openingTab;
                var cards=sets.Adventure(book,i);
                sets.names[i]=Input("构筑名称",sets.names[i],"最多 7 个字符");
                sets.tips[i]=Input("玩法提示",sets.tips[i],"最多 36 个字符，建议说明起手和连招");
                DrawDeck(cards);
                int playable=cards.Count(id=>book.Find(id)?.cost<=book.rules.startPoints);
                int first=cards.Take(2).Count(id=>book.Find(id)?.cost<=book.rules.startPoints);
                Hint($"起手 {book.rules.startPoints} 点    首两张可支付 {first} 张    整副可支付 {playable} 张"+
                    (first==0?"。首战需要先用普攻或格挡攒点。":""),first==0);
                if(cards.Count<5&&book.skills.Count>0&&Button("补到五张","用首张有效技能补足最低张数"))
                    Apply("补足牌组",()=>{while(cards.Count<5)cards.Add(book.skills[0].id);},1);
                return;
            }
            if(openingTab==3)
            {
                if(Button("从远征 01 复制主牌","只复制六张主牌，不再跟随远征的后续编辑"))
                {
                    if(book.deck.Count==6)Apply("复制标准赛主牌",()=>sets.standard=new List<string>(book.deck),1);
                    else ShowNotification(new GUIContent("需要恰好六张主牌"));
                }
                if(sets.standard.Count!=6&&Button("整理为六张","按现有顺序保留有效主牌，再用牌库中的其他牌补齐"))
                    Apply("整理主牌",()=>sets.standard=sets.standard.Concat(book.skills.Select(s=>s.id))
                        .Where(id=>book.Find(id)!=null&&!book.reserve.Contains(id)).Distinct().Take(6).ToList(),1);
                DrawDeck(sets.standard,true);DrawReserve();
                return;
            }
            Heading("第三课  ·  格挡反击");
            var list=book.skills;
            int which=list.FindIndex(s=>s.id==sets.counter);
            int choice=EditorGUI.Popup(ValueRow("起手第一槽","完美格挡之后用此牌造成伤害即通过"),
                which,list.Select(s=>s.title+"  ·  "+s.id).ToArray());
            if(choice>=0&&choice!=which)sets.counter=list[choice].id;
            int sp=Mathf.Min(book.rules.maxPoints,book.rules.startPoints+1);
            Hint($"完美格挡一次后预计可用 {sp} 点。建议选定可在同一行命中、无需额外条件的伤害牌。");
            if(sets.Counter(book)?.id!=sets.counter)Hint("这张牌不可用于教学。请检查费用与伤害段。",true);
        }
    }

    public static partial class DesignerChecks
    {
        static void ValidateOpenings(CombatBook b,List<string> errors)
        {
            var sets=b.openings;
            if(sets==null||sets.names?.Length!=3||sets.tips?.Length!=3)
            {errors.Add("缺少起手构筑。请在牌组页补入。");return;}
            for(int i=0;i<3;i++)
            {
                string label="远征 0"+(i+1);
                if(string.IsNullOrWhiteSpace(sets.names[i])||sets.names[i].Length>7)
                    errors.Add(label+" · 名称需要 1 到 7 个字符。");
                if(string.IsNullOrWhiteSpace(sets.tips[i])||sets.tips[i].Length>36)
                    errors.Add(label+" · 提示需要 1 到 36 个字符。");
                if(i==0)continue;
                var cards=sets.Adventure(b,i);
                if(cards==null||cards.Count<5||cards.Count>9)errors.Add(label+" · 需要 5 到 9 张牌。");
                if(cards!=null)foreach(var id in cards)if(b.Find(id)==null)errors.Add(label+" · 无效技能 "+id);
            }
            if(b.rules!=null&&(string.IsNullOrWhiteSpace(sets.counter)||sets.Counter(b)?.id!=sets.counter))
                errors.Add("反击教学 · 请选择一次完美格挡后可支付的伤害牌。");
            if(sets.standard?.Count!=6||sets.standard.Any(id=>b.Find(id)==null))
                errors.Add("标准赛 · 需要六张有效主牌。");
        }
    }
}
