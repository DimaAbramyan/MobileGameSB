#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class SpatialPortalPlayModeTests
{
    [UnityTest]
    public IEnumerator ProjectilesAndLasersUsePortalsAndBattleEndCleansUp()
    {
        var suite = Type.GetType("SpatialPortalRegression, Assembly-CSharp-Editor", true);
        return (IEnumerator)suite.GetMethod("BattleLifecycle").Invoke(null, null);
    }
}
#endif
