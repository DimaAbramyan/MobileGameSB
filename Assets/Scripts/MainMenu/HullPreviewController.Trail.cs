using UnityEngine;

public sealed partial class HullPreviewController
{
    [SerializeField, Range(.2f, 1f), InspectorName("Trail Preview Scale"),
        Tooltip("Target scale relative to the model's original scale while viewing Trail Color. 0.5 is the default; 0.75 restores the previous framing.")]
    private float trailViewScale = .5f;
    [SerializeField, Range(0, .5f)] private float trailViewOffset = .22f;
    [SerializeField, Min(.01f)] private float trailViewDuration = .3f;
    private HullContentDefinition trailHull;
    private PixelTrailHost trailHost;
    private PixelTrailEmitter[] trailSources;
    private PixelTrailProfile previewTrailProfile;
    private Color32 previewTrailColor;
    private bool trailView;
    private float trailBlend;
    private Vector3 trailModelOrigin, trailModelScale = Vector3.one;
    private Bounds trailPreviewBounds;
    public float TrailViewBlend => trailBlend;

    public void SetTrailView(bool value)
    {
        trailView = value;
        if (!value) StopTrailSources();
    }

    public void ShowTrail(PixelTrailProfile profile, Color color)
    {
        if (!trailView || previewInstance == null) return;
        if (trailHost == null && !CreateTrailSources()) return;
        Color32 bytes = color;
        bool changed = previewTrailProfile != profile || !previewTrailColor.Equals(bytes);
        if (changed)
        {
            StopTrailSources();
            previewTrailProfile = profile;
            previewTrailColor = bytes;
        }
        // Get/create the group once per selection, shared by every engine.
        var source = trailHull.GameplayPrefab.GetComponent<ShipPixelTrailController>();
        SynchronizeTrailSources(source, profile);
        var target = profile != null ? trailHost.GetSystemWithModifiers(profile, color, source.GlobalTrailSettings.Modifiers) : null;
        for (int i = 0; i < trailSources.Length; i++)
        {
            var emitter = trailSources[i];
            if (emitter == null || source.Mounts[i]?.point == null) continue;
            if (emitter.system != target) emitter.BindSystem(target, null);
            bool active = target != null && source.Mounts[i].emissionEnabled;
            emitter.emitting = active;
            emitter.enabled = active;
            emitter.gameObject.SetActive(active);
        }
    }

    private bool CreateTrailSources()
    {
        var source = trailHull != null && trailHull.GameplayPrefab != null
            ? trailHull.GameplayPrefab.GetComponent<ShipPixelTrailController>() : null;
        if (source == null || source.Mounts.Length == 0)
        {
            Debug.LogWarning("Trail preview needs engine mounts on the selected hull gameplay prefab.", this);
            return false;
        }
        var hostObject = new GameObject("Craft Trail Preview Host");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(hostObject, gameObject.scene);
        trailHost = hostObject.AddComponent<PixelTrailHost>();
        trailHost.IsPreview = true;
        trailHost.PreviewLayer = previewLayer;
        SynchronizeTrailSources(source, previewTrailProfile);
        return true;
    }

