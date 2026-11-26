using System;
using NUnit.Framework;
public sealed class AndroidPerformanceAuditPlayModeTests
{
    [Test] public void UnchangedStatViewReusesRowsAndNewMetaRebuildsThem()
    {
#if UNITY_EDITOR
        try {Type.GetType("PerformanceAuditRegression, Assembly-CSharp-Editor",true).GetMethod("StatRowsInPlay").Invoke(null,null);}
        catch(System.Reflection.TargetInvocationException error){throw error.InnerException;}
#else
        Assert.Ignore("Uses the project's original asset fixtures in the Editor.");
#endif
    }
}
