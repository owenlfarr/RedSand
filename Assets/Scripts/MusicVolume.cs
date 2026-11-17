using UnityEngine;

[RequireComponent(typeof(AudioSource))]
[DisallowMultipleComponent]
public sealed class MusicVolume : MonoBehaviour
{
    [SerializeField, Range(0f,1f)] float baseVolume=.5f;
    void Awake(){ApplyVolume();}
    void OnEnable(){ApplyVolume();}
    public void SetBaseVolume(float volume){baseVolume=Mathf.Clamp01(volume);ApplyVolume();}
    public void ApplyVolume(){GetComponent<AudioSource>().volume=baseVolume*PlayerSettingsUI.PreferredMusicVolume;}
}
