using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Neon
{
    public sealed partial class Ink
    {
        // Geometry and letters use the very same camera, including off-screen verification.
        // Keep the OS font atlas native to the output resolution. Coordinates are snapped
        // to pixel centres after projection so drifting numbers do not shimmer.
        readonly List<Vector3> glyphs=new(4096);
        readonly List<Vector2> glyphUvs=new(4096);
        readonly List<Color32> glyphColors=new(4096);
        readonly List<int> glyphTris=new(6144);
        readonly Dictionary<int,int> baselines=new();
        Material lettering;
        Mesh type;
        GameObject labelObject;
        void CreateType(GameObject host)
        {
            type=new Mesh{name="Relay type",indexFormat=IndexFormat.UInt32};type.MarkDynamic();
            lettering=new Material(Resources.Load<Shader>("Neon/Letter"));
            labelObject=new GameObject("Text");
            labelObject.transform.SetParent(host.transform,false);
            labelObject.AddComponent<MeshFilter>().sharedMesh=type;
            var renderer=labelObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=lettering;renderer.sortingOrder=2;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
        }
        // Rasterize only the authored size. During a card deal or panel zoom,
        // transform glyph quads around the text anchor instead of creating an
        // entire new set of OS glyphs at every in-between size.
        void Typeset()
        {
            type.Clear(false);
            glyphs.Clear();glyphUvs.Clear();glyphColors.Clear();glyphTris.Clear();
            if(!font||labels.Count==0)return;
            foreach(var l in labels)
            {
                int px=Math.Max(9,Mathf.RoundToInt(l.size*Scale));
                var style=l.bold?FontStyle.Bold:FontStyle.Normal;
                font.RequestCharactersInTexture(l.value,px,style);
                int key=px*2+(l.bold?1:0);
                if(!baselines.ContainsKey(key))
                {
                    font.RequestCharactersInTexture("中",px,style);
                    baselines[key]=font.GetCharacterInfo('中',out var c,px,style)?
                        Mathf.RoundToInt((c.maxY+c.minY)*.5f):Mathf.RoundToInt(px*.38f);
                }
            }
            lettering.mainTexture=font.material.mainTexture;
            foreach(var l in labels)
            {
                int px=Math.Max(9,Mathf.RoundToInt(l.size*Scale));
                var style=l.bold?FontStyle.Bold:FontStyle.Normal;
                float zoom=l.zoom;
                int width=0;
                var align=(int)l.anchor;
                if(align%3!=0)
                    foreach(char c in l.value)
                        if(font.GetCharacterInfo(c,out var info,px,style))width+=info.advance;
                float x=l.pos.x*Scale+Margin.x-width*zoom*(align%3)*.5f;
                float y=l.pos.y*Scale+Margin.y+((1-align/3)*px*.5f+baselines[px*2+(l.bold?1:0)])*zoom;
                if(Mathf.Abs(1-zoom)<.0001f)
                {
                    x=Mathf.RoundToInt(x);y=Mathf.RoundToInt(y);
                }
                foreach(char c in l.value)
                {
                    if(!font.GetCharacterInfo(c,out var info,px,style))continue;
                    if(info.glyphWidth>0&&info.glyphHeight>0)
                    {
                        float x0=(x+info.minX*zoom-Margin.x)/Scale,x1=(x+info.maxX*zoom-Margin.x)/Scale;
                        float y0=(info.minY*zoom-y+Margin.y)/Scale,y1=(info.maxY*zoom-y+Margin.y)/Scale;
                        int n=glyphs.Count;
                        glyphs.Add(new(x0,y0));glyphs.Add(new(x1,y0));glyphs.Add(new(x1,y1));glyphs.Add(new(x0,y1));
                        glyphUvs.Add(info.uvBottomLeft);glyphUvs.Add(info.uvBottomRight);
                        glyphUvs.Add(info.uvTopRight);glyphUvs.Add(info.uvTopLeft);
                        for(int a=0;a<4;a++)glyphColors.Add(l.tint);
                        glyphTris.Add(n);glyphTris.Add(n+1);glyphTris.Add(n+2);
                        glyphTris.Add(n);glyphTris.Add(n+2);glyphTris.Add(n+3);
                    }
                    x+=info.advance*zoom;
                }
            }
            type.SetVertices(glyphs);type.SetColors(glyphColors);type.SetUVs(0,glyphUvs);type.SetTriangles(glyphTris,0,false);
            type.bounds=mesh.bounds;
        }
    }
}