    private void SynchronizeTrailSources(ShipPixelTrailController source, PixelTrailProfile profile)
    {
        if (trailSources == null || trailSources.Length != source.Mounts.Length)
        {
            if (trailSources != null)
                foreach (var emitter in trailSources)
                    if (emitter != null)
                    {
                        emitter.enabled = false;
                        emitter.BindSystem(null, null);
                        emitter.gameObject.SetActive(false);
                        Destroy(emitter.gameObject);
                    }
            trailSources = new PixelTrailEmitter[source.Mounts.Length];
        }
        Bounds sourceBounds = GetTrailVisualBounds(source.gameObject);
        Vector3 ratio = new Vector3(
            trailPreviewBounds.size.x / Mathf.Max(.001f, sourceBounds.size.x),
            trailPreviewBounds.size.y / Mathf.Max(.001f, sourceBounds.size.y), 1);
        for (int i = 0; i < source.Mounts.Length; i++)
        {
            var mount = source.Mounts[i];
            var emitter = trailSources[i];
            if (mount == null || mount.point == null || !mount.point.IsChildOf(source.transform))
            {
                if (emitter != null)
                {
                    emitter.enabled = false;
                    emitter.BindSystem(null, null);
                    emitter.gameObject.SetActive(false);
                }
                continue;
            }
            if (emitter == null)
            {
                var point = new GameObject("Preview Engine " + i);
                point.SetActive(false);
                point.layer = previewLayer;
                point.transform.SetParent(previewInstance.transform, false);
                emitter = point.AddComponent<PixelTrailEmitter>();
                emitter.clearOnStop = false;
                emitter.sustainWhileStationary = true;
                trailSources[i] = emitter;
            }
            Vector3 sourcePoint = source.transform.InverseTransformPoint(mount.point.position);
            Vector3 previewPoint = trailPreviewBounds.center + Vector3.Scale(sourcePoint - sourceBounds.center, ratio);
            previewPoint.z = 0;
            emitter.transform.localPosition = previewPoint;
            emitter.transform.localRotation = Quaternion.Inverse(source.transform.rotation) * mount.point.rotation;
            Vector3 direction = source.transform.InverseTransformDirection(
                PixelTrailEmitter.ResolveDirection(profile, mount.point.rotation, mount.overrideDirection, mount.emissionDirection));
            direction = Vector3.Scale(direction, ratio).normalized;
            emitter.overrideDirection = true;
            emitter.localDirection = Quaternion.Inverse(emitter.transform.localRotation) * direction;
            emitter.intensityMultiplier = PixelTrailModifiers.NonNegative(source.GlobalTrailSettings.baseIntensity)
                * PixelTrailModifiers.NonNegative(mount.intensityMultiplier);
            emitter.seedOffset = mount.seedOffset;
            emitter.ConfigureSpeedResponse(mount.speedAffectsEmission ? mount.emissionOverSpeed : null,
                mount.referenceSpeed, mount.minimumEmissionMultiplier);
        }
    }

    // High-resolution menu artwork can have different units/pivots from its gameplay prefab.
    // Map authored engine positions between the two local visual bounds without moving real mounts.
    private static Bounds GetTrailVisualBounds(GameObject root)
    {
        Bounds bounds = default;
        bool found = false;
        foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (!renderer.enabled || renderer.sprite == null || !renderer.gameObject.activeSelf) continue;
            Bounds sprite = renderer.sprite.bounds;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector3 point = new Vector3((corner & 1) == 0 ? sprite.min.x : sprite.max.x,
                    (corner & 2) == 0 ? sprite.min.y : sprite.max.y, 0);
                point = root.transform.InverseTransformPoint(renderer.transform.TransformPoint(point));
                if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                else bounds.Encapsulate(point);
            }
        }
        return found ? bounds : new Bounds(Vector3.zero, Vector3.one);
    }

    private void Update()
    {
        float old = trailBlend;
        trailBlend = Mathf.MoveTowards(trailBlend, trailView ? 1 : 0,
            Time.unscaledDeltaTime / Mathf.Max(.01f, trailViewDuration));
        if (previewInstance == null || old == 0 && trailBlend == 0) return;
        float smooth = trailBlend * trailBlend * (3 - 2 * trailBlend);
        previewInstance.transform.localScale = trailModelScale * Mathf.Lerp(1, trailViewScale, smooth);
        previewInstance.transform.position = trailModelOrigin + previewCamera.transform.up
            * (previewCamera.orthographicSize * 2 * trailViewOffset * smooth);
    }

    private void StopTrailSources()
    {
        if (trailSources != null)
            for (int i = 0; i < trailSources.Length; i++)
            {
                var emitter = trailSources[i];
                if (emitter == null) continue;
                emitter.emitting = false;
                emitter.enabled = false;
                emitter.BindSystem(null, null);
            }
        // Preview must switch immediately. Gameplay groups retain their normal lifetime policy.
        if (trailHost != null) trailHost.ClearTrails();
    }

    private void ClearTrailPreview()
    {
        StopTrailSources();
        if (trailHost != null)
        {
            trailHost.gameObject.SetActive(false);
            Destroy(trailHost.gameObject);
        }
        trailHost = null;
        if (trailSources != null)
            for (int i = 0; i < trailSources.Length; i++)
                if (trailSources[i] != null) Destroy(trailSources[i].gameObject);
        trailSources = null;
        previewTrailProfile = null;
        if (previewInstance != null)
        {
            previewInstance.transform.position = trailModelOrigin;
            previewInstance.transform.localScale = trailModelScale;
        }
        trailBlend = 0;
    }
}
