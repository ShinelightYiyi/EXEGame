using System;

namespace Neon.Pulse
{
    /// <summary>Creates an expedition-only cast timeline for an upgraded card.</summary>
    public static class UpgradeTempo
    {
        const int Step=6;
        const int WhiteLead=36;

        // Round up to the next 50 ms slot, never lengthen an off-grid beat.
        // Long arithmetic keeps a malformed high tick from wrapping around.
        static int Earlier(int tick,int haste)
        {
            const int divisor=100*Step;
            long slots=((long)tick*(100-haste)+divisor-1)/divisor;
            return (int)Math.Min(tick,slots*Step);
        }

        public static Skill Apply(Skill card)
        {
            if(card==null || card.upgradeHaste<=0 || card.upgradeHaste>40 ||
               card.beats==null || card.beats.Count==0 || card.commit<0 || card.after<0 ||
               card.releaseTick!=0 || card.cost<0 ||
               (card.charge!=ChargeRule.None && card.charge!=ChargeRule.Hit))return card;

            // Only direct white hits with a single shared tell at cast start.
            // Blockable attacks depend on a book-specific perfect guard window.
            // Staggered tells, simultaneous shapes and attached effects are atomic:
            // keep their entire authored timeline instead of retiming a subset.
            int previous=0,earlier=0;
            bool changed=false;
            foreach(var beat in card.beats)
            {
                if(beat==null || beat.kind!=AttackKind.White || beat.effect!=Effect.Damage ||
                   beat.warn!=0 || beat.lockAt!=0 || beat.group<1 || beat.durationTicks<0 ||
                   !beat.ValidSignalPower || beat.tick<=previous ||
                   (uint)beat.aim>=(uint)Aim.EmptyPair || beat.aim==Aim.Self || beat.aim==Aim.All ||
                   (beat.aim==Aim.Mask && (beat.mask<=0 || beat.mask>=65535)))return card;
                int next=Earlier(beat.tick,card.upgradeHaste);
                if(next<WhiteLead || next<card.commit || next-earlier<Step)return card;
                changed|=next<beat.tick;
                previous=beat.tick;
                earlier=next;
            }
            if(!changed || previous>int.MaxValue-card.after)return card;

            var copy=card.ForEncounter();
            foreach(var beat in copy.beats)beat.tick=Earlier(beat.tick,card.upgradeHaste);
            copy.upgradeHaste=0; // A discarded/redrawn or rechecked copy cannot compound haste.
            return copy;
        }
    }
}
