using UnityEngine;

internal static class StationResultsDisplay
{
    private static GameObject currentPanel;

    public static void Show(GameObject panel)
    {
        if (currentPanel != null && currentPanel != panel)
        {
            currentPanel.SetActive(false);
        }

        currentPanel = panel;
        panel.SetActive(true);
    }

    public static void Hide(GameObject panel)
    {
        if (panel != null && currentPanel == panel)
        {
            currentPanel = null;
            panel.SetActive(false);
        }
    }
}
