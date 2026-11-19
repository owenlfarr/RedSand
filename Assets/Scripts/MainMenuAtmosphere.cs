using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class MainMenuAtmosphere : MonoBehaviour
{
    const float PlanetDegreesPerSecond = 1.1f;

    struct Star
    {
        public Image image;
        public Color color;
        public Vector2 position;
    }

    readonly List<Star> stars = new List<Star>();
    Transform planet;
    Vector3 planetCenter;
    float elapsed;

    void Start()
    {
        foreach (var image in GetComponentsInChildren<Image>(true))
        {
            if (!image.name.StartsWith("OrbitStar", StringComparison.Ordinal)) continue;
            stars.Add(new Star { image = image, color = image.color, position = image.rectTransform.anchoredPosition });
        }

        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            if (root.name != "MarsSphere") continue;
            if (root.GetComponentInChildren<MeshRenderer>() is MeshRenderer surface)
            {
                planet = root.transform;
                planetCenter = surface.bounds.center;
            }
            break;
        }
    }

    void Update()
    {
        float step = Time.unscaledDeltaTime;
        elapsed += step;
        if (planet != null)
            planet.RotateAround(planetCenter, Vector3.up, step * PlanetDegreesPerSecond);

        for (int i = 0; i < stars.Count; i++)
        {
            var star = stars[i];
            float phase = elapsed * (.48f + i % 4 * .16f) + i * 2.4f;
            var color = star.color;
            color.a *= .83f + .17f * Mathf.Sin(phase);
            star.image.color = color;
            star.image.rectTransform.anchoredPosition = star.position + new Vector2(
                Mathf.Sin(elapsed * .2f + i) * 4f, Mathf.Sin(elapsed * .27f + i * 2f) * 3f);
        }
    }
}
