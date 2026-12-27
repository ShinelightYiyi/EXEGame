using System.Collections.Generic;

namespace Neon
{
    [System.Serializable]
    public sealed class OpeningSets
    {
        // The first expedition uses CombatBook.deck for compatibility with saved
        // books. All remaining presets own their lists, including the duel.
        public List<string> tempo=new(){"wisp","lance","tag","arc","twin","guard"};
        public List<string> trap=new(){"volta","rift","twin","ember","guard","tag"};
        public List<string> standard=new(){"volta","guard","arc","tag","wisp","lance"};
        public string counter="arc";
        public string[] names={"反击","换手","封路"};
        public string[] tips={"天雷逼走，镜盾保位，等对手出手再赚点。","让刀与枪交替命中，用变招加快出牌。","先锁住空格，再用白刃和双行压缩退路。"};

        public List<string> Adventure(CombatBook book,int index)=>index switch
        {
            1=>tempo,2=>trap,_=>book.deck
        };

        public void Rename(string from,string to)
        {
            foreach(var list in new[]{tempo,trap,standard})
                if(list!=null)for(int i=0;i<list.Count;i++)if(list[i]==from)list[i]=to;
            if(counter==from)counter=to;
        }

        public Skill Counter(CombatBook book)
        {
            bool Usable(Skill s)=>s!=null&&s.cost<=System.Math.Min(book.rules.maxPoints,book.rules.startPoints+1)&&
                s.beats!=null&&s.beats.Exists(b=>b!=null&&b.effect==Effect.Damage&&b.power>0);
            var selected=book.Find(counter);
            return Usable(selected)?selected:book.skills.Find(Usable);
        }
    }

    // This check has no dependency on the Editor. It is safe to run on both sides of a between-round trade.
    public static class SignalDeck
    {
        public static List<string> Check(CombatBook book, IList<string> deck, IList<string> reserve = null)
        {
            var errors = new List<string>();
            if (book == null || book.version != 2 || deck == null || book.skills == null)
            { errors.Add("竞技牌组需要第二版规则库和主牌组。"); return errors; }
            if (deck.Count != 6) errors.Add("主牌组需要 6 张不同的技能牌。");
            var ids = new HashSet<string>();
            int cost = 0, low = 0, utility = 0;
            bool red = false, white = false, open = false;
            for (int i = 0; i < deck.Count; i++)
            {
                Skill s = book.Find(deck[i]);
                if (s == null) { errors.Add($"第 {i+1} 张引用无效。"); continue; }
                if (!ids.Add(s.id)) errors.Add("主牌重复「" + s.title + "」。");
                cost += s.cost;
                if (s.cost == 1) { low++; open |= i < 2; }
                switch (s.Category)
                {
                    case AttackKind.Red: red = true; break;
                    case AttackKind.White: white = true; break;
                    case AttackKind.Blue:
                    case AttackKind.Grey: utility++; break;
                    default: errors.Add("未知技能分类「" + s.title + "」。"); break;
                }
            }
            if (cost > 12) errors.Add("总费不能超过 12 点。");
            if (low < 2) errors.Add("至少需要两张 1 费牌。");
            if (!open) errors.Add("起手两张中至少有一张 1 费。");
            if (!white || !red) errors.Add("白色攻击与红色攻击各至少一张。");
            if (utility > 2) errors.Add("蓝色与灰色合计最多两张。");
            if (reserve != null)
            {
                if (reserve.Count != 2) errors.Add("需要两张备牌。");
                foreach (string id in reserve)
                    if (book.Find(id) == null || !ids.Add(id)) errors.Add("备牌无效或重复「" + id + "」。");
            }
            return errors;
        }
    }
}
