using UnityEngine;
using static UnityEngine.Mathf;

namespace Neon
{
    /// <summary>Perspective of the play surface in design pixels. Only the view consumes this.</summary>
    public sealed class BattleLens
    {
        const float Pivot = 410;
        Vector2 follow,focus,drift;
        float kick,zoom=1,depth,age=1,strength;
        Color hue;
        Battle battle;
        public float Magnification => zoom;
        public Vector2 Center => Ground(focus,24);
        public Color Tint => hue;
        public float Pulse => strength*Clamp01(1-age/.32f);
        public float Phase => Clamp01(age/.32f);
        public float Intensity {get;private set;}
        public void ResetPose()
        {
            follow=drift=Vector2.zero;focus=new Vector2(800,Pivot);
            age=1;strength=kick=0;zoom=1;battle=null;
        }
        public void Contact(Vector2 point,Color tint,float power)
        {
            if(power<Pulse)return;
            age=0;strength=power;focus=point;hue=tint;
        }
        public void Pose(Feel config,Vector2 anchor,float dt,Vector2 shake,float push,bool reduced,
            Vector2 directedPan=default,float directedZoom=0,float zoomGain=1,float lightGain=1)
        {
            depth=.236f*Clamp(config.perspective,0,1.25f);
            Vector2 goal=new((470-anchor.x)*.065f,(418-anchor.y)*.048f);
            follow=Vector2.Lerp(follow,goal,1-Exp(-12*dt));
            age+=dt;
            parallaxScale=reduced?0:Clamp(config.cameraFollow,0,2);
            float impactZoom=reduced?1:Clamp(1+(push-1)*config.cameraPunch*zoomGain,.94f,1.042f);
            zoom=reduced?1:Clamp(impactZoom+directedZoom*Clamp01(config.cameraPunch)*zoomGain,.94f,1.042f);
            drift=follow*parallaxScale+(reduced?Vector2.zero:shake+directedPan*Clamp01(config.cameraFollow));
            // A director push is centered on the board, never on an old hit.
            drift.x+=Clamp((800-focus.x)*(impactZoom-1)*.42f,-8,8);
            drift.y+=Clamp((Pivot-focus.y)*(impactZoom-1)*.48f,-4,4);
            drift.x=Clamp(drift.x,-30,30);drift.y=Clamp(drift.y,-16,16);
            Intensity=reduced?0:Clamp(config.lensFx*lightGain,0,2);
        }
        public void Track(Battle b,float dt,Vector2 shake)
        {
            if(battle!=b)
            {
                battle=b;age=1;follow=Vector2.zero;strength=kick=0;focus=Ink.Pos(b.Player,false);
            }
            var f=b.Tuning;
            depth=.236f*Clamp(f.perspective,0,1.25f);
            var pos=Ink.Pos(b.Player,false);
            var goal=new Vector2((470-pos.x)*.049f,(419-pos.y)*.032f);
            follow=Vector2.Lerp(follow,goal,1-Exp(-11*dt));
            age+=dt;
            kick*=Exp(-13*dt);
            foreach(var e in b.Events)Respond(e);
            zoom=1+Min(.036f,kick*Clamp(f.cameraPunch,0,2));
            var bias=Clamp(f.cameraFollow,0,2);
            drift=follow*bias+shake;
            // Bias zoom toward contact while keeping the outermost cells on screen.
            drift.x+=Clamp((800-focus.x)*(zoom-1)*.35f,-6,6);
            drift.y+=Clamp((Pivot-focus.y)*(zoom-1)*.4f,-3,3);
            drift.x=Clamp(drift.x,-32,32);drift.y=Clamp(drift.y,-15,15);
            Intensity=Clamp(f.lensFx,0,2);
            parallaxScale=bias;
        }
        float parallaxScale;
        public Vector2 Horizon => follow*parallaxScale;
        void Respond(Feedback e)
        {
            bool enemy=false;
            float amplitude;
            Color color=Ink.Mint;
            switch(e.Kind)
            {
                case Signal.Impact:
                    if(e.Value<17)return;
                    amplitude=e.Value>=55?.84f:.28f;enemy=true;
                    if(e.Value>=55)color=Ink.Amber;
                    break;
                case Signal.Parry:amplitude=1;break;
                case Signal.Destroy:amplitude=e.Value==3?1.18f:.7f;enemy=true;color=Ink.Amber;break;
                case Signal.Hurt:
                    if(e.Value<=0)return;
                    amplitude=.85f;color=Ink.Red;break;
                case Signal.Rage:amplitude=.95f;enemy=true;color=Ink.Red;break;
                case Signal.Dash:amplitude=.22f;break;
                default:return;
            }
            kick=Max(kick,.028f*amplitude);
            if(amplitude<Pulse)return;
            focus=Ink.Pos(e.Cell,enemy);
            hue=color;age=0;strength=amplitude;
        }
        // A pinhole projection. Perspective changes apparent row heights as well as column widths.
        float Depth(float y)=>Max(.6f,1-depth*((y-203)/432));
        // Limit the front corners to the safe frame at maximum shake and designer zoom.
        float Framing=>Min(1-depth*.5f,1.155f*(1-depth));
        public float Scale(float y)=>zoom*Framing/Depth(y);
        public int Pick(Vector2 pixel,out bool enemy)
        {
            // Invert the previous presented frame, including its shake, rather than a future frame.
            float rise=(pixel.y-drift.y-Pivot)/zoom+Pivot-225;
            float t=rise/Max(1,379*(1-depth)+rise*depth);
            float x=(pixel.x-drift.x-800)/Scale(203+t*432)+800;
            enemy=x>=830;
            x-=enemy?830:170;
            if(x<0||x>=600||t<0||t>=1)return -1;
            return Board.At(FloorToInt(x/150),FloorToInt(t*4));
        }
        public Vector2 Ground(Vector2 v,float height=0)
        {
            float inv=1/Depth(v.y),s=Framing*inv;
            float y=225+379*(v.y-203)/432*(1-depth)*inv;
            return new Vector2(800+zoom*(v.x-800)*s,Pivot+zoom*(y-Pivot-height*s))+drift;
        }
    }
}
