using System.Collections.Generic;
using UnityEngine;

namespace Networking
{
    /// <summary>
    /// Adds a restrained menu idle to an astronaut's skeleton without moving its display anchor.
    /// </summary>
    public sealed class MenuAstronautIdle : MonoBehaviour
    {
        public float PhaseOffset { get; set; }
        public bool UseWavePose { get; set; }

        private SpriteRenderer passingShadow;
        private Sprite shadowSprite;
        private Texture2D shadowTexture;
        private Transform headBone;
        private Quaternion headBaseRotation;
        private float shadowPassTimer = -1f;
        private float nextShadowPassAt = -1f;
        private const float ShadowPassDuration = 2.4f;

        private struct BonePose
        {
            public Transform transform;
            public Quaternion rotation;
            public Vector3 axis;
            public float amplitude;
            public float phase;
        }

        private readonly List<BonePose> bones = new List<BonePose>();
        private bool initialized;

        private void LateUpdate()
        {
            if (!initialized) InitializeBones();

            if (Input.GetKeyDown(KeyCode.P))
            {
                shadowPassTimer = 0f;
                nextShadowPassAt = Time.time + Random.Range(14f, 28f);
            }

            if (nextShadowPassAt < 0f)
            {
                nextShadowPassAt = Time.time + Random.Range(7f, 15f);
            }
            else if (shadowPassTimer < 0f && Time.time >= nextShadowPassAt)
            {
                shadowPassTimer = 0f;
                nextShadowPassAt = Time.time + Random.Range(14f, 28f);
            }

            UpdatePassingShadow();

            float t = Time.time * 1.15f + PhaseOffset;
            for (int i = 0; i < bones.Count; i++)
            {
                BonePose bone = bones[i];
                if (bone.transform == null) continue;
                float angle = Mathf.Sin(t + bone.phase) * bone.amplitude;
                bone.transform.localRotation = bone.rotation * Quaternion.AngleAxis(angle, bone.axis);
            }

            UpdateHeadTracking();
        }

        private void InitializeBones()
        {
            initialized = true;
            Animator animator = FindHumanoidAnimator();
            if (UseWavePose) ApplyWavePose(animator);
            if (animator != null)
            {
                AddBone(animator, HumanBodyBones.Spine, Vector3.right, 1.5f, 0f);
                AddBone(animator, HumanBodyBones.Chest, Vector3.forward, 2.0f, 0.45f);
                AddBone(animator, HumanBodyBones.Head, Vector3.right, 2.5f, 1.1f);
                AddBone(animator, HumanBodyBones.LeftUpperArm, Vector3.forward, 5.5f, 0.2f);
                AddBone(animator, HumanBodyBones.RightUpperArm, Vector3.forward, 5.5f, Mathf.PI + 0.2f);
                AddBone(animator, HumanBodyBones.LeftLowerArm, Vector3.forward, 3.0f, 0.8f);
                AddBone(animator, HumanBodyBones.RightLowerArm, Vector3.forward, 3.0f, Mathf.PI + 0.8f);
                AddBone(animator, HumanBodyBones.LeftUpperLeg, Vector3.right, 1.5f, Mathf.PI);
                AddBone(animator, HumanBodyBones.RightUpperLeg, Vector3.right, 1.5f, 0f);
                return;
            }

            // Keep the menu animation working for imported rigs whose Avatar is not marked humanoid.
            AddNamedBone("Bip001 Spine", Vector3.right, 1.5f, 0f);
            AddNamedBone("Bip001 Spine1", Vector3.forward, 2.0f, 0.45f);
            AddNamedBone("Bip001 Head", Vector3.right, 2.5f, 1.1f);
            AddNamedBone("Bip001 L UpperArm", Vector3.forward, 5.5f, 0.2f);
            AddNamedBone("Bip001 R UpperArm", Vector3.forward, 5.5f, Mathf.PI + 0.2f);
            AddNamedBone("Bip001 L Forearm", Vector3.forward, 3.0f, 0.8f);
            AddNamedBone("Bip001 R Forearm", Vector3.forward, 3.0f, Mathf.PI + 0.8f);
            AddNamedBone("Bip001 L Thigh", Vector3.right, 1.5f, Mathf.PI);
            AddNamedBone("Bip001 R Thigh", Vector3.right, 1.5f, 0f);
        }

