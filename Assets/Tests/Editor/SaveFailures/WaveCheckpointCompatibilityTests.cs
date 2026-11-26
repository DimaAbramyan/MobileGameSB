using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;

public sealed class WaveCheckpointCompatibilityTests
{
    [TestCase("{}")] [TestCase("{\"settings\":{\"languageCode\":\"ru\"},\"progression\":{\"resources\":{\"metal\":17}}}")]
    public void OldProfilesWithoutCheckpointLoadWithNoActiveRun(string legacy)
    {
        string root = Path.Combine(Path.GetTempPath(), "CheckpointCompatibility", Guid.NewGuid().ToString("N"));
        string path = Path.Combine(root, "Saves", "Profile", "player.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        try
        {
            // Missing profiles and valid version-zero profiles are both supported.
            if (legacy != "{}") File.WriteAllText(path, legacy);
            var type = Type.GetType("SaveManager, Assembly-CSharp", true);
            var manager = Activator.CreateInstance(type, root);
            var run = type.GetMethod("ReadRunState").Invoke(manager, null);
            Assert.That(run.GetType().GetField("hasActiveRun").GetValue(run), Is.False);
            Assert.That(run.GetType().GetField("pendingWaveLoot").GetValue(run), Is.Not.Null);
            Assert.That(type.GetProperty("IsReadOnly").GetValue(manager), Is.False);
        }
        finally
        {
            if (Path.GetFullPath(root).StartsWith(Path.Combine(Path.GetTempPath(), "CheckpointCompatibility") + Path.DirectorySeparatorChar))
                Directory.Delete(root, true);
        }
    }
}
