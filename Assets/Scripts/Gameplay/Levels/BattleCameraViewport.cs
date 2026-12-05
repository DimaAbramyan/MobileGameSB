using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

[ExecuteAlways]
[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
public sealed class BattleCameraViewport : MonoBehaviour
{
    [SerializeField] private Camera targetCamera;
    [SerializeField] private CinemachineCamera cinemachineCamera;

    private static readonly HashSet<Camera> gameplayCameras = new();
    private Camera registeredCamera;
    private int lastWidth;
    private int lastHeight;

    public Rect GameplayScreenRect => targetCamera != null ? targetCamera.pixelRect : Rect.zero;

    public bool ContainsScreenPoint(Vector2 screenPoint) => GameplayScreenRect.Contains(screenPoint);

    // Cinemachine shake affects rendering only. Gameplay queries keep the arena stationary.
    internal static bool UsesFixedBattleBounds(Camera camera) => gameplayCameras.Contains(camera);

    private void OnEnable() => Apply();

    private void OnDisable()
    {
        if (registeredCamera != null) gameplayCameras.Remove(registeredCamera);
        registeredCamera = null;
    }

    private void LateUpdate()
    {
        if (lastWidth != Screen.width || lastHeight != Screen.height) Apply();
    }

    [ContextMenu("Apply Gameplay Viewport")]
    public void Apply() => ApplyForDisplay(Screen.width, Screen.height);

    public Rect ApplyForDisplay(int screenWidth, int screenHeight)
    {
        if (targetCamera == null || screenWidth <= 0 || screenHeight <= 0) return Rect.zero;

        lastWidth = screenWidth;
        lastHeight = screenHeight;
        Rect pixels = WaveCompositionField.GetBattleScreenRect(screenWidth, screenHeight);
        Rect bounds = WaveCompositionField.BattleBounds;
        float size = bounds.height * .5f;
        targetCamera.rect = new Rect(pixels.x / screenWidth, pixels.y / screenHeight,
            pixels.width / screenWidth, pixels.height / screenHeight);
        targetCamera.aspect = bounds.width / bounds.height;
        targetCamera.orthographic = true;
        targetCamera.orthographicSize = size;
        MoveToCenter(targetCamera.transform, bounds.center);
        if (isActiveAndEnabled && registeredCamera != targetCamera)
        {
            if (registeredCamera != null) gameplayCameras.Remove(registeredCamera);
            gameplayCameras.Add(targetCamera);
            registeredCamera = targetCamera;
        }

        if (cinemachineCamera != null)
        {
            LensSettings lens = cinemachineCamera.Lens;
            lens.ModeOverride = LensSettings.OverrideModes.Orthographic;
            lens.OrthographicSize = size;
            cinemachineCamera.Lens = lens;
            MoveToCenter(cinemachineCamera.transform, bounds.center);
        }
        return pixels;
    }

    private static void MoveToCenter(Transform target, Vector2 center)
    {
        Vector3 position = target.position;
        if (position.x != center.x || position.y != center.y)
            target.position = new Vector3(center.x, center.y, position.z);
    }

    private void OnValidate() => lastWidth = 0;
}
