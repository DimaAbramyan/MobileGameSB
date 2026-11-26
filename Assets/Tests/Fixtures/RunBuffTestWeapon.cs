#if UNITY_EDITOR
public sealed class RunBuffTestWeapon : Weapon
{
    protected override void Start() { }
    protected override bool Fire() => true;
}
#endif
