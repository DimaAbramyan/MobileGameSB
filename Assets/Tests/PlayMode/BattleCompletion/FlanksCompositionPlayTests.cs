#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class FlanksCompositionPlayTests
{
    static IEnumerator Run(string name)
    {
        try { return (IEnumerator)Type.GetType("FlanksRegression, Assembly-CSharp-Editor", true).GetMethod(name).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    [UnityTest] public IEnumerator RealAttacksRunConcurrentlyStopAndRestart() => Run("ConcurrentStopAndRestart");
    [UnityTest] public IEnumerator RepeatedTemplateHasIndependentCompletion() => Run("DuplicateSourceAndCompletion");
    [UnityTest] public IEnumerator DetachedEnemiesAreCleanedWithoutRewards() => Run("DetachedEnemiesAreOwned");
}
#endif
