using UnityEngine;
using Neon.MotionLab;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    // Keep text and the card it belongs to in a single column even while
    // adjacent cards are at different phases of the staggered animation.
    public readonly struct DealPose
    {
        public readonly float Scale;
        public readonly Vector2 Move;
        public DealPose(Vector2 center,float w,float h,MotionFrame deal,float zoom,float lift,bool reduced)
        {
            Scale=reduced?1:Clamp(deal.Scale*zoom,.01f,1.03f);
            if(reduced){Move=Vector2.zero;return;}
            // The narrowest gutter is 26 units. Leave space for the shadow.
            float halfRoom=(1-Scale)*.5f;
            float dx=Max(0,10+w*halfRoom);
            float x=Clamp((800-center.x)*.19f,-80,80)*(1-deal.Progress)+deal.X;
            float y=deal.Y+lift+60*(1-deal.Progress);
            Move=new Vector2(Clamp(x,-dx,dx),Clamp(y,-16-h*halfRoom,9+h*halfRoom));
        }
    }
}
