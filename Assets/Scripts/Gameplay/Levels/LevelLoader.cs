public static class LevelLoader
{
    public const int FirstFightingSceneBuildIndex = 5;
    public const string MainMenuSceneName = "NewMainMenu";
    public const string FightingSceneName = "Fighting";

    public static string LevelName;
    public static int LevelIndex;
    public static LevelConfig SelectedLevelConfig;
    public static LevelDifficulty SelectedDifficulty { get; private set; }
    public static BattleMode SelectedMode { get; private set; }
    private static bool openMapOnMainMenuLoad;

    public static void RequestMapOnMainMenuLoad()
    {
        openMapOnMainMenuLoad = true;
    }

    public static bool ConsumeMapOnMainMenuLoadRequest()
    {
        bool requested = openMapOnMainMenuLoad;
        openMapOnMainMenuLoad = false;
        return requested;
    }

    public static int GetLevelIndex(int sceneBuildIndex)
    {
        return System.Math.Max(0, sceneBuildIndex - FirstFightingSceneBuildIndex);
    }

    public static void SelectLevel(LevelConfig config)
    {
        SelectedMode = BattleMode.Classic;
        SelectedLevelConfig = config;
        if (config == null)
            return;

        LevelIndex = config.Id;
        SelectedDifficulty = config.Difficulty;
        LevelName = config.DisplayName;
    }

    public static void SelectInfinite(LevelConfig environment, long levelIndex)
    {
        SelectedLevelConfig = environment;
        SelectedMode = BattleMode.Infinite;
        LevelIndex = environment != null ? environment.Id : 0;
        SelectedDifficulty = environment != null ? environment.Difficulty : LevelDifficulty.Normal;
        LevelName = "Infinite · " + levelIndex;
    }

    public static void SelectMutation(LevelConfig config)
    {
        SelectLevel(config);
        SelectedMode = BattleMode.Mutation;
    }

    public static bool TrySelectNextLevel(LevelCatalog catalog, LevelProgressService progress)
    {
        var current = SelectedLevelConfig;
        if (SelectedMode != BattleMode.Classic || catalog == null || progress == null || current == null
            || current.Id != LevelIndex || current.Difficulty != SelectedDifficulty
            || !catalog.TryGetNextLevel(current, out var next) || !progress.CanStartLevel(next)) return false;
        SelectLevel(next);
        return true;
    }

    public static LevelConfig GetSelectedLevel(LevelCatalog catalog)
    {
        if (SelectedLevelConfig != null
            && SelectedLevelConfig.Id == LevelIndex)
        {
            return SelectedLevelConfig;
        }

        if (catalog == null || !catalog.TryGetLevel(LevelIndex, SelectedDifficulty, out var config))
            return null;
        SelectedLevelConfig = config;
        return config;
    }
}
