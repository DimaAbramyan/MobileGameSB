using System;
using System.Reflection;
using NUnit.Framework;

public sealed class SpatialPortalEditModeTests
{
    [TestCase("SeedAndSnapshot")]
    [TestCase("ProjectileSweep")]
    [TestCase("Ricochet")]
    [TestCase("LaserTelegraphAndDamage")]
    [TestCase("WavePreviewSnapshot")]
    [TestCase("BattleLifecycleInEditor")]
    [TestCase("PlayModePreflight")]
    [TestCase("Benchmark")]
    public void PortalBehavior(string check)
    {
        var suite = Type.GetType("SpatialPortalRegression, Assembly-CSharp-Editor", true);
        try { suite.GetMethod(check).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
}
