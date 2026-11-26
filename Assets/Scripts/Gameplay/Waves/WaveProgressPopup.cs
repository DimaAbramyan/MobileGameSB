using System.Collections;
using TMPro;
using UnityEngine;

public sealed class WaveProgressPopup : MonoBehaviour
{
    private static WaveProgressPopup scenePopup;

    [SerializeField] private GameObject root;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private string format = "Волна {0} из {1}";
    [SerializeField, Min(0f)] private float visibleDuration = 1.5f;
    [SerializeField] private bool hideAfterDelay = true;

    private Coroutine hideRoutine;

    public static WaveProgressPopup FindScenePopup()
    {
        if (scenePopup != null)
            return scenePopup;

#if UNITY_2023_1_OR_NEWER
        scenePopup = FindFirstObjectByType<WaveProgressPopup>(
            FindObjectsInactive.Include);
#else
        scenePopup = FindObjectOfType<WaveProgressPopup>(true);
#endif
        return scenePopup;
    }

    private void Awake()
    {
        EnsureReferences();
        scenePopup = this;

        Hide();
    }

    private void OnEnable()
    {
        scenePopup = this;
    }

    private void OnDestroy()
    {
        if (scenePopup == this)
            scenePopup = null;
    }

    public void Show(int current, int total)
        => ShowMessage(string.Format(format, current, total));

    private void ShowMessage(string message)
    {
        EnsureReferences();

        if (progressText != null)
            progressText.text = message;

        if (root != null)
            root.SetActive(true);

        if (!hideAfterDelay)
            return;

        if (hideRoutine != null)
            StopCoroutine(hideRoutine);

        hideRoutine = StartCoroutine(HideAfterDelay());
    }

    public IEnumerator ShowAndWait(int current, int total)
        => ShowMessageAndWait(string.Format(format, current, total));

    public IEnumerator ShowInfiniteVictoryAndWait(InfiniteLevelRewardReceipt reward, string evolutionBuffName = null)
    {
        EnsureReferences();
        string message = FormatInfiniteVictory(reward, evolutionBuffName);
        if (progressText == null) yield break;
        float fontSize = progressText.fontSize;
        var alignment = progressText.alignment;
        try
        {
            // The wave banner normally uses a large, single-line label.
            progressText.fontSize = Mathf.Min(fontSize, 14f);
            progressText.alignment = TextAlignmentOptions.Center;
            yield return ShowMessageAndWait(message);
        }
        finally
        {
            progressText.fontSize = fontSize;
            progressText.alignment = alignment;
        }
    }

    internal static string FormatInfiniteVictory(InfiniteLevelRewardReceipt reward, string evolutionBuffName = null)
    {
        bool russian = RunBuffLocale.IsRussian;
        string message = russian ? "Победа" : "Victory";
        if (reward.HasAdventurerReward)
            message += russian
                ? $" · Авантюрист\nМеталл +{reward.adventurerMetal}\nЗолото +{reward.adventurerGold}"
                : $" · Adventurer\nMetal +{reward.adventurerMetal}\nGold +{reward.adventurerGold}";
        if (reward.HasEvolutionReward)
            message += russian
                ? $"\nЭволюция · {evolutionBuffName ?? reward.evolutionBuffId} (ур. {reward.evolutionBuffLevel})"
                : $"\nEvolution · {evolutionBuffName ?? reward.evolutionBuffId} (Lv. {reward.evolutionBuffLevel})";
        return message;
    }

    private IEnumerator ShowMessageAndWait(string message)
    {
        bool previousHideAfterDelay = hideAfterDelay;
        hideAfterDelay = false;

        try
        {
            ShowMessage(message);
            yield return new WaitForSeconds(visibleDuration);
        }
        finally { hideAfterDelay = previousHideAfterDelay; Hide(); }
    }

    public void Hide()
    {
        EnsureReferences();

        if (hideRoutine != null)
        {
            StopCoroutine(hideRoutine);
            hideRoutine = null;
        }

        if (root != null)
            root.SetActive(false);
    }

    private IEnumerator HideAfterDelay()
    {
        yield return new WaitForSeconds(visibleDuration);
        hideRoutine = null;

        if (root != null)
            root.SetActive(false);
    }

    private void EnsureReferences()
    {
        if (root == null)
            root = gameObject;

        if (progressText == null)
            progressText = GetComponentInChildren<TMP_Text>(true);
    }
}
