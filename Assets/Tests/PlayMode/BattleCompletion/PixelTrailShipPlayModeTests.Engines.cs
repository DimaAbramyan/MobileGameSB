#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class PixelTrailShipPlayModeTests
{
    [UnityTest] public IEnumerator HullAndIndividualIntensityAffectRealEmissionAndZeroKeepsParticles()
    {
        yield return Setup();
        var mounts = (Array)Read(firstController, "Mounts"); var globals = Read(firstController, "GlobalTrailSettings");
        Set(globals, "baseIntensity", .8f); Set(mounts.GetValue(0), "intensityMultiplier", 1.5f); Set(mounts.GetValue(1), "intensityMultiplier", .35f);
        Call(firstController, "RefreshTrailSettings"); yield return new WaitForSeconds(.05f);
        var engines = first.GetComponentsInChildren(T("PixelTrailEmitter"), true);
        long a = (long)Read(engines[0], "TotalEmitted"), b = (long)Read(engines[1], "TotalEmitted"); float start = Time.time;
        yield return new WaitForSeconds(.5f); float elapsed = Time.time - start;
        Assert.That((long)Read(engines[0], "TotalEmitted") - a, Is.EqualTo(80 * .8 * 1.5 * elapsed).Within(3));
        Assert.That((long)Read(engines[1], "TotalEmitted") - b, Is.EqualTo(80 * .8 * .35 * elapsed).Within(3));
        var system = Field<object>(engines[0], "system"); Assert.That(system, Is.SameAs(Field<object>(engines[1], "system")));
        Set(mounts.GetValue(0), "intensityMultiplier", 0f); Call(firstController, "RefreshTrailSettings");
        int count = (int)Read(Read(system, "Buffer"), "Count"); a = (long)Read(engines[0], "TotalEmitted"); b = (long)Read(engines[1], "TotalEmitted");
        Assert.That(count, Is.GreaterThan(0)); yield return new WaitForSeconds(.12f);
        Assert.That(Read(engines[0], "TotalEmitted"), Is.EqualTo(a)); Assert.That((long)Read(engines[1], "TotalEmitted"), Is.GreaterThan(b));
    }
    [UnityTest] public IEnumerator ChangingHullGeometryKeepsResidualGroupAndRebindsOnce()
    {
        yield return Setup(); var old = SystemFor(); var oldBuffer = Read(old, "Buffer"); int before = (int)Read(oldBuffer, "Count");
        var globals = Read(firstController, "GlobalTrailSettings"); Set(globals, "particleLifetimeMultiplier", 2f); Set(globals, "particleSizeMultiplier", 1.5f);
        Call(firstController, "RefreshTrailSettings");
        Assert.That(Read(oldBuffer, "Count"), Is.EqualTo(before));
        var engines = first.GetComponentsInChildren(T("PixelTrailEmitter"), true); var current = Field<object>(engines[0], "system");
        Assert.That(current, Is.Not.SameAs(old)); Assert.That(Read(current, "EffectiveLifetime"), Is.EqualTo(2.4f).Within(.001f));
        Assert.That(Read(Host(), "SystemCount"), Is.EqualTo(2));
        yield return new WaitForSeconds(.12f); Assert.That((int)Read(Read(current, "Buffer"), "Count"), Is.GreaterThan(0));
        Assert.That(Field<object>(engines[0], "system"), Is.SameAs(current)); Assert.That((int)Read(oldBuffer, "Count"), Is.GreaterThan(0));
    }
}
#endif
