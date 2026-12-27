using UnityEngine;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        static string PatternLabel(SkillFootprint f)
        {
            if(f.Friendly)return f.Event.effect==Effect.Move?(f.Event.power<0?"后撤":"前进"):"自身";
            if(f.Combined)return "合并范围";
            return f.Event.aim switch
            {
                Aim.First=>"首个目标",Aim.Row=>"起手同行",Aim.Column=>"对应列",
                Aim.Cross=>"十字",Aim.All=>"全盘",Aim.AdjacentRows=>"上下行",
                Aim.TargetColumn=>"目标列",Aim.TargetRow=>"目标行",Aim.PairRows=>"间隔双行",
                Aim.OtherRow=>"相邻行",Aim.TargetCell or Aim.Nearest=>"锁定单格",
                Aim.EmptyPair=>"相邻空格",_=>"指定格"
            };
        }

        SkillFootprint Footprint(Skill card,float x,float y,float w,bool focused)
        {
            var f=SkillFootprint.Read(poster,poster.A,card,FloorToInt(d.Age*1.25f),Reduced||!focused);
            if(!f.Valid)return default;
            Color tint=Of(f.Event.kind);
            float dx=w*.25f,dy=dx*.61f;
            float pulse=focused&&!Reduced?.92f+.08f*Cos(2*PI*d.Age*1.25f):.86f;
            for(int row=0;row<4;row++)
            for(int col=0;col<4;col++)
            {
                int cell=Board.At(f.Friendly?col:3-col,row);
                float left=x+col*dx,top=y+row*dy;
                bool hit=Board.Has(f.Mask,cell);
                p.Rect(left,top,dx-2,dy-2,hit?Alpha(tint,pulse):Alpha(Rule,.73f));
                if(cell==f.Focus)
                {
                    var pos=new Vector2(left+dx*.5f-1,top+dy*.5f-1);
                    p.Diamond(pos,dy*.27f,hit?Void:Snow);
                    if(!hit)p.Diamond(pos,dy*.13f,Deck);
                }
            }
            if(f.Count>1&&!f.Combined)
            {
                float step=w/Min(12,f.Count);
                for(int i=0;i<Min(12,f.Count);i++)p.Rect(x+i*step,y+4*dy+3,step-2,2,
                    i==Min(11,f.Index)?tint:Rule);
            }
            return f;
        }

        void RewardDiagram(Skill card,float x,bool focus)
        {
            var a=Footprint(card,x+35,276,96,focus);
            if(!a.Valid)return;
            Label(PatternLabel(a),x+367,291,16,focus?Snow:Fog,C,true);
            string timing=a.Combined?a.Count+" 段":a.Event.tick+" 刻";
            Label(timing,x+367,321,16,focus?Of(a.Event.kind):Dust,C,true);
        }
    }
}
