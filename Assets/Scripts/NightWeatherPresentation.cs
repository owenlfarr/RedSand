using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

internal sealed class NightWeatherPresentation : IDisposable
{
    private readonly GameObject root;
    private readonly Mesh mesh;
    private readonly Material material;
    private readonly Mesh vortexBounds;
    private readonly Material vortexMaterial;
    private readonly MeshRenderer vortexRenderer;
    private readonly TMP_Text heading, detail, phase, timer;
    private readonly Image tint;
    private readonly Image accentBar, progressBar;
    private int displayedSeconds = -1;
    private readonly AudioSource wind, thunder;
    private readonly Light darkFlash;
    private AudioClip windClip, thunderClip;
    private NightWeather windKind;
    private readonly GameObject meteorRoot;
    private readonly List<(ShowerImpact Impact, MeteorStrike Strike)> shower = new();
    private int thunderBeat = -1;
    private readonly List<Vector3> vertices = new List<Vector3>(5600);
    private readonly List<Color> colors = new List<Color>(5600);
    private readonly List<Vector2> uv = new List<Vector2>(5600);
    private readonly List<int> triangles = new List<int>(8400);
    private readonly float[] noise = new float[2600];
    private Vector3 cameraPosition, right, up;
    private int loadedSeed;
    private static readonly Color32 Ink = new Color32(240, 226, 205, 255);
    private static readonly Color32 SecondaryInk = new Color32(195, 178, 164, 255);

