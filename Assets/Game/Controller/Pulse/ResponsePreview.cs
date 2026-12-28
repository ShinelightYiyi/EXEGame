using UnityEngine;
using Neon.MotionLab;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        const string ResponsePref="relay.impact.";
        Playfield sampleField;
        MotionPlayer sampleMotion;
        ResponseLoop sample;
        float sampleRemainder,sampleStop;

        void LoadResponse()
        {
            for(int i=0;i<ImpactMix.Count;i++)
                d.Effects[i]=Application.isBatchMode?ImpactMix.Unit:PlayerPrefs.GetInt(ResponsePref+i,ImpactMix.Unit);
            field.Effects=d.Effects;
        }

        void OpenResponse()
        {
            d.DraftEffects.CopyFrom(d.Effects);d.ReferenceEffects=false;
            sampleMotion=new MotionPlayer{ReducedMotion=d.Reduced,Strength=d.Power};
            sampleField=new Playfield(ink,sampleMotion);
            d.Cycles=0;RestartSample();
            Switch(Panel.Response);
        }
        void RestartSample()
        {
            sample=new ResponseLoop(d.Book);
            sampleRemainder=sampleStop=0;
            sampleField.Begin(sample.Fight,0,true);
            d.Cycles++;
        }
        void UpdateResponse(float dt)
        {
            var mix=sampleField.Effects=d.ReferenceEffects?d.Effects:d.DraftEffects;
            if(sample.Complete)RestartSample();
            sampleMotion.Tick(dt);
            if(sampleStop>0)sampleStop=Mathf.Max(0,sampleStop-dt);
            else
            {
                sampleRemainder+=dt*Fight.Hz;
                while(sampleRemainder>=1&&!sample.Complete)
                {
                    sampleRemainder--;
                    sample.Step();
                    foreach(var e in sample.Fight.Events)
                    {
                        sampleField.Receive(e);
                        audio.PlayPulse(e,sample.Fight,0,false);
                        sampleStop=Mathf.Max(sampleStop,mix.Pause(e,sample.Fight,d.Reduced));
                    }
                    if(sampleStop>0){sampleRemainder=0;break;}
                }
            }
            d.ResponseCaption=sample.Caption;
            d.ResponseTick=sample.Fight.Tick;
            sampleField.Render(dt,0);
        }
        void SetEffect(int index,int level)
        {
            if((uint)index>=ImpactMix.Count)return;
            d.ReferenceEffects=false;
            d.DraftEffects[index]=level;
            audio.Click();
        }
        void ResponseClick(int index)
        {
            if(index<ImpactMix.Count)
            {
                int value=d.Mouse?PulseUI.EffectLevel(index,ink.Pointer.x):(d.DraftEffects[index]+1)%(ImpactMix.Max+1);
                SetEffect(index,value);return;
            }
            if(index<=8){d.DraftEffects.Preset(index-6);d.ReferenceEffects=false;RestartSample();}
            if(index==9){d.ReferenceEffects=!d.ReferenceEffects;RestartSample();}
            if(index==10)CloseResponse(false);
            if(index==11)CloseResponse(true);
        }
        void CloseResponse(bool save)
        {
            if(save)
            {
                if(!Automated&&!isolated)
                {
                    try
                    {
                        for(int i=0;i<ImpactMix.Count;i++)PlayerPrefs.SetInt(ResponsePref+i,d.DraftEffects[i]);
                        PlayerPrefs.Save();
                    }
                    catch(PlayerPrefsException){Message("未能保存打击反馈，请检查本机存储");return;}
                }
                d.Effects.CopyFrom(d.DraftEffects);
            }
            d.ReferenceEffects=false;d.DraftEffects.CopyFrom(d.Effects);
            sample=null;sampleField=null;sampleMotion=null;
            Switch(Panel.Settings);d.Cursor=6;
        }
    }
}
