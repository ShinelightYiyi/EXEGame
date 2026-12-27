using UnityEngine;
using static Neon.Ink;
using static Neon.Pulse.Pigment;
using static UnityEngine.Mathf;

namespace Neon.Pulse
{
    public sealed partial class Playfield
    {
        // A seek rebuilds the fight but retains the original expedition battle.
        // Keep its first crossing, and never let a practice branch replace it.
        struct PhaseClock
        {
            Fight source;
            Unit previous;
            int seen,entered;
            bool active;
            public int Entry(Fight original)=>source==original?entered:-1;

            public float Sample(Fight original,Fight fight,Unit boss,int inherited=-1)
            {
                if(source!=original)
                {
                    source=original;previous=null;entered=inherited;
                }
                bool second=fight.SecondPhase(boss);
                int now=fight.Tick;
                if(second&&entered<0&&(previous!=boss||!active))
                {
                    if(previous==boss&&!active&&seen<now)
                        entered=Clamp(boss.LastHit,seen+1,now);
                    else
                    {
                        // A reconstruction may start exactly on the crossing
                        // tick. Later hits must not restart the transformation.
                        int lost=0;
                        foreach(var e in fight.Events)
                            if(e.Tick==now&&e.Source==boss.Id&&e.Kind==PulseEvent.Damage&&e.Value>0)
                                lost+=e.Value;
                        if(((long)boss.Hp+lost)*100>(long)boss.Max*boss.Enemy.phaseAt)
                            entered=now;
                    }
                }
                previous=boss;seen=now;active=second;
                if(!second)return -1;
                // Arriving deep in phase two without a known entry shows the
                // settled silhouette rather than playing a new transition.
                return entered<0||entered>now?1:Clamp01((now-entered)/(.55f*Fight.Hz));
            }
        }

        PhaseClock expeditionWings,branchWings;

        // Behind movement plans, attack masks, actors and their timing rings.
        void DrawPhaseArt()
        {
            if(match.Duel||match.Training||Screen==null||
               Screen.Mode is not (Mode.Journey or Mode.Playback or Mode.Rehearsal))return;
            foreach(var boss in match.Units)
            {
                if(boss.Stage!=3||boss.Enemy==null||!boss.Alive)continue;
                var original=Screen.Trip?.Fight??match;
                float phase;
                if(Screen.Mode==Mode.Rehearsal)
                {
                    int crossing=expeditionWings.Entry(original);
                    phase=branchWings.Sample(match,match,boss,crossing<=Screen.PracticeStart?crossing:-1);
                }
                else phase=expeditionWings.Sample(original,match,boss);
                if(phase>=0)
                    PhaseWings(p,Anchor(boss),UnitScale(boss),Reduced?1:phase,Reduced?0:match.Tick);
                return;
            }
        }

        static float Rise(float t,float from,float to)=>SmoothStep(0,1,(t-from)/(to-from));

        static void PhaseWings(Ink ink,Vector2 feet,float scale,float phase,int tick)
        {
            // Keep the crown below the header even on the back row.
            float k=Min(scale,1.3f),height=Min(k,(feet.y-172)/120f);
            if(height<=0||phase<=0)return;
            float fold=Rise(phase,.08f,.29f);
            float spread=Rise(phase,.28f,.68f);
            float settle=Rise(phase,.68f,1);
            float flash=Rise(phase,.24f,.52f)*(1-Rise(phase,.59f,.94f));
            float alpha=Rise(phase,0,.10f);
            float lift=Sin(tick*(3.4f/Fight.Hz))*1.45f*settle;
            Color metal=Alpha(Deck,alpha),baseColor=Alpha(Void,alpha);
            Color heat=Alpha(Color.Lerp(Crimson,Rose,.45f*flash),alpha);
            Color bevel=Alpha(Color.Lerp(Dust,Snow,flash),alpha);
            Color light=Alpha(Snow,alpha);

            for(int side=-1;side<=1;side+=2)
            {
                Vector2 V(float x,float y)=>feet+new Vector2(side*x*k,-Max(13*scale,y*height));
                // Draw each extra blade as an armored sheath with a narrow
                // exposed conductor. The lower pair opens a few ticks later.
                for(int row=0;row<2;row++)
                {
                    bool high=row==0;
                    float open=high?spread:Rise(phase,.35f,.77f);
                    float recoil=high?settle:Rise(phase,.77f,1);
                    float x=78-44*fold+43*open-4*recoil;
                    float y=high?66+6*open+lift:43-3*open-lift;
                    var root=V(x-24,y+(high?-9:7));
                    var elbow=V(x,y);
                    var heel=V(x-12,y+(high?11:-8));
                    var tip=high?V(x-12+32*open-7*recoil,y+15+31*open-6*recoil):
                        V(x-15+34*open-5*recoil,y-9-17*open+5*recoil);
                    var foldEdge=Vector2.Lerp(heel,elbow,.58f);
                    var spur=Vector2.Lerp(elbow,tip,.54f);
                    var ridge=Vector2.Lerp(heel,tip,.62f);
                    if(open>0)
                    {
                        var hub=V(16,high?56:42);
                        ink.Line(hub,root,k*3.9f,Alpha(Void,open));
                        ink.Line(hub,root,k*1.35f,Alpha(Crimson,.69f*open));
                    }
                    ink.Quad(root,heel,tip,elbow,baseColor);
                    ink.Tri(root,heel,foldEdge,metal);
                    ink.Tri(foldEdge,tip,ridge,heat);
                    ink.Tri(heel,ridge,foldEdge,Alpha(Crimson,.58f*alpha));
                    ink.Line(heel,tip,2*k,baseColor);
                    ink.Line(root,heel,1.45f*k,bevel);
                    ink.Line(elbow,tip,3.4f*k,baseColor);
                    ink.Line(spur,tip,1.9f*k,light);
                    ink.Line(elbow,spur,1.65f*k,heat);
                    ink.Line(foldEdge,Vector2.Lerp(foldEdge,tip,.69f),1.6f*k,light);
                    ink.Diamond(foldEdge,3.2f*k,baseColor);
                    ink.Diamond(foldEdge,1.65f*k,bevel);
                    if(flash>0)
                    {
                        var lead=Vector2.Lerp(foldEdge,tip,Rise(phase,.33f,.76f));
                        ink.Line(lead,Vector2.Lerp(lead,foldEdge,.40f),3*k,Alpha(Snow,.7f*flash));
                    }
                }

                // The paired seams converge behind the shoulder. No ring or
                // full-board flash that could resemble a guard instruction.
                if(phase<.71f)
                {
                    float amount=Rise(phase,0,.14f)*(1-Rise(phase,.37f,.71f));
                    for(int i=-1;i<=1;i+=2)
                    {
                        var a=V(91-54*fold+30*spread,56+i*(35-26*fold+18*spread));
                        var b=V(67-41*fold+19*spread,56+i*(22-17*fold+11*spread));
                        ink.Line(a,b,1.7f*k,Alpha(Crimson,.86f*amount));
                        ink.Line(Vector2.Lerp(a,b,.59f),b,2.4f*k,Alpha(Snow,.91f*amount));
                    }
                }
            }
        }
    }
}
