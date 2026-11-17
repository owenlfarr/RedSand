#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

// Retarget through a temporary humanoid avatar, then bake back to the player's Generic rig.
// The production astronaut avatar and existing Generic locomotion clips stay unchanged.
[InitializeOnLoad]
public static class AstronautDanceSetup
{
    const string Source = "Assets/Animations/Snake Hip Hop Dance (2).fbx";
    const string Model = "Assets/Art/Models/astronaut skinned.fbx";
    const string Output = "Assets/Animations/Player/AstronautDance.anim";
    const string Controller = "Assets/New Animator Controller.controller";
    static AstronautDanceSetup() { EditorApplication.update += Requested; }
    static void Requested()
    {
        if (!File.Exists("Logs/DanceSetup.request") || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete("Logs/DanceSetup.request");
        try { Install(); } catch (Exception e) { File.WriteAllText("Logs/DanceSetupResult.txt", "FAIL: " + e); Debug.LogException(e); }
    }

    static Avatar CreateAvatar(GameObject model)
    {
        var mapping = new Dictionary<string, string> {
            {"Hips", "Pelvis"}, {"Spine", "Spine"}, {"Chest", "Spine1"}, {"Neck", "Neck"}, {"Head", "Head"},
            {"LeftUpperLeg", "L Thigh"}, {"LeftLowerLeg", "L Calf"}, {"LeftFoot", "L Foot"}, {"LeftToes", "L Toe0"},
            {"RightUpperLeg", "R Thigh"}, {"RightLowerLeg", "R Calf"}, {"RightFoot", "R Foot"}, {"RightToes", "R Toe0"},
            {"LeftShoulder", "L Clavicle"}, {"LeftUpperArm", "L UpperArm"}, {"LeftLowerArm", "L Forearm"}, {"LeftHand", "L Hand"},
            {"RightShoulder", "R Clavicle"}, {"RightUpperArm", "R UpperArm"}, {"RightLowerArm", "R Forearm"}, {"RightHand", "R Hand"}
        };
        var description = new HumanDescription {
            human = mapping.Select(pair => new HumanBone {humanName=pair.Key, boneName="Bip001 "+pair.Value, limit=new HumanLimit {useDefaultValues=true}}).ToArray(),
            skeleton = model.GetComponentsInChildren<Transform>().Select(t => new SkeletonBone {name=t.name, position=t.localPosition, rotation=t.localRotation, scale=t.localScale}).ToArray(),
            upperArmTwist=.5f, lowerArmTwist=.5f, upperLegTwist=.5f, lowerLegTwist=.5f, armStretch=.05f, legStretch=.05f
        };
        var avatar = AvatarBuilder.BuildHumanAvatar(model, description);
        if (!avatar.isValid || !avatar.isHuman) throw new Exception("Temporary astronaut humanoid mapping is invalid.");
        return avatar;
    }

    [MenuItem("Tools/Player Animations/Retarget and Validate Dance")]
    public static void Install()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(Source);
        if (importer.animationType != ModelImporterAnimationType.Human || importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) {
            importer.sourceAvatar=null;
            importer.animationType=ModelImporterAnimationType.Human;
            importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();
        }
        var sourceAvatar=AssetDatabase.LoadAllAssetsAtPath(Source).OfType<Avatar>().Single();
        var source=AssetDatabase.LoadAllAssetsAtPath(Source).OfType<AnimationClip>().First(c=>!c.name.StartsWith("__preview"));
        if (!sourceAvatar.isValid || !sourceAvatar.isHuman || !source.humanMotion || source.length<=0) throw new Exception("Dance source is not a valid Humanoid animation.");
        var model=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
        model.hideFlags=HideFlags.HideAndDontSave;
        Avatar avatar=null;
        PlayableGraph graph=default;
        try {
            avatar=CreateAvatar(model);
            var animator=model.GetComponent<Animator>();
            animator.runtimeAnimatorController=null; animator.avatar=avatar; animator.applyRootMotion=false; animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            var bones=model.GetComponentsInChildren<Transform>().Where(t=>t!=model.transform && t.name.StartsWith("Bip001")).ToArray();
            var rest= bones.Select(t=>t.localPosition).ToArray();
            var paths=bones.Select(t=>AnimationUtility.CalculateTransformPath(t,model.transform)).ToArray();
            var curves=bones.Select(t=>Enumerable.Range(0,7).Select(_=>new AnimationCurve()).ToArray()).ToArray();
            graph=PlayableGraph.Create("Bake astronaut dance");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var playable=AnimationClipPlayable.Create(graph,source);playable.SetApplyFootIK(false);
            AnimationPlayableOutput.Create(graph,"Pose",animator).SetSourcePlayable(playable);graph.Play();
            int frames=Mathf.CeilToInt(source.length*30);
            var previous=new Quaternion[bones.Length];
            for(int frame=0;frame<=frames;frame++) {
                float time=Mathf.Min(source.length,frame/30f);
                playable.SetTime(time);graph.Evaluate(0);
                for(int b=0;b<bones.Length;b++) {
                    Quaternion rotation=bones[b].localRotation;
                    if(frame>0 && Quaternion.Dot(previous[b],rotation)<0)rotation=new Quaternion(-rotation.x,-rotation.y,-rotation.z,-rotation.w);
                    previous[b]=rotation;
                    for(int axis=0;axis<4;axis++)curves[b][axis].AddKey(time,rotation[axis]);
                    // Retain retargeted hip height/bounce; pin horizontal motion to the model's rest location.
                    Vector3 position=bones[b].localPosition;
                    if(bones[b].name=="Bip001 Pelvis" || bones[b].name=="Bip001") {position.x=rest[b].x;position.z=rest[b].z;}
                    for(int axis=0;axis<3;axis++)curves[b][axis+4].AddKey(time,position[axis]);
                }
            }
            var clip=new AnimationClip {name="AstronautDance",frameRate=30};
            for(int b=0;b<bones.Length;b++)for(int axis=0;axis<7;axis++) {
                for(int k=0;k<curves[b][axis].length;k++)AnimationUtility.SetKeyLeftTangentMode(curves[b][axis],k,AnimationUtility.TangentMode.Linear);
                for(int k=0;k<curves[b][axis].length;k++)AnimationUtility.SetKeyRightTangentMode(curves[b][axis],k,AnimationUtility.TangentMode.Linear);
                clip.SetCurve(paths[b],typeof(Transform),(axis<4?"localRotation.":"localPosition.")+"xyzw"[axis<4?axis:axis-4],curves[b][axis]);
            }
            clip.EnsureQuaternionContinuity();
            var settings=AnimationUtility.GetAnimationClipSettings(clip);settings.loopTime=false;AnimationUtility.SetAnimationClipSettings(clip,settings);
            var saved=AssetDatabase.LoadAssetAtPath<AnimationClip>(Output);
            if(saved==null){AssetDatabase.CreateAsset(clip,Output);saved=clip;}else{EditorUtility.CopySerialized(clip,saved);UnityEngine.Object.DestroyImmediate(clip);EditorUtility.SetDirty(saved);}
            var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
            var dance=controller.layers[0].stateMachine.states.Single(s=>s.state.name=="Dance").state;
            dance.motion=saved;dance.iKOnFeet=false;EditorUtility.SetDirty(controller);AssetDatabase.SaveAssets();
        } finally { if(graph.IsValid())graph.Destroy();UnityEngine.Object.DestroyImmediate(model);if(avatar!=null)UnityEngine.Object.DestroyImmediate(avatar); }
        Validate();
    }

