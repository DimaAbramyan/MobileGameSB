using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class LightAbsorptionSettings
{
    [Min(.01f)] public float circleRadius = .5f;
    [Min(.01f)] public float coneRange = 4f;
    [Range(1f, 180f)] public float coneAngle = 40f;
    [Range(0f, 180f)] public float leftOffset = 25f;
    [Range(0f, 180f)] public float rightOffset = 25f;
    [Range(0f, 1f)] public float darkness = .92f;
    [Tooltip("Width of the transition across the boundary in world units.")]
    [Min(0f)] public float feather = .12f;

    internal bool IsValid => BattleAnomalySettings.InRange(circleRadius, .01f, 100f)
        && BattleAnomalySettings.InRange(coneRange, .01f, 100f)
        && BattleAnomalySettings.InRange(coneAngle, 1f, 180f)
        && BattleAnomalySettings.InRange(leftOffset, 0f, 180f)
        && BattleAnomalySettings.InRange(rightOffset, 0f, 180f)
        && BattleAnomalySettings.InRange(darkness, 0f, 1f)
        && BattleAnomalySettings.InRange(feather, 0f, 10f);

    public Vector2 ConeDirection(Vector2 forward, bool left) =>
        (Vector2)(Quaternion.Euler(0f, 0f, left ? leftOffset : -rightOffset) * forward);
}

// Registration belongs to one battle or one preview. The render pass reads the
// live presentation pose, including motion between fixed simulation steps.
public sealed class LightAbsorptionView : IDisposable
{
    private static readonly Dictionary<Camera, LightAbsorptionView> Views = new();
    private readonly List<Camera> cameras = new();
    private readonly LightAbsorptionSettings settings;
    private readonly PlayerController player;
    private readonly Transform previewTarget;
    private Camera arenaCamera;
    private bool disposed;
    public bool Visible { get; set; } = true;

    public LightAbsorptionView(LightAbsorptionSettings settings, PlayerController player)
    {
        this.settings = settings;
        this.player = player;
        BindBattleCamera();
    }

    public LightAbsorptionView(LightAbsorptionSettings settings, Transform previewTarget)
    {
        this.settings = settings;
        this.previewTarget = previewTarget;
    }

    public void BindBattleCamera()
    {
        var camera = player != null ? player.GameplayCamera : null;
        if (arenaCamera == camera) return;
        ClearCameras();
        Attach(camera, camera);
    }

    public void Attach(Camera outputCamera, Camera gameplayCamera)
    {
        if (disposed || outputCamera == null) return;
        arenaCamera = gameplayCamera;
        if (Views.TryGetValue(outputCamera, out var current))
        {
            if (current == this) return;
            current.cameras.Remove(outputCamera);
        }
        Views[outputCamera] = this;
        cameras.Add(outputCamera);
        for (int i = cameras.Count - 1; i >= 0; i--)
        {
            if (cameras[i] != null) continue;
            Views.Remove(cameras[i]);
            cameras.RemoveAt(i);
        }
    }

    internal static bool TryGetFrame(Camera camera, out LightAbsorptionFrame frame)
    {
        frame = default;
        return Views.TryGetValue(camera, out var view) && view.TryGetFrame(out frame);
    }

    private bool TryGetFrame(out LightAbsorptionFrame frame)
    {
        frame = default;
        if (!Visible || settings.darkness <= 0f) return false;
        var ship = player != null ? player.CurrentShip : null;
        Transform focus = ship != null ? ship.transform : previewTarget;
        if (focus == null) return false;
        Vector3 position = focus.position;
        if (!EnemyEmissionOriginSettings.TryGetGameplayBounds(arenaCamera, position.z, out var bounds)) return false;
        Vector2 forward = ship != null ? (Vector2)focus.up : Vector2.up;
        forward = forward.sqrMagnitude > .00001f ? forward.normalized : Vector2.up;
        frame = new LightAbsorptionFrame(settings, bounds, position, forward);
        return true;
    }

    private void ClearCameras()
    {
        foreach (var camera in cameras) Views.Remove(camera);
        cameras.Clear();
        arenaCamera = null;
    }

    public void Dispose()
    {
        disposed = true;
        ClearCameras();
    }
}

internal readonly struct LightAbsorptionFrame
{
    public readonly Vector4 Bounds, Origin, Cones, Shape;

    public LightAbsorptionFrame(LightAbsorptionSettings settings, Rect bounds, Vector3 position, Vector2 forward)
    {
        var left = settings.ConeDirection(forward, true);
        var right = settings.ConeDirection(forward, false);
        float halfAngle = settings.coneAngle * .5f * Mathf.Deg2Rad;
        Bounds = new Vector4(bounds.xMin, bounds.yMin, bounds.xMax, bounds.yMax);
        Origin = new Vector4(position.x, position.y, position.z, settings.darkness);
        Cones = new Vector4(left.x, left.y, right.x, right.y);
        Shape = new Vector4(settings.circleRadius, settings.coneRange, Mathf.Sin(halfAngle), Mathf.Cos(halfAngle));
        Feather = settings.feather;
    }

    public readonly float Feather;
}
