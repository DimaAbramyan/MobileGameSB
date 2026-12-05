using System;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class SegmentedShipVitals : MonoBehaviour
{
    [Serializable]
    private struct Palette
    {
        public Color empty, full;
        public Palette(Color empty, Color full) { this.empty = empty; this.full = full; }
    }

    [SerializeField] private ShipVitalSegment segmentPrefab;
    [SerializeField] private ShipVitalSegmentRow hullRow, shieldRow;
    [SerializeField] private TMP_Text healthValueText, shieldValueText;
    [SerializeField] private bool showNumbers = true;
    [SerializeField] private Palette health = new(new(.07f, .20f, .13f), new(.25f, .88f, .29f));
    [SerializeField] private Palette shield = new(new(.07f, .16f, .25f), new(.18f, .70f, .97f));
    [SerializeField] private Palette permanentBarrier = new(new(.27f, .19f, .05f), new(1f, .75f, .26f));
    [SerializeField] private Palette temporaryBarrier = new(new(.23f, .13f, .27f), new(.86f, .54f, 1f));

    private ParentShip ship;
    private ExtraHealthPassive barriers;

    internal void Bind(ParentShip target)
    {
        Unbind();
        ship = target;
        if (healthValueText != null) healthValueText.gameObject.SetActive(showNumbers);
        if (shieldValueText != null) shieldValueText.gameObject.SetActive(showNumbers);
        if (ship == null) return;

        ship.SubscribeHealth(RefreshHull);
        ship.OnMaxHealthChanged += RefreshHull;
        ship.OnHealthRegenerationCooldownProgressChanged += RefreshHull;
        ship.SubscribeShield(RefreshShield);
        ship.OnMaxShieldChanged += RefreshShield;
        ship.OnShieldRegenerationCooldownProgressChanged += RefreshShield;
        ship.OnDied += Refresh;
        barriers = ship.GetComponent<ExtraHealthPassive>();
        if (barriers != null)
        {
            // Temporary can change while the total stays constant when barriers are restored or converted.
            barriers.SubscribeBarrierHealth(RefreshHull);
            barriers.SubscribeExtraHealth(RefreshHull);
        }
        Refresh();
    }

    internal void Unbind()
    {
        if (barriers != null)
        {
            barriers.UnsubscribeBarrierHealth(RefreshHull);
            barriers.UnsubscribeExtraHealth(RefreshHull);
            barriers = null;
        }
        if (ship != null)
        {
            ship.UnsubscribeHealth(RefreshHull);
            ship.OnMaxHealthChanged -= RefreshHull;
            ship.OnHealthRegenerationCooldownProgressChanged -= RefreshHull;
            ship.UnsubscribeShield(RefreshShield);
            ship.OnMaxShieldChanged -= RefreshShield;
            ship.OnShieldRegenerationCooldownProgressChanged -= RefreshShield;
            ship.OnDied -= Refresh;
        }
        ship = null;
    }

    private void OnDestroy() => Unbind();

    private void Refresh()
    {
        RefreshHull(0f);
        RefreshShield(0f);
    }

    private void RefreshHull(float _)
    {
        float maximum = ship.MaximumHealthPoints;
        float current = ship.IsDestroyed ? 0f : Mathf.Clamp(ship.CurrentHealthPoints, 0f, maximum);
        float durable = ship.IsDestroyed ? 0f : ship.GetBarrier(ShipBarrierType.Permanent);
        float fragile = ship.IsDestroyed ? 0f : ship.GetBarrier(ShipBarrierType.Temporary);
        hullRow.Show(segmentPrefab,
            MakeGroup(maximum, WithRecovery(current, maximum, ship.HullRecoveryDisplayProgress), health),
            MakeGroup(durable, durable, permanentBarrier),
            MakeGroup(fragile, fragile, temporaryBarrier));
        SetValue(healthValueText, current, maximum);
    }

    private void RefreshShield(float _)
    {
        float maximum = ship.MaximumShieldPoints;
        float current = ship.IsDestroyed ? 0f : Mathf.Clamp(ship.CurrentShieldPoints, 0f, maximum);
        shieldRow.Show(segmentPrefab,
            MakeGroup(maximum, WithRecovery(current, maximum, ship.ShieldRecoveryDisplayProgress), shield));
        if (ship.ShieldsSuppressed && showNumbers && shieldValueText != null) shieldValueText.SetText("—");
        else SetValue(shieldValueText, current, maximum);
    }

    private static float WithRecovery(float current, float maximum, float progress)
        => current + Mathf.Clamp(maximum - current, 0f, 1f) * progress;

    private static ShipVitalSegmentRow.Group MakeGroup(float capacity, float current, Palette palette)
        => new(capacity, current, palette.empty, palette.full);

    private void SetValue(TMP_Text label, float value, float maximum)
    {
        if (showNumbers && label != null)
            label.SetText("{0}/{1}", Mathf.CeilToInt(value), Mathf.CeilToInt(maximum));
    }
}
