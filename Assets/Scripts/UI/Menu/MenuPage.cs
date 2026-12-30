using System;
using System.Collections.Generic;
using UnityEngine;

// Alt alta menü satırları. Fareyle ya da yön tuşları ve Enter ile kullanılır; oyun dururken de çalışır.
public class MenuPage : MonoBehaviour
{
    private readonly List<MenuItem> items = new List<MenuItem>();
    private MenuItem selected;
    private float rowHeight;
    private float nextTop;

    public static MenuPage Create(Transform parent, string pageName, Vector2 topLeft, float rowHeight)
    {
        var corner = new Vector2(0f, 1f);
        RectTransform rect = UiKit.Box(parent, pageName, corner, corner, topLeft, new Vector2(MenuItem.Width, 0f));
        var page = rect.gameObject.AddComponent<MenuPage>();
        page.rowHeight = rowHeight;
        return page;
    }

    public void AddButton(string title, Action onClick, bool asksFirst = false)
    {
        Add(title).MakeButton(onClick, asksFirst);
    }

    public void AddSlider(string title, Func<float> get, Action<float> set, Func<string> text)
    {
        Add(title).MakeSlider(get, set, text);
    }

    public void AddChoice(string title, Func<string> text, Action<int> step)
    {
        Add(title).MakeChoice(text, step);
    }

    public void AddGap(float height)
    {
        nextTop += height;
    }

    private MenuItem Add(string title)
    {
        MenuItem item = MenuItem.Create(this, title, nextTop, rowHeight);
        nextTop += rowHeight + 8f;
        items.Add(item);
        return item;
    }

    public void Open()
    {
        gameObject.SetActive(true);
        foreach (MenuItem item in items)
            item.Refresh();
        selected = items.Count > 0 ? items[0] : null;
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }

    public void Select(MenuItem item)
    {
        selected = item;
    }

    private void Update()
    {
        if (items.Count == 0 || LoadingScreen.IsVisible)
            return;
        int index = items.IndexOf(selected);
        if (Input.GetKeyDown(KeyCode.DownArrow))
            selected = items[(index + 1) % items.Count];
        if (Input.GetKeyDown(KeyCode.UpArrow))
            selected = items[(Mathf.Max(index, 0) + items.Count - 1) % items.Count];
        if (Input.GetKeyDown(KeyCode.LeftArrow))
            selected.Step(-1);
        if (Input.GetKeyDown(KeyCode.RightArrow))
            selected.Step(1);
        foreach (MenuItem item in items)
            item.Tick(item == selected, Time.unscaledDeltaTime);
        // En sonda: satır bu sayfayı kapatabilir
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            selected.Press();
    }
}
