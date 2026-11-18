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
            var strike = meteor.AddComponent<MeteorStrike>();
            // Ordinary MonoBehaviour Awake does not run in edit-mode validation.
            typeof(MeteorStrike).GetMethod("Awake", flags).Invoke(strike, null);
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
            var now = Time.unscaledTimeAsDouble;
            typeof(MeteorStrike).GetMethod("ApplyFlight", flags).Invoke(strike, new object[] { (Vector3)args[0], end, ground, now + 1, .5f });
            if (Vector3.Distance(meteor.transform.position, (Vector3)args[0]) > .001f) throw new Exception("Meteor did not teleport to the sky.");
            typeof(MeteorStrike).GetField("began", flags).SetValue(strike, Time.unscaledTimeAsDouble - .25);
            typeof(MeteorStrike).GetMethod("TickFlight", flags).Invoke(strike, null);
            if (Vector3.Distance(meteor.transform.position, Vector3.Lerp((Vector3)args[0], end, .5f)) > 5)
                throw new Exception("Meteor did not descend along its flight path.");
            typeof(MeteorStrike).GetField("began", flags).SetValue(strike, now - 2);
            typeof(MeteorStrike).GetMethod("TickFlight", flags).Invoke(strike, null);
            if (Vector3.Distance(meteor.transform.position, end) > .001f || (bool)typeof(MeteorStrike).GetField("flying", flags).GetValue(strike))
                throw new Exception("Completed strike failed to stop exactly at contact.");
            typeof(MeteorStrike).GetMethod("TickFlight", flags).Invoke(strike, null);
            if (meteor.transform.position != end) throw new Exception("Resting meteor moved after impact.");
            var clip = (AudioClip)typeof(MeteorStrike).GetField("impactClip", flags).GetValue(strike);
            var data = new float[clip.samples]; clip.GetData(data, 0);
            float peak = 0; foreach (float sample in data) { if (float.IsNaN(sample)) throw new Exception("Invalid impact audio."); peak = Mathf.Max(peak, Mathf.Abs(sample)); }
            if (peak < .5f || peak > 1 || clip.length < 1.9f) throw new Exception("Impact audio has an invalid level/duration.");
            Debug.Log("METEOR_STRIKE_PASS: sky teleport, fast descent, swept ground contact, trigger/self exclusion, no-ground rejection, exact stop, stable resting position, and generated impact audio.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
#endif
