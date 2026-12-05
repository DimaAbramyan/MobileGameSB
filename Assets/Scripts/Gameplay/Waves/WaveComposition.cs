using System;
using System.Collections.Generic;
using UnityEngine;

// Describes a normal Wave schedule. Attack execution remains in Wave and DirectedEnemySubWave.
[DisallowMultipleComponent, RequireComponent(typeof(Wave))]
public sealed class WaveComposition : MonoBehaviour
{
    [SerializeField] private WaveCompositionLayout layout;
    [SerializeField] private int seed = 12345;
    private readonly List<WaveSubWaveCue> schedule = new();
    private WaveCompositionLayout cachedLayout;
    private int cachedRevision = -1;
    private WaveCompositionLayout ownedLayout;
    public WaveCompositionLayout Layout => layout;
    public int Seed => seed;
    public void Configure(WaveCompositionLayout value, int formationSeed)
    { ReleaseOwnedLayout(); layout = value; seed = formationSeed; cachedRevision = -1; }
    public void Configure(WaveBlueprintPlan plan) => ConfigureOwned(plan.CreateLayout(), plan.seed);
    internal void ConfigureSaved(IReadOnlyList<WaveCompositionSlot> slots, int formationSeed)
    {
        var value = ScriptableObject.CreateInstance<WaveCompositionLayout>();
        value.hideFlags = HideFlags.DontSave;
        value.Configure(slots);
        ConfigureOwned(value, formationSeed);
    }
#if UNITY_EDITOR
    public void ConfigurePreview(WaveBlueprintPlan plan) => ConfigureOwned(plan.CreatePreviewLayout(), plan.seed);
#endif
    private void ConfigureOwned(WaveCompositionLayout value, int formationSeed)
    {
        Configure(value, formationSeed); ownedLayout = value;
    }
    private void ReleaseOwnedLayout()
    {
        if (ownedLayout == null) return;
        if (Application.isPlaying) Destroy(ownedLayout); else DestroyImmediate(ownedLayout);
        ownedLayout = null;
    }
    private void OnDestroy() => ReleaseOwnedLayout();
    public IReadOnlyList<WaveSubWaveCue> Schedule
    {
        get
        {
            if (cachedLayout == layout && cachedRevision == (layout != null ? layout.Revision : 0)) return schedule;
            schedule.Clear(); cachedLayout = layout; cachedRevision = layout != null ? layout.Revision : 0;
            if (layout != null)
                foreach (var slot in layout.Slots) schedule.Add(new WaveSubWaveCue(slot?.SubWave, slot != null ? slot.StartDelay : 0f));
            return schedule;
        }
    }
    public bool TryResolve(Camera camera, float worldZ, out Vector3[] translations, out string error, Transform parent = null)
    {
        translations = null;
        if (layout == null) { error = "No composition layout configured."; return false; }
        if (!layout.TryValidate(out error)) return false;
        Rect bounds = default;
        bool needsCamera = false;
        foreach (var slot in layout.Slots) if (!slot.UseWorldAnchor) needsCamera = true;
        if (needsCamera && !EnemyEmissionOriginSettings.TryGetGameplayBounds(camera, worldZ, out bounds))
        { error = "No valid gameplay camera bounds for composition placement."; return false; }
        translations = new Vector3[layout.Slots.Count];
        for (int i = 0; i < translations.Length; i++)
        {
            var slot = layout.Slots[i];
            if (slot.UseWorldAnchor)
            {
                var directed = slot.SubWave.GetComponent<DirectedEnemySubWave>();
                Vector3 center = Vector3.zero; int total = directed.GetSimulationEnemyCount();
                for (int enemy = 0; enemy < total; enemy++) center += directed.GetSimulationFormationPosition(enemy, parent);
                if (total > 0) center /= total;
                if (slot.HasOrientation)
                {
                    if (parent == null) center = slot.MapOffset(center);
                    else center = parent.TransformPoint(slot.MapOffset(parent.InverseTransformPoint(center)));
                }
                translations[i] = slot.WorldAnchor - center;
                continue;
            }
            translations[i] = slot.ResolveTranslation(bounds);
            if (!slot.CenterFormationOnSlotX) continue;
            var source = slot.SubWave.GetComponent<DirectedEnemySubWave>();
            int count = source.GetSimulationEnemyCount();
            float centerX = 0;
            for (int enemy = 0; enemy < count; enemy++) centerX += source.GetSimulationFormationPosition(enemy, parent).x;
            if (count > 0) centerX /= count;
            translations[i].x += bounds.center.x - centerX;
        }
        return true;
    }
    public int GetSlotSeed(int index)
    {
        // Stable across process launches and independent of string.GetHashCode / UnityEngine.Random.
        unchecked
        {
            uint value = (uint)seed ^ 2166136261u;
            var slot = layout.Slots[index];
            foreach (char c in slot.SeedKey) value = (value ^ c) * 16777619u;
            return (int)((value ^ (uint)slot.SourceVersion) * 16777619u);
        }
    }
}
