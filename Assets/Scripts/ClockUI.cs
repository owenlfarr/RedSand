using UnityEngine;
using TMPro;

public class ClockUI : MonoBehaviour
{
    [Header("References")]
    [Tooltip("TextMeshPro component to display the time")]
    public TextMeshProUGUI timeText;

    [Header("Visual Settings")]
    public Color normalColor = Color.white;
    public Color lateNightColor = Color.red;
    
    [Tooltip("Hour when color starts transitioning to late night color")]
    public int lateNightStartHour = 5;

    int displayedHour = -1;
    int displayedMinute = -1;

    void OnEnable()
    {
        displayedHour = displayedMinute = -1;
    }

    void Update()
    {
        var clock = NightTimeManager.Instance;
        if (clock == null || timeText == null)
            return;

        if (displayedHour != clock.CurrentHour || displayedMinute != clock.CurrentMinute)
        {
            displayedHour = clock.CurrentHour;
            displayedMinute = clock.CurrentMinute;
            timeText.text = clock.GetFormattedTime();
        }

        UpdateTimeColor(clock);
    }

    void UpdateTimeColor(NightTimeManager clock)
    {
        int currentHour = clock.CurrentHour;

        if (currentHour >= lateNightStartHour && currentHour < clock.endHour)
        {
            float lerpAmount = Mathf.PingPong(Time.time, 1f);
            timeText.color = Color.Lerp(normalColor, lateNightColor, lerpAmount);
        }
        else
        {
            timeText.color = normalColor;
        }
    }
}
