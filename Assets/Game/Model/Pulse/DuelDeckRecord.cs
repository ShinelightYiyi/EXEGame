using System;
using System.Collections.Generic;

namespace Neon.Pulse
{
    // Only ordered skill IDs cross the local storage boundary. All card values,
    // rules and loadout legality come from the active build at the time of use.
    [Serializable]
    public sealed class DuelDeckRecord
    {
        public const int Slots=3, Format=1;
        public int format,version;
        public string[] main,reserve;

        public static bool Validate(CombatBook book,IList<string> cards,IList<string> spare,out string issue)
        {
            issue="";
            if(book==null||book.version!=2||book.skills==null)
                issue="当前对战牌库不可用";
            else if(cards==null||spare==null||cards.Count!=6||spare.Count!=2)
                issue="需要 6 张主牌和 2 张备牌";
            else
            {
                // A deleted ID or an ambiguous replacement must never silently
                // resolve to a differently ordered card or to a default skill.
                for(int i=0;i<8;i++)
                {
                    string id=i<6?cards[i]:spare[i-6];
                    int matches=0;
                    foreach(var skill in book.skills)
                        if(skill!=null&&skill.id==id)matches++;
                    if(string.IsNullOrWhiteSpace(id)||matches!=1)
                    {
                        issue=matches>1?"牌库中有重复技能编号":"有技能已不在当前牌库";
                        return false;
                    }
                }
                var errors=SignalDeck.Check(book,cards,spare);
                if(errors.Count>0)issue=errors[0];
            }
            return issue.Length==0;
        }

        public static bool TryCreate(CombatBook book,IList<string> cards,IList<string> spare,
            out DuelDeckRecord entry,out string issue)
        {
            entry=null;
            if(!Validate(book,cards,spare,out issue))return false;
            entry=new DuelDeckRecord{format=Format,version=book.version,main=new string[6],reserve=new string[2]};
            cards.CopyTo(entry.main,0);
            spare.CopyTo(entry.reserve,0);
            return true;
        }

        public bool Compatible(CombatBook book,out string issue)
        {
            if(format!=Format||book==null||version!=book.version)
            {
                issue="此牌组来自不兼容的版本";
                return false;
            }
            return Validate(book,main,reserve,out issue);
        }

        public bool TryEquip(CombatBook book,List<string> cards,List<string> spare,out string issue)
        {
            if(!Compatible(book,out issue))return false;
            if(cards==null||spare==null||cards==spare||cards==book.deck||spare==book.deck||
                cards==book.reserve||spare==book.reserve||
                cards==book.openings?.tempo||spare==book.openings?.tempo||
                cards==book.openings?.trap||spare==book.openings?.trap||
                cards==book.openings?.standard||spare==book.openings?.standard)
            {
                issue="无法替换系统预设";
                return false;
            }
            cards.Clear();cards.AddRange(main);
            spare.Clear();spare.AddRange(reserve);
            return true;
        }
    }
}
