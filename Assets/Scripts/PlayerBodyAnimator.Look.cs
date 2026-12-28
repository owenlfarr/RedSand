using UnityEngine;

public partial class PlayerBodyAnimator
{
    // The astronaut uses a Generic rig. Resolve only the skeleton under the
    // active Animator, never the similarly named bones on the source model.
    readonly Transform[] lookBones = new Transform[7];
    readonly Quaternion[] clipRotations = new Quaternion[7];
    bool rigReady, poseApplied;
    float previousHeading, bodyLag, lookPitch, lookYaw, bend;

    void BindLookRig()
    {
        ResetLook();
        lookBones[0] = visualRoot.Find("Bip001/Bip001 Pelvis/Bip001 Spine");
        if (!lookBones[0]) return;
        lookBones[1] = lookBones[0].Find("Bip001 Spine1");
        if (!lookBones[1]) return;
        lookBones[2] = lookBones[1].Find("Bip001 Neck");
        if (!lookBones[2]) return;
        lookBones[3] = lookBones[2].Find("Bip001 Neck1");
        if (!lookBones[3]) return;
        lookBones[4] = lookBones[3].Find("Bip001 Head");
        lookBones[5] = lookBones[2].Find("Bip001 L Clavicle/Bip001 L UpperArm");
        lookBones[6] = lookBones[2].Find("Bip001 R Clavicle/Bip001 R UpperArm");
        rigReady = lookBones[4] != null;
    }

    void ResetLook()
    {
        RestoreClipPose();
        previousHeading = transform.eulerAngles.y;
        bodyLag = lookPitch = lookYaw = bend = 0f;
        rigReady = false;
    }

    // Restore before Unity samples the next clip, including culled frames,
    // transitions and clips without a key for every neck joint.
    void Update() => RestoreClipPose();

    void RestoreClipPose()
    {
        if (!poseApplied) return;
        for (int i = 0; i < lookBones.Length; i++)
            if (lookBones[i]) lookBones[i].localRotation = clipRotations[i];
        poseApplied = false;
    }

    void UpdateLookHeading(Vector2 move, bool suppressed)
    {
        float heading = transform.eulerAngles.y;
        float delta = Mathf.DeltaAngle(previousHeading,heading);
        previousHeading = heading;
        // Let the head lead a turn briefly. Keep foot direction close to the
        // locomotion clip during a run and discard teleport-sized corrections.
        if (!rigReady || suppressed || danceActive || Mathf.Abs(delta)>75f)
        {
            bodyLag = 0f;
            return;
        }
        float limit = Mathf.Lerp(20f,8f,move.magnitude);
        bodyLag = Mathf.Clamp(bodyLag * Mathf.Exp(-12f * Time.deltaTime) - delta, -limit, limit);
    }

    void ApplyLook(PlayerAnimationSnapshot state)
    {
        if (!rigReady) return;
        if (state.Suppressed)
        {
            lookPitch = lookYaw = bend = 0f;
            return;
        }
        // The root already carries network yaw. Counter the visual strafe
        // offset and read the existing owner-authored camera pitch.
        float pitch = Mathf.Clamp(player.GetCameraPitch(),-80f,80f);
        float weight = danceActive ? 0f : 1f;
        float reach = jumping ? .4f : state.Sprint && state.Move.sqrMagnitude>.01f ? .55f : 1f;
        float targetBend = pitch>0f
            ? 30f * Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(12f,80f,pitch))
            : pitch * .09f;
        float neck = Mathf.Clamp(pitch-targetBend*reach,-42f,39f);
        float headBlend = 1f-Mathf.Exp(-18f*Time.deltaTime);
        lookPitch = Mathf.Lerp(lookPitch,neck*weight,headBlend);
        lookYaw = Mathf.Lerp(lookYaw,Mathf.Clamp(-visualYaw-bodyLag,-46f,46f)*weight,headBlend);
        bend = Mathf.Lerp(bend,targetBend*reach*weight,1f-Mathf.Exp(-10f*Time.deltaTime));

        // Layer rotations over this frame's actual pose. The model's bone axes
        // differ from Unity axes, so pitch about the actor's right direction.
        for (int i=0; i<lookBones.Length; i++) if (lookBones[i]) clipRotations[i]=lookBones[i].localRotation;
        poseApplied = true;
        Vector3 right = Quaternion.AngleAxis(visualYaw+bodyLag,transform.up)*transform.right;
        RotateJoint(0,0f,bend*.42f,right);
        RotateJoint(1,lookYaw*.17f,bend*.58f,right);
        RotateJoint(2,lookYaw*.23f,lookPitch*.27f,transform.right);
        RotateJoint(3,lookYaw*.25f,lookPitch*.28f,transform.right);
        RotateJoint(4,lookYaw*.35f,lookPitch*.45f,transform.right);
        // Let the arms hang while leaning, retaining the clip's arm swing.
        for (int i=5; i<=6; i++)
            if (lookBones[i]) RotateJoint(i,0f,-bend*.8f,right);
    }

    void RotateJoint(int index,float yaw,float pitch,Vector3 axis)
    {
        var joint=lookBones[index];
        joint.rotation = Quaternion.AngleAxis(pitch,axis)*Quaternion.AngleAxis(yaw,transform.up)*joint.rotation;
    }
}
