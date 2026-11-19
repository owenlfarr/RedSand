using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public sealed class MenuButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler
{
    Button button;
    Vector3 normalScale;
    float scale = 1f;
    bool hovered;
    bool pressed;

    public static void Apply(Button target)
    {
        if (!target.TryGetComponent<MenuButtonFeedback>(out _))
            target.gameObject.AddComponent<MenuButtonFeedback>();
    }

    void Awake()
    {
        button = GetComponent<Button>();
        normalScale = transform.localScale;
    }

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;
    public void OnPointerExit(PointerEventData eventData) => hovered = pressed = false;
    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && button.IsInteractable())
            pressed = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) pressed = false;
    }

    void Update()
    {
        float target = !button.IsInteractable() ? 1f : pressed ? .975f : hovered ? 1.035f : 1f;
        if (scale == target) return;
        scale = Mathf.MoveTowards(scale, target, Time.unscaledDeltaTime * .55f);
        transform.localScale = normalScale * scale;
    }

    void OnDisable()
    {
        hovered = pressed = false;
        scale = 1f;
        transform.localScale = normalScale;
    }
}
