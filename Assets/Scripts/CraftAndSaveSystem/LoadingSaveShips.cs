using System;
using UnityEngine;
using UnityEngine.Serialization;
using Zenject;

public class CreatePlayerShips : MonoBehaviour
{

    [Inject] private DiContainer _container;
    [Inject] private TeamSave teamSave;
    [Inject] private ContentCatalogService contentCatalog;

    public event Action<PlayerController> OnPlayerSpawned;

    [SerializeField] private PlayerController player;
    // Только для старых чертежей, созданных до HullCatalog.
    // Новые чертежи всегда используют SaveData.hullContentId.
    [SerializeField, FormerlySerializedAs("Ships")]
    private GameObject[] legacyShipPrefabs;
    [SerializeField] private GameObject[] Weapons;

    private void Awake()
    {
        if (teamSave.AllSavesThatLoaded == null)
        {
            Debug.LogError("Cannot create player ships: TeamSave data is missing.");
            return;
        }

        SaveData[] saveData = teamSave.AllSavesThatLoaded;
        var shipIds = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < saveData.Length; i++)
        {
            if (saveData[i] != null && (string.IsNullOrEmpty(saveData[i].runShipId) || !shipIds.Add(saveData[i].runShipId)))
            {
                saveData[i] = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(saveData[i]));
                saveData[i].runShipId = Guid.NewGuid().ToString("N");
                shipIds.Add(saveData[i].runShipId);
            }
            BuildShip(saveData[i], i);
        }

        ShipSelect shipSelect = player.GetComponent<ShipSelect>();
        if (shipSelect == null)
        {
            Debug.LogError("Cannot initialize player ships: ShipSelect is missing.");
            return;
        }

        shipSelect.InitializeShips();
        OnPlayerSpawned?.Invoke(player);
    }

    private void BuildShip(SaveData shipData, int slot)
    {
        if (!TryResolveHullPrefab(shipData, out GameObject hullPrefab))
            return;

        ParentShip shipInstance = _container.InstantiatePrefabForComponent<ParentShip>(
            hullPrefab,
            player.transform.position,
            Quaternion.identity,
            player.transform);

        shipInstance.RunSlot = slot;
        shipInstance.RunShipId = shipData.runShipId;
        if(contentCatalog.TryGetHull(shipData.hullContentId,shipData.shipId,out var trailHull)
            && shipInstance.TryGetComponent<ShipPixelTrailController>(out var trailController))
            trailController.ApplyTrail(trailHull.trailCatalog, shipData.trail);
        var appearance = ShipColorMaterialApplier.ForShip(shipInstance.gameObject);
        appearance.Apply(shipData.colors ?? new ShipColorPalette());
        appearance.ApplySurface(trailHull != null ? trailHull.surfaceCatalog : null, shipData.surface);
        appearance.ApplyPattern(trailHull != null ? trailHull.patternCatalog : null, shipData.pattern);
        WeaponController weaponController = shipInstance.GetComponent<WeaponController>();
        if (weaponController == null)
        {
            Debug.LogError(
                $"Cannot build weapons for '{shipInstance.name}': "
                + $"{nameof(WeaponController)} is missing.",
                shipInstance);
            return;
        }

        if (shipData.WeaponData == null)
            return;

        foreach (WeaponDataSer weaponData in shipData.WeaponData)
        {
            if (weaponData == null)
                continue;

            if (!TryResolveWeaponPrefab(
                    weaponData,
                    out GameObject weaponPrefab,
                    out _))
                continue;

            if (string.IsNullOrWhiteSpace(weaponData.contentId)
                && contentCatalog.TryGetWeaponByPrefab(weaponPrefab, out var canonical)) weaponData.contentId = canonical.Id;
            GameObject weaponInstance = _container.InstantiatePrefab(
                weaponPrefab,
                shipInstance.transform.position,
                Quaternion.identity,
                shipInstance.transform);

            foreach (var weapon in weaponInstance.GetComponentsInChildren<Weapon>(true))
                weapon.RunContentId = string.IsNullOrWhiteSpace(weaponData.contentId) ? "legacy:" + weaponData.ID : weaponData.contentId;
            weaponInstance.transform.localPosition = Vector3.zero;
            weaponInstance.transform.localRotation = Quaternion.identity;
        }
    }

    private bool TryResolveHullPrefab(
        SaveData shipData,
        out GameObject hullPrefab)
    {
        hullPrefab = null;
        if (shipData == null)
        {
            Debug.LogError("Cannot build player ship: save data is missing.", this);
            return false;
        }

        if (contentCatalog == null)
        {
            Debug.LogError("Cannot build player ship: HullCatalog is unavailable.", this);
            return false;
        }

        HullContentDefinition hull;
        if (!string.IsNullOrWhiteSpace(shipData.hullContentId))
        {
            if (!contentCatalog.TryGetHull(shipData.hullContentId, shipData.shipId, out hull)
                || hull.GameplayPrefab == null)
            {
                Debug.LogError(
                    $"Cannot build saved ship '{shipData.shipName}': hull content "
                    + $"'{shipData.hullContentId}' is not configured.",
                    this);
                return false;
            }

            shipData.hullContentId = hull.Id;
            hullPrefab = hull.GameplayPrefab;
            return true;
        }

        if (contentCatalog.TryGetHullByShipId(shipData.shipId, out hull)
            && hull.GameplayPrefab != null)
        {
            Debug.LogWarning(
                $"Saved ship '{shipData.shipName}' has no hull content id. "
                + "Resolve it by opening and saving the craft again.",
                this);
            shipData.hullContentId = hull.Id;
            hullPrefab = hull.GameplayPrefab;
            return true;
        }

        if (TryResolveLegacyHullPrefab(shipData.shipId, out hullPrefab))
        {
            Debug.LogWarning(
                $"Saved ship '{shipData.shipName}' has no hull content id. "
                + "It was created through the legacy compatibility path; save the craft again.",
                this);
            return true;
        }

        Debug.LogError(
            $"Cannot build saved ship '{shipData.shipName}': no unambiguous hull "
            + $"was found for legacy ship id {shipData.shipId}.",
            this);
        return false;
    }

    private bool TryResolveLegacyHullPrefab(int shipId, out GameObject hullPrefab)
    {
        hullPrefab = null;
        if (legacyShipPrefabs == null)
            return false;

        for (int i = 0; i < legacyShipPrefabs.Length; i++)
        {
            GameObject candidate = legacyShipPrefabs[i];
            if (candidate == null)
                continue;

            BodyData bodyData = candidate.GetComponentInChildren<BodyData>(true);
            if (bodyData != null && bodyData.ShipId == shipId)
            {
                hullPrefab = candidate;
                return true;
            }
        }

        if (shipId < 0 || shipId >= legacyShipPrefabs.Length)
            return false;

        hullPrefab = legacyShipPrefabs[shipId];
        return hullPrefab != null;
    }

    private bool TryResolveWeaponPrefab(
        WeaponDataSer weaponData,
        out GameObject weaponPrefab,
        out WeaponContentDefinition weaponContent)
    {
        weaponPrefab = null;
        weaponContent = null;

        if (!string.IsNullOrWhiteSpace(weaponData.contentId))
        {
            if (contentCatalog != null
                && contentCatalog.TryGetWeapon(weaponData.contentId, out WeaponContentDefinition weapon)
                && weapon.Prefab != null)
            {
                weaponPrefab = weapon.Prefab;
                weaponContent = weapon;
                return true;
            }

            Debug.LogError(
                $"Cannot build saved weapon: content id '{weaponData.contentId}' is not configured.",
                this);
            return false;
        }

        if (Weapons == null || weaponData.ID < 0 || weaponData.ID >= Weapons.Length)
        {
            Debug.LogError($"Cannot build saved weapon with legacy id {weaponData.ID}.", this);
            return false;
        }

        weaponPrefab = Weapons[weaponData.ID];
        return weaponPrefab != null;
    }

}
