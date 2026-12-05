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
            if (waveManager == null && checkpoints != null && !checkpoints.TryPrepareRestart()) return;
            ReturnToSelection();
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
