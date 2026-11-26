using System;
using System.Collections.Generic;

public enum TutorialStatus
{
    NotStarted = 0,
    InProgress = 1,
    Completed = 2,
    Skipped = 3
}

[Serializable]
public sealed class PlayerSaveData
{
    public System.Collections.Generic.List<HullTrailSaveData> hullTrails = new System.Collections.Generic.List<HullTrailSaveData>();
    public SettingsSaveData settings = new();
    public OnboardingSaveData onboarding = new();
    public ProgressionSaveData progression = new();
    public RunStateSaveData runState = new();
    public InfiniteEntryReceipt infiniteEntry;
}

[Serializable]
public sealed class SettingsSaveData
{
    public string languageCode = "en";
    public int musicVolume = 100;
    public int sfxVolume = 100;
    public bool musicMuted;
    public bool sfxMuted;
    public string battleMusicId = string.Empty;
    // -1 preserves the project's graphics/frame-rate defaults when integrated later.
    public int qualityLevel = -1;
    public int targetFrameRate = -1;
}

[Serializable]
public sealed class OnboardingSaveData
{
    public bool hasLaunched;
    public TutorialStatus tutorialStatus;
    public int tutorialVersion = 1;
    public string currentStepId = string.Empty;
    public List<string> completedStepIds = new();
}

[Serializable]
public sealed class ProgressionSaveData
{
    public ResourceSaveData resources = new();
    public LevelProgressSaveData levels = new();
    public ContentProgressSaveData content = new();
    // Craft blueprints remain in Saves/*.json, owned by SaveManager.SavedShips.
}

[Serializable]
public sealed class ResourceSaveData
{
    public int metal;
    public int gold;
    // Preserve the original key: Chips were previously called Cores.
    public int cores;
}

[Serializable]
public sealed class LevelProgressSaveData
{
    public List<int> completedLevelIds = new();
    public List<long> completedDifficultyKeys = new();
}

[Serializable]
public sealed class ContentProgressSaveData
{
    public List<string> unlockedCosmeticIds = new();
    public List<CosmeticRewardReceipt> cosmeticRewards = new();
    public List<ContentFragmentBalance> fragments = new();
    public List<string> wishlistIds = new();
    public List<FragmentRewardReceipt> fragmentRewards = new();
    public List<ContentProgressEntry> entries = new();
}

[Serializable]
public sealed class ContentProgressEntry
{
    public string contentId;
    public bool isOwned;
    public int upgradeLevel;
}

[Serializable]
public sealed class RunStateSaveData
{
    public bool hasActiveRun;
    public bool restoreInvalid;
    public string modeId = string.Empty;
    public int stateVersion;
    // Each mode versions its payload; wave checkpoints use WaveCheckpointData.
    public string payloadJson = string.Empty;
    public ResourceSaveData pendingWaveLoot = new();
}

// A debit awaiting the first persisted battle checkpoint. Null in all older saves.
[Serializable]
public sealed class InfiniteEntryReceipt
{
    public bool pending;
    public int version = 1;
    public string entryId;
    public int metalCost;
}
