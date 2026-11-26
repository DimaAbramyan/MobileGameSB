using System;
using NUnit.Framework;
public sealed class AndroidPerformanceAuditTests
{
    static void Run(string method)
    {
        try {Type.GetType("PerformanceAuditRegression, Assembly-CSharp-Editor",true).GetMethod(method).Invoke(null,null);}
        catch(System.Reflection.TargetInvocationException error){throw error.InnerException;}
    }
    [Test] public void BoundaryMatchesPreviousAlgorithmAcrossCameraAndProjectileStates()=>Run("Boundary");
    [Test] public void TrailBoundsPaletteAndMaterialSurviveChangingParticleCounts()=>Run("TrailBounds");
}
