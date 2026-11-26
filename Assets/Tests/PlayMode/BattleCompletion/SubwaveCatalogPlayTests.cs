#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEngine.TestTools;
public sealed class SubwaveCatalogPlayTests
{
    [UnityTest] public IEnumerator CatalogDuplicatesDelaysStopCompletionAndReplay()
    {
        IEnumerator routine;
        try { routine = (IEnumerator)Type.GetType("SubwaveCatalogRegression, Assembly-CSharp-Editor", true).GetMethod("Runtime").Invoke(null, null); }
        catch (TargetInvocationException e) { throw e.InnerException; }
        while (routine.MoveNext()) yield return routine.Current;
    }
}
#endif
