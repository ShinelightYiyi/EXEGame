using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;

namespace Neon
{
    public sealed partial class Arena
    {
        // Low-contrast projected blocks in two atmospheric layers below the playing surface.
        void Skyline(Battle b,BattleLens lens,float time)
        {
            var sky=b.Run.Index switch
            {
                1=>Rgb(0xe4e3ec),2=>Rgb(0xf2e4d7),3=>Rgb(0xd9dce9),_=>Rgb(0xdce8ea)
            };
            p.Gradient(0,129,1600,138,Paper,sky);
            p.Gradient(0,267,1600,452,sky,Rgb(0xb0c3cc));
            for(int layer=0;layer<2;layer++)
            {
                Vector2 scroll=lens.Horizon*(layer==0?.22f:.48f);
                float start=layer==0?-100:-173;
                for(int i=0;i<29;i++)
                {
                    int id=(i*89+layer*37+b.Run.Index*73)%211;
                    float x=start+scroll.x;
                    float w=(layer==0?42:92)+id%35;
                    float y=(layer==0?240:390)+id%7*23+Sin(i*2.7f+b.Run.Index)*30+scroll.y;
                    start+=w+11;
                    if(x>1600||x+w+40<0)continue;
                    float inset=(800-x)*.04f;
                    Color side=layer==0?Rgb(0x9bb2be,.29f):Rgb(0x8499a8,.4f);
                    Color face=layer==0?Rgb(0xb2c4cd,.57f):Rgb(0xb5c9cf,.94f);
                    Color roof=layer==0?Rgb(0xedf4f5):Rgb(0xdfe9eb);
                    float h=w*.26f;
                    p.Quad(new(x,y),new(x+w,y),new(x+w+inset,y-h),new(x+inset,y-h),roof);
                    float corner=x+(x<800?w:0);
                    p.Quad(new(corner,y),new(corner+inset,y-h),new(corner+inset,720),new(corner,720),side);
                    p.Gradient(x,y,w,720-y,face,sky);
                    p.Rect(x+w*.16f,y,3,720-y,Alpha(roof,.6f));
                    p.Rect(x+w*.75f,y,w*.13f,720-y,Alpha(side,.34f));
                    for(int k=0;k<6;k++)p.Rect(x+w*.23f,y+8+10*k,w*.48f,2,Alpha(roof,.5f));
                    if(i%3==0&&y-h>239)
                    {
                        float mast=x+w*.45f;
                        p.Rect(mast,y-h-32,2,32+h*.54f,Alpha(Soft,.4f));
                        p.Disc(new(mast+1,y-h-32),2.5f,Alpha(Red,.58f));
                    }
                }
            }
            p.Gradient(0,325,1600,385,Alpha(Paper,0),Alpha(Paper,.68f));
            for(int i=0;i<25;i++)
            {
                var point=new Vector2((i*211+time*(8+i%5))%1600,233+(i*71)%449);
                p.Line(point,point+Vector2.right*(12+i%7*5),1.7f,Alpha(Color.white,.7f));
            }
            p.Gradient(0,628,1600,94,Alpha(Paper,0),Paper);
        }

        void Foundation(BattleLens lens,int x0,bool enemy)
        {
            var accent=enemy?Rgb(0xf65a47):Teal;
            Vector2 back=lens.Ground(new(x0,203)),near=lens.Ground(new(x0,635));
            Vector2 end=lens.Ground(new(x0+600,635)),far=lens.Ground(new(x0+600,203));
            float x=near.x,y=near.y,width=end.x-x;
            float drop=39*lens.Scale(635);
            Vector2 foot=Vector2.up*drop;
            // Supports and underside are placed before the floor; the deck always covers their upper joins.
            p.Gradient(x+20,y+drop-2,width-40,32,Alpha(Navy,.42f),Alpha(Navy,0));
            p.Quad(back,near,near+foot,back+foot,Rgb(0x708796));
            p.Quad(end,far,far+foot,end+foot,Rgb(0x8195a0));
            p.Rect(x+11,y+drop-4,width-22,9,Navy);
            p.Rect(x,y,width,drop,Rgb(0x253646));
            float slot=width/4;
            for(int i=0;i<4;i++)
            {
                float left=x+slot*i;
                p.Gradient(left+2,y+8,slot-4,drop-12,Rgb(0x869da8),Rgb(0xd8e1e2));
                p.Rect(left+11,y+drop*.48f,slot-22,3,Alpha(Navy,.42f));
                p.Rect(left+slot*.36f,y+drop*.48f-4,slot*.28f,11,Navy);
                p.Rect(left+slot*.4f,y+drop*.48f,slot*.20f,3,enemy?Rgb(0xff876b):Mint);
                for(int k=0;k<4;k++)
                {
                    var a=new Vector2(left+12+k*6,y+drop-7);
                    p.Line(a,a+new Vector2(4,-7),2,Soft);
                }
                p.Rect(left+slot-14,y+11,5,drop-18,Alpha(Navy,.33f));
                p.Rect(left+slot-11,y+11,3,drop-18,Alpha(Color.white,.61f));
                p.Rect(left+slot*.25f,y+drop+1,slot*.50f,3,accent);
            }
            p.Rect(x,y,width,7,accent);
            p.Rect(x,y+1,width,2,Alpha(Color.white,.65f));
            p.Rect(x,y+7,width,2,Navy);
            // Recessed rails on the far edge. Brackets end exactly on the four cell boundaries.
            float rail=far.x-back.x;
            p.Rect(back.x,back.y-8,rail,10,Navy);
            p.Rect(back.x+1,back.y-7,rail-2,4,accent);
            for(int i=0;i<5;i++)
            {
                var m=Vector2.Lerp(back,far,i*.25f);
                p.Rect(m.x-6,m.y-13,12,15,Navy);
                p.Rect(m.x-5,m.y-12,10,4,Paper);
            }
            Vector2 pivot=enemy?far:back;
            float dx=enemy?10:-10;
            float post=Clamp(pivot.y-194,10,22);
            p.Rect(pivot.x+dx-4,pivot.y-post,8,post,Navy);
            p.Rect(pivot.x+dx-2,pivot.y-post+2,4,post*.53f,accent);
            p.Diamond(pivot+new Vector2(dx,-post-5),4,accent);
        }
        void Shadow(Vector2 pos,float size,float lift)
        {
            var v=pos+new Vector2(6+lift*.1f,10);
            p.Ellipse(v+new Vector2(5,2),size*1.28f,size*.53f,Alpha(Navy,.09f));
            p.Ellipse(v,size,size*.42f,Alpha(Navy,.20f));
            p.Ellipse(v-new Vector2(3,0),size*.68f,size*.30f,Alpha(Navy,.25f));
        }
    }
}
