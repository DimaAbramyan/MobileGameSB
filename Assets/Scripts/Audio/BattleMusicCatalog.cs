using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[Serializable]
public sealed class BattleMusicTrack
{
    public string id, title, author;
    [Tooltip("Optional Inspector preview. Runtime playback streams the original resource through FMOD.")]
    public AudioClip clip;
    public string streamingPath;
    [NonSerialized] internal string resolvedStreamPath;
    [Range(0f, 1f)] public float gain = 1f;
    public string sourceUrl, license, licenseUrl;
    [TextArea(2, 8)] public string attribution;
    public string originalSha256, licenseEvidence, verifiedAt;
    public string StreamPath
    {
        get
        {
            if (!string.IsNullOrEmpty(resolvedStreamPath)) return resolvedStreamPath;
            string folder = Application.streamingAssetsPath;
#if UNITY_ANDROID && !UNITY_EDITOR
            // Match the installed FMOD Android platform's APK/OBB path handling.
            if (!FMODUnity.Settings.Instance.AndroidUseOBB && !FMODUnity.Settings.Instance.AndroidPatchBuild)
                folder = "file:///android_asset";
#endif
            return folder.TrimEnd('/') + "/" + streamingPath;
        }
    }
    public bool IsPlayable => !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(streamingPath)
        && !Path.IsPathRooted(streamingPath) && !streamingPath.Contains("..")
        && float.IsFinite(gain) && gain > 0f && gain <= 1f
        && (StreamPath.Contains("://") || File.Exists(StreamPath));
}

[CreateAssetMenu(menuName = "Audio/Battle Music Catalog")]
public sealed class BattleMusicCatalog : ScriptableObject
{
    [Serializable] public sealed class Translation
    { public string code, title, credits, unavailable; }
    public Translation[] translations = Array.Empty<Translation>();
    [SerializeField] private string defaultTrackId;
    [SerializeField] private List<BattleMusicTrack> tracks = new();
    [SerializeField, Range(.5f, 1f)] private float crossfadeSeconds = .75f;
    public IReadOnlyList<BattleMusicTrack> Tracks => tracks.AsReadOnly();
    public float CrossfadeSeconds => Mathf.Clamp(crossfadeSeconds, .5f, 1f);
    public BattleMusicTrack Default => Find(defaultTrackId);
    public static BattleMusicCatalog LoadConfigured()
    {
        // Load once during ProjectContext composition. FMOD streams the original files from StreamingAssets.
        var data = Resources.Load<TextAsset>("Audio/BattleMusicCatalogConfig");
        if (data == null) { Debug.LogWarning("Battle music catalog configuration is missing."); return null; }
        var catalog = CreateInstance<BattleMusicCatalog>(); catalog.name = "BattleMusicCatalog";
        JsonUtility.FromJsonOverwrite(data.text, catalog);
#if UNITY_EDITOR
        foreach (var track in catalog.tracks)
            track.clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/StreamingAssets/" + track.streamingPath);
#endif
        if (!catalog.Validate(out string reason))
        { Debug.LogError(reason); Destroy(catalog); return null; }
        return catalog;
    }
    public BattleMusicTrack Find(string id)
    {
        if (tracks == null) return null;
        foreach (var track in tracks) if (track != null && track.id == id) return track;
        return null;
    }
    public bool Validate(out string reason)
    {
        reason = "Battle music catalog has missing/duplicate metadata or an invalid default.";
        if (tracks == null || tracks.Count == 0 || Default == null) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var track in tracks)
            if (track == null || string.IsNullOrWhiteSpace(track.id) || !ids.Add(track.id)
                || string.IsNullOrWhiteSpace(track.title) || string.IsNullOrWhiteSpace(track.author)
                || string.IsNullOrWhiteSpace(track.license) || string.IsNullOrWhiteSpace(track.streamingPath)
                || string.IsNullOrWhiteSpace(track.attribution) || !Uri.IsWellFormedUriString(track.sourceUrl, UriKind.Absolute)
                || !Uri.IsWellFormedUriString(track.licenseUrl, UriKind.Absolute)) return false;
        reason = null; return true;
    }
}
