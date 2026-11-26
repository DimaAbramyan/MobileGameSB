using UnityEditor;
using UnityEngine;

// Every track added to this catalog folder gets mobile streaming settings on its first normal Unity import.
public sealed class BattleMusicAudioImporter : AssetPostprocessor
{
    private void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith("Assets/StreamingAssets/Audio/BattleTracks/", System.StringComparison.Ordinal)) return;
        var importer = (AudioImporter)assetImporter;
        var sample = importer.defaultSampleSettings;
        sample.loadType = AudioClipLoadType.Streaming; sample.compressionFormat = AudioCompressionFormat.Vorbis;
        sample.quality = .75f; sample.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
        importer.defaultSampleSettings = sample; importer.loadInBackground = false; importer.forceToMono = false;
    }
}
