using DotGalacticos.Sound;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Menüde bir satır: düğme, sürgü ya da seçenek. Seçili satırın arkasına kan rengi fırça izi gelir.
public class MenuRow
    : MonoBehaviour,
        IPointerEnterHandler,
        IPointerClickHandler,
        IPointerDownHandler,
        IDragHandler
{
    public const float Width = 760f;
    private const float ValueLeft = 380f;
    private const float SliderWidth = 240f;
    private const string Sure = "Are you sure?";

    private MenuPage page;
    private RectTransform rect;
    private Image highlight;
    private TextMeshProUGUI label;
    private TextMeshProUGUI valueText;
    private RectTransform sliderArea;
    private Image sliderFill;
    private string title;
    private float light;
    private bool wasSelected;

    private Action click;
    private bool needsSure;
    private bool isAsking;

    private Func<float> getShare;
    private Action<float> setShare;
    private Func<string> getText;
    private Action<int> step;

    public static MenuRow Create(MenuPage page, string title, float top, float height)
    {
        var corner = new Vector2(0f, 1f);
        RectTransform rect = UiKit.Box(page.transform, title, corner, corner, new Vector2(0f, -top), new Vector2(Width, height));
        var item = rect.gameObject.AddComponent<MenuRow>();
        item.page = page;
        item.rect = rect;
        item.title = title;
        // Görünmez alan: satırın her yeri tıklanır
        UiKit.Picture(rect, null, Color.clear).raycastTarget = true;

        var middle = new Vector2(0f, 0.5f);
        item.highlight = UiKit.Picture(
            UiKit.Box(rect, "Highlight", middle, middle, new Vector2(-46f, -2f), new Vector2(470f, height * 0.95f)), UiKit.Load("brush_wide"), Color.clear);
        item.label = UiKit.Text(
            UiKit.Box(rect, "Label", middle, middle, Vector2.zero, new Vector2(ValueLeft, height)), UiKit.TitleFont, height * 0.86f, UiKit.Bone, TextAlignmentOptions.Left);
        item.label.text = title;
        return item;
    }

    public void MakeButton(Action onClick, bool asksFirst)
    {
        click = onClick;
        needsSure = asksFirst;
    }

    // Değer 0-1 arasında gider gelir
    public void MakeSlider(Func<float> get, Action<float> set, Func<string> text)
    {
        getShare = get;
        setShare = set;
        getText = text;
        var middle = new Vector2(0f, 0.5f);
        sliderArea = UiKit.Box(rect, "Slider", middle, middle, new Vector2(ValueLeft, 0f), new Vector2(SliderWidth, 18f));
        Sprite brush = UiKit.Load("brush_bar");
        UiKit.Picture(UiKit.Stretch(UiKit.Box(sliderArea, "Back", middle, middle, Vector2.zero, Vector2.zero)), brush, UiKit.Fade(UiKit.Bone, 0.18f));
        sliderFill = UiKit.Bar(UiKit.Stretch(UiKit.Box(sliderArea, "Fill", middle, middle, Vector2.zero, Vector2.zero)), brush, UiKit.Blood);
        MakeValue(ValueLeft + SliderWidth + 24f, 110f, TextAlignmentOptions.Left);
        Refresh();
    }

    public void MakeChoice(Func<string> text, Action<int> onStep)
    {
        getText = text;
        step = onStep;
        MakeValue(ValueLeft, 330f, TextAlignmentOptions.Left);
        Refresh();
    }

    private void MakeValue(float left, float width, TextAlignmentOptions alignment)
    {
        var middle = new Vector2(0f, 0.5f);
        valueText = UiKit.Text(
            UiKit.Box(rect, "Value", middle, middle, new Vector2(left, 0f), new Vector2(width, rect.sizeDelta.y)),
            UiKit.BodyFont, rect.sizeDelta.y * 0.62f, UiKit.Bone, alignment);
    }

    public void Refresh()
    {
        isAsking = false;
        label.text = title;
        if (sliderFill != null)
            sliderFill.fillAmount = getShare();
        if (valueText != null)
            valueText.text = step != null ? "<  " + getText() + "  >" : getText();
    }

    public void Press()
    {
        if (step != null)
        {
            Step(1);
            return;
        }
        if (click == null)
            return;
        GameAudio.PlayOwn("Interface.Select");
        if (needsSure && !isAsking)
        {
            isAsking = true;
            label.text = Sure;
            return;
        }
        click();
    }

    public void Step(int way)
    {
        if (setShare != null)
            setShare(Mathf.Clamp01(Mathf.Round((getShare() + way * 0.05f) * 20f) / 20f));
        else
            step?.Invoke(way);
        Refresh();
    }

    public void Tick(bool isSelected, float deltaTime)
    {
        if (!isSelected && isAsking)
            Refresh();
        if (isSelected && !wasSelected && light <= 0f)
            GameAudio.PlayOwn("Interface.Move");
        wasSelected = isSelected;
        light = Mathf.MoveTowards(light, isSelected ? 1f : 0f, 8f * deltaTime);
        highlight.color = UiKit.Fade(UiKit.Blood, 0.95f * light);
        label.rectTransform.anchoredPosition = new Vector2(12f * light, 0f);
        label.color = UiKit.Fade(UiKit.Bone, Mathf.Lerp(0.62f, 1f, light));
        if (valueText != null)
            valueText.color = UiKit.Fade(UiKit.Bone, Mathf.Lerp(0.62f, 1f, light));
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        page.Select(this);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (setShare != null)
            return;
        // Seçenekte sol ok geri götürür
        if (step != null && LocalX(eventData) - ValueLeft < 40f && LocalX(eventData) >= ValueLeft - 20f)
            Step(-1);
        else
            Press();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        DragSlider(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        DragSlider(eventData);
    }

    private void DragSlider(PointerEventData eventData)
    {
        if (setShare == null || LocalX(eventData) < ValueLeft - 20f)
            return;
        setShare(Mathf.Clamp01((LocalX(eventData) - ValueLeft) / SliderWidth));
        Refresh();
    }

    private float LocalX(PointerEventData eventData)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, eventData.pressEventCamera, out Vector2 point);
        return point.x;
    }
}
