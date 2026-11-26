#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class PixelTrailShipPlayModeTests
{
    [UnityTest] public IEnumerator Stage8CompositionsRespectZeroEngineModifiersPaletteAndShipSwitching()
    {
        yield return Setup();
        var catalog = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/TrailCatalog.asset");
        var mounts = (Array)Read(firstController, "Mounts"); var globals = Read(firstController, "GlobalTrailSettings");
        Set(globals, "baseIntensity", .8f); Set(globals, "particleSizeMultiplier", 1.25f); Set(globals, "particleSpeedMultiplier", 1.1f);
        Set(globals, "particleLifetimeMultiplier", 1.2f); Set(globals, "trailWidthMultiplier", 1.3f);
        Set(mounts.GetValue(0), "intensityMultiplier", 0f); Set(mounts.GetValue(1), "intensityMultiplier", .5f);
        Set(mounts.GetValue(1), "overrideDirection", true); Set(mounts.GetValue(1), "emissionDirection", Vector2.left);
        var sources = first.GetComponentsInChildren(T("PixelTrailEmitter"), true);
        foreach (string id in new[] { "electric", "crystal", "digital", "glitch", "ghost" })
        {
            var settings = Activator.CreateInstance(T("ShipTrailSettings")); Set(settings, "styleId", id); Set(settings, "baseColor", Color.magenta);
            var style = Call(catalog, "Find", id); var profile = Field<object>(style, "profile"); string before = JsonUtility.ToJson(profile);
            Call(firstController, "ApplyTrail", catalog, settings); Call(firstController, "RefreshTrailSettings");
            var system = (Component)Field<object>(sources[1], "system"); var buffer = Read(system, "Buffer"); var visuals = Read(buffer, "Visuals");
            long zeroBirths = (long)Read(sources[0], "TotalEmitted");
            float end = Time.time + 2;
            while ((int)Read(visuals, "Count") == 0 && Time.time < end) yield return null;
            Assert.That((int)Read(visuals, "Count"), Is.GreaterThan(0), id + " has no live additional layer");
            Assert.That(Read(sources[0], "TotalEmitted"), Is.EqualTo(zeroBirths), id + " zero engine emitted");
            Assert.That(Field<object>(sources[0], "system"), Is.SameAs(system));
            Assert.That((float)Read(system, "EffectiveLifetime"), Is.EqualTo(Field<float>(profile, "lifetime") * 1.2f).Within(.0001f));
            var cell = Cell(buffer, 0); Assert.That(Field<Vector2>(cell, "DirectionalVelocity").x, Is.LessThan(0), "engine direction override applies to the new style");
            var renderer = system.GetComponent(T("PixelTrailRenderer")); Assert.That((int)Read(renderer, "VisualQuadCount"), Is.GreaterThan(0));
            var palette = Read(renderer, "RuntimePalette"); var generation = Field<object>(profile, "paletteGeneration"); int baseIndex = Field<int>(generation, "baseIndex");
            Assert.That(palette.GetType().GetProperty("Item").GetValue(palette, new object[] { baseIndex }), Is.EqualTo((Color32)Color.magenta));
            Assert.That(JsonUtility.ToJson(profile), Is.EqualTo(before));
            var secondController = second.GetComponent(T("ShipPixelTrailController")); Call(secondController, "ApplyTrail", catalog, settings);
            long born = (long)Read(visuals, "TotalBorn"); Call(selection, "SwitchShip"); yield return new WaitForSeconds(.08f);
            Assert.That(Read(visuals, "TotalBorn"), Is.EqualTo(born), "previous ship still spawns additional elements");
            Assert.That((int)Read(buffer, "Count"), Is.GreaterThan(0), "switch destroyed residual particles");
            Call(selection, "SwitchShip"); yield return null;
        }
    }
}
#endif
