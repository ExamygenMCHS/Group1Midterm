// QuestBoardPopup.cs
// Put this on the same object as QuestBoard (the sign). When the player walks close,
// a quest panel fades in on the left side of the screen; it fades out when they leave.
// The UI is built in code, so there is nothing to wire up except telling it who the player is:
//   - tag your player object "Player" (Inspector > Tag dropdown), or
//   - drag the player into the "Player" field on this component.

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(QuestBoard))]
public class QuestBoardPopup : MonoBehaviour
{
    [Header("Who triggers it")]
    public Transform player;
    public string playerTag = "Player";

    [Header("Distance (metres, ignores height)")]
    public float showDistance = 4f;
    public float hideDistance = 5.5f;   // a bit larger than showDistance so it doesn't flicker at the edge

    [Header("Look")]
    public Vector2 screenOffset = new Vector2(24f, 0f);   // from the left edge, vertically centred
    public float fadeSpeed = 8f;
    public int sortingOrder = 50;

    class Row
    {
        public TMP_Text title, progress, reward;
        public RectTransform fill;
    }

    static readonly Color Trim = new Color(0.74f, 0.52f, 0.33f);
    static readonly Color Parchment = new Color(0.93f, 0.85f, 0.66f);
    static readonly Color RowBack = new Color(0.90f, 0.80f, 0.58f);
    static readonly Color Ink = new Color(0.27f, 0.17f, 0.09f);
    static readonly Color Gold = new Color(0.45f, 0.30f, 0.05f);
    static readonly Color BarBack = new Color(0.55f, 0.42f, 0.28f);
    static readonly Color BarFill = new Color(0.42f, 0.70f, 0.28f);

    QuestBoard board;
    CanvasGroup group;
    readonly List<Row> rows = new List<Row>();
    bool shown;
    float findTimer;
    bool warned;

    void Start()
    {
        board = GetComponent<QuestBoard>();
        BuildUI();
        board.Changed += OnBoardChanged;
        OnBoardChanged();
    }

    void OnDestroy()
    {
        if (board != null) board.Changed -= OnBoardChanged;
    }

    void Update()
    {
        if (group == null) return;
        if (player == null) FindPlayer();

        bool near = shown;
        if (player != null)
        {
            Vector3 a = player.position, b = transform.position;
            a.y = 0f; b.y = 0f;
            float d = (a - b).magnitude;
            if (!shown && d <= showDistance) near = true;
            else if (shown && d > hideDistance) near = false;
        }

        if (near != shown)
        {
            shown = near;
            if (shown) OnBoardChanged();
        }

        group.alpha = Mathf.MoveTowards(group.alpha, shown ? 1f : 0f, fadeSpeed * Time.unscaledDeltaTime);
    }

    void FindPlayer()
    {
        findTimer -= Time.unscaledDeltaTime;
        if (findTimer > 0f) return;
        findTimer = 1f;

        try
        {
            var go = GameObject.FindWithTag(playerTag);
            if (go != null) player = go.transform;
        }
        catch (UnityException) { /* tag doesn't exist in this project */ }

        if (player == null && !warned)
        {
            warned = true;
            Debug.LogWarning("QuestBoardPopup: no player found. Tag your player '" + playerTag +
                             "' or drag it into the Player field on the Quest Board Popup component.");
        }
    }

    void OnBoardChanged()
    {
        if (board == null) return;
        for (int i = 0; i < rows.Count && i < board.slots.Count; i++)
        {
            string title, progress, reward;
            float fill;
            board.GetDisplay(board.slots[i], out title, out progress, out reward, out fill);
            rows[i].title.text = title;
            rows[i].progress.text = progress;
            rows[i].reward.text = reward;
            rows[i].fill.anchorMax = new Vector2(Mathf.Clamp01(fill), 1f);
        }
    }

    // ------------------------------------------------------------------
    // UI (built once, in code)
    // ------------------------------------------------------------------
    void BuildUI()
    {
        var canvasGo = new GameObject("QuestPopupCanvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        group = canvasGo.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;   // never steals clicks from your game UI

        int n = Mathf.Max(1, board.slots.Count);
        const float width = 440f, headerH = 70f, rowH = 96f, pad = 12f;
        float height = headerH + n * rowH + pad;

        var panel = Img(canvasGo.GetComponent<RectTransform>(), "Panel", Trim);
        panel.anchorMin = new Vector2(0f, 0.5f);
        panel.anchorMax = new Vector2(0f, 0.5f);
        panel.pivot = new Vector2(0f, 0.5f);
        panel.anchoredPosition = screenOffset;
        panel.sizeDelta = new Vector2(width, height);

        var inner = Img(panel, "Inner", Parchment);
        inner.anchorMin = Vector2.zero;
        inner.anchorMax = Vector2.one;
        inner.offsetMin = new Vector2(6f, 6f);
        inner.offsetMax = new Vector2(-6f, -6f);

        var header = Txt(inner, "Header", "QUEST BOARD", 38, Ink, FontStyles.Bold, TextAlignmentOptions.Center);
        TopStretch(header.rectTransform, 0f, 1f, 0f, -62f, 0f, -10f);

        var line = Img(inner, "Line", Trim);
        TopStretch(line, 0f, 1f, 16f, -66f, -16f, -64f);

        for (int i = 0; i < n; i++)
        {
            float top = -(headerH + i * rowH);

            var rowBg = Img(inner, "Row" + (i + 1), RowBack);
            TopStretch(rowBg, 0f, 1f, 10f, top - rowH + 6f, -10f, top);

            var row = new Row();
            row.title = Txt(rowBg, "Title", "Quest", 30, Ink, FontStyles.Bold, TextAlignmentOptions.Left);
            TopStretch(row.title.rectTransform, 0f, 1f, 10f, -42f, -10f, -6f);

            row.progress = Txt(rowBg, "Progress", "0 / 0", 26, Ink, FontStyles.Normal, TextAlignmentOptions.Left);
            TopStretch(row.progress.rectTransform, 0f, 0.5f, 10f, -68f, 0f, -42f);

            row.reward = Txt(rowBg, "Reward", "+$ 0", 26, Gold, FontStyles.Bold, TextAlignmentOptions.Right);
            TopStretch(row.reward.rectTransform, 0.5f, 1f, 0f, -68f, -10f, -42f);

            var barBack = Img(rowBg, "BarBack", BarBack);
            TopStretch(barBack, 0f, 1f, 10f, -82f, -10f, -72f);

            row.fill = Img(barBack, "BarFill", BarFill);
            row.fill.anchorMin = new Vector2(0f, 0f);
            row.fill.anchorMax = new Vector2(0f, 1f);
            row.fill.offsetMin = Vector2.zero;
            row.fill.offsetMax = Vector2.zero;

            rows.Add(row);
        }
    }

    // Anchors the rect across the top edge of its parent (anchorMinX..anchorMaxX) and sets pixel offsets.
    static void TopStretch(RectTransform rt, float anchorMinX, float anchorMaxX,
                           float left, float bottomFromTop, float right, float topFromTop)
    {
        rt.anchorMin = new Vector2(anchorMinX, 1f);
        rt.anchorMax = new Vector2(anchorMaxX, 1f);
        rt.offsetMin = new Vector2(left, bottomFromTop);
        rt.offsetMax = new Vector2(right, topFromTop);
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

    static TMP_Text Txt(RectTransform parent, string name, string text, float size, Color color,
                        FontStyles style, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Ellipsis;
        t.raycastTarget = false;
        return t;
    }
}