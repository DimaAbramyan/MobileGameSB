using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class InfiniteMerchantView : MonoBehaviour
{
    [SerializeField] internal TMP_Text heading, balance, ships, status, footerLabel;
    [SerializeField] internal Button footer;
    [SerializeField] internal Button[] tabs;
    [SerializeField] internal TMP_Text[] tabLabels;
    [SerializeField] internal ScrollRect scroll;
    [SerializeField] internal RectTransform modal;
    [SerializeField] internal TMP_Text modalDetails, modalAcceptLabel, modalCancelLabel;
    [SerializeField] internal Button modalAccept, modalCancel;

    private readonly List<InfiniteMerchantCardView> cards = new();
    private InfiniteMerchantPresentation presentation;
    private InfiniteMerchantSettings settings;
    private InfiniteMerchantTab tab;
    private InfiniteMerchantCommand? pending;
    private InfiniteMerchantRow selected;
    private bool busy, browsingReforge;

    internal void Initialize(InfiniteMerchantSettings config)
    {
        settings = config;
        BindTab(0, "buffs");
        BindTab(1, "repair");
        BindTab(2, "services");
        footer.onClick.AddListener(Back);
        modalAcceptLabel.text = InfiniteMerchantPresentation.Text("confirm");
        modalCancelLabel.text = InfiniteMerchantPresentation.Text("cancel");
        modalAccept.onClick.AddListener(() => { modal.gameObject.SetActive(false); Queue(selected.Command); });
        modalCancel.onClick.AddListener(() => modal.gameObject.SetActive(false));
        modal.gameObject.SetActive(false);
    }

    private void BindTab(int index, string key)
    {
        tabLabels[index].text = InfiniteMerchantPresentation.Text(key);
        tabs[index].onClick.AddListener(() => { tab = (InfiniteMerchantTab)index; Render(resetScroll: true); });
    }

    internal void Show(InfiniteMerchantPresentation model)
    {
        bool newPage = presentation == null || presentation.ChoosingReforge != model.ChoosingReforge;
        if (newPage) browsingReforge = false;
        presentation = model;
        busy = false;
        status.text = string.Empty;
        Render(newPage);
    }

    private void Render(bool resetScroll)
    {
        bool reforge = presentation.ChoosingReforge;
        float position = resetScroll ? 1f : scroll.verticalNormalizedPosition;
        heading.text = InfiniteMerchantPresentation.Text(reforge ? "chooseReforge" : browsingReforge ? "reforge" : "title");
        balance.text = presentation.Metal;
        ships.text = presentation.ShipSummary;
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i].gameObject.SetActive(!reforge && !browsingReforge);
            tabs[i].interactable = !busy && (int)tab != i;
        }
        footerLabel.text = InfinitePreparationPanel.Text(reforge || browsingReforge ? "infinite.merchant.cancel" : "tutorial.continue");
        footer.interactable = !busy;
        foreach (var card in cards)
        {
            card.gameObject.SetActive(false);
            Destroy(card.gameObject);
        }
        cards.Clear();
        foreach (var row in presentation.Rows(tab, browsingReforge))
        {
            bool product = row.Command.Action is InfiniteMerchantAction.Buy or InfiniteMerchantAction.Reforge;
            var prefab = product ? settings.productCard : settings.serviceCard;
            var card = prefab != null ? Instantiate(prefab, scroll.content) : InfiniteMerchantLayout.CreateCard(scroll.content, product);
            card.Show(row, Select);
            cards.Add(card);
        }
        status.text = cards.Count == 0 ? InfiniteMerchantPresentation.Text("empty") : string.Empty;
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = float.IsFinite(position) ? Mathf.Clamp01(position) : 1f;
    }

    private void Select(InfiniteMerchantRow row)
    {
        if (busy) return;
        if (row.Command.Action == InfiniteMerchantAction.BrowseReforge)
        {
            browsingReforge = true;
            Render(resetScroll: true);
            return;
        }
        if (!row.Confirm) { Queue(row.Command); return; }
        selected = row;
        modalDetails.text = row.Title + "\n" + row.Button;
        modal.gameObject.SetActive(true);
    }

    private void Back()
    {
        if (busy) return;
        if (browsingReforge)
        {
            browsingReforge = false;
            Render(resetScroll: true);
            return;
        }
        if (presentation.ChoosingReforge) tab = InfiniteMerchantTab.Services;
        Queue(new InfiniteMerchantCommand(presentation.ChoosingReforge
            ? InfiniteMerchantAction.CancelReforge : InfiniteMerchantAction.Leave));
    }

    private void Queue(InfiniteMerchantCommand command)
    {
        if (busy) return;
        busy = true;
        pending = command;
        footer.interactable = false;
    }

    internal InfiniteMerchantCommand? TakeCommand()
    {
        var result = pending;
        pending = null;
        return result;
    }

    internal void ShowError()
    {
        busy = false;
        footer.interactable = true;
        status.text = InfiniteMerchantPresentation.Text("unavailable");
    }
}
