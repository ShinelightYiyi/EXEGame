using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class StampRendererTests
    {
        [UnityTest] public IEnumerator AtlasSpritesRespectGroupsOcclusionAndTheNextFrame()
        {
            var root=new GameObject("Layer test");
            var cam=root.AddComponent<Camera>();
            cam.enabled=false;cam.cullingMask=1<<29;
            var host=new GameObject("Test vectors"){layer=29};
            var texture=new Texture2D(8,4,TextureFormat.RGBA32,false);
            var pixels=new Color[32];
            for(int i=0;i<pixels.Length;i++)pixels[i]=i%8<4?Color.red:Color.green;
            texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply();
            var art=Sprite.Create(texture,new Rect(4,0,4,4),new(.25f,.5f),1,0,SpriteMeshType.FullRect);
            var ink=new Ink(cam,host);
            try
            {
                yield return null;
                ink.Begin(default);
                ink.Rect(0,0,1600,900,Color.black);
                ink.Group(new(700,450),new(100,0),.8f);
                ink.Sprite(art,new(700,450),500,Color.white);
                ink.EndGroup();
                ink.Rect(800,250,100,400,Color.blue);
                ink.End();
                var mesh=host.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(3,mesh.subMeshCount);
                Assert.AreEqual(3,host.GetComponent<MeshRenderer>().sharedMaterials.Length);
                Assert.AreEqual(mesh.vertexCount,mesh.uv.Length);
                Assert.That(mesh.uv[4].x,Is.GreaterThanOrEqualTo(.5f));
                var bounds=mesh.vertices;
                float min=9999,max=0;
                for(int i=4;i<8;i++){min=Mathf.Min(min,bounds[i].x);max=Mathf.Max(max,bounds[i].x);}
                Assert.AreEqual(600,min,.001f);Assert.AreEqual(1000,max,.001f);
                if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                {
                    var rt=RenderTexture.GetTemporary(320,180,24);
                    var previous=RenderTexture.active;
                    var frame=new Texture2D(320,180,TextureFormat.RGB24,false);
                    try
                    {
                        cam.orthographicSize=450;cam.aspect=16f/9;
                        cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
                        frame.ReadPixels(new Rect(0,0,320,180),0,0);frame.Apply();
                        var left=frame.GetPixel(145,90);
                        var cover=frame.GetPixel(170,90);
                        Assert.Greater(left.g,.7f,left.ToString());Assert.Less(left.r,.12f);
                        Assert.Greater(cover.b,.7f,cover.ToString());Assert.Less(cover.g,.12f);
                        Debug.Log("NEON_ATLAS_GPU_OK "+left+" / "+cover);
                    }
                    finally
                    {
                        RenderTexture.active=previous;cam.targetTexture=null;
                        RenderTexture.ReleaseTemporary(rt);Object.Destroy(frame);
                    }
                }
                ink.Begin(default);ink.Rect(50,50,30,24,Color.white);ink.End();
                Assert.AreEqual(1,mesh.subMeshCount);
                Assert.AreEqual(1,host.GetComponent<MeshRenderer>().sharedMaterials.Length);
                Assert.AreEqual(4,mesh.vertexCount);
            }
            finally
            {
                ink.Dispose();Object.Destroy(art);Object.Destroy(texture);
                Object.Destroy(host);Object.Destroy(root);
            }
        }
    }
}
