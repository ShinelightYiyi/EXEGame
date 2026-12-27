using System.Collections.Generic;
using UnityEngine;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        const string MixPref="relay.mix.";
        readonly float[] authored=new float[4],savedMix=new float[4];
        readonly List<(Strike hit,SoundCue cue)> alerts=new(8);
        bool savedMute;

        void LoadAudio()
        {
            authored[0]=audio.MasterVolume;authored[1]=audio.WarningVolume;
            authored[2]=audio.CombatVolume;authored[3]=audio.UiVolume;
            for(int i=0;i<4;i++)
                d.Mix[i]=Application.isBatchMode?authored[i]:Sounds.Volume(PlayerPrefs.GetFloat(MixPref+i,authored[i]));
            d.Muted=audio.Muted=!Application.isBatchMode&&PlayerPrefs.GetInt(MixPref+"mute",0)!=0;
            ApplyMix();
        }

        void ApplyMix()=>audio.SetVolumes(d.Mix[0],d.Mix[1],d.Mix[2],d.Mix[3]);
        void OpenMixer()
        {
            savedMute=d.Muted;
            System.Array.Copy(d.Mix,savedMix,4);
            Switch(Panel.Mixer);
        }
        void CloseMixer(bool save)
        {
            if(!save)
            {
                d.Muted=audio.Muted=savedMute;
                System.Array.Copy(savedMix,d.Mix,4);
                ApplyMix();
            }
            else if(!Automated&&!isolated)
            {
                try
                {
                    for(int i=0;i<4;i++)PlayerPrefs.SetFloat(MixPref+i,d.Mix[i]);
                    PlayerPrefs.SetInt(MixPref+"mute",d.Muted?1:0);
                    PlayerPrefs.Save();
                }
                catch(PlayerPrefsException){Message("未能保存声音设置，请检查本机存储");return;}
            }
            Switch(Panel.Settings);d.Cursor=5;
        }
        void SetLevel(int index,float value)
        {
            d.Mix[index]=Mathf.Round(Mathf.Clamp01(value)*20)*.05f;
            ApplyMix();
            audio.Play(index switch{1=>SoundCue.WarningBasic,2=>SoundCue.Parry,3=>SoundCue.Deal,_=>SoundCue.Click});
        }
        void MixClick(int index)
        {
            if(index<4)
            {
                float next=d.Mouse?(ui.MenuPointer.x-369)/615f:d.Mix[index]>=.999f?0:d.Mix[index]+.05f;
                SetLevel(index,next);return;
            }
            switch(index)
            {
                case 4:audio.PlayWarning(AttackKind.Basic);break;
                case 5:audio.PlayWarning(AttackKind.Red);break;
                case 6:audio.PlayWarning(AttackKind.White);break;
                case 7:System.Array.Copy(authored,d.Mix,4);ApplyMix();audio.Click();break;
                case 8:CloseMixer(false);break;
                case 9:CloseMixer(true);audio.Click();break;
            }
        }

        // Warnings are chosen at their simulation tick. They are heard only if
        // still actionable on the frame the player actually sees.
        void PresentSound(Notice e,Fight fight,int first=0)
        {
            if(e.Kind!=PulseEvent.Warn)
            {
                audio.PlayPulse(e,fight,d.Side,d.Mode==Mode.Local);return;
            }
            var cue=SoundRouting.Pulse(e,fight,d.Side,d.Mode==Mode.Local,first);
            if(cue!=SoundCue.Count)alerts.Add((e.Hit,cue));
        }
        void FlushAlerts()
        {
            if(alerts.Count==0)return;
            var fight=d.Fight;
            SoundCue best=SoundCue.Count;
            int score=-1;
            if(d.Page==Panel.Field&&fight!=null&&!fight.Ended&&!d.Paused&&!d.FreezeReplay)
                foreach(var (hit,cue) in alerts)
                {
                    if(!hit.Owner.Alive||!fight.Pending.Contains(hit)||hit.At<=fight.Tick||
                       d.Mode!=Mode.Local&&(hit.Nullified&(1<<d.Player.Id))!=0)continue;
                    int priority=Sounds.Spec(cue).Priority;
                    if(priority>score){best=cue;score=priority;}
                }
            alerts.Clear();
            if(best!=SoundCue.Count)audio.Play(best);
        }
        void PreviewCast(Fight fight,Unit owner,Skill skill)
        {
            int first=fight.Events.Count;
            fight.Preview(owner,skill);
            // Preview queues before Step, which clears Events. Show only the
            // newly appended warnings and cast, never the previous tick's hits.
            for(int i=first;i<fight.Events.Count;i++)
            {
                var ev=fight.Events[i];
                field.Receive(ev);
                PresentSound(ev,fight,first);
            }
        }
    }
}
