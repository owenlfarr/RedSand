using UnityEngine;

public enum FootstepSurfaceKind { Sand, Metal, Stone }

// Optional explicit override for floors whose object/material names are ambiguous.
public sealed class FootstepSurface : MonoBehaviour
{
    public FootstepSurfaceKind surface = FootstepSurfaceKind.Stone;
}