    static void Validate()
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/NetworkRealPlayer.prefab");
        var root=UnityEngine.Object.Instantiate(prefab);root.hideFlags=HideFlags.HideAndDontSave;
        var scene=EditorSceneManager.NewPreviewScene();
        SceneManager.MoveGameObjectToScene(root,scene);
        try {
            var animator=root.GetComponent<PlayerBodyAnimator>().bodyAnimator;
            if(animator.avatar==null || !animator.avatar.isValid || animator.avatar.isHuman)throw new Exception("Player must retain its valid Generic avatar.");
            var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(Output);
            var bindings=AnimationUtility.GetCurveBindings(clip);
            if(clip.humanMotion || bindings.Length==0)throw new Exception("Expected baked Generic dance curves.");
            foreach(var binding in bindings)if(animator.transform.Find(binding.path)==null)throw new Exception("Unbound dance bone: "+binding.path);
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;animator.applyRootMotion=false;animator.Rebind();
            var bones=animator.GetComponentsInChildren<Transform>();
            animator.Play("Base Layer.Locomotion",0,0);animator.Update(.1f);
            animator.SetTrigger("dance");animator.Update(.2f);animator.Update(.2f);
            if(!animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Dance"))throw new Exception("Trigger failed to enter Dance.");
            var first=bones.Select(b=>b.localRotation).ToArray();animator.Update(.7f);
            int moving=bones.Where((b,i)=>Quaternion.Angle(first[i],b.localRotation)>5).Count();
            if(moving<8)throw new Exception("Dance did not evaluate enough moving bones: "+moving);
            // Advance in normal frame steps to exercise the actual exit-time transition.
            for(int i=0;i<520;i++)animator.Update(1f/30);
            if(!animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Locomotion"))throw new Exception("Dance failed to return to Locomotion.");
            RenderPoses(animator,clip,scene);
            File.WriteAllText("Logs/DanceSetupResult.txt",$"PASS: source Humanoid avatar valid; baked Generic dance {clip.length:F3}s, {bindings.Length} bound curves; trigger enters Dance; {moving} bones rotate >5 degrees; exit returns to Locomotion; original Generic player avatar retained.");
        } finally {UnityEngine.Object.DestroyImmediate(root);EditorSceneManager.ClosePreviewScene(scene);}
    }

    static void RenderPoses(Animator animator,AnimationClip clip,Scene scene)
    {
        foreach(var camera in animator.transform.root.GetComponentsInChildren<Camera>(true))camera.enabled=false;
        var cameraObject=new GameObject("Dance preview",typeof(Camera));SceneManager.MoveGameObjectToScene(cameraObject,scene);
        var preview=cameraObject.GetComponent<Camera>();preview.scene=scene;preview.clearFlags=CameraClearFlags.SolidColor;preview.backgroundColor=new Color(.1f,.12f,.16f);preview.orthographic=true;
        var lightObject=new GameObject("Preview light",typeof(Light));SceneManager.MoveGameObjectToScene(lightObject,scene);
        var light=lightObject.GetComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.transform.rotation=Quaternion.Euler(35,-25,0);
        var sheet=new Texture2D(1600,600,TextureFormat.RGB24,false);var render=new RenderTexture(400,600,24);
        var previous=RenderTexture.active;
        try {
            for(int i=0;i<4;i++) {
                animator.Play("Base Layer.Dance",0,new[]{.05f,.22f,.45f,.7f}[i]);animator.Update(0);
                var renderers=animator.GetComponentsInChildren<SkinnedMeshRenderer>();
                foreach(var renderer in renderers)renderer.updateWhenOffscreen=true;
                Bounds bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
                preview.orthographicSize=Mathf.Max(1,bounds.extents.y*1.25f);preview.transform.position=bounds.center+new Vector3(2,1,5).normalized*6;preview.transform.LookAt(bounds.center);
                preview.targetTexture=render;preview.Render();RenderTexture.active=render;sheet.ReadPixels(new Rect(0,0,400,600),400*i,0);
            }
            sheet.Apply();File.WriteAllBytes("Logs/AstronautDance-poses.png",sheet.EncodeToPNG());
        } finally {RenderTexture.active=previous;preview.targetTexture=null;UnityEngine.Object.DestroyImmediate(render);UnityEngine.Object.DestroyImmediate(sheet);}
    }
}
#endif
