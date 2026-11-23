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
    private readonly AudioSource wind;
    private readonly Light darkFlash;
    private AudioClip windClip;
    private readonly List<Vector3> vertices = new List<Vector3>(5600);
    private readonly List<Color> colors = new List<Color>(5600);
    private readonly List<Vector2> uv = new List<Vector2>(5600);
    private readonly List<int> triangles = new List<int>(8400);
    private readonly float[] noise = new float[2600];
    private Vector3 cameraPosition, right, up;
    private int loadedSeed;
    private Vector3[] impacts;
    private const int MeteorCount = 7;
    private static readonly Color32 Ink = new Color32(240, 226, 205, 255);
    private static readonly Color32 SecondaryInk = new Color32(195, 178, 164, 255);

    internal NightWeatherPresentation(Transform owner)
    {
        root = new GameObject("Night weather");
        root.transform.SetParent(owner, false);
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
        wind.loop = true;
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

    internal void Draw(WeatherSnapshot state, double now, PlayerController player, Action collect)
    {
        var camera = player != null && player.playerCamera != null
            ? player.playerCamera.GetComponent<Camera>() : Camera.main;
        bool outside = NightTimeManager.WeatherExposed(player);
        Light flashlight = outside && player.TryGetComponent<OxygenSystem>(out var oxygen) ? oxygen.WeatherFlashlight : null;
        DrawFrame(state, now, camera, outside, flashlight);
        if (outside && state.Kind == NightWeather.MeteorShower && !state.SampleTaken && now >= state.StartsAt + 10 &&
            Vector3.Distance(player.transform.position, impacts[0]) <= 4f)
        {
            detail.text = "[F] Recover sample  /  +1 plasma";
            detail.color = phase.color;
            if (Input.GetKeyDown(KeyCode.F)) collect();
        }
        UpdateWind(state.Kind, now >= state.StartsAt && outside);
    }

    internal void DrawFrame(WeatherSnapshot state, double now, Camera camera, bool outside, Light flashlight = null)
    {
        root.SetActive(true);
        if (loadedSeed != state.Seed)
        {
            loadedSeed = state.Seed;
            var random = new System.Random(state.Seed);
            for (int i = 0; i < noise.Length; i++) noise[i] = (float)random.NextDouble();
            if (state.Kind == NightWeather.MeteorShower)
            {
                impacts = new Vector3[MeteorCount];
                for (int i = 0; i < impacts.Length; i++) impacts[i] = NightTimeManager.MeteorImpact(state, i);
            }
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
                case NightWeather.StaticStorm: Static(state, elapsed, outside); break;
                case NightWeather.Crosswind: Crosswind(state, elapsed, outside); break;
                case NightWeather.MeteorShower: Meteors(state, elapsed); break;
                case NightWeather.Tornado: Funnel(center, elapsed, camera, flashlight); break;
            }
            if (flashlight != null && flashlight.isActiveAndEnabled) FlashlightShaft(flashlight);
            if (!outside) darkFlash.enabled = false;
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
    }

    private void FlashlightShaft(Light flashlight)
    {
        Vector3 direction = flashlight.transform.forward;
        Vector3 origin = flashlight.transform.position;
        float reach = Mathf.Min(flashlight.range, 60f);
        if (Physics.Raycast(origin, direction, out var wall, reach, flashlight.cullingMask,
            QueryTriggerInteraction.Ignore)) reach = wall.distance;
        if (reach < 1.5f) return;
        float spread = Mathf.Tan(flashlight.spotAngle * .5f * Mathf.Deg2Rad);
        Color lit = Color.Lerp(flashlight.color, new Color(1f, .78f, .48f), .23f);

        // Light the dust already in the cone and draw soft haze inside the beam.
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

        var beamRight = flashlight.transform.right;
        var beamUp = flashlight.transform.up;
        for (int slice = 1; slice <= 14; slice++)
        {
            float fraction = slice / 15f;
            float depth = Mathf.Lerp(1.35f, reach, fraction);
            float size = depth * spread * .55f;
            lit.a = .013f * Mathf.Sin(fraction * Mathf.PI) * Mathf.Clamp01(flashlight.intensity);
            Quad(origin + direction * depth, beamRight * size, beamUp * size, lit);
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
        Vector3 direction = (state.End - state.Start).normalized;
        Vector3 cross = Vector3.Cross(Vector3.up, direction);
        float proximity = 1f - Mathf.Clamp01(Mathf.Abs(Vector3.Dot(cameraPosition - center, direction)) / 40f);
        if (outside && Vector3.Distance(cameraPosition, center) < 165)
            tint.color = new Color(.69f, .23f, .10f, proximity * .49f);
        for (int i = 0; i < 245; i++)
        {
            float drift = Mathf.Repeat(N(i, 0) + t * .035f, 1) - .5f;
            Vector3 p = center + cross * (drift * 225) + direction * ((N(i, 1) - .5f) * 36) +
                Vector3.up * (2 + N(i, 2) * 32);
            Billboard(p, 7 + N(i, 3) * 18, 3 + N(i, 4) * 14,
                new Color(.68f + N(i, 5) * .21f, .23f + N(i, 6) * .14f, .10f, .14f));
        }
    }

    private void Static(WeatherSnapshot state, float t, bool outside)
    {
        int beat = Mathf.FloorToInt(t / 2.6f);
        float pulse = Mathf.Repeat(t, 2.6f);
        if (outside && pulse < .42f) tint.color = new Color(.29f, .53f, 1, (1f - pulse / .42f) * .29f);
        for (int i = 0; i < 8; i++)
        {
            Vector3 pos = state.Start + new Vector3((N(i, 0) - .5f) * 160, 55 + N(i, 1) * 13, (N(i, 2) - .5f) * 150);
            Billboard(pos, 35, 14, new Color(.21f, .37f, .63f, .18f));
        }
        if (pulse >= .46f) return;
        int seed = beat % 90;
        for (int bolt = 0; bolt < 3; bolt++)
        {
            int id = seed + bolt * 71;
            Vector3 basePoint = state.Start + new Vector3((N(id, 0) - .5f) * 114, 0, (N(id, 1) - .5f) * 90);
            if (bolt == 0)
                LightWeather(basePoint + Vector3.up * 17, new Color(.42f, .61f, 1f),
                    3.4f * (1f - pulse / .46f), 90f);
            Vector3 previous = basePoint + Vector3.up * (52 + bolt * 9);
            for (int step = 1; step <= 9; step++)
            {
                Vector3 next = basePoint + new Vector3((N(id + step, 2) - .5f) * 14,
                    (52 + bolt * 9) * (1 - step / 9f), (N(id + step, 3) - .5f) * 11);
                Streak(previous, next, .32f, new Color(.55f, .72f, 1, .92f));
                previous = next;
            }
        }
    }

    private void Crosswind(WeatherSnapshot state, float t, bool outside)
    {
        if (!outside) return;
        Vector3 windAxis = Quaternion.Euler(0, state.Seed % 360, 0) * Vector3.forward;
        Vector3 cross = Vector3.Cross(Vector3.up, windAxis);
        tint.color = new Color(.53f, .35f, .24f, .1f);
        for (int i = 0; i < 280; i++)
        {
            float slide = Mathf.Repeat(N(i, 0) + t * (.24f + N(i, 4) * .14f), 1) - .5f;
            Vector3 p = cameraPosition + windAxis * (slide * 83) + cross * ((N(i, 1) - .5f) * 63) +
                Vector3.up * ((N(i, 2) - .45f) * 12f);
            Streak(p, p - windAxis * (2.3f + N(i, 3) * 7.2f), .08f + .13f * N(i, 5),
                new Color(.92f, .75f, .53f, .25f + N(i, 6) * .3f));
        }
    }

    private void Meteors(WeatherSnapshot state, float t)
    {
        for (int i = 0; i < impacts.Length; i++)
        {
            Vector3 impact = impacts[i];
            float age = t - (10f + i * 3.2f);
            if (age >= -4.5f && age < 0)
            {
                Vector3 trajectory = new Vector3(51, 104, -35);
                Vector3 head = impact + trajectory * (-age / 4.5f);
                Streak(head + trajectory.normalized * 29, head, 1.2f, new Color(1, .35f, .09f, .68f));
                Streak(head + trajectory.normalized * 17, head, .38f, new Color(1, .82f, .51f, .95f));
                Billboard(head, 1.4f, 1.4f, new Color(1, .68f, .22f, 1));
            }
            if (age < 0 || age > 5) continue;
            if (age < .65f)
                LightWeather(impact + Vector3.up * 2.5f, new Color(1f, .31f, .095f),
                    6f * (1f - age / .65f), 35f);
            for (int j = 0; j < 26; j++)
            {
                float radius = (2 + age * 2.8f) * N(i * 26 + j, 0);
                float angle = j * 2.4f;
                Vector3 p = impact + new Vector3(Mathf.Sin(angle) * radius, 1 + age * 1.6f * N(j, 2),
                    Mathf.Cos(angle) * radius);
                Billboard(p, 2 + age * .8f, 1.4f + age * .45f,
                    new Color(.92f, .36f, .12f, .24f * (1 - age / 5)));
            }
        }
        if (t >= 10 && !state.SampleTaken)
        {
            var position = impacts[0] + Vector3.up * .55f;
            Billboard(position, 1.3f, 1.1f, new Color(1, .26f, .10f, .8f));
            Billboard(position, .5f, .5f, new Color(1, .91f, .52f, 1));
        }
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

    private void Billboard(Vector3 p, float width, float height, Color color) =>
        Quad(p, right * width * .5f, up * height * .5f, color);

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

    private void UpdateWind(NightWeather kind, bool outside)
    {
        bool audible = outside && (kind == NightWeather.DustFront || kind == NightWeather.Crosswind || kind == NightWeather.Tornado);
        if (!audible) { if (wind.isPlaying) wind.Stop(); return; }
        if (windClip == null)
        {
            const int rate = 16000;
            var samples = new float[rate * 3];
            var random = new System.Random(250);
            float filtered = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                filtered = Mathf.Lerp(filtered, (float)random.NextDouble() * 2 - 1, .075f);
                samples[i] = filtered * Mathf.Sin(Mathf.PI * i / samples.Length) * .55f;
            }
            windClip = AudioClip.Create("Weather wind", samples.Length, 1, rate, false);
            windClip.SetData(samples, 0);
            wind.clip = windClip;
        }
        wind.volume = kind == NightWeather.Tornado ? .62f : .44f;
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
        Object.Destroy(mesh);
        Object.Destroy(material);
        Object.Destroy(vortexBounds);
        Object.Destroy(vortexMaterial);
        if (windClip != null) Object.Destroy(windClip);
    }
}
