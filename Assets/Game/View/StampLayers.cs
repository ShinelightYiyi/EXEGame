using System.Collections.Generic;
using UnityEngine;

namespace Neon
{
    public sealed partial class Ink
    {
        // Reuse the sprite's actual triangulation and UVs (including tight,
        // trimmed and rotated atlas sprites). No texture readback is required.
        sealed class Art
        {
            public readonly Texture Texture;
            public readonly Vector2[] Positions,Uv;
            public readonly ushort[] Indices;
            public Art(Sprite sprite)
            {
                Texture=sprite.texture;
                Positions=sprite.vertices;
                Uv=sprite.uv;
                Indices=sprite.triangles;
                var rect=sprite.rect.size;
                float longest=Mathf.Max(1,Mathf.Max(rect.x,rect.y));
                var offset=sprite.pivot-rect*.5f;
                for(int i=0;i<Positions.Length;i++)
                {
                    Vector2 pos=(Positions[i]*sprite.pixelsPerUnit+offset)/longest;
                    Positions[i]=new Vector2(pos.x,-pos.y);
                }
            }
        }
        readonly Dictionary<Sprite,Art> sprites=new();
        readonly Dictionary<Texture,Material> papers=new();
        readonly List<Vector2> coords=new();
        readonly List<Material> layers=new();
        readonly List<int> boundaries=new();
        Shader stamp;
        bool textured;
        int end;
        void ClearStamps()
        {
            coords.Clear();boundaries.Clear();layers.Clear();
            end=0;
        }
        void ReleaseStamps()
        {
            foreach(var kv in papers)Object.Destroy(kv.Value);
            papers.Clear();sprites.Clear();
        }
        void Seal(Material mat)
        {
            if(end==triangles.Count)return;
            int n=layers.Count;
            if(n>0&&layers[n-1]==mat)boundaries[n-1]=triangles.Count;
            else {layers.Add(mat);boundaries.Add(triangles.Count);}
            end=triangles.Count;
        }
        void FillCoordinates()
        {
            while(coords.Count<verts.Count)coords.Add(Vector2.zero);
        }
        public void Sprite(Sprite sprite,Vector2 center,float size,Color c)
        {
            if(!sprite||!sprite.texture||size<=0||c.a*opacity<=.001f)return;
            if(!sprites.TryGetValue(sprite,out var art)||art.Texture!=sprite.texture)
                sprites[sprite]=art=new Art(sprite);
            if(!papers.TryGetValue(art.Texture,out var paper))
            {
                if(!stamp)stamp=Resources.Load<Shader>("Neon/Stamp");
                papers[art.Texture]=paper=new Material(stamp){mainTexture=art.Texture};
            }
            // Flush preceding geometry. Subsequent overlays, actors and warning
            // stamps will be painted over the sprite in the same camera pass.
            Seal(material);
            FillCoordinates();
            int start=verts.Count;
            for(int i=0;i<art.Positions.Length;i++)V(center+art.Positions[i]*size,c);
            coords.AddRange(art.Uv);
            foreach(var id in art.Indices)triangles.Add(start+id);
            Seal(paper);
        }
        void UploadLayers()
        {
            if(layers.Count==0)
            {
                // The included game uses only procedural art. Preserve the
                // single-draw path and avoid a UV stream until needed.
                mesh.subMeshCount=1;
                mesh.SetTriangles(triangles,0,false);
                if(textured)
                {
                    layers.Add(material);
                    surface.SetSharedMaterials(layers);
                    textured=false;
                }
                return;
            }
            FillCoordinates();mesh.SetUVs(0,coords);
            Seal(material);
            mesh.subMeshCount=layers.Count;
            for(int i=0,first=0;i<layers.Count;i++)
            {
                mesh.SetTriangles(triangles,first,boundaries[i]-first,i,false);
                first=boundaries[i];
            }
            surface.SetSharedMaterials(layers);
            textured=true;
        }
    }
}
