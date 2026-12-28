using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Local presentation, started by the synchronized meteor flight.</summary>
public sealed class MeteorStrikeEffects : MonoBehaviour
{
    static readonly System.Collections.Generic.HashSet<MeteorStrikeEffects> activeEffects = new System.Collections.Generic.HashSet<MeteorStrikeEffects>();
    ParticleSystem fire, smoke, impactFire, impactSmoke;
    ParticleSystem embers, settledSmoke;
    Transform emitter;
    Transform landingRoot;
    Light emberLight;
    Material fireMaterial, smokeMaterial;
    bool emitting;
    ParticleSystem[] systems;
    ParticleSystemRenderer[] renderers;
    public ParticleSystem[] Systems => systems ??= new[] { fire, smoke, impactFire, impactSmoke, embers, settledSmoke };

    bool settledFragment;
    public static float RequiredViewDistance(Vector3 eye)
    {
        float distance = 0;
        foreach (var effect in activeEffects)
        {
            if (effect == null || effect.settledFragment || !effect.isActiveAndEnabled) continue;
            for (int i = 0; i < effect.Systems.Length; i++)
            {
                var system = effect.Systems[i];
                if (system == null || !system.gameObject.activeInHierarchy || (!system.isPlaying && system.particleCount == 0)) continue;
                var renderer = effect.renderers[i];
                if (!renderer.enabled) continue;
                var bounds = renderer.bounds;
                // Include live world-space particles after the flying sphere hides.
                // The emitter covers the first frame before particle bounds update.
                distance = Mathf.Max(distance, Vector3.Distance(eye, system.transform.position) + 10);
                distance = Mathf.Max(distance, Vector3.Distance(eye, bounds.center) + bounds.extents.magnitude + 10);
            }
        }
        return distance;
    }

