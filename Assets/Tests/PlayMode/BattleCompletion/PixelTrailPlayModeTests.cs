#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class PixelTrailPlayModeTests
{
    [UnityTest]
    public IEnumerator ScheduledEmissionPausesResetsAndSupportsMultipleEmitters()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Config/PixelTrails/PixelTrailRig.prefab");
        var parent = new GameObject("Scheduled emission fixture"); parent.SetActive(false);
        var rig = UnityEngine.Object.Instantiate(prefab, parent.transform);
        var st = Type.GetType("PixelTrailSystem, Assembly-CSharp", true);
        var et = Type.GetType("PixelTrailEmitter, Assembly-CSharp", true);
        var system = rig.GetComponent(st); var emitter = rig.GetComponentInChildren(et);
        var field = st.GetField("profile", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var profile = UnityEngine.Object.Instantiate((ScriptableObject)field.GetValue(system));
        profile.GetType().GetField("emissionMode").SetValue(profile,
            Enum.Parse(Type.GetType("PixelTrailEmissionMode, Assembly-CSharp", true), "Time"));
        profile.GetType().GetField("emissionRate").SetValue(profile, 120f);
        profile.GetType().GetField("lifetime").SetValue(profile, 2f);
        field.SetValue(system, profile);
        float oldScale = Time.timeScale;
        try
        {
            parent.SetActive(true);
            yield return null; yield return null;
            yield return new WaitForSeconds(.1f);
            object buffer = st.GetProperty("Buffer").GetValue(system);
            long Births() => (long)buffer.GetType().GetProperty("TotalEmitted").GetValue(buffer);
            long before = Births(); Assert.That(before, Is.GreaterThan(3));
            Time.timeScale = 0;
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(Births(), Is.EqualTo(before));
            float start = Time.time; Time.timeScale = oldScale;
            yield return null; yield return null;
            Assert.That(Births() - before, Is.LessThanOrEqualTo((Time.time - start) * 120 + 2));
            before = Births(); start = Time.time;
            emitter.transform.position += Vector3.up * 20;
            yield return null; yield return null;
            Assert.That(Births() - before, Is.LessThanOrEqualTo((Time.time - start) * 120 + 2));
            var second = new GameObject("Second emitter"); second.SetActive(false);
            second.transform.SetParent(parent.transform);
            var secondEmitter = second.AddComponent(et); et.GetField("system").SetValue(secondEmitter, system);
            second.SetActive(true);
            yield return new WaitForSeconds(.1f);
            ((Behaviour)emitter).enabled = false;
            int count = (int)buffer.GetType().GetProperty("Count").GetValue(buffer);
            Assert.That(count, Is.GreaterThan(0), "Other emitter particles must survive owner clearing.");
            ((Behaviour)system).enabled = false;
            Assert.That((int)buffer.GetType().GetProperty("Count").GetValue(buffer), Is.Zero);
            ((Behaviour)system).enabled = true;
            yield return new WaitForSeconds(.05f);
            Assert.That((int)buffer.GetType().GetProperty("Count").GetValue(buffer), Is.InRange(1, 30));
        }
        finally
        {
            Time.timeScale = oldScale; UnityEngine.Object.Destroy(parent); UnityEngine.Object.Destroy(profile);
        }
    }

    [UnityTest]
    public IEnumerator MovingParticlesOutliveEmitterAndFreezeDuringPause()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Config/PixelTrails/PixelTrailRig.prefab");
        var parent = new GameObject("Motion lifecycle fixture");
        parent.SetActive(false);
        var rig = UnityEngine.Object.Instantiate(prefab, parent.transform);
        var systemType = Type.GetType("PixelTrailSystem, Assembly-CSharp", true);
        var emitterType = Type.GetType("PixelTrailEmitter, Assembly-CSharp", true);
        var system = rig.GetComponent(systemType);
        var emitter = rig.GetComponentInChildren(emitterType);
        var field = systemType.GetField("profile", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var profile = UnityEngine.Object.Instantiate((ScriptableObject)field.GetValue(system));
        profile.GetType().GetField("motionMode").SetValue(profile,
            Enum.Parse(Type.GetType("PixelTrailMotionMode, Assembly-CSharp", true), "Directional"));
        profile.GetType().GetField("lifetime").SetValue(profile, 2f);
        field.SetValue(system, profile);
        emitterType.GetField("clearOnStop").SetValue(emitter, false);
        float oldScale = Time.timeScale;
        try
        {
            parent.SetActive(true);
            yield return null;
            yield return null;
            ((Behaviour)emitter).enabled = false;
            object buffer = systemType.GetProperty("Buffer").GetValue(system);
            Vector2 Position()
            {
                object cell = buffer.GetType().GetProperty("Item").GetValue(buffer, new object[] { 0 });
                return (Vector2)cell.GetType().GetField("Position").GetValue(cell);
            }
            Vector2 first = Position();
            yield return new WaitForSeconds(.15f);
            Assert.That(Vector2.Distance(first, Position()), Is.GreaterThan(.05f), "Disabled emitter must leave particles moving.");
            Time.timeScale = 0f;
            Vector2 paused = Position();
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(Position(), Is.EqualTo(paused));
            Time.timeScale = oldScale;
            yield return null;
            yield return null;
            Assert.That(Vector2.Distance(paused, Position()), Is.LessThan(.12f), "Resume must not integrate real pause duration.");
            emitterType.GetField("clearOnStop").SetValue(emitter, true);
            ((Behaviour)emitter).enabled = true;
            yield return null;
            yield return null;
            ((Behaviour)emitter).enabled = false;
            Assert.That((int)buffer.GetType().GetProperty("Count").GetValue(buffer), Is.Zero);
        }
        finally
        {
            Time.timeScale = oldScale;
            UnityEngine.Object.Destroy(parent);
            UnityEngine.Object.Destroy(profile);
        }
    }

    [UnityTest]
    public IEnumerator TrailFreezesOnPauseBreaksOnTeleportAndCleansUp()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Config/PixelTrails/PixelTrailRig.prefab");
        Assert.That(prefab, Is.Not.Null);
        var rig = UnityEngine.Object.Instantiate(prefab);
        var systemType = Type.GetType("PixelTrailSystem, Assembly-CSharp", true);
        var emitterType = Type.GetType("PixelTrailEmitter, Assembly-CSharp", true);
        var system = rig.GetComponent(systemType);
        var emitter = rig.GetComponentInChildren(emitterType);
        object buffer = systemType.GetProperty("Buffer").GetValue(system);
        int Count() => (int)buffer.GetType().GetProperty("Count").GetValue(buffer);
        float oldScale = Time.timeScale;
        try
        {
            yield return null;
            rig.transform.position += new Vector3(0, .7f);
            yield return null;
            yield return null;
            Assert.That(Count(), Is.GreaterThan(20));
            int beforePause = Count();
            Time.timeScale = 0;
            rig.transform.position += new Vector3(0, 1);
            yield return new WaitForSecondsRealtime(.7f);
            Assert.That(Count(), Is.EqualTo(beforePause), "Paused trail must neither emit nor expire.");
            Time.timeScale = oldScale;
            rig.transform.position += new Vector3(0, 10);
            yield return null;
            yield return null;
            Assert.That(Count(), Is.LessThanOrEqualTo(beforePause + 3), "Resume and teleport must not bridge.");
            ((Behaviour)emitter).enabled = false;
            Assert.That(Count(), Is.Zero);
            ((Behaviour)emitter).enabled = true;
            yield return null;
            yield return null;
            Assert.That(Count(), Is.EqualTo(3));
            emitterType.GetField("emitting").SetValue(emitter, false);
            emitterType.GetField("clearOnStop").SetValue(emitter, false);
            yield return new WaitForSeconds(.7f);
            Assert.That(Count(), Is.Zero, "Stopping with fade must allow cells to expire.");
        }
        finally
        {
            Time.timeScale = oldScale;
            UnityEngine.Object.Destroy(rig);
        }
    }
}
#endif
