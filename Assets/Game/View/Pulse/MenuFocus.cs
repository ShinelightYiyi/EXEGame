using UnityEngine;

namespace Neon.Pulse
{
    // Drawing order gives stable action IDs. Navigation uses layout rectangles
    // before hover scaling, so expanding a card never changes where Down goes.
    public sealed class MenuFocus
    {
        Rect[] regions=new Rect[48];
        public int Count {get;private set;}
        public void Clear()=>Count=0;

        public void Add(Rect rect)
        {
            if(Count==regions.Length)System.Array.Resize(ref regions,Count*2);
            regions[Count++]=rect;
        }

        public int Move(int from,int dx,int dy)
        {
            if(Count<2)return 0;
            if((uint)from>=(uint)Count)return 0;
            if(dx==0&&dy==0)return from;
            bool vertical=dx==0;
            float sign=vertical?dy:dx;
            var a=regions[from];
            int direct=-1,wrap=-1;
            float best=float.PositiveInfinity,edge=float.PositiveInfinity;
            for(int i=0;i<Count;i++)
            {
                if(i==from)continue;
                var b=regions[i];
                var offset=b.center-a.center;
                float forward=(vertical?offset.y:offset.x)*sign;
                float cross=Mathf.Abs(vertical?offset.x:offset.y);
                float gap=forward-(vertical?a.height+b.height:a.width+b.width)*.5f;
                float drift=cross-(vertical?a.width+b.width:a.height+b.height)*.5f;
                // A button inside the current row's vertical span isn't below it.
                if(gap>=-4)
                {
                    float score=gap+cross*.34f+Mathf.Max(0,drift)*2.8f;
                    if(score<best){best=score;direct=i;}
                }
                else if(forward<0&&drift<=1)
                {
                    float score=forward+cross*.35f;
                    if(score<edge){edge=score;wrap=i;}
                }
            }
            if(direct>=0)return direct;
            if(wrap>=0)return wrap;
            return (from+(sign<0?-1:1)+Count)%Count;
        }
    }
}
