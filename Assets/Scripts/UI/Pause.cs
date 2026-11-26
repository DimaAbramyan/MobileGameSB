using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Zenject;

public class Pause : MonoBehaviour
{
    [SerializeField] GameObject PauseTitle;
    [InjectOptional] private WaveManager waveManager;
    [InjectOptional] private PlayerController playerController;
    [InjectOptional] private AudioVolumeService audioService;
    [InjectOptional] private AudioDatabase audioDatabase;
    private Button[] audioButtons;

    private bool paused;
    private bool applicationFocused = true;
    private bool applicationPaused;
    private float resumeTimeScale;

    // Resume buttons have their own legacy Pause components. They use the battle's owner.
    private Pause Controller => waveManager != null && waveManager.BattlePause != null
        ? waveManager.BattlePause : this;
    private bool CanPause => waveManager != null && waveManager.isActiveAndEnabled
        && !waveManager.IsBattleFinished;
    public bool IsPaused => Controller.paused;

    public void PauseOn()
    {
        var controller = Controller;
        if (controller != this) { controller.PauseOn(); return; }
        if (!CanPause || paused) return;
        resumeTimeScale = Time.timeScale;
        paused = true;
        audioService?.SetBattlePaused(true);
        Time.timeScale = 0f;
        playerController?.CancelGameplayInput();
        if (PauseTitle != null)
        {
            BindButtonAudio();
            PauseTitle.SetActive(true);
        }
    }

    public void PauseOff()
    {
        var controller = Controller;
        if (controller != this) { controller.PauseOff(); return; }
        if (!paused || !CanPause || applicationPaused || !applicationFocused) return;
        paused = false;
        audioService?.SetBattlePaused(false);
        playerController?.CancelGameplayInput();
        Time.timeScale = resumeTimeScale;
        if (PauseTitle != null) PauseTitle.SetActive(false);
    }

    public void DismissForBattleEnd()
    {
        paused = false;
        if (PauseTitle != null) PauseTitle.SetActive(false);
    }

    private void BindButtonAudio()
    {
        if (audioButtons != null) return;
        audioButtons = PauseTitle.GetComponentsInChildren<Button>(true);
        foreach (var button in audioButtons) button.onClick.AddListener(PlayButtonAudio);
    }

    private void PlayButtonAudio()
    {
        if (audioDatabase != null) audioService?.PlayUiSfx(audioDatabase.buttonClick, Vector3.zero);
    }

    private void OnDisable()
    {
        // Legacy Resume components do not own the pause state.
        if (!paused) return;
        paused = false;
        audioService?.EndBattlePlayback();
    }

    private void OnDestroy()
    {
        if (audioButtons == null) return;
        foreach (var button in audioButtons)
            if (button != null) button.onClick.RemoveListener(PlayButtonAudio);
    }

    private void OnApplicationFocus(bool focused)
    {
        if (Controller != this || applicationFocused == focused) return;
        applicationFocused = focused;
        if (!focused) PauseOn();
    }

    private void OnApplicationPause(bool suspended)
    {
        if (Controller != this || applicationPaused == suspended) return;
        applicationPaused = suspended;
        if (suspended) PauseOn();
    }

    private void Update()
    {
        if (Controller == this && Input.GetKeyDown(KeyCode.Escape)) HandleBack();
    }

    private bool HandleBack()
    {
        if (!CanPause || applicationPaused || !applicationFocused) return false;
        // StandaloneInputModule already sends Cancel to the selected UI control.
        // Let dropdowns and other existing Cancel handlers consume Back themselves.
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (selected != null && ExecuteEvents.GetEventHandler<ICancelHandler>(selected) != null
            && selected.GetComponentInParent<PlayerJoystick>() == null) return false;
        if (paused) PauseOff();
        else PauseOn();
        return true;
    }
}