    internal NightWeatherPresentation(Transform owner)
    {
        root = new GameObject("Night weather");
        root.transform.SetParent(owner, false);
        meteorRoot = new GameObject("Meteor shower debris");
        meteorRoot.transform.SetParent(owner, false);
        var world = new GameObject("Weather particles", typeof(MeshFilter), typeof(MeshRenderer));
        world.transform.SetParent(root.transform, false);
        // Particle coordinates are sampled in world space.
        world.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        mesh = new Mesh { name = "Weather particles" };
        mesh.MarkDynamic();
        world.GetComponent<MeshFilter>().sharedMesh = mesh;
        material = new Material(Resources.Load<Shader>("RedSandWeather"));
        var renderer = world.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var volume = new GameObject("Convective dust vortex", typeof(MeshFilter), typeof(MeshRenderer));
        volume.transform.SetParent(root.transform, false);
        volume.transform.localScale = new Vector3(84, 70, 84);
        vortexBounds = CreateVortexBounds();
        volume.GetComponent<MeshFilter>().sharedMesh = vortexBounds;
        vortexMaterial = new Material(Resources.Load<Shader>("RedSandDustVortex"));
        vortexRenderer = volume.GetComponent<MeshRenderer>();
        vortexRenderer.sharedMaterial = vortexMaterial;
        vortexRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        vortexRenderer.receiveShadows = false;
        vortexRenderer.enabled = false;

        var canvas = new GameObject("Weather forecast", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvas.transform.SetParent(root.transform, false);
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.GetComponent<Canvas>().sortingOrder = 45;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        tint = new GameObject("Local weather haze", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        tint.transform.SetParent(canvas.transform, false);
        tint.rectTransform.anchorMin = Vector2.zero;
        tint.rectTransform.anchorMax = Vector2.one;
        tint.rectTransform.offsetMin = tint.rectTransform.offsetMax = Vector2.zero;
        tint.raycastTarget = false;
        var card = Plate(canvas.transform, "Weather warning", new Vector2(558, 86), Vector2.zero,
            new Color32(15, 13, 16, 247));
        card.rectTransform.anchorMin = card.rectTransform.anchorMax = new Vector2(.5f, 1);
        card.rectTransform.anchoredPosition = new Vector2(0, -71);
        Plate(card.transform, "Inset", new Vector2(556, 84), Vector2.zero, new Color32(30, 24, 25, 245));
        accentBar = Plate(card.transform, "Weather accent", new Vector2(4, 84), new Vector2(-276, 0), Color.white);
        Plate(card.transform, "Timing panel", new Vector2(112, 84), new Vector2(222, 0), new Color32(21, 18, 21, 255));
        Plate(card.transform, "Timing divider", new Vector2(1, 63), new Vector2(166, 0), new Color32(76, 62, 58, 255));
        var track = Plate(card.transform, "Time remaining track", new Vector2(552, 2), new Vector2(2, -42),
            new Color32(71, 55, 52, 255));
        progressBar = Plate(track.transform, "Time remaining", new Vector2(552, 2), Vector2.zero, Color.white);
        progressBar.rectTransform.anchorMin = Vector2.zero;
        progressBar.rectTransform.anchorMax = Vector2.one;
        progressBar.rectTransform.offsetMin = progressBar.rectTransform.offsetMax = Vector2.zero;

        var font = FindHudFont();
        heading = Label(card.transform, font, 23, new Vector2(-43, 12), 422, Ink, TextAlignmentOptions.MidlineLeft);
        detail = Label(card.transform, font, 14, new Vector2(-43, -16), 422, SecondaryInk, TextAlignmentOptions.MidlineLeft);
        phase = Label(card.transform, font, 12, new Vector2(222, 17), 100, Ink, TextAlignmentOptions.Center);
        phase.characterSpacing = 2f;
        timer = Label(card.transform, font, 26, new Vector2(222, -8), 100, Ink, TextAlignmentOptions.Center);
        wind = root.AddComponent<AudioSource>();
        thunder = root.AddComponent<AudioSource>();
        thunder.playOnAwake = false;
        thunder.priority = 15;
        wind.loop = true;
        wind.priority = 56;
        wind.playOnAwake = false;
        wind.spatialBlend = 0;
        darkFlash = new GameObject("Weather light").AddComponent<Light>();
        darkFlash.transform.SetParent(root.transform, false);
        darkFlash.type = LightType.Point;
        darkFlash.shadows = LightShadows.None;
        darkFlash.renderMode = LightRenderMode.ForcePixel;
        darkFlash.enabled = false;
        Hide();
    }

    private static TMP_FontAsset FindHudFont()
    {
        foreach (var label in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (label.font != null && label.font.name == "SpaceMono-Bold SDF") return label.font;
        return TMP_Settings.defaultFontAsset;
    }

    private static Image Plate(Transform parent, string name, Vector2 size, Vector2 position, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.sizeDelta = size;
        image.rectTransform.anchoredPosition = position;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text Label(Transform parent, TMP_FontAsset font, float size, Vector2 position,
        float width, Color color, TextAlignmentOptions alignment)
    {
        var label = new GameObject("Forecast", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(parent, false);
        label.rectTransform.sizeDelta = new Vector2(width, Mathf.Max(30f, size * 1.9f));
        label.rectTransform.anchoredPosition = position;
        label.font = font;
        label.alignment = alignment;
        label.fontSize = size;
        label.color = color;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.raycastTarget = false;
        return label;
    }

    internal void Draw(NightTimeManager night, WeatherSnapshot state, double now, PlayerController player, Action collect)
    {
        var camera = player != null && player.playerCamera != null
            ? player.playerCamera.GetComponent<Camera>() : Camera.main;
        bool outside = NightTimeManager.WeatherExposed(player);
        Light flashlight = outside && player.TryGetComponent<OxygenSystem>(out var oxygen) ? oxygen.WeatherFlashlight : null;
        DrawFrame(state, now, camera, outside, flashlight, player);
        if (outside && state.Kind == NightWeather.MeteorShower && !state.SampleTaken &&
            night.TryGetSampleImpact(out var impact) && now >= impact.LandsAt &&
            Vector3.Distance(player.transform.position, impact.Point) <= 4f)
        {
            detail.text = "[F] Recover sample  /  +1 plasma";
            detail.color = phase.color;
            if (Input.GetKeyDown(KeyCode.F)) collect();
        }
    }

    internal void DrawFrame(WeatherSnapshot state, double now, Camera camera, bool outside, Light flashlight = null, PlayerController listener = null)
    {
        root.SetActive(true);
        if (loadedSeed != state.Seed)
        {
            thunderBeat = -1;
            loadedSeed = state.Seed;
            var random = new System.Random(state.Seed);
            for (int i = 0; i < noise.Length; i++) noise[i] = (float)random.NextDouble();
        }

        float elapsed = (float)(now - state.StartsAt);
        (string name, string advice, Color32 accent) = state.Kind switch
        {
            NightWeather.DustFront => ("ROLLING DUST FRONT", "Low visibility. Stay near cover.", new Color32(255, 147, 91, 255)),
            NightWeather.StaticStorm => ("STATIC STORM", "Locator interference. Verify echoes.", new Color32(126, 212, 255, 255)),
            NightWeather.Crosswind => ("CROSSWIND", "Strong gusts. Use sheltered routes.", new Color32(215, 213, 190, 255)),
            NightWeather.MeteorShower => ("METEOR SHOWER", state.SampleTaken ? "Sample recovered." :
                "Watch for impacts and glowing debris.", new Color32(255, 174, 96, 255)),
            _ => ("CONVECTIVE DUST VORTEX", "Seek shelter. Stay clear of the funnel.", new Color32(255, 168, 125, 255))
        };
        bool incoming = elapsed < 0;
        float remaining = incoming ? -elapsed : (float)(state.EndsAt - now);
        float duration = incoming ? NightTimeManager.WeatherWarningSeconds : (float)(state.EndsAt - state.StartsAt);
        heading.text = name;
        detail.text = advice;
        detail.color = SecondaryInk;
        phase.text = incoming ? "INCOMING" : "ACTIVE";
        phase.color = accent;
        int seconds = Mathf.Max(0, Mathf.CeilToInt(remaining));
        if (displayedSeconds != seconds)
        {
            displayedSeconds = seconds;
            timer.text = $"0:{seconds:00}";
        }
        accentBar.color = progressBar.color = accent;
        progressBar.rectTransform.anchorMax = new Vector2(
            Mathf.Clamp01(remaining / Mathf.Max(.01f, duration)), 1f);
        vertices.Clear(); colors.Clear(); uv.Clear(); triangles.Clear();
        tint.color = Color.clear;
        darkFlash.enabled = false;
        vortexRenderer.enabled = false;
        if (elapsed >= 0 && camera != null)
        {
            cameraPosition = camera.transform.position;
            right = camera.transform.right;
            up = camera.transform.up;
            Vector3 center = NightTimeManager.WeatherGround(state.Center(now));
            switch (state.Kind)
            {
                case NightWeather.DustFront: Dust(state, center, elapsed, outside); break;
                case NightWeather.StaticStorm: Static(state, elapsed, outside, listener); break;
                case NightWeather.Crosswind: Crosswind(state, elapsed, outside); break;
                case NightWeather.Tornado: Funnel(center, elapsed, camera, flashlight); break;
            }
            if (flashlight != null && flashlight.isActiveAndEnabled) LightAirborneParticles(flashlight);
            if (!outside) darkFlash.enabled = false;
        }
        if (Application.isPlaying) UpdateWind(state.Kind, elapsed >= 0, outside, elapsed);
        material.SetFloat("_ParticleMode", state.Kind == NightWeather.StaticStorm ? 2f :
            state.Kind == NightWeather.DustFront || state.Kind == NightWeather.Crosswind ? 1f : 0f);
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
    }

    private void LightAirborneParticles(Light flashlight)
    {
        Vector3 direction = flashlight.transform.forward;
        Vector3 origin = flashlight.transform.position;
        float reach = Mathf.Min(flashlight.range, 60f);
        if (Physics.Raycast(origin, direction, out var wall, reach, flashlight.cullingMask,
            QueryTriggerInteraction.Ignore)) reach = wall.distance;
        if (reach < 1.5f) return;
        float spread = Mathf.Tan(flashlight.spotAngle * .5f * Mathf.Deg2Rad);
        Color lit = Color.Lerp(flashlight.color, new Color(1f, .78f, .48f), .23f);

        // Illuminate the moving particles inside the unobstructed flashlight cone.
        for (int i = 0; i < vertices.Count; i += 4)
        {
            var center = (vertices[i] + vertices[i + 2]) * .5f - origin;
            float depth = Vector3.Dot(center, direction);
            if (depth <= 0 || depth > reach) continue;
            float radius = Mathf.Max(.1f, depth * spread);
            float amount = 1 - Mathf.Clamp01((center - direction * depth).magnitude / radius);
            for (int j = 0; j < 4; j++)
            {
                var old = colors[i + j];
                var highlight = Color.Lerp(old, lit, amount * .8f);
                highlight.a = old.a * (1f + amount * .35f);
                colors[i + j] = highlight;
            }
        }

    }

    private void LightWeather(Vector3 position, Color color, float intensity, float range)
    {
        if (intensity <= 0 || darkFlash.enabled && darkFlash.intensity >= intensity) return;
        darkFlash.transform.position = position;
        darkFlash.color = color;
        darkFlash.intensity = intensity;
        darkFlash.range = range;
        darkFlash.enabled = true;
    }

    private void Dust(WeatherSnapshot state, Vector3 center, float t, bool outside)
    {
        if (!outside) return;
        Vector3 direction = Vector3.ProjectOnPlane(state.End - state.Start, Vector3.up).normalized;
        float density = 1f - Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(-15f, 50f, Vector3.Dot(cameraPosition - center, direction)));
        if (density < .01f) return;
        GroundGusts(direction, t, density, true);
    }

    internal static Vector3 StrikeGround(WeatherSnapshot state, float x, float z)
    {
        // Campaign storms carry the map corners; the editor range supplies a nearby focal point.
        Vector3 point = state.Start == state.End
            ? state.Start + new Vector3((x - .5f) * 80f, 0, (z - .5f) * 80f)
            : new Vector3(Mathf.Lerp(state.Start.x, state.End.x, x), 0, Mathf.Lerp(state.Start.z, state.End.z, z));
        return NightTimeManager.WeatherGround(point);
    }

    private void Static(WeatherSnapshot state, float t, bool outside, PlayerController listener)
    {
        const float period = 3.6f, descent = .37f;
        int beat = Mathf.FloorToInt(t / period);
        float age = t - beat * period - (.15f + N(beat, 4) * .85f);
        if (age < 0) return;
        int id = beat * 31;
        // Spread strikes around the shared crew focus instead of scattering them
        // over kilometres of terrain beyond the 150 m gameplay camera.
        Vector3 focus = state.Start == state.End ? state.Start : state.StormFocus;
        float angle = beat*137.5f + N(0,3)*360f;
        float radius = state.Start == state.End ? 14f : 62f + 27f*N(id,1);
        Vector3 impact = NightTimeManager.WeatherGround(focus +
            Quaternion.Euler(0,angle,0)*Vector3.forward*radius);
        float distance = Vector3.Distance(cameraPosition, impact);
        float arrival = descent + Mathf.Clamp(distance / 343f, .035f, 2.25f);
        float strength = Mathf.Lerp(.18f, 1f, 1f / (1f + distance / 125f)) * (outside ? 1f : .43f);
        if (Application.isPlaying && age >= arrival && age < arrival + .75f && thunderBeat != beat)
        {
            thunderBeat = beat;
            if (thunderClip == null) thunderClip = CreateThunder();
            thunder.panStereo = Mathf.Clamp(Vector3.Dot((impact - cameraPosition).normalized, right), -.8f, .8f);
            thunder.PlayOneShot(thunderClip, strength);
            if (listener != null) listener.ShakeFromThunder(strength);
        }

        if (age > descent + .55f) return;
        float after = Mathf.Max(0, age - descent);
        float flash = age < descent ? .8f : Mathf.Exp(-after * 6f);
        if (outside && age >= descent)
        {
            tint.color = new Color(.60f, .71f, .95f, flash * strength * .32f);
            LightWeather(impact + Vector3.up * 12, new Color(.68f, .8f, 1f), 18f * flash, 145f);
        }

        DrawBolt(impact,id,age,descent,flash);
        if (state.Start!=state.End)
        {
            // Secondary forks occupy complementary sight lines. All peers use
            // the same strike directions, seed and time, even on late arrival.
            for (int fork=1;fork<=2;fork++)
            {
                var point=focus+Quaternion.Euler(0,angle+120*fork,0)*Vector3.forward*(radius+6f);
                DrawBolt(NightTimeManager.WeatherGround(point),id+41*fork,age,descent,flash*.77f);
            }
        }
    }

    void DrawBolt(Vector3 impact,int id,float age,float descent,float flash)
    {
        const int segments = 24;
        float progress = Mathf.Clamp01(age / descent);
        float head = segments * progress * (.7f + .3f * progress);
        Vector3 cloud = impact + new Vector3((N(id, 5) - .5f) * 82f, 126f, (N(id, 6) - .5f) * 65f);
        Vector3 previous = cloud;
        for (int j = 1; j <= Mathf.CeilToInt(head); j++)
        {
            float f = j / (float)segments;
            Vector3 point = Vector3.Lerp(cloud, impact, f) + Mathf.Sin(f * Mathf.PI) * 13f *
                new Vector3(N(id+j, 2)-.5f, 0, N(id+j, 3)-.5f);
            Vector3 tip = Vector3.Lerp(previous, point, Mathf.Clamp01(head - j + 1));
            Streak(previous, tip, 1.02f, new Color(.4f, .58f, 1f, flash * .6f));
            Streak(previous, tip, .29f, new Color(.91f, .96f, 1f, flash));
            if (j % 5 == 0 && head > j)
            {
                Vector3 elbow = point + new Vector3((N(id+j, 5)-.5f)*20f,-5f,4f);
                float branch = Mathf.Clamp01((head-j)/2f);
                Streak(point, Vector3.Lerp(point, elbow, branch), .11f, new Color(.7f,.82f,1f,flash));
                if (branch >= 1f) Streak(elbow, elbow + (elbow-point)*.8f + Vector3.down*3f,
                    .065f, new Color(.67f,.78f,1f,flash*.7f));
            }
            previous = point;
        }
    }

    private static AudioClip CreateThunder()
    {
        const int rate = 22050;
        var samples = new float[rate * 3];
        var random = new System.Random(171);
        float low = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float noise = (float)random.NextDouble() * 2 - 1;
            low = Mathf.Lerp(low, noise, .055f);
            float crack = noise * Mathf.Exp(-t * 19f);
            float roll = Mathf.Sin(2f * Mathf.PI * (48f*t - 3f*t*t)) * .63f + low * 1.7f;
            samples[i] = Mathf.Clamp(crack + roll * Mathf.Exp(-t * 1.45f), -1f, 1f)
                * Mathf.Clamp01(t * 700f) * Mathf.Clamp01((3f-t)*8f);
        }
        var clip = AudioClip.Create("Thunder crack and rolling bass", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void Crosswind(WeatherSnapshot state, float t, bool outside)
    {
        if (!outside) return;
        Vector3 axis = Quaternion.Euler(0, state.Seed % 360, 0) * Vector3.forward;
        GroundGusts(axis, t, .8f, false);
    }

    private void GroundGusts(Vector3 axis, float t, float density, bool dust)
    {
        Vector3 side = Vector3.Cross(Vector3.up, axis);
        var terrains = Terrain.activeTerrains;
        var origin = NightTimeManager.WeatherGround(cameraPosition, terrains);

        for (int i = 0; i < 24; i++)
        {
            float across = (N(i, 2) - .5f) * 65f;
            float along = (Mathf.Repeat(N(i, 1) + t * (.16f + N(i, 3) * .09f), 1f) - .5f) * 85f;
            Vector3 start = origin + side * across + axis * along;
            Vector3 finish = start - axis * (8f + N(i, 4) * 8f) + side * Mathf.Sin(t * 2f + across) * 1.1f;
            start = NightTimeManager.WeatherGround(start, terrains);
            finish = NightTimeManager.WeatherGround(finish, terrains);
            start.y += .38f + N(i, 6) * .45f;
            finish.y += .24f;
            Streak(start, finish, .48f + N(i, 5) * .55f,
                new Color(.36f, .25f, .17f, density * (.12f + N(i, 0) * .13f)));
        }
        for (int i = 0; i < 230; i++)
        {
            float across = (N(i, 1) - .5f) * 73f;
            float drift = (Mathf.Repeat(N(i, 0) + t * (.23f + N(i, 3) * .16f), 1f) - .5f) * 86f;
            float gust = .55f + .45f * Mathf.Sin(across * .29f + drift * .06f - t * 2.5f);
            Vector3 p = origin + axis * drift + side * across;
            p = NightTimeManager.WeatherGround(p, terrains);
            p.y += .18f + N(i, 2) * N(i, 2) * 4f;
            if ((p - cameraPosition).sqrMagnitude < 4f) continue;
            float opacity = density * gust * (dust ? .28f : .37f);
            var shade = dust ? new Color(.34f, .18f, .11f, opacity) : new Color(.55f, .43f, .33f, opacity);
            Vector3 tip = p - axis * (.8f + N(i, 4) * 3.7f);
            tip.y += (N(i, 5) - .5f) * .65f;
            Streak(p, tip, .018f + .063f * N(i, 6), shade);
        }
    }

    internal void SyncMeteors(NightTimeManager night, double now)
    {
        int count = night.ShowerImpactCount;
        for (int i = shower.Count - 1; i >= count; i--)
        {
            DestroyStrike(shower[i].Strike);
            shower.RemoveAt(i);
        }

        for (int i = 0; i < count; i++)
        {
            var impact = night.GetShowerImpact(i);
            if (i == shower.Count) shower.Add((impact, null));
            var rendered = shower[i];
            if (!rendered.Impact.Equals(impact))
            {
                DestroyStrike(rendered.Strike);
                shower[i] = (impact, null);
            }
            else if (rendered.Strike != null) continue;

            if (now < impact.LandsAt - 4.5) continue;
            var prefab = Resources.Load<GameObject>("BurningMeteor");
            if (prefab == null) return;
            shower[i] = (impact, MeteorStrike.CreateShowerStrike(prefab, meteorRoot.transform,
                impact.Point, impact.LandsAt, impact.Seed));
        }
    }

    private static void DestroyStrike(MeteorStrike strike)
    {
        if (strike == null) return;
        strike.gameObject.SetActive(false);
        Object.Destroy(strike.gameObject);
    }

    private static Mesh CreateVortexBounds()
    {
        var result = new Mesh { name = "Dust vortex bounds" };
        result.vertices = new[]
        {
            new Vector3(-.5f,0,-.5f), new Vector3(.5f,0,-.5f), new Vector3(.5f,1,-.5f), new Vector3(-.5f,1,-.5f),
            new Vector3(-.5f,0,.5f), new Vector3(.5f,0,.5f), new Vector3(.5f,1,.5f), new Vector3(-.5f,1,.5f)
        };
        result.triangles = new[]
        {
            0,2,1, 0,3,2, 4,5,6, 4,6,7, 0,4,7, 0,7,3,
            1,2,6, 1,6,5, 0,1,5, 0,5,4, 3,7,6, 3,6,2
        };
        result.RecalculateBounds();
        return result;
    }

    private void Funnel(Vector3 center, float t, Camera camera, Light flashlight)
    {
        camera.depthTextureMode |= DepthTextureMode.Depth;
        vortexRenderer.enabled = true;
        vortexRenderer.transform.position = center;
        vortexMaterial.SetVector("_VortexBase", center);
        vortexMaterial.SetFloat("_VortexTime", t);
        if (flashlight != null && flashlight.isActiveAndEnabled)
        {
            var origin = flashlight.transform.position;
            var direction = flashlight.transform.forward;
            vortexMaterial.SetVector("_BeamOrigin", new Vector4(origin.x, origin.y, origin.z, flashlight.range));
            vortexMaterial.SetVector("_BeamDirection", new Vector4(direction.x, direction.y, direction.z,
                Mathf.Tan(flashlight.spotAngle * .5f * Mathf.Deg2Rad)));
        }
        else vortexMaterial.SetVector("_BeamOrigin", Vector4.zero);

        for (int i = 0; i < 48; i++)
        {
            float height = Mathf.Repeat(N(i, 1) + t * (.10f + N(i, 4) * .08f), 1);
            float angle = N(i, 0) * 6.283f + t * (5f - height * 2.8f);
            float radius = (6f + height * height * 25f) * (.9f + N(i, 2) * .26f);
            Vector3 radial = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
            Vector3 p = center + radial * radius + new Vector3(height * height * 10, height * height * 43, 0);
            Vector3 tail = Vector3.Cross(Vector3.up, radial) * (1.1f + N(i, 3) * 2.2f) - Vector3.up * .3f;
            Streak(p, p + tail, .025f + N(i, 5) * .10f, new Color(.92f, .57f, .33f, .14f + N(i, 6) * .31f));
        }
    }

    private float N(int index, int lane) => noise[(index * 7 + lane) % noise.Length];

    private void Streak(Vector3 start, Vector3 end, float width, Color color)
    {
        Vector3 half = (end - start) * .5f;
        Vector3 middle = start + half;
        Vector3 side = Vector3.Cross(half, cameraPosition - middle).normalized * width;
        Quad(middle, side, half, color);
    }

    private void Quad(Vector3 p, Vector3 x, Vector3 y, Color color)
    {
        int index = vertices.Count;
        vertices.Add(p - x - y); vertices.Add(p + x - y); vertices.Add(p + x + y); vertices.Add(p - x + y);
        uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.one); uv.Add(Vector2.up);
        for (int i = 0; i < 4; i++) colors.Add(color);
        triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
        triangles.Add(index); triangles.Add(index + 2); triangles.Add(index + 3);
    }

    private void UpdateWind(NightWeather kind, bool active, bool outside, float elapsed)
    {
        if (!active)
        {
            if (wind.isPlaying) wind.Stop();
            return;
        }
        if (windClip == null || windKind != kind)
        {
            if (windClip != null) Object.Destroy(windClip);
            windKind = kind;
            const int rate = 22050;
            var samples = new float[rate * 4];
            var random = new System.Random(250 + (int)kind);
            float low = 0f, mid = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float raw = (float)random.NextDouble() * 2f - 1f;
                low = Mathf.Lerp(low, raw, .026f);
                mid = Mathf.Lerp(mid, raw, .21f);
                float time = (float)i / rate;
                float rumble = kind == NightWeather.Tornado ? Mathf.Sin(time * 2f * Mathf.PI * 43f) * .11f : 0f;
                float window = Mathf.Clamp01(Mathf.Min(time, 4f - time) * 14f);
                samples[i] = Mathf.Clamp(low * 2.9f + mid * .44f + raw * .055f + rumble, -.93f, .93f) * window;
            }
            windClip = AudioClip.Create(kind + " ambience", samples.Length, 1, rate, false);
            windClip.SetData(samples, 0);
            wind.clip = windClip;
        }
        float strength = kind switch
        {
            NightWeather.Tornado => .86f,
            NightWeather.DustFront => .74f,
            NightWeather.Crosswind => .66f,
            NightWeather.StaticStorm => .46f,
            _ => .29f
        };
        wind.volume = (outside ? strength : strength * .33f) * (.84f + .16f * Mathf.Sin(elapsed * 2.6f));
        if (!wind.isPlaying) wind.Play();
    }

    internal void Hide()
    {
        if (wind.isPlaying) wind.Stop();
        root.SetActive(false);
    }

    public void Dispose()
    {
        Object.Destroy(root);
        Object.Destroy(meteorRoot);
        Object.Destroy(mesh);
        Object.Destroy(material);
        Object.Destroy(vortexBounds);
        Object.Destroy(vortexMaterial);
        if (windClip != null) Object.Destroy(windClip);
        if (thunderClip != null) Object.Destroy(thunderClip);
    }
}
