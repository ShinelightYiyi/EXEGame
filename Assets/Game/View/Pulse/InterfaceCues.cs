using UnityEngine;
using Neon.MotionLab;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    // Decorative only. An absent clip, skipped cue or full effect pool leaves
    // the current choices, hand and counts in their final, usable positions.
    public sealed partial class PulseUI
    {
        public Vector2 MenuPointer {get;private set;}
        int entrance,cursor,tally,trade,fromSlot,toSlot;
        readonly int[] leaving=new int[2],denied=new int[2];
        readonly Skill[] released=new Skill[2];
        bool hasFocus,sawFocus;
        Vector2 focusAt,focusStart,focusTarget;
        MotionFrame entry;

        void StartMenu()
        {
            motion.Stop(cursor);motion.Stop(entrance);motion.Stop(tally);motion.Stop(trade);
            cursor=tally=trade=entrance=0;
            hasFocus=false;
            if(d.Page==Panel.Field)return;
            if(d.Page!=Panel.Home)entrance=motion.Play(MotionIds.Panel);
            if(d.Page is Panel.Recap or Panel.Result)tally=motion.Play(MotionIds.Tally);
        }

        void OpenMenuLayer()
        {
            entry=motion.IsPlaying(entrance)?motion.Sample(entrance):MotionFrame.Rest;
            // Protect hit targets from extreme custom transforms.
            p.Layer(new(800,450),new(Clamp(entry.X,-80,80),Clamp(entry.Y,-64,64)),
                Clamp(entry.Scale,.91f,1.06f),Max(.08f,entry.Alpha));
            MenuPointer=p.LayerPointer;
        }
        void GuideFocus(Rect bounds)
        {
            if(d.Page==Panel.Field)return;
            var next=new Vector2(bounds.xMin-10,bounds.center.y);
            sawFocus=true;
            if(!hasFocus||last!=Selected)
            {
                focusStart=hasFocus?focusAt:next;
                focusTarget=next;
                motion.Stop(cursor);
                cursor=motion.Play(MotionIds.Focus);
                hasFocus=true;
            }
            else focusTarget=next;
        }
        void FocusArt()
        {
            if(!sawFocus){hasFocus=false;return;}
            var value=motion.IsPlaying(cursor)?motion.Sample(cursor):MotionFrame.Rest;
            focusAt=Vector2.Lerp(focusStart,focusTarget,Reduced?1:value.Progress);
            var c=focusAt;
            if(!Reduced&&value.Glow>0)
            {
                var delta=Vector2.ClampMagnitude(focusStart-focusAt,38);
                p.Line(c,c+delta,2,Alpha(Ice,Clamp01(value.Glow*.54f)));
                p.Diamond(c,10+3*value.Glow,Alpha(Blue,Clamp01(value.Glow*.2f)));
            }
            float r=Clamp(value.Scale,0,1.4f)*4.5f;
            p.Diamond(c,r,Ice);
        }

        public void ClearHandCues()
        {
            for(int i=0;i<2;i++)
            {
                motion.Stop(leaving[i]);motion.Stop(denied[i]);motion.Stop(draws[i]);
                leaving[i]=denied[i]=draws[i]=0;
                released[i]=null;
            }
        }
        public void ReleaseCard(int slot,Skill skill)
        {
            if((uint)slot>=2 || skill==null)return;
            motion.Stop(leaving[slot]);
            motion.Stop(denied[slot]);
            released[slot]=skill;
            leaving[slot]=motion.Play(MotionIds.Spend);
        }
        public void DenyCard(int slot)
        {
            if((uint)slot>=2)return;
            motion.Stop(denied[slot]);
            denied[slot]=motion.Play(MotionIds.Denied);
        }
        void ReleasedArt(int slot,float x)
        {
            if(!motion.IsPlaying(leaving[slot])||Reduced)return;
            var v=motion.Sample(leaving[slot]);
            Skill old=released[slot];
            if(old==null||v.Alpha<=0)return;
            var center=new Vector2(x+78,766);
            var move=new Vector2(Clamp(v.X,-20,20),Clamp(v.Y,-55,14));
            var c=Of(old.Category);
            if(v.Trail>0)
                for(int n=-1;n<=1;n++)
                {
                    var a=center+new Vector2(n*21,16);
                    p.Line(a+move,a+new Vector2(0,13),1.5f,Alpha(c,v.Alpha*v.Trail*.49f));
                }
            p.Group(center,move,Clamp(v.Scale,.2f,1.4f),v.Alpha);
            p.Disc(center,39,Deep);
            Emblem(old,center.x,center.y,77);
            p.EndGroup();
        }
        public void Exchange(int first,int second)
        {
            if((uint)first>=8||(uint)second>=8||first==second)return;
            motion.Stop(trade);
            fromSlot=first;toSlot=second;
            trade=motion.Play(MotionIds.Trade);
        }
        bool Crossing(int index)=>!Reduced&&(index==fromSlot||index==toSlot)&&motion.IsPlaying(trade);
        static float LoadoutX(int i)=>i<6?70+i*180:1184+(i-6)*180;
        void TradeArt()
        {
            if(Reduced||!motion.IsPlaying(trade))return;
            var frame=motion.Sample(trade);
            for(int direction=-1;direction<=1;direction+=2)
            {
                int dest=direction>0?toSlot:fromSlot,origin=direction>0?fromSlot:toSlot;
                Skill skill=DuelSlot(dest);
                if(skill==null)continue;
                float x0=LoadoutX(origin)+83,x1=LoadoutX(dest)+83;
                var center=new Vector2(Lerp(x0,x1,frame.Progress),329.73f+direction*Clamp(frame.Y,-45,45));
                float size=92.96f*Clamp(frame.Scale,.47f,1.2f);
                if(frame.Glow>0)
                    p.Ring(center,size*.55f,2,Alpha(Ice,Clamp01(frame.Glow)));
                Emblem(skill,center.x,center.y,size);
            }
        }
    }
}
