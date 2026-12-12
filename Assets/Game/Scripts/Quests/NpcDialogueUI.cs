// NpcDialogueUI.cs
// One shared dialogue box for every NPC. It builds itself in code the first time an NPC needs it,
// so there is nothing to put in the scene.
//
// It does not read any keys itself: E goes through your WorldInteractor prompt, which calls
// NpcQuestGiver.Interact(), which calls Advance() here.
// If the box overlaps your prompt, change BottomOffset (pixels from the bottom of a 1080p screen).

using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class NpcDialogueUI : MonoBehaviour
{
    const float BottomOffset = 250f;
    const string KeyLabel = "E";

    static NpcDialogueUI instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
    }

    public static NpcDialogueUI Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("NpcDialogueUI");
                instance = go.AddComponent<NpcDialogueUI>();
            }
            return instance;
        }
    }

    // null if it was never needed (use this when you only want to close things)
    public static NpcDialogueUI Existing { get { return instance; } }

    public bool IsOpen { get; private set; }
    public object Owner { get; private set; }

    // what the E prompt should say while the box is open
    public string CurrentHint
    {
        get { return (pages != null && pageIndex < pages.Length - 1) ? "Continue" : lastHint; }
    }

    static readonly Color Trim = new Color(0.74f, 0.52f, 0.33f);
    static readonly Color Parchment = new Color(0.93f, 0.85f, 0.66f);
    static readonly Color Ink = new Color(0.27f, 0.17f, 0.09f);
    static readonly Color Gold = new Color(0.55f, 0.36f, 0.06f);
    static readonly Color Muted = new Color(0.50f, 0.38f, 0.24f);

    CanvasGroup group;
    TMP_Text nameText, bodyText, hintText;

    string[] pages;
    int pageIndex;
    string lastHint = "Close";
    Action onFinished;

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        BuildUI();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // ------------------------------------------------------------------
    public void Open(object owner, string npcName, string[] pagesIn, string lastPageHint, Action finished)
    {
        Owner = owner;
        pages = (pagesIn != null && pagesIn.Length > 0) ? pagesIn : new[] { "..." };
        pageIndex = 0;
        lastHint = string.IsNullOrEmpty(lastPageHint) ? "Close" : lastPageHint;
        onFinished = finished;
        IsOpen = true;
        nameText.text = npcName;
        ShowPage();
    }

    // Next page; after the last page the box closes and the "finished" callback runs.
    public void Advance()
    {
        if (!IsOpen) return;
        pageIndex++;
        if (pageIndex >= pages.Length)
        {
            var callback = onFinished;
            Close();
            if (callback != null) callback();
        }
        else
        {
            ShowPage();
        }
    }

    // Closes without running the "finished" callback (e.g. the player walked away).
    public void Close()
    {
        IsOpen = false;
        Owner = null;
        onFinished = null;
    }

    void Update()
    {
        group.alpha = Mathf.MoveTowards(group.alpha, IsOpen ? 1f : 0f, 10f * Time.unscaledDeltaTime);
    }

    void ShowPage()
    {
        bodyText.text = pages[pageIndex];
        hintText.text = "[" + KeyLabel + "]  " + CurrentHint;
    }

    // ------------------------------------------------------------------
    // UI (built once, in code)
    // ------------------------------------------------------------------
    void BuildUI()
    {
        var canvasGo = new GameObject("Canvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var root = canvasGo.GetComponent<RectTransform>();

        var dlg = Img(root, "Dialogue", Trim);
        dlg.anchorMin = new Vector2(0.5f, 0f);
        dlg.anchorMax = new Vector2(0.5f, 0f);
        dlg.pivot = new Vector2(0.5f, 0f);
        dlg.anchoredPosition = new Vector2(0f, BottomOffset);
        dlg.sizeDelta = new Vector2(1000f, 240f);

        group = dlg.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;   // never steals clicks from your game UI

        var inner = Img(dlg, "Inner", Parchment);
        Anchor(inner, 0f, 0f, 1f, 1f, 6f, 6f, -6f, -6f);

        nameText = Txt(inner, "Name", 40, Gold, FontStyles.Bold, TextAlignmentOptions.Left, false);
        Anchor(nameText.rectTransform, 0f, 1f, 1f, 1f, 28f, -62f, -28f, -12f);

        bodyText = Txt(inner, "Body", 32, Ink, FontStyles.Normal, TextAlignmentOptions.TopLeft, true);
        Anchor(bodyText.rectTransform, 0f, 0f, 1f, 1f, 28f, 52f, -28f, -66f);

        hintText = Txt(inner, "Hint", 24, Muted, FontStyles.Italic, TextAlignmentOptions.Right, false);
        Anchor(hintText.rectTransform, 0f, 0f, 1f, 0f, 28f, 12f, -28f, 46f);
    }

    static void Anchor(RectTransform rt, float minX, float minY, float maxX, float maxY,
                       float left, float bottom, float right, float top)
    {
        rt.anchorMin = new Vector2(minX, minY);
        rt.anchorMax = new Vector2(maxX, maxY);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(right, top);
    }

    static RectTransform Img(RectTransform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return go.GetComponent<RectTransform>();
    }

    static TMP_Text Txt(RectTransform parent, string name, float size, Color color, FontStyles style,
                        TextAlignmentOptions align, bool wrap)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = align;
        t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Ellipsis;
        t.raycastTarget = false;
        return t;
    }
}