using UnityEngine;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        readonly CombatBook source;
        readonly bool ownsSource;
        CombatBook frozen;

        // Keep drafts in the editor live for training. A trip, all rounds of a
        // duel and their replays must share one stable set of rule objects.
        void LockRules(bool versus)
        {
#if UNITY_EDITOR
            if(frozen)return;
            frozen=Object.Instantiate(source);
            frozen.hideFlags=HideFlags.HideAndDontSave;
            d.Book=frozen;
            if(versus)
            {
                // The rules digest and the default deck are computed in the
                // constructor. Refresh them before entering the lobby, never
                // while the session is connected or waiting for a rematch.
                var next=new DuelSession(frozen);
                net.Dispose();
                net=next;
            }
#endif
        }
        void UseSource()
        {
            d.Book=source;
            if(!frozen)return;
            ReleaseBook(frozen);
            frozen=null;
        }
        static void ReleaseBook(CombatBook instance)
        {
            if(Application.isPlaying)Object.Destroy(instance);
            else Object.DestroyImmediate(instance);
        }

        // Lab commands can interrupt the confirm animation or an outbound
        // wipe. Discard pending callbacks before they can mutate a new mode.
        void CancelPending()
        {
            if(covered!=null)
            {
                motion.Stop(wipe);
                covered=null;
                transitioning=false;
                wipe=0;
            }
            if(closing)motion.Stop(ui.ConfirmHandle);
            closing=settling=autoReplay=false;
            first=second=default;offer=-1;
        }
        public bool CanOpenLab=>d.Mode!=Mode.Network;
    }
}
