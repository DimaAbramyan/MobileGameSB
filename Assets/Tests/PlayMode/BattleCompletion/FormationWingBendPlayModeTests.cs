using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class FormationWingBendPlayModeTests
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    GameObject root, restored;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Call(object target, string name, params object[] args)
    {
        foreach (var method in target.GetType().GetMethods(Flags))
            if (method.Name == name && method.GetParameters().Length == args.Length)
                return method.Invoke(target, args);
        throw new MissingMethodException(name);
    }
    static Component Create(GameObject go, string json)
    {
        var wave = go.AddComponent(T("DirectedEnemySubWave"));
        var formation = go.AddComponent(T("DirectedWaveFormationBehaviour"));
        Call(wave, "SetFormationBehaviour", formation);
        JsonUtility.FromJsonOverwrite(json, formation.GetType().GetProperty("Configuration").GetValue(formation));
        Call(wave, "InvalidateBehaviourComponentCache");
        return wave;
    }
    [TearDown] public void Cleanup()
    {
        if (root != null) Object.DestroyImmediate(root);
        if (restored != null) Object.DestroyImmediate(restored);
    }
    [UnityTest] public IEnumerator PreparedRuntimePositionsStayBentWithoutRotatingEnemies()
    {
        root = new GameObject("Wing Bend runtime"); root.SetActive(false);
        var wave = Create(root, "{\"enemyCount\":5,\"formationCenter\":{\"x\":0,\"y\":0,\"z\":0},\"spacing\":{\"x\":1,\"y\":1},\"wingBend\":{\"enabled\":true,\"leftAngle\":90,\"rightAngle\":0,\"leftInnerBoundary\":1}}");
        var enemyVisual = new GameObject("Enemy orientation"); enemyVisual.transform.SetParent(root.transform);
        enemyVisual.transform.rotation = Quaternion.Euler(0, 0, 43);
        Call(wave, "PrepareForActivation"); yield return null;
        var first = (Vector3)Call(wave, "GetSimulationFormationPosition", 0);
        var last = (Vector3)Call(wave, "GetSimulationFormationPosition", 4);
        Assert.That(Vector3.Distance(first, Vector3.up * 2), Is.LessThan(.0001f));
        Assert.That(Vector3.Distance(last, Vector3.right * 2), Is.LessThan(.0001f));
        yield return null;
        Assert.That((Vector3)Call(wave, "GetSimulationFormationPosition", 0), Is.EqualTo(first));
        Assert.That(enemyVisual.transform.eulerAngles.z, Is.EqualTo(43f).Within(.001f));
    }
    [UnityTest] public IEnumerator SerializedFormationRebuildMatchesTheOriginalActivationPlan()
    {
        root = new GameObject("Wing Bend original"); root.SetActive(false);
        var wave = Create(root, "{\"formationLayout\":2,\"enemyCount\":6,\"columns\":3,\"rows\":2,\"wingBend\":{\"enabled\":true,\"leftAngle\":33,\"rightAngle\":-17,\"leftInnerBoundary\":0.2,\"rightInnerBoundary\":0.7}}");
        var formation = root.GetComponent(T("DirectedWaveFormationBehaviour"));
        string json = JsonUtility.ToJson(formation.GetType().GetProperty("Configuration").GetValue(formation));
        Call(wave, "PrepareForActivation"); yield return null;
        restored = new GameObject("Wing Bend restored"); restored.SetActive(false);
        var replay = Create(restored, json); Call(replay, "PrepareForActivation");
        for (int i = 0; i < 6; i++)
            Assert.That((Vector3)Call(replay, "GetSimulationFormationPosition", i), Is.EqualTo((Vector3)Call(wave, "GetSimulationFormationPosition", i)));
        CollectionAssert.AreEqual((int[])Call(wave, "GetSimulationSpawnOrder"), (int[])Call(replay, "GetSimulationSpawnOrder"));
    }
}
