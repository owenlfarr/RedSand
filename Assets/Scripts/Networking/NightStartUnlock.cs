using UnityEngine;
namespace Networking
{
    public static class NightStartUnlock
    {
        const string Key="Campaign.Night4Cleared.v1";
        const string Choice="Campaign.StartingNight.v1";
        static int Limit => Mathf.Clamp(Mathf.Max(PlayerPrefs.GetInt("Campaign.Highest",1),PlayerPrefs.GetInt(Key,0)==1?3:1),1,9);
        public static bool IsUnlocked => Limit > 1;
        public static void Cleared(int chapter)
        {
            if (DevPlay.Active || chapter >= 9 || chapter < Limit) return;
            PlayerPrefs.SetInt("Campaign.Highest",chapter+1);
            PlayerPrefs.Save();
        }
        public static int SelectedNight => IsUnlocked ? Mathf.Clamp(PlayerPrefs.GetInt(Choice,1),1,Limit) : 1;
        public static string StartingScene => SelectedNight == 1 ? "Night1_MultiplayerTest" : $"Night {SelectedNight}";
        public static bool UnlocksOnClear(string scene) => scene == "Night 4";

        public static void Cycle()
        {
            if(!IsUnlocked)return;
            PlayerPrefs.SetInt(Choice,SelectedNight % Limit + 1);
            PlayerPrefs.Save();
        }

        public static void Grant(){
            if(DevPlay.Active)return;
            if(IsUnlocked)return;
            PlayerPrefs.SetInt(Key,1);PlayerPrefs.Save();
            var canvas=new GameObject("Starting Nights Unlocked",typeof(Canvas),typeof(UnityEngine.UI.CanvasScaler));
            Object.DontDestroyOnLoad(canvas);
            var c=canvas.GetComponent<Canvas>();c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=900;
            var scaler=canvas.GetComponent<UnityEngine.UI.CanvasScaler>();scaler.uiScaleMode=UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);
            var label=new GameObject("Unlock message",typeof(RectTransform),typeof(TMPro.TextMeshProUGUI));label.transform.SetParent(canvas.transform,false);
            var text=label.GetComponent<TMPro.TextMeshProUGUI>();text.text="NIGHTS 2 AND 3 UNLOCKED\nChoose your starting night when hosting a lobby.";text.raycastTarget=false;text.fontSize=26;text.alignment=TMPro.TextAlignmentOptions.Center;
            var rt=label.GetComponent<RectTransform>();rt.anchorMin=new Vector2(.15f,.78f);rt.anchorMax=new Vector2(.85f,.92f);rt.offsetMin=rt.offsetMax=Vector2.zero;
            Object.Destroy(canvas,7);
        }
    }
}
