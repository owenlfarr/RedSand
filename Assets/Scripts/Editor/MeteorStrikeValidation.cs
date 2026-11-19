#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class MeteorStrikeValidation
{
    [MenuItem("Tools/Red Sand/Validate Meteor Strike")]
    public static void Validate()
    {
        var root = new GameObject("Temporary meteor strike validation");
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        try
        {
            var meteor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            meteor.transform.SetParent(root.transform);
            meteor.name = "Strike test meteor"; meteor.transform.position = new Vector3(8000, 80, 8000);
            meteor.transform.localScale = Vector3.one * 12;
            var rock = new GameObject("Meteorite"); rock.transform.SetParent(root.transform);
            rock.transform.position = new Vector3(8020, 4, 8000);
            rock.transform.rotation = Quaternion.Euler(0, 23, 0); rock.transform.localScale = new Vector3(1.4f, 1.2f, 1.6f);
            var stone = GameObject.CreatePrimitive(PrimitiveType.Cube); stone.transform.SetParent(rock.transform, false);
            stone.transform.localPosition = new Vector3(1, 2, 0); stone.transform.localScale = Vector3.one * 3;
            var rockRotation = rock.transform.rotation; var rockScale = rock.transform.localScale;
            var strike = meteor.AddComponent<MeteorStrike>();
            strike.meteorite = rock;
            // Ordinary MonoBehaviour Awake does not run in edit-mode validation.
            typeof(MeteorStrike).GetMethod("Awake", flags).Invoke(strike, null);
            if (strike.meteorite != rock || rock.activeSelf) throw new Exception("Authored Meteorite was not found and hidden before impact.");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform);
            floor.transform.position = new Vector3(8000, -1, 8000); floor.transform.localScale = new Vector3(100, 2, 100);
            var trigger = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trigger.transform.SetParent(root.transform);
            trigger.transform.position = new Vector3(8000, 40, 8000); trigger.GetComponent<Collider>().isTrigger = true;
            Physics.SyncTransforms();
            var contact = typeof(MeteorStrike).GetMethod("TryContact", flags);
            object[] args = { new Vector3(8000, 320, 8000), new Vector3(8000, -320, 8000), Vector3.one * 6, Vector3.zero, Vector3.zero };
            if (!(bool)contact.Invoke(strike, args)) throw new Exception("Strike missed the ground.");
            var end = (Vector3)args[3]; var ground = (Vector3)args[4];
            if (Mathf.Abs(end.y - 6.05f) > .1f || Mathf.Abs(ground.y) > .1f)
                throw new Exception("Strike did not stop with its full radius above ground, or hit a trigger/self.");
            floor.SetActive(false); Physics.SyncTransforms();
            if ((bool)contact.Invoke(strike, args)) throw new Exception("Strike invented a ground contact in empty space.");
            floor.SetActive(true);
            // A shallow, long-distance trajectory must stop on real ground even
            // when the aim coordinate sits above it, rather than ending in midair.
            var routeGround = GameObject.CreatePrimitive(PrimitiveType.Cube);
            routeGround.transform.SetParent(root.transform);
            routeGround.transform.position = new Vector3(2475, 91, 775);
            routeGround.transform.localScale = new Vector3(1200, 2, 1200);
            Physics.SyncTransforms();
            var sky = strike.spawnPosition;
            var aim = strike.targetPosition;
            var beyond = aim + (aim - sky).normalized * 2000;
            object[] route = { sky, beyond, Vector3.one * 6, Vector3.zero, Vector3.zero };
            if (!(bool)contact.Invoke(strike, route)) throw new Exception("Configured diagonal route missed real ground.");
            var landed = (Vector3)route[3];
            if (Mathf.Abs(landed.y - 98) > .2f || Vector3.Distance(landed, aim) < 1 || Vector3.Distance(landed, aim) > 120)
                throw new Exception("Diagonal route was forced to the aim coordinate instead of the ground.");
            var now = Time.unscaledTimeAsDouble;
            typeof(MeteorStrike).GetMethod("ApplyFlight", flags).Invoke(strike, new object[] { (Vector3)args[0], end, ground, now + 1, .5f });
            if (Vector3.Distance(meteor.transform.position, (Vector3)args[0]) > .001f) throw new Exception("Meteor did not teleport to the sky.");
            if (rock.activeSelf) throw new Exception("Meteorite appeared before impact.");
            typeof(MeteorStrike).GetField("began", flags).SetValue(strike, Time.unscaledTimeAsDouble - .25);
            typeof(MeteorStrike).GetMethod("TickFlight", flags).Invoke(strike, null);
            if (Vector3.Distance(meteor.transform.position, Vector3.Lerp((Vector3)args[0], end, .5f)) > 5)
                throw new Exception("Meteor did not descend along its flight path.");
            typeof(MeteorStrike).GetField("began", flags).SetValue(strike, now - 2);
            typeof(MeteorStrike).GetMethod("TickFlight", flags).Invoke(strike, null);
            var buried = (Vector3)typeof(MeteorStrike).GetField("buriedFinish", flags).GetValue(strike);
            if (Vector3.Distance(meteor.transform.position, buried) > .001f || (bool)typeof(MeteorStrike).GetField("flying", flags).GetValue(strike))
                throw new Exception("Completed strike failed to continue underground and stop.");
            var flightMesh = meteor.GetComponent<Renderer>();
            if (flightMesh.enabled || flightMesh.bounds.max.y > ground.y - strike.burialDepth + .1f)
                throw new Exception("Fiery sphere remains visible above ground after burial.");
            if (!rock.activeSelf || rock.transform.rotation != rockRotation || rock.transform.localScale != rockScale)
                throw new Exception("Landed Meteorite did not retain its authored appearance.");
            var rockBounds = stone.GetComponent<Renderer>().bounds;
            if (Mathf.Abs(rockBounds.center.x - ground.x) > .01f || Mathf.Abs(rockBounds.center.z - ground.z) > .01f || Mathf.Abs(rockBounds.min.y + rockBounds.size.y * .1f - ground.y) > .01f)
                throw new Exception("Offset-pivot Meteorite was not seated at the actual impact point.");
            typeof(MeteorStrike).GetMethod("TickFlight", flags).Invoke(strike, null);
            if (meteor.transform.position != buried) throw new Exception("Buried meteor moved after stopping.");
            var flightAudio = (AudioSource)typeof(MeteorStrike).GetField("flightAudio", flags).GetValue(strike);
            var impactAudio = (AudioSource)typeof(MeteorStrike).GetField("audioSource", flags).GetValue(strike);
            if (!flightAudio.loop || flightAudio.clip == null || flightAudio.volume >= impactAudio.volume * .3f || flightAudio.isPlaying)
                throw new Exception("Flight sound must loop quietly, then stop on impact.");
            var wind = new float[flightAudio.clip.samples]; flightAudio.clip.GetData(wind, 0);
            if (Mathf.Abs(wind[0] - wind[wind.Length - 1]) > .1f) throw new Exception("Flight audio has a discontinuous loop seam.");
            var clip = (AudioClip)typeof(MeteorStrike).GetField("impactClip", flags).GetValue(strike);
            var data = new float[clip.samples]; clip.GetData(data, 0);
            float peak = 0; foreach (float sample in data) { if (float.IsNaN(sample)) throw new Exception("Invalid impact audio."); peak = Mathf.Max(peak, Mathf.Abs(sample)); }
            if (peak < .5f || peak > 1 || clip.length < 1.9f) throw new Exception("Impact audio has an invalid level/duration.");
            var effects = meteor.GetComponent<MeteorStrikeEffects>();
            var before = (Bounds)typeof(MeteorStrike).GetMethod("MeteorBounds", flags).Invoke(strike, null);
            effects.BeginFlight(Vector3.down);
            int trailParticles = 0;
            foreach (var system in effects.Systems)
            {
                if (system.main.simulationSpace != ParticleSystemSimulationSpace.World) throw new Exception("Meteor trail is not in world space.");
                if (!system.name.EndsWith("trail")) continue;
                system.Simulate(.3f, false, false, true); trailParticles += system.particleCount;
            }
            if (trailParticles < 4) throw new Exception("Fire/smoke trail did not emit.");
            effects.Impact(ground);
            int burstParticles = 0;
            foreach (var system in effects.Systems)
                if (system.name.StartsWith("Impact")) burstParticles += system.particleCount;
            if (burstParticles < 50) throw new Exception("Meteor impact burst did not emit.");
            var anchor = effects.Systems[2].transform.position;
            meteor.transform.position += Vector3.down * 20;
            if (effects.Systems[2].transform.position != anchor) throw new Exception("Landing effects followed the meteor underground.");
            meteor.transform.position = buried;
            int persistentParticles = 0;
            foreach (var system in effects.Systems)
                if (system.name.StartsWith("Meteorite")) { system.Simulate(.5f, false, false, true); persistentParticles += system.particleCount; }
            if (persistentParticles < 4) throw new Exception("Landed rock has no lingering smoke or small flames.");
            var after = (Bounds)typeof(MeteorStrike).GetMethod("MeteorBounds", flags).Invoke(strike, null);
            if (Vector3.Distance(before.size, after.size) > .001f) throw new Exception("Particles changed the collision size of the meteor.");
            effects.ResetTrail();
            foreach (var system in effects.Systems)
                if (system.particleCount != 0) throw new Exception("Repeated strikes retain particles from a previous flight.");
            typeof(MeteorStrike).GetMethod("ApplyFlight", flags).Invoke(strike, new object[] { (Vector3)args[0], end, ground, Time.unscaledTimeAsDouble - 20, .5f });
            if (!rock.activeSelf || effects.Systems[2].particleCount != 0 || effects.Systems[3].particleCount != 0)
                throw new Exception("Late state replay failed to show the rock without an old explosion.");
            typeof(MeteorStrike).GetMethod("ApplyFlight", flags).Invoke(strike, new object[] { (Vector3)args[0], end, ground, Time.unscaledTimeAsDouble + 1, .5f });
            if (rock.activeSelf || !flightMesh.enabled || !meteor.GetComponent<Collider>().enabled)
                throw new Exception("Repeated strike failed to restore the flying meteor and hide the previous rock.");
            Debug.Log("METEOR_STRIKE_PASS: diagonal flight, swept ground contact, full underground run-out, hidden fiery sphere, offset-pivot Meteorite placement, late-state restore and repeat-strike reset.");
            Debug.Log("METEOR_PARTICLES_PASS: world-space trail, anchored impact burst, lingering smoke/small flames, unchanged collision bounds and quiet flight/loud impact audio.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
#endif