        private void ApplyWavePose(Animator animator)
        {
            var rig = animator == null ? GetComponentsInChildren<Transform>(true) : null;
            Transform Joint(HumanBodyBones bone, string name)
            {
                if (animator != null) return animator.GetBoneTransform(bone);
                foreach (var child in rig)
                    if (child.name == name) return child;
                return null;
            }

            var leftArm = Joint(HumanBodyBones.LeftUpperArm, "Bip001 L UpperArm");
            var rightArm = Joint(HumanBodyBones.RightUpperArm, "Bip001 R UpperArm");
            var hips = Joint(HumanBodyBones.Hips, "Bip001 Pelvis");
            var head = Joint(HumanBodyBones.Head, "Bip001 Head");
            if (leftArm == null || rightArm == null || hips == null || head == null) return;

            Vector3 right = (rightArm.position - leftArm.position).normalized;
            Vector3 forward = Vector3.Cross(right, head.position - hips.position).normalized;
            Vector3 up = Vector3.Cross(forward, right);

            var rightElbow = Joint(HumanBodyBones.RightLowerArm, "Bip001 R Forearm");
            AimJoint(rightArm, rightElbow, right + up * .32f + forward * .2f);
            AimJoint(rightElbow, Joint(HumanBodyBones.RightHand, "Bip001 R Hand"), up + right * .16f + forward * .15f);

            var leftElbow = Joint(HumanBodyBones.LeftLowerArm, "Bip001 L Forearm");
            AimJoint(leftArm, leftElbow, -right * .45f - up + forward * .1f);
            AimJoint(leftElbow, Joint(HumanBodyBones.LeftHand, "Bip001 L Hand"), -up * .8f - right * .25f + forward * .3f);

            var leftKnee = Joint(HumanBodyBones.LeftLowerLeg, "Bip001 L Calf");
            AimJoint(Joint(HumanBodyBones.LeftUpperLeg, "Bip001 L Thigh"), leftKnee, forward * .8f - up - right * .18f);
            AimJoint(leftKnee, Joint(HumanBodyBones.LeftFoot, "Bip001 L Foot"), -up * .65f - forward * .75f);

            var rightKnee = Joint(HumanBodyBones.RightLowerLeg, "Bip001 R Calf");
            AimJoint(Joint(HumanBodyBones.RightUpperLeg, "Bip001 R Thigh"), rightKnee, -up + right * .2f);
            AimJoint(rightKnee, Joint(HumanBodyBones.RightFoot, "Bip001 R Foot"), -up - forward * .2f);
        }

        private static void AimJoint(Transform joint, Transform child, Vector3 direction)
        {
            if (joint == null || child == null) return;
            joint.rotation = Quaternion.FromToRotation(child.position - joint.position, direction) * joint.rotation;
        }

        private Animator FindHumanoidAnimator()
        {
            Animator[] animators = GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                if (animators[i] != null && animators[i].isHuman)
                {
                    return animators[i];
                }
            }

            return null;
        }

        private void AddBone(Animator animator, HumanBodyBones bone, Vector3 axis, float amplitude, float phase)
        {
            Transform target = animator.GetBoneTransform(bone);
            if (target == null) return;
            if (bone == HumanBodyBones.Head)
            {
                headBone = target;
                headBaseRotation = target.localRotation;
            }
            bones.Add(new BonePose { transform = target, rotation = target.localRotation, axis = axis, amplitude = amplitude, phase = phase });
        }

