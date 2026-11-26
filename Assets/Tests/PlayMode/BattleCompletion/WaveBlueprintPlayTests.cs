#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEngine.TestTools;
public sealed class WaveBlueprintPlayTests
{
    [UnityTest] public IEnumerator DelayedCuesPauseStopCleanCompleteAndReplay()
    {
        IEnumerator routine;
        try { routine = (IEnumerator)Type.GetType("WaveBlueprintRegression, Assembly-CSharp-Editor", true).GetMethod("RuntimeDelaysStopCompletionAndReplay").Invoke(null, null); }
        catch (TargetInvocationException e) { throw e.InnerException; }
        while (routine.MoveNext()) yield return routine.Current;
    }
}
#endif
