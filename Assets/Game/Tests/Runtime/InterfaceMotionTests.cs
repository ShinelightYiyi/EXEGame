using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Neon.Pulse;
using Neon.MotionLab;

namespace Neon.Tests
{
    public sealed class InterfaceMotionTests
    {
        [UnityTest] public IEnumerator MovingPanelsKeepNestedGeometryAndHitCoordinatesTogether()
        {
            var go=new GameObject("Layer test");
            var cam=new GameObject("Layer camera").AddComponent<Camera>();
            cam.enabled=false;
            var ink=new Ink(cam,go);
            try
            {
                ink.Begin(Vector2.zero);
                ink.Pointer=new Vector2(719,478);
                ink.Layer(new(800,450),new(9,28),.9f,.5f);
                Assert.AreEqual(700,ink.LayerPointer.x,.01f);
                Assert.AreEqual(450,ink.LayerPointer.y,.01f);
                ink.Rect(700,450,50,25,Color.white);
                ink.Group(new(700,450),new(20,10),.5f,.4f);
                ink.Rect(700,450,50,25,Color.white);
                ink.EndGroup();
                ink.Rect(700,450,50,25,Color.white);
                ink.EndLayer();
                ink.Rect(700,450,50,25,Color.white);
                ink.End();
                var mesh=go.GetComponent<MeshFilter>().sharedMesh;
                var v=mesh.vertices;
                var c=mesh.colors;
                Assert.AreEqual(719,v[0].x,.01f);
                Assert.AreEqual(-478,v[0].y,.01f);
                Assert.AreEqual(737,v[4].x,.01f);
                Assert.AreEqual(-487,v[4].y,.01f);
                Assert.AreEqual(v[0],v[8]);
                Assert.AreEqual(700,v[12].x,.01f);
                Assert.AreEqual(.2f,c[4].a,.005f);
                Assert.AreEqual(.5f,c[8].a,.005f);
                Assert.AreEqual(1,c[12].a);
                Assert.AreEqual(ink.Pointer,ink.LayerPointer);

                var motion=new MotionPlayer();
                var stage=new Playfield(ink,motion);
                var d=new ScreenData{
                    Book=Resources.Load<CombatBook>("Neon/SignalBook"),
                    Page=Panel.Practice,Mouse=true
                };
                var ui=new PulseUI(ink,motion,stage,d);
                ui.Enter();
                // Top edge has moved down by 26 px at the initial sample.
                ink.Begin(Vector2.zero);ink.Pointer=new(710,190);
                ui.Draw(0);
                Assert.AreEqual(-1,ui.Over);
                motion.Tick(.3f);
                ink.Begin(Vector2.zero);ink.Pointer=new(710,190);
                ui.Draw(.3f);
                Assert.AreEqual(0,ui.Over);
                Assert.AreEqual(7,ui.Count);
                Assert.AreEqual(ink.Pointer,ink.LayerPointer);
            }
            finally
            {
                ink.Dispose();
                Object.Destroy(go);Object.Destroy(cam.gameObject);
            }
            yield return null;
        }
    }
}
