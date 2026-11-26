using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
public sealed class LinearEmissionTests
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type T(string n)=>Type.GetType(n+", Assembly-CSharp",true);
    static object E(string n,string v)=>Enum.Parse(T(n),v);
    static object Call(object o,string n,params object[] a){foreach(var m in o.GetType().GetMethods(F))if(m.Name==n&&m.GetParameters().Length==a.Length)return m.Invoke(o,a);throw new MissingMethodException(n);}
    static object Read(object o,string n)=>o.GetType().GetProperty(n).GetValue(o);
    static object Layout(int count=4,float spacing=2,float angle=0,Vector3 offset=default,string order="Simultaneous")
    {var o=Activator.CreateInstance(T("EnemyEmissionLayoutSettings"));Call(o,"ConfigureLinear",count,spacing,angle,offset,E("EnemyLinearLaunchOrder",order),.25f);return o;}
    static Vector3 Pos(object o,int i,Quaternion basis=default)=> (Vector3)Call(o,"GetPosition",i,Vector3.zero,Vector3.zero,basis==default?Quaternion.identity:basis,Quaternion.identity,Quaternion.identity,Vector3.one);
    static void Near(Vector3 a,Vector3 b)=>Assert.That(Vector3.Distance(a,b),Is.LessThan(.0001f));
    [TestCase(1)] [TestCase(2)] [TestCase(4)] [TestCase(5)]
    public void CountSymmetryAndSpacing(int count)
    {var l=Layout(count);Assert.That(Read(l,"EmissionCount"),Is.EqualTo(count));for(int i=0;i<count;i++){Near(Pos(l,i),new Vector3((i-(count-1)*.5f)*2,0));Near(Pos(l,i),-Pos(l,count-1-i));}Near(Pos(Layout(1,999),0),Vector3.zero);}
    [Test] public void LineAngleOffsetAndLayoutRotationComposeOnce()
    {var l=Layout(3,2,90,new Vector3(3,4));Near(Pos(l,2),new Vector3(3,6));Near(Pos(l,2,Quaternion.Euler(0,0,90)),new Vector3(1,4));}
    [TestCase("Simultaneous",new[]{0,1,2,3})] [TestCase("Forward",new[]{0,1,2,3})]
    [TestCase("Reverse",new[]{3,2,1,0})] [TestCase("CenterOut",new[]{1,2,0,3})] [TestCase("EdgesIn",new[]{3,0,2,1})]
    public void OrderAndTiming(string mode,int[] expected)
    {var l=Layout(order:mode);for(int i=0;i<4;i++){Assert.That(Call(l,"GetLaunchIndex",i),Is.EqualTo(expected[i]));Assert.That(Call(l,"GetLaunchDelay",expected[i]),Is.EqualTo(mode=="Simultaneous"?0:i*.25f));}Assert.That(Read(l,"LaunchDuration"),Is.EqualTo(mode=="Simultaneous"?0:.75f));}
    [TestCase(3)] [TestCase(5)] public void OddCenterOut(int count)
    {var l=Layout(count,order:"CenterOut");Assert.That(Call(l,"GetLaunchIndex",0),Is.EqualTo(count/2));var seen=new System.Collections.Generic.HashSet<int>();for(int i=0;i<count;i++)Assert.That(seen.Add((int)Call(l,"GetLaunchIndex",i)),Is.True);}
    [Test] public void ForwardAndAimedDirectionsAreIndependentOfLineAngle()
    {var shooting=Activator.CreateInstance(T("EnemyShootingSettings"));var l=shooting.GetType().GetProperty("EmissionLayout").GetValue(shooting);Call(l,"ConfigureLinear",4,2f,35f,Vector3.zero,E("EnemyLinearLaunchOrder","Forward"),.25f);
    for(int i=0;i<4;i++){Near((Vector3)Call(shooting,"GetEmissionDirection",i,Quaternion.identity,0f,Vector3.up,false,null,false),Vector3.up);Near((Vector3)Call(shooting,"GetEmissionDirection",i,Quaternion.identity,0f,Vector3.right,true,null,false),Vector3.right);}}
    [Test] public void CopyAndSerializedEnumCompatibility()
    {Assert.That(Convert.ToInt32(E("EnemyEmissionLayoutType","Sector")),Is.EqualTo(3));var l=Layout(5,3,27,Vector3.one,"EdgesIn");var copy=Activator.CreateInstance(l.GetType());Call(copy,"CopyFrom",l);for(int i=0;i<5;i++){Near(Pos(copy,i),Pos(l,i));Assert.That(Call(copy,"GetLaunchDelay",i),Is.EqualTo(Call(l,"GetLaunchDelay",i)));}}

    [Test] public void RuntimeAndPreviewSharePositionsDirectionsAndLaunchTimes()
    {
        var shooting=Activator.CreateInstance(T("EnemyShootingSettings")); var l=Read(shooting,"EmissionLayout");
        Call(l,"ConfigureLinear",4,1.5f,30f,new Vector3(2,1),E("EnemyLinearLaunchOrder","CenterOut"),.25f);
        var frameType=Type.GetType("EnemyEmissionPreviewFrame, Assembly-CSharp-Editor",true);
        var frame=Activator.CreateInstance(frameType);
        frameType.GetField("Scale").SetValue(frame,Vector3.one);
        frameType.GetField("EnemyBasis").SetValue(frame,Quaternion.identity);
        frameType.GetField("PointBasis").SetValue(frame,Quaternion.identity);
        var preview=Type.GetType("EnemyShootingPreviewGeometry, Assembly-CSharp-Editor",true).GetMethod("GetEmitter");
        var basis=Quaternion.Euler(0,0,17);
        for(int index=0;index<4;index++)
        {
            var emitter=preview.Invoke(null,new object[]{shooting,index,frame,basis,0f,null,Vector3.up,false,false});
            Near((Vector3)emitter.GetType().GetField("Position").GetValue(emitter),Pos(l,index,basis));
            Near((Vector3)emitter.GetType().GetField("BaseDirection").GetValue(emitter),Vector3.up);
            Assert.That(emitter.GetType().GetField("LaunchDelay").GetValue(emitter),Is.EqualTo(Call(l,"GetLaunchDelay",index)));
        }
    }
    [Test] public void ExistingPointCircleRadialAndSectorGeometryAndSchedulingRemainUnchanged()
    {
        var l=Activator.CreateInstance(T("EnemyEmissionLayoutSettings"));
        Call(l,"Configure",E("EnemyEmissionLayoutType","Circle"),4,2f,0f,Vector3.zero,Vector3.zero);
        Near(Pos(l,0),Vector3.up*2);Near(Pos(l,1),Vector3.left*2);
        Call(l,"Configure",E("EnemyEmissionLayoutType","Radial"),4,2f,0f,Vector3.zero,Vector3.zero);
        Near(Pos(l,1),Vector3.zero);Assert.That(Call(l,"GetAngle",1),Is.EqualTo(90f));
        Call(l,"ConfigureSector",0f,90f,3,E("EnemySectorLaunchMode","Sequential"),.5f,.25f,false,true);
        Assert.That(Call(l,"GetLaunchIndex",0),Is.EqualTo(2));Assert.That(Call(l,"GetLaunchDelay",2),Is.EqualTo(.5f));
        Call(l,"Configure",E("EnemyEmissionLayoutType","Point"),4,2f,0f,Vector3.right,Vector3.zero);
        Near(Pos(l,0),Vector3.right);Assert.That(Read(l,"EmissionCount"),Is.EqualTo(1));
    }
}
