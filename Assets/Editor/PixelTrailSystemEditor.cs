using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PixelTrailSystem))]
public sealed class PixelTrailSystemEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var system = (PixelTrailSystem)target;
        if (!Application.isPlaying) return;
        var metrics = system.Metrics;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Diagnostics (CPU, Editor/Development only)", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Active Logical Particles", (system.Buffer?.Count ?? 0).ToString());
        EditorGUILayout.LabelField("Visible Grid Cells", metrics.VisibleGridCells.ToString());
        EditorGUILayout.LabelField("Emitted Particles / Second", metrics.EmittedPerSecond.ToString("F1"));
        EditorGUILayout.LabelField("Particle Update (ms)", metrics.ParticleUpdateMilliseconds.ToString("F4"));
        EditorGUILayout.LabelField("Mesh Build / Upload (ms)", metrics.MeshBuildMilliseconds.ToString("F4"));
        EditorGUILayout.LabelField("Total Pixel Trail CPU (ms)", metrics.TotalCpuMilliseconds.ToString("F4"));
        EditorGUILayout.LabelField("Managed GC Alloc (bytes)", metrics.ManagedAllocatedBytes.ToString());
        EditorGUILayout.LabelField("Dropped Births This Frame", metrics.DroppedEmissions.ToString());
        EditorGUILayout.HelpBox("Enable Diagnostics for timings. GC covers this main-thread code only. Draw calls/GPU timings are not measured here; use Frame Debugger or Profiler.", MessageType.Info);
        if (system.Buffer != null) Repaint();
    }
}
