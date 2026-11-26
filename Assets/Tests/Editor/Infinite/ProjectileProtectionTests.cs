using System;
using System.Reflection;
using NUnit.Framework;

public sealed class ProjectileProtectionTests
{
    [TestCase("ProjectileProtectionBattle")]
    [TestCase("ProjectileProtectionEcs")]
    [TestCase("ProjectileProtectionSpecialProjectiles")]
    [TestCase("ProjectileProtectionRewind")]
    public void Anomaly(string check)
    {
        var suite = Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true);
        try { suite.GetMethod(check).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
}