        private void AddNamedBone(string boneName, Vector3 axis, float amplitude, float phase)
        {
            Transform[] transforms = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i].name != boneName) continue;
                if (boneName == "Bip001 Head")
                {
                    headBone = transforms[i];
                    headBaseRotation = transforms[i].localRotation;
                }
                bones.Add(new BonePose { transform = transforms[i], rotation = transforms[i].localRotation, axis = axis, amplitude = amplitude, phase = phase });
                return;
            }
        }

        private void UpdateHeadTracking()
        {
            if (headBone == null || Camera.main == null) return;

            Vector3 localDirection = headBone.parent.InverseTransformDirection(Camera.main.transform.position - headBone.position).normalized;
            float yaw = Mathf.Clamp(Mathf.Atan2(localDirection.x, localDirection.z) * Mathf.Rad2Deg, -22f, 22f);
            float pitch = Mathf.Clamp(-Mathf.Asin(localDirection.y) * Mathf.Rad2Deg, -12f, 12f);
            Quaternion targetRotation = headBaseRotation * Quaternion.Euler(pitch * 0.28f, yaw * 0.28f, 0f);
            headBone.localRotation = Quaternion.Slerp(headBone.localRotation, targetRotation, Time.deltaTime * 1.2f);
        }

        private void UpdatePassingShadow()
        {
            if (passingShadow == null)
            {
                GameObject shadowObject = new GameObject("MenuPassingShadow");
                shadowObject.transform.SetParent(transform, false);
                passingShadow = shadowObject.AddComponent<SpriteRenderer>();
                passingShadow.sortingOrder = 20;

                shadowTexture = new Texture2D(32, 64, TextureFormat.RGBA32, false);
                shadowTexture.name = "MenuShadowTexture";
                shadowTexture.filterMode = FilterMode.Bilinear;
                for (int y = 0; y < shadowTexture.height; y++)
                {
                    for (int x = 0; x < shadowTexture.width; x++)
                    {
                        float nx = (x + 0.5f) / shadowTexture.width * 2f - 1f;
                        float ny = (y + 0.5f) / shadowTexture.height * 2f - 1f;
                        float torso = Mathf.Clamp01(1f - (nx * nx / 0.42f + Mathf.Pow((ny + 0.12f) / 0.72f, 2f)));
                        float head = Mathf.Clamp01(1f - (nx * nx / 0.22f + Mathf.Pow((ny - 0.72f) / 0.22f, 2f)));
                        float silhouette = Mathf.Max(torso, head);
                        shadowTexture.SetPixel(x, y, new Color(0f, 0f, 0f, silhouette * silhouette * 0.42f));
                    }
                }
                shadowTexture.Apply();
                shadowSprite = Sprite.Create(shadowTexture, new Rect(0, 0, 32, 64), new Vector2(0.5f, 0.5f), 32f);
                passingShadow.sprite = shadowSprite;
                passingShadow.color = new Color(0.02f, 0.005f, 0.005f, 0.75f);
                passingShadow.transform.localScale = new Vector3(1.2f, 2.8f, 1f);
                passingShadow.gameObject.SetActive(false);
            }

            if (shadowPassTimer < 0f)
            {
                if (passingShadow.gameObject.activeSelf) passingShadow.gameObject.SetActive(false);
                return;
            }

            shadowPassTimer += Time.deltaTime;
            if (shadowPassTimer >= ShadowPassDuration)
            {
                shadowPassTimer = -1f;
                passingShadow.gameObject.SetActive(false);
                return;
            }

            if (!passingShadow.gameObject.activeSelf) passingShadow.gameObject.SetActive(true);

            float progress = shadowPassTimer / ShadowPassDuration;
            float travel = Mathf.SmoothStep(-3.2f, 3.2f, progress);
            float verticalDrift = Mathf.Sin(progress * Mathf.PI * 2f + PhaseOffset) * 0.22f;
            float width = 0.85f + Mathf.Sin(progress * Mathf.PI * 3f + PhaseOffset) * 0.18f;
            float height = 2.5f + Mathf.Sin(progress * Mathf.PI * 2f + PhaseOffset * 1.3f) * 0.25f;
            passingShadow.transform.localPosition = new Vector3(travel, 0.95f + verticalDrift, -0.35f);
            passingShadow.transform.localScale = new Vector3(width, height, 1f);
            passingShadow.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(progress * Mathf.PI * 4f + PhaseOffset) * 7f);

            Color color = passingShadow.color;
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Min(progress * 5f, (1f - progress) * 5f));
            color.a = 0.78f * fade;
            passingShadow.color = color;
        }

        private void OnDestroy()
        {
            if (shadowSprite != null)
            {
                Destroy(shadowSprite);
            }
            if (shadowTexture != null)
            {
                Destroy(shadowTexture);
            }
        }
    }
}
