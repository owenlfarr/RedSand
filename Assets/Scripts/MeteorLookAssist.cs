using UnityEngine;

// Each owner decides locally whether to watch the shared meteor or take control.
public sealed class MeteorLookAssist
{
    public bool Cancelled { get; private set; }
    bool tracking;
    float yawVelocity, pitchVelocity;
    public void Begin() { Cancelled = tracking = false; yawVelocity = pitchVelocity = 0; }
    public bool TryGuide(Vector2 mouse, bool outside, Vector3 direction, ref float yaw, ref float pitch, float pitchLimit, float deltaTime)
    {
        if (Cancelled) return false;
        if (mouse.sqrMagnitude > .000001f) { Cancelled = true; return false; }
        if (!outside) { if (tracking) Cancelled = true; return false; }
        if (direction.sqrMagnitude < .01f || deltaTime <= 0) return false;
        tracking = true;
        float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float targetPitch = Mathf.Clamp(-Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg, -pitchLimit, pitchLimit);
        yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVelocity, .085f, 720, deltaTime);
        pitch = Mathf.SmoothDampAngle(pitch, targetPitch, ref pitchVelocity, .085f, 420, deltaTime);
        pitch = Mathf.Clamp(Mathf.DeltaAngle(0, pitch), -pitchLimit, pitchLimit);
        return true;
    }
}
