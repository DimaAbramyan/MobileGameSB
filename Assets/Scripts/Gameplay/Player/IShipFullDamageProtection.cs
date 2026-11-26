/// <summary>Read-only notification of protection from all incoming damage; never bypasses the damage pipeline.</summary>
public interface IShipFullDamageProtection
{
    bool IsProvidingFullDamageProtection { get; }
}
