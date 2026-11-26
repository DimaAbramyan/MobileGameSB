using UnityEngine;

/// <summary>Isolated integration demonstration. Uses the existing player ship-change event.</summary>
public sealed class PixelTrailShipDemo : MonoBehaviour
{
    public PlayerController player;
    public ParentShip first, second;
    public SpriteRenderer firstVisual, secondVisual;
    public bool move = true;
    private float elapsed;
    private Vector3 origin;
    private void Start() { origin = player.transform.position; Select(first); }
    private void Update()
    {
        if (move)
        {
            elapsed += Time.deltaTime;
            player.transform.position = origin + new Vector3(Mathf.Sin(elapsed * 1.4f), Mathf.Sin(elapsed * .6f) * .18f);
            player.transform.rotation = Quaternion.Euler(0, 0, Mathf.Sin(elapsed) * 14);
        }
    }
    private void Select(ParentShip ship)
    {
        if (player.CurrentShip != null) player.CurrentShip.HideShip();
        firstVisual.enabled = ship == first; secondVisual.enabled = ship == second;
        ship.ShowShip(); player.ChangeShipData(ship);
    }
    [ContextMenu("Switch Ship (Keep Existing Trail)")]
    public void SwitchShip() => Select(player.CurrentShip == first ? second : first);
    [ContextMenu("Grant Invulnerability (0.5 seconds)")]
    public void GrantInvulnerability() => player.CurrentShip.SetDamageInvulnerableForSeconds(.5f);
    [ContextMenu("Phase (0.7 seconds)")]
    public void Phase() => player.CurrentShip.SetIntangibleForSeconds(.7f);
}
