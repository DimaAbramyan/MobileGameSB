using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

public enum ShipSelectionOutcome { Selected, Cancelled, NoEligibleShip }

public readonly struct ShipSelectionResult
{
    public ShipSelectionOutcome Outcome { get; }
    public ShipSelectionCandidate Candidate { get; }
    internal ShipSelectionResult(ShipSelectionOutcome outcome, ShipSelectionCandidate candidate = default)
    { Outcome = outcome; Candidate = candidate; }
}

public readonly struct ShipSelectionCandidate
{
    public string Id { get; }
    public ParentShip Ship { get; }
    public string Name { get; }
    public Sprite Icon { get; }
    internal ShipSelectionCandidate(string id, ParentShip ship, string name, Sprite icon)
    { Id = id; Ship = ship; Name = name; Icon = icon; }
}

public sealed class ShipSelection : MonoBehaviour
{
    [SerializeField] private TMP_Text title, description, cancelLabel;
    [SerializeField] private Button cancel;
    [SerializeField] private ShipSelectionCard[] cards;
    private LocalizedString titleSource, descriptionSource, cancelSource;
    private Action<ShipSelectionResult> onResult;
    private Func<ShipSelectionCandidate, bool> eligible;

    // Returns a window only when manual selection is needed. The callback may run synchronously.
    public static ShipSelection Show(ShipSelection prefab, Transform host, IReadOnlyList<ShipSelectionCandidate> team,
        LocalizedString title, LocalizedString description, Func<ShipSelectionCandidate, bool> eligible,
        Action<ShipSelectionResult> onResult, bool allowCancel = true)
    {
        if (eligible == null) throw new ArgumentNullException(nameof(eligible));
        if (onResult == null) throw new ArgumentNullException(nameof(onResult));
        if (team == null) throw new ArgumentNullException(nameof(team));
        int count = 0;
        ShipSelectionCandidate only = default;
        foreach (var member in team)
            if (member.Ship != null && eligible(member)) { count++; only = member; }
        if (count < 2)
        {
            onResult(count == 1 ? new ShipSelectionResult(ShipSelectionOutcome.Selected, only)
                : new ShipSelectionResult(ShipSelectionOutcome.NoEligibleShip));
            return null;
        }
        if (prefab == null || host == null) throw new ArgumentException("Ship Selection prefab and UI host are required.");
        if (title == null || description == null) throw new ArgumentException("Ship Selection needs localized title and description.");
        var view = Instantiate(prefab, host, false);
        view.onResult = onResult;
        view.eligible = eligible;
        view.titleSource = title;
        view.descriptionSource = description;
        view.cancelSource = Text("cancel");
        title.StringChanged += view.SetTitle;
        description.StringChanged += view.SetDescription;
        view.cancelSource.StringChanged += view.SetCancel;
        view.cancel.gameObject.SetActive(allowCancel);
        view.cancel.onClick.AddListener(() => view.Finish(new ShipSelectionResult(ShipSelectionOutcome.Cancelled)));
        for (int i = 0; i < view.cards.Length; i++)
        {
            bool present = i < team.Count;
            view.cards[i].gameObject.SetActive(present);
            if (!present) continue;
            var candidate = team[i];
            view.cards[i].Bind(candidate, candidate.Ship != null && eligible(candidate), view.Select);
        }
        return view;
    }

    public static LocalizedString Text(string key, params object[] arguments) =>
        new("UI", "shipSelection." + key) { Arguments = arguments };

    private void Select(ShipSelectionCandidate candidate)
    {
        if (candidate.Ship == null || !eligible(candidate))
        {
            foreach (var card in cards) if (card.gameObject.activeSelf) card.RefreshAvailability(eligible);
            if (!Array.Exists(cards, card => card.gameObject.activeSelf && card.CanSelect))
                Finish(new ShipSelectionResult(ShipSelectionOutcome.NoEligibleShip));
            return;
        }
        Finish(new ShipSelectionResult(ShipSelectionOutcome.Selected, candidate));
    }

    private void Finish(ShipSelectionResult result)
    {
        var callback = onResult;
        if (callback == null) return;
        onResult = null;
        gameObject.SetActive(false);
        if (Application.isPlaying) Destroy(gameObject);
        else DestroyImmediate(gameObject);
        callback(result);
    }

    private void SetTitle(string value) => title.text = value;
    private void SetDescription(string value) => description.text = value;
    private void SetCancel(string value) => cancelLabel.text = value;

    private void OnDestroy()
    {
        if (titleSource != null) titleSource.StringChanged -= SetTitle;
        if (descriptionSource != null) descriptionSource.StringChanged -= SetDescription;
        if (cancelSource != null) cancelSource.StringChanged -= SetCancel;
    }
}
