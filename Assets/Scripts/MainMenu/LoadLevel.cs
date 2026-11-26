using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

public class LoadLevel : MonoBehaviour
{
    [SerializeField]
    private bool IsNextLevel;
    [SerializeField]
    private bool IsThatRepat;

    [InjectOptional] private AudioVolumeService audioVolumeService;
    [Inject] private LevelCatalog levelCatalog;
    [Inject] private LevelProgressService progressService;
    [InjectOptional] private WaveCheckpointService checkpoints;
    [InjectOptional] private InfiniteRunService infinite;
    [InjectOptional] private InfiniteEntryService infiniteEntry;
    [InjectOptional] private WaveManager waveManager;
    private bool transitionStarted;
    public void LoadScene()
    {
        if (transitionStarted) return;
#if UNITY_EDITOR
        if (BattleAnomalyTestLaunch.IsActive)
        {
            transitionStarted = true;
            if (IsThatRepat) LoadFightingScene();
            else UnityEditor.EditorApplication.isPlaying = false;
            return;
        }
#endif
        if (LevelLoader.SelectedMode == BattleMode.Infinite && (IsThatRepat || IsNextLevel))
        {
            if (infinite == null || waveManager != null && !waveManager.AbandonInfiniteBattle()) return;
            if (waveManager == null && checkpoints != null && !checkpoints.TryPrepareRestart()) return;
            // A restart is a new paid run; resume remains on the checkpoint path and is free.
            InfiniteDifficultyProfile profile = infinite.Configuration.difficulty;
            foreach (var candidate in infinite.Configuration.preparationProfiles)
                if (candidate != null && candidate.id == infinite.Current?.difficulty?.profileId) { profile = candidate; break; }
            if (!Application.CanStreamedLevelBeLoaded(LevelLoader.FightingSceneName) || infiniteEntry == null)
            { ReturnToSelection(); return; }
            if (!infinite.TryStartNew(System.BitConverter.ToInt32(System.Guid.NewGuid().ToByteArray(), 0), profile, out string reason)
                || !infiniteEntry.TryReserve(infinite.Current, profile, out reason))
            { Debug.LogWarning("Cannot restart Infinite: " + reason, this); ReturnToSelection(); return; }
            transitionStarted = true;
            try { LoadFightingScene(); }
            catch (System.Exception error) when (error is UnityException || error is System.ArgumentException)
            { infiniteEntry.RefundPending(); transitionStarted = false; Debug.LogWarning(error.Message, this); }
            return;
        }
        if (IsThatRepat)
        {
            if (TryPrepareBattleTransition(true)) LoadFightingScene();
            else ReturnToSelection();
            return;
        }

        if (IsNextLevel)
        {
            if (TryPrepareBattleTransition(false)) LoadFightingScene();
            else ReturnToSelection();
            return;
        }

        ReturnToSelection();
    }

    private bool TryPrepareBattleTransition(bool repeat)
    {
        if (transitionStarted) return false;
        if (repeat)
        {
            var current = LevelLoader.SelectedLevelConfig;
            if (levelCatalog == null || progressService == null || current == null
                || current.Id != LevelLoader.LevelIndex || current.Difficulty != LevelLoader.SelectedDifficulty
                || !levelCatalog.TryGetLevel(current.Id, current.Difficulty, out var registered)
                || registered != current || !progressService.CanStartLevel(current)) return false;
        }
        else if (!LevelLoader.TrySelectNextLevel(levelCatalog, progressService)) return false;
        if (repeat && checkpoints != null && !checkpoints.TryPrepareRestart()) return false;
        transitionStarted = true;
        return true;
    }

    private void ReturnToSelection()
    {
        if (LevelLoader.SelectedMode == BattleMode.Infinite && waveManager != null
            && !waveManager.AbandonInfiniteBattle()) return;
        transitionStarted = true;
        LoadMapScene();
    }

    private static void LoadFightingScene()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(LevelLoader.FightingSceneName);
    }

    private void LoadMapScene()
    {
        StopBattleAudio();
        LevelLoader.RequestMapOnMainMenuLoad();
        Time.timeScale = 1f;
        SceneManager.LoadScene(LevelLoader.MainMenuSceneName);
    }

    private void StopBattleAudio()
    {
        if (audioVolumeService == null)
        {
            ProjectContext projectContext = ProjectContext.Instance;
            if (projectContext != null
                && projectContext.Container.HasBinding<AudioVolumeService>())
            {
                audioVolumeService = projectContext.Container
                    .Resolve<AudioVolumeService>();
            }
        }

        if (audioVolumeService == null)
        {
            Debug.LogError(
                "Could not resolve AudioVolumeService while leaving the battle.",
                this);
            return;
        }

        audioVolumeService.StopAllPlayback();
    }
}
