using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Neon.Pulse
{
    internal static class MatchRules
    {
        internal static int SpawnCell(int round) => round % 2 == 1 ? 5 : 9;

        // Exclude Unity object IDs, localization, audio clips and other presentation data.
        internal static string Digest(CombatBook book)
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                w.Write("Neon.Pulse.Duel/2");
                w.Write(book.version); w.Write(book.feel.health);
                w.Write(Fight.Hz); w.Write(Fight.RoundTicks);
                w.Write(SpawnCell(1)); w.Write(SpawnCell(2));
                var r = book.rules;
                foreach (int n in new[] {
                    r.maxPoints, r.startPoints, r.hitsPerPoint, r.ultMax, r.chargeCap,
                    r.guardTicks, r.perfectTicks, r.missRecovery, r.guardRecovery, r.perfectRecovery,
                    r.reduction, r.pointCooldown, r.switchWindow, r.switchCooldown, r.dodgeWindow,
                    r.dodgeBonus, r.moveTicks, r.repeatTicks, r.bufferTicks, r.dashTicks, r.dashDistance,
                    r.dashCooldown, r.comboWindow, r.shotTicks, r.shotInterval, r.shotDamage,
                    r.skillCancel, r.guardCancel, r.finisherExtra, r.refillTicks, r.shuffleTicks,
                    r.swapTicks, r.swapCooldown }) w.Write(n);
                foreach (var list in new[] { r.bladeTicks, r.bladeDamage })
                {
                    w.Write(list.Length);
                    foreach (int value in list) w.Write(value);
                }
                w.Write(book.skills.Count);
                foreach (var skill in book.skills) WriteSkill(w, skill);
                WriteSkill(w, book.ultimate);
                w.Flush();
                using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(stream.ToArray()));
            }
        }

        static void WriteSkill(BinaryWriter w, Skill s)
        {
            w.Write(s.id); w.Write(s.cost); w.Write(s.commit); w.Write(s.after); w.Write(s.releaseTick); w.Write((int)s.charge);
            w.Write(s.beats.Count);
            foreach (var b in s.beats)
            {
                w.Write((int)b.kind); w.Write(b.tick); w.Write(b.warn); w.Write(b.lockAt);
                w.Write(b.group); w.Write(b.durationTicks); w.Write((int)b.effect);
                w.Write((int)b.aim); w.Write(b.power); w.Write(b.mask);
            }
        }

        internal sealed class Loadout
        {
            public readonly List<string> Main, Spare;
            internal Loadout(IList<string> main, IList<string> spare)
            {
                Main = new List<string>(main);
                Spare = new List<string>(spare);
            }

            public bool CanReplace(Loadout previous)
            {
                if (previous == null) return true;
                int m = -1, s = -1;
                for (int i = 0; i < 6; i++)
                {
                    if (Main[i] == previous.Main[i]) continue;
                    if (m >= 0) return false;
                    m = i;
                }
                for (int i = 0; i < 2; i++)
                {
                    if (Spare[i] == previous.Spare[i]) continue;
                    if (s >= 0) return false;
                    s = i;
                }
                if (m == -1 || s == -1) return m == s;
                return Main[m] == previous.Spare[s] && Spare[s] == previous.Main[m];
            }

            internal void Write(BinaryWriter w, CombatBook book)
            {
                foreach (var id in Main) w.Write((ushort)book.skills.IndexOf(book.Find(id)));
                foreach (var id in Spare) w.Write((ushort)book.skills.IndexOf(book.Find(id)));
            }

            internal static Loadout Read(BinaryReader r, CombatBook book)
            {
                var main = new string[6];
                var spare = new string[2];
                for (int i = 0; i < 8; i++)
                {
                    int index = r.ReadUInt16();
                    if (index >= book.skills.Count) throw new InvalidDataException();
                    if (i < 6) main[i] = book.skills[index].id;
                    else spare[i - 6] = book.skills[index].id;
                }
                if (SignalDeck.Check(book, main, spare).Count != 0) throw new InvalidDataException();
                return new Loadout(main, spare);
            }
        }
    }
}
