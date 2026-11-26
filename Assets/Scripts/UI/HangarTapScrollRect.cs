using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>A full-screen raycast surface that scrolls on drag and dismisses only on a short tap.</summary>
public sealed class HangarTapScrollRect : ScrollRect, IPointerDownHandler, IPointerUpHandler
{
    public event Action Tapped;
    private int pointer = int.MinValue;
    private Vector2 press;
    private float pressTime;
    private bool dragged;
    public void OnPointerDown(PointerEventData data)
    {
        if (pointer != int.MinValue || data.button != PointerEventData.InputButton.Left) return;
        pointer = data.pointerId; press = data.position; pressTime = Time.unscaledTime; dragged = false;
    }
    public override void OnBeginDrag(PointerEventData data) { dragged = true; base.OnBeginDrag(data); }
    public void OnPointerUp(PointerEventData data)
    {
        if (pointer != data.pointerId) return;
        float threshold = Mathf.Max(12f, EventSystem.current != null ? EventSystem.current.pixelDragThreshold : 0);
        bool tap = !dragged && !data.dragging && (data.position - press).sqrMagnitude <= threshold * threshold
            && Time.unscaledTime - pressTime < .6f;
        pointer = int.MinValue;
        if (tap) Tapped?.Invoke();
    }
    protected override void OnDisable() { pointer = int.MinValue; base.OnDisable(); }
}
