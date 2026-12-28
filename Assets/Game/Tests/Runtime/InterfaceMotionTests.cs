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
        [TestCase(90,481,455,493,3)]
        [TestCase(91,482,451,430,3)]
        [TestCase(91,482,451,512,3)]
        [TestCase(90,727,687,500,2)]
        public void StaggeredChoicesStayInsideIndependentColumns(int start,int step,int w,int h,int count)
        {
            var deal=MotionDefaults.Catalog().Find(c=>c.id==MotionIds.Deal);
            Assert.IsNotNull(deal);
            float shortest=float.MaxValue;
            for(int ms=0;ms<=310;ms++)
            foreach(float strength in new[]{.5f,1f,1.5f})
            for(int active=0;active<count;active++)
            {
                float last=-500;
                for(int i=0;i<count;i++)
                {
                    var center=new Vector2(start+step*i+w*.5f,210+h*.5f);
                    var frame=MotionSampler.Sample(deal,ms*.001f,i,strength);
                    var pose=new DealPose(center,w,h,frame,i==active?1.03f:1,i==active?-15:0,false);
                    float half=w*pose.Scale*.5f,x=center.x+pose.Move.x;
                    shortest=Mathf.Min(shortest,x-half-last);
                    last=x+half;
                    float top=pose.Move.y+h*(1-pose.Scale)*.5f;
                    float bottom=pose.Move.y-h*(1-pose.Scale)*.5f;
                    if(top< -16.01f||bottom>9.01f)Assert.Fail($"Clipped at {ms}ms / card {i}");
                }
            }
            Assert.Greater(shortest,5f);
            var still=new DealPose(Vector2.zero,w,h,MotionSampler.Sample(deal,.04f),1.03f,-10,true);
            Assert.AreEqual(1,still.Scale);
            Assert.AreEqual(Vector2.zero,still.Move);
        }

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