    public void Initialize(float radius)
    {
        if (emitter != null) return;
        var shader = Resources.Load<Shader>("MeteorParticles");
        if (shader == null) { Debug.LogWarning("[Meteor] Particle shader is missing."); return; }
        radius = Mathf.Max(.5f, radius);
        fireMaterial = new Material(shader) { name = "Meteor flame particles" };
        fireMaterial.SetFloat("_Fire", 1);
        smokeMaterial = new Material(shader) { name = "Meteor smoke particles" };
        var root = new GameObject("Meteor fire and smoke");
        root.transform.position = transform.position;
        // Keep world-scale emitters even when the authored sphere is scaled up.
        root.transform.SetParent(transform, true);
        emitter = root.transform;
        var landing = new GameObject("Meteorite landing effects");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(landing, gameObject.scene);
        landingRoot = landing.transform;
        fire = Create("Flame trail", radius, .22f, .55f, radius * 1.8f, radius * 3.3f, fireMaterial, 650);
        smoke = Create("Smoke trail", radius * 1.1f, 2.2f, 4, radius * 2.8f, radius * 4.6f, smokeMaterial, 700);
        impactFire = Create("Impact flames", radius, .25f, .8f, radius * 2, radius * 5, fireMaterial, 100, landingRoot);
        impactSmoke = Create("Impact smoke", radius, 1.8f, 3.6f, radius * 3, radius * 6, smokeMaterial, 120, landingRoot);
        embers = Create("Meteorite small flames", .5f, .35f, .85f, .3f, .8f, fireMaterial, 60, landingRoot);
        settledSmoke = Create("Meteorite lingering smoke", .5f, 10, 14, .6f, 1.5f, smokeMaterial, 220, landingRoot);
        renderers = System.Array.ConvertAll(Systems, p => p.GetComponent<ParticleSystemRenderer>());
        activeEffects.Add(this);
        var glow = new GameObject("Meteorite ember glow");
        glow.transform.SetParent(landingRoot, false);
        emberLight = glow.AddComponent<Light>();
        emberLight.type = LightType.Point; emberLight.color = new Color(1, .27f, .055f);
        emberLight.renderMode = LightRenderMode.ForceVertex;
        emberLight.shadows = LightShadows.None; emberLight.enabled = false;
        ConfigureTrail(fire, .58f, radius * 4);
        ConfigureTrail(smoke, .16f, radius * 1.5f);
        ConfigureBurst(impactFire, radius * 9);
        ConfigureBurst(impactSmoke, radius * 5);
        var flames = new Gradient();
        flames.SetKeys(new[] {
            new GradientColorKey(new Color(4, 2.3f, .35f), 0),
            new GradientColorKey(new Color(3, .5f, .04f), .35f),
            new GradientColorKey(new Color(.8f, .06f, .01f), 1)
        }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.9f, .08f), new GradientAlphaKey(.65f, .4f), new GradientAlphaKey(0, 1) });
        var soot = new Gradient();
        soot.SetKeys(new[] {
            new GradientColorKey(new Color(.32f, .13f, .07f), 0),
            new GradientColorKey(new Color(.15f, .13f, .12f), .25f),
            new GradientColorKey(new Color(.075f, .07f, .065f), 1)
        }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.6f, .12f), new GradientAlphaKey(.3f, .65f), new GradientAlphaKey(0, 1) });
        foreach (var system in new[] { fire, impactFire, embers }) { var color = system.colorOverLifetime; color.enabled = true; color.color = flames; }
        foreach (var system in new[] { smoke, impactSmoke, settledSmoke })
        {
            var color = system.colorOverLifetime; color.enabled = true; color.color = soot;
            var velocity = system.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            velocity.y = new ParticleSystem.MinMaxCurve(radius * .4f, radius * 1.4f);
            velocity.x = new ParticleSystem.MinMaxCurve(-radius * .2f, radius * .2f);
            velocity.z = new ParticleSystem.MinMaxCurve(-radius * .2f, radius * .2f);
        }
    }

    ParticleSystem Create(string label, float radius, float lifeMin, float lifeMax, float sizeMin, float sizeMax, Material material, int limit, Transform parent = null)
    {
        var child = new GameObject(label);
        child.transform.SetParent(parent != null ? parent : emitter, false);
        var system = child.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.playOnAwake = false; main.loop = true; main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = 0; main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape; main.useUnscaledTime = true;
        main.maxParticles = limit; main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var shape = system.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = radius;
        var emission = system.emission; emission.rateOverTime = 0; emission.rateOverDistance = 0;
        var size = system.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .6f, 1, material == smokeMaterial ? 3 : .2f));
        var renderer = system.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        renderer.maxParticleSize = material == smokeMaterial ? .135f : .10f;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        return system;
    }

    static void ConfigureTrail(ParticleSystem system, float perMetre, float speed)
    {
        var emission = system.emission; emission.rateOverTime = 16; emission.rateOverDistance = perMetre;
        var main = system.main; main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .5f, speed);
        var shape = system.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 22;
    }
    static void ConfigureBurst(ParticleSystem system, float speed)
    {
        var main = system.main; main.loop = false; main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .4f, speed);
        var shape = system.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere;
        system.transform.localRotation = Quaternion.Euler(-90, 0, 0);
    }
    public void BeginFlight(Vector3 direction)
    {
        if (emitter == null || emitting) return;
        emitter.rotation = Quaternion.LookRotation(-direction.normalized);
        emitting = true; fire.Play(); smoke.Play();
    }
    public void StopTrail()
    {
        emitting = false;
        if (fire != null) fire.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        if (smoke != null) smoke.Stop(false, ParticleSystemStopBehavior.StopEmitting);
    }
    public void ResetTrail()
    {
        emitting = false;
        if (emitter == null) return;
        foreach (var system in Systems)
            system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (emberLight != null) emberLight.enabled = false;
    }
    public void SetStrikeSeed(uint seed)
    {
        var systems = Systems;
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] == null) continue;
            systems[i].useAutoRandomSeed = false;
            systems[i].randomSeed = 1u + (seed * 7919u + (uint)i * 104729u) % 2147483646u;
        }
    }

    public void WarmRemnant(float age)
    {
        // Restore an established plume on late join without replaying the blast.
        float seconds = Mathf.Clamp(age, 0, 14);
        foreach (var system in new[] { embers, settledSmoke })
        {
            if (system == null) continue;
            system.Simulate(seconds, false, true, true);
            system.Play(false);
        }
    }
    public void Impact(Vector3 contact, bool fragment = false)
    {
        StopTrail();
        if (emitter == null) return;
        landingRoot.position = contact + Vector3.up * .2f;
        foreach (var system in new[] { impactFire, impactSmoke })
        {
            system.transform.position = contact + Vector3.up * .2f;
            system.transform.rotation = Quaternion.Euler(-90, 0, 0);
            system.Play(false);
            system.Emit(fragment ? 12 : system == impactFire ? 32 : 38);
        }
    }

    public void LeaveRemnant(Bounds rock, bool fragment = false)
    {
        settledFragment = fragment;
        if (landingRoot == null) return;
        float radius = Mathf.Max(.5f, Mathf.Max(rock.extents.x, rock.extents.z));
        // Keep the big, brief burst at ground level; position the small persistent
        // effects separately around the visible upper surface of the actual rock.
        var position = new Vector3(rock.center.x, rock.max.y - rock.extents.y * .08f, rock.center.z);
        foreach (var system in new[] { embers, settledSmoke })
        {
            system.transform.position = position;
            system.transform.rotation = Quaternion.Euler(-90, 0, 0);
            var shape = system.shape; shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = radius * .5f; shape.angle = 18;
            var main = system.main;
            bool flame = system == embers;
            main.startSize = new ParticleSystem.MinMaxCurve(radius * (flame ? .07f : .16f), radius * (flame ? .16f : .35f));
            main.startSpeed = new ParticleSystem.MinMaxCurve(.2f, flame ? 1.2f : .6f);
            if (fragment && !flame) main.startLifetime = new ParticleSystem.MinMaxCurve(3, 5);
            var emission = system.emission;
            emission.rateOverTime = fragment ? (flame ? 3 : 2) : (flame ? 7 : 9);
            system.Play(false);
        }
        var velocity = settledSmoke.velocityOverLifetime;
        // A tall, slow-fading column marks the crash site above nearby hills.
        velocity.y = new ParticleSystem.MinMaxCurve(6, 9);
        velocity.x = new ParticleSystem.MinMaxCurve(-.2f, .2f); velocity.z = new ParticleSystem.MinMaxCurve(-.2f, .2f);
        if (fragment) { emberLight.enabled = false; return; }
        emberLight.range = Mathf.Max(8, radius * 5);
        emberLight.transform.position = rock.center + Vector3.up * (rock.extents.y + radius * .7f);
        emberLight.intensity = 2.5f;
        emberLight.enabled = true;
    }
    void OnDestroy()
    {
        activeEffects.Remove(this);
        if (landingRoot != null) { if (Application.isPlaying) Destroy(landingRoot.gameObject); else DestroyImmediate(landingRoot.gameObject); }
        foreach (var material in new[] { fireMaterial, smokeMaterial })
            if (material != null) { if (Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
    }
}
