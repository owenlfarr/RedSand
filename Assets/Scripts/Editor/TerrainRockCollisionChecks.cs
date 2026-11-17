#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

public static class TerrainRockCollisionChecks
{
    static bool meshMatches(TerrainRockCollisions root) => root.GetComponentsInChildren<MeshCollider>().All(c=>c.GetComponent<MeshFilter>()?.sharedMesh==c.sharedMesh && c.GetComponent<MeshRenderer>()!=null);
    static int checks;
    static void Check(bool okay,string message){if(!okay)throw new Exception(message);checks++;}
    static void SweepRock(MeshCollider rock, CharacterController template, string context)
    {
        var actor = new GameObject("Collision sweep " + context);
        SceneManager.MoveGameObjectToScene(actor, rock.gameObject.scene);
        var motor = actor.AddComponent<CharacterController>();
        motor.enabled = false;
        motor.radius = template.radius;
        motor.height = template.height;
        motor.center = template.center;
        motor.skinWidth = template.skinWidth;
        motor.stepOffset = Mathf.Min(template.stepOffset, motor.height);
        motor.minMoveDistance = 0f;
        actor.transform.localScale = template.transform.lossyScale;
        Vector3 centerOffset = Vector3.Scale(motor.center, actor.transform.localScale);
        float radius = motor.radius * Mathf.Max(actor.transform.localScale.x, actor.transform.localScale.z);
        actor.transform.position = new Vector3(rock.bounds.min.x - radius - 2f, rock.bounds.center.y, rock.bounds.center.z) - centerOffset;
        motor.enabled = true;
        Physics.SyncTransforms();
        bool hit = false;
        // Use repeated swept moves, including a lunge-sized step, stopping on contact.
        for (int step = 0; step < 100 && !hit; step++)
            hit = (motor.Move(Vector3.right * (step == 0 ? 1.5f : .5f)) & CollisionFlags.Sides) != 0;
        Check(hit && actor.transform.position.x + centerOffset.x < rock.bounds.center.x,
            context + ": real controller dimensions blocked by rock");
        UnityEngine.Object.DestroyImmediate(actor);
    }

    public static void BakeMultiplayerNightOne()
    {
        var level = EditorSceneManager.OpenScene("Assets/Scenes/Night1_MultiplayerTest.unity");
        var generated = TerrainRockCollisions.Install(level);
        Check(generated.RockCount > 0 && generated.ColliderCount >= generated.RockCount,"baked Night 1 rocks and solid colliders");
        int rocks = generated.RockCount, colliders = generated.ColliderCount;
        EditorSceneManager.MarkSceneDirty(level);
        EditorSceneManager.SaveScene(level);
        level = EditorSceneManager.OpenScene(level.path);
        generated = TerrainRockCollisions.Install(level);
        Check(generated.RockCount == rocks && generated.ColliderCount == colliders,"saved setup survives scene reload without duplication");
        var mesh = generated.GetComponentInChildren<MeshCollider>();
        var renderer = mesh.GetComponent<Renderer>();
        generated.RefreshVisibility(mesh.bounds.center + Vector3.right * 10000);
        Check(!renderer.enabled && mesh.enabled,"saved distance bindings hide distant visuals and preserve collision");
        generated.RefreshVisibility(mesh.bounds.center);
        Check(renderer.enabled && mesh.enabled,"saved distance bindings restore nearby rock");
        File.WriteAllText("Logs/NightOneBakedRocks.txt", "PASS: " + rocks + " rocks, " + colliders + " solid colliders; serialized distance settings and reload verified.");
        new NetworkSceneIdentityBuildCheck().OnPreprocessBuild(null);
    }

