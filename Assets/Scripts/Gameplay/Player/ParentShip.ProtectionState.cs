public partial class ParentShip
{
    [Zenject.InjectOptional] private GameSettings protectionGameSettings;
    // Keep separate from IsDamageInvulnerable: conversion abilities must still receive/heal damage.
    public bool HasFullDamageProtection => IsDamageInvulnerable || IsIntangible
        || protectionGameSettings != null && protectionGameSettings.IsGodModeOn
        || activeAbility is IShipFullDamageProtection protection && protection.IsProvidingFullDamageProtection;
}
