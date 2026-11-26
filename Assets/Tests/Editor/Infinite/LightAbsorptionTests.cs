using System;
using System.Reflection;
using NUnit.Framework;

public sealed class LightAbsorptionTests
{
    [TestCase("RenderedShapeAndLifetime")]
    [TestCase("PreviewReplayAndCompatibility")]
    [TestCase("ProjectilesTelegraphAndHud")]
    [TestCase("Benchmark")]
    public void Mask(string check)
    {
        var suite = Type.GetType("LightAbsorptionRegression, Assembly-CSharp-Editor", true);
        try { suite.GetMethod(check).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
}
