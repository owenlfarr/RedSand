using UnityEngine;

// The array order on the console is the stable channel ID on every peer.
public sealed class SecurityStation : MonoBehaviour
{
    public Transform lens;
    public Transform serviceBox;
    public string sector;
    public const float RepairReach = 3.8f;
    public bool InReach(Transform player) => player != null &&
        Vector3.Distance(player.position + Vector3.up, serviceBox.position) <= RepairReach;
}