    public static void Run()
    {
        Directory.CreateDirectory("Logs");
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        TerrainData data=null;
        try
        {
            data=new TerrainData { heightmapResolution=33, size=new Vector3(200,10,200) };
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MarsTerrainRocks/MarsTerrainBoulder.prefab");
            data.treePrototypes=new[]{new TreePrototype{prefab=prefab}};
            data.SetTreeInstances(new[]{new TreeInstance{position=new Vector3(.5f,0,.5f),rotation=.7f,widthScale=.15f,heightScale=.2f,color=Color.white,lightmapColor=Color.white,prototypeIndex=0}},false);
            var ground=Terrain.CreateTerrainGameObject(data);
            var terrain=ground.GetComponent<Terrain>();terrain.drawTreesAndFoliage=false;terrain.treeDistance=0;
            ground.GetComponent<TerrainCollider>().enabled=false;
            var collisions=TerrainRockCollisions.Install(scene);
            Check(collisions.RockCount==1&&collisions.ColliderCount==1,"one painted rock produces one solid collider");
            Check(TerrainRockCollisions.Install(scene)==collisions,"repeated scene setup cannot duplicate colliders");
            Check(collisions.GetComponentsInChildren<Renderer>().Length==1 && terrain.treeDistance==0,"explicit mesh replaces native rock rendering"); Check(meshMatches(collisions),"visible geometry exactly matches solid meshes"); TerrainRockCollisions.EnsureLoadedScenes(); Check(TerrainRockCollisions.Install(scene)==collisions,"initial-scene fallback is idempotent");
            var mesh=collisions.GetComponentInChildren<MeshCollider>();
            Check(!mesh.isTrigger&&mesh.enabled&&!mesh.convex,"painted rock is solid static mesh geometry");
            Check(Vector3.Distance(mesh.transform.position,new Vector3(100,0,100))<.001f,"painted position preserved");
            Check(Quaternion.Angle(mesh.transform.rotation,Quaternion.Euler(0,.7f*Mathf.Rad2Deg,0))<.01f,"painted rotation preserved");
            Check(Vector3.Distance(mesh.transform.localScale,new Vector3(.75f,1,.75f))<.001f,"painted width/height include prefab root scale");
            var visible=collisions.GetComponentInChildren<MeshRenderer>();
            collisions.RefreshVisibility(mesh.bounds.center + Vector3.right * 400f);
            Check(!visible.enabled && mesh.enabled,"distant rock hides while collision remains active");
            collisions.RefreshVisibility(mesh.bounds.center);
            Check(visible.enabled && mesh.enabled,"nearby rock reappears with collision intact");
            Physics.SyncTransforms();
            foreach(var radius in new[]{.4f,.8f})
            {
                var actor=new GameObject(radius==.4f?"Player motor":"Monster motor");
                actor.transform.position=new Vector3(mesh.bounds.min.x-3,mesh.bounds.center.y-1,mesh.bounds.center.z);
                var motor=actor.AddComponent<CharacterController>();motor.height=2;motor.radius=radius;motor.center=Vector3.up;motor.minMoveDistance=0;
                Physics.SyncTransforms();
                bool hit=false;
                // Stop on first contact: continuing to push a capsule into an
                // irregular boulder can legitimately slide it around the side.
                for(int step=0;step<100&&!hit;step++)hit=(motor.Move(Vector3.right*.5f)&CollisionFlags.Sides)!=0;
                Check(hit&&actor.transform.position.x<mesh.bounds.center.x,"actual "+actor.name+" cannot cross painted rock with terrain rendering/native tree colliders off");
                UnityEngine.Object.DestroyImmediate(actor);
            }
            typeof(TerrainRockCollisions).GetField("geometryVersion",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(collisions,0);
            var upgraded=TerrainRockCollisions.Install(scene);
            Check(upgraded!=collisions&&upgraded.RockCount==1,"older live collision setup is rebuilt on script reload");
            Check(meshMatches(upgraded)&&TerrainRockCollisions.Install(scene)==upgraded,"upgraded geometry matches rendering and stays idempotent");
            foreach(string name in new[]{"Night 1","Night1_MultiplayerTest","Night 2","Night 3","Night 4","Night 5"})
            {
                var level=EditorSceneManager.OpenScene("Assets/Scenes/"+name+".unity",OpenSceneMode.Additive);
                try {
                    var generated=TerrainRockCollisions.Install(level);
                    Check(generated.RockCount>0&&generated.ColliderCount>=generated.RockCount,name+": every painted rock has explicit collision");
                    Check(generated.GetComponentsInChildren<MeshCollider>().All(c=>c.sharedMesh!=null&&c.sharedMesh.isReadable&&!c.isTrigger),name+": all collider meshes valid/readable");
                    foreach (var surveyor in level.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<SurveyorMonster>(true)))
                        typeof(SurveyorMonster).GetMethod("CollisionMotor",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(surveyor,null);
                    var templates = level.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<CharacterController>(true)).ToList();
                    templates.Add(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/NetworkRealPlayer.prefab").GetComponent<CharacterController>());
                    // Isolate the real geometry so terrain, neighboring rocks, and actors cannot mask a failure.
                    foreach (var source in generated.GetComponentsInChildren<MeshCollider>().GroupBy(c=>c.sharedMesh).Select(g=>g.First()))
                    {
                        var probe = new GameObject("Isolated " + source.sharedMesh.name);
                        SceneManager.MoveGameObjectToScene(probe, scene);
                        probe.transform.position = new Vector3(1000,1000,1000);
                        probe.transform.rotation = source.transform.rotation;
                        probe.transform.localScale = source.transform.lossyScale;
                        var solid = probe.AddComponent<MeshCollider>(); solid.sharedMesh = source.sharedMesh;
                        foreach (var template in templates)
                            SweepRock(solid, template, name + "/" + template.name + "/" + source.sharedMesh.name);
                        UnityEngine.Object.DestroyImmediate(probe);
                    }
                } finally {EditorSceneManager.CloseScene(level,true);}
            }
            File.WriteAllText("Logs/TerrainRockCollisionResult.txt","PASS "+checks+" assertions: real player/monster CharacterController sweeps blocked by scaled/rotated painted rock, independent of native tree collision and rendering; all campaign nights have valid explicit rock collision.");
        }
        catch(Exception error){File.WriteAllText("Logs/TerrainRockCollisionResult.txt","FAIL "+error);throw;}
        finally{EditorSceneManager.CloseScene(scene,true);if(data!=null)UnityEngine.Object.DestroyImmediate(data);}
    }
}
#endif
