using System;
using System.Reflection;
using NUnit.Framework;
public sealed class WaveContextWarningTests
{
    static object Rule(string name, params object[] args) => Type.GetType("WaveContextWarnings, Assembly-CSharp-Editor",true).GetMethod(name,BindingFlags.Public|BindingFlags.Static).Invoke(null,args);
    [TestCase(true,false,true,false,true)]
    [TestCase(true,true,false,false,true)]
    [TestCase(true,true,true,false,false)]
    [TestCase(true,false,false,false,false)]
    [TestCase(false,true,false,false,false)]
    [TestCase(true,false,true,true,false)]
    [TestCase(true,true,false,true,false)]
    public void LaserWarningsAreContextualAndDoNotDuplicateFullRotation(bool laser,bool rotates,bool follow,bool full,bool expected)
        => Assert.That(Rule("LaserFollow",laser,rotates,follow,full)!=null,Is.EqualTo(expected));
    [TestCase(false,true,true,true)] [TestCase(false,false,true,false)] [TestCase(false,true,false,false)] [TestCase(true,true,true,false)]
    public void RandomSpeedRequiresAnIgnoredOverride(bool laser,bool random,bool over,bool expected)
        => Assert.That(Rule("RandomSpeed",laser,random,over)!=null,Is.EqualTo(expected));
    [TestCase(true,true,0,0,true)] [TestCase(false,true,0,0,false)] [TestCase(true,false,0,0,false)]
    [TestCase(true,true,-1,0,false)] [TestCase(true,true,-1,1,false)] [TestCase(true,true,1,0,false)]
    public void EmptyBoundaryChecksRespectLegacyMigration(bool evt,bool boundary,int sides,int legacy,bool expected)
        => Assert.That(Rule("Boundary",evt,boundary,sides,legacy)!=null,Is.EqualTo(expected));
    [TestCase(true,true,true)] [TestCase(true,false,false)] [TestCase(false,true,false)] [TestCase(false,false,false)]
    public void ParentWarningRequiresIgnoredDestruction(bool until,bool destroy,bool expected)
        => Assert.That(Rule("Parent",until,destroy)!=null,Is.EqualTo(expected));
    [TestCase(true,true,5,0f,360f,false,true)] [TestCase(true,true,5,360f,0f,false,true)]
    [TestCase(true,false,5,0f,360f,false,false)] [TestCase(true,true,1,0f,360f,false,false)]
    [TestCase(false,true,5,0f,360f,false,false)] [TestCase(true,true,5,0f,90f,false,false)]
    [TestCase(true,true,5,350f,10f,false,false)] [TestCase(true,true,5,0f,360f,true,false)]
    public void SectorOnlyWarnsForCertainSimultaneousOverlap(bool sector,bool same,int n,float a,float b,bool random,bool expected)
        => Assert.That(Rule("Sector",sector,same,n,a,b,random)!=null,Is.EqualTo(expected));
    [TestCase(true,false)] [TestCase(false,true)]
    public void CompletionDoesNotWarnForDefault(bool flag,bool expected)
        => Assert.That(Rule("Completion",flag)!=null,Is.EqualTo(expected));

    [Test] public void DefaultSerializedSettingsAreQuietAndUnchanged()
    {
        var host=UnityEngine.ScriptableObject.CreateInstance(Type.GetType("EnemyProjectilePreset, Assembly-CSharp",true));
        try
        {
            using var serialized=new UnityEditor.SerializedObject(host);
            var p=serialized.FindProperty("projectile");
            string before=UnityEngine.JsonUtility.ToJson(host);
            Assert.That(Rule("Shooting",p,false),Is.Null);
            Assert.That(Rule("Shooting",p,true),Is.Null);
            Assert.That(Rule("Layout",p.FindPropertyRelative("emissionLayout")),Is.Null);
            Assert.That(serialized.hasModifiedProperties,Is.False);
            Assert.That(UnityEngine.JsonUtility.ToJson(host),Is.EqualTo(before));
        }
        finally {UnityEngine.Object.DestroyImmediate(host);}
    }
    [Test] public void SerializedLaserWarningDisappearsWhenFixedAndDoesNotWarnForStoppedSpeed()
    {
        var host=UnityEngine.ScriptableObject.CreateInstance(Type.GetType("EnemyProjectilePreset, Assembly-CSharp",true));
        try
        {
            using var serialized=new UnityEditor.SerializedObject(host);var p=serialized.FindProperty("projectile");
            p.FindPropertyRelative("emissionLayoutVersion").intValue=1;
            p.FindPropertyRelative("projectileType").intValue=Convert.ToInt32(Enum.Parse(Type.GetType("EnemyProjectileType, Assembly-CSharp",true),"Laser"));
            p.FindPropertyRelative("laser.followLayoutRotation").boolValue=true;
            p.FindPropertyRelative("layoutRotationEnabled").boolValue=false;
            Assert.That(Rule("Shooting",p,false),Is.Not.Null);
            p.FindPropertyRelative("layoutRotationEnabled").boolValue=true;
            p.FindPropertyRelative("rotation.rotationSpeedDegreesPerSecond").floatValue=90;
            Assert.That(Rule("Shooting",p,false),Is.Null);
            p.FindPropertyRelative("laser.followLayoutRotation").boolValue=false;
            Assert.That(Rule("Shooting",p,false),Is.Not.Null);
            p.FindPropertyRelative("rotation.rotationSpeedDegreesPerSecond").floatValue=0;
            Assert.That(Rule("Shooting",p,false),Is.Null);
        }
        finally {UnityEngine.Object.DestroyImmediate(host);}
    }
}
