using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

//the crafting window of the workbench in the cabin: the wood and stone the player has (bag + chest), and one row per
//recipe with its icon, name, a line about it, the cost (red when short) and a Craft button.
//It is built in code the first time the bench is used, in the trader shop's colours (the chest window's style).
//While it is open the farm controls wait, the same way the trader's shop pauses them, and Esc or the X closes it.
public class WorkbenchPanel : MonoBehaviour
{
    //one recipe's row
    public class Row
    {
        public CraftingRecipe recipe;
        public Button craftButton;
        public TMP_Text craftLabel;
        public readonly List<TMP_Text> costLabels = new List<TMP_Text>();
    }

    private const float WindowWidth = 1180f;

    private static readonly Color Wood = new Color(0.34f, 0.25f, 0.13f, 1f);
    private static readonly Color Parchment = new Color(0.95f, 0.88f, 0.71f, 1f);
    private static readonly Color RowColor = new Color(0.89f, 0.79f, 0.58f, 1f);
    private static readonly Color SlotColor = new Color(0.62f, 0.42f, 0.2f, 1f);
    private static readonly Color ButtonColor = new Color(0.38f, 0.7f, 0.28f, 1f);
    private static readonly Color Short = new Color(0.78f, 0.16f, 0.1f, 1f);
    private static readonly Color Done = new Color(0.22f, 0.5f, 0.16f, 1f);

    private static WorkbenchPanel activePanel;
    public static bool IsAnyOpen { get { return activePanel != null; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { activePanel = null; }

    private ChestPanel.Style style;
    private CraftingRecipe[] recipes;
    private Canvas canvas;
    private GraphicRaycaster raycaster;
    private Button closeButton;
    private TMP_Text messageLabel;
    private readonly List<Row> rows = new List<Row>();
    private readonly List<ResourceData> stockResources = new List<ResourceData>();
    private readonly List<TMP_Text> stockLabels = new List<TMP_Text>();

    private readonly List<Behaviour> suspended = new List<Behaviour>();
    private FarmInventory inventory;
    private WorldInteractor player;
    private Workbench owner;
    private int openedFrame = -1;
    private bool closing;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;

    public bool IsOpen { get; private set; }
    public Workbench Owner { get { return owner; } }
    public IReadOnlyList<Row> Rows { get { return rows; } }
    public string Message { get { return messageLabel != null ? messageLabel.text : ""; } }

    public static WorkbenchPanel Create(Transform parent, ChestPanel.Style style, CraftingRecipe[] recipes)
    {
        GameObject go = new GameObject("Workbench Window");
        go.transform.SetParent(parent, false);
        WorkbenchPanel panel = go.AddComponent<WorkbenchPanel>();
        panel.style = style ?? new ChestPanel.Style();
        panel.recipes = recipes ?? new CraftingRecipe[0];
        panel.Build();
        panel.SetVisible(false);
        return panel;
    }

    public Row RowOf(CraftingRecipe recipe)
    {
        foreach (Row row in rows)
            if (row.recipe == recipe)
                return row;
        return null;
    }

    // ---------------------------------------------------------------- opening and closing

    public bool TryOpen(WorldInteractor user, Workbench bench)
    {
        if (IsAnyOpen || ChestPanel.IsAnyOpen || TraderShopPanel.IsAnyOpen || user == null || bench == null || FarmFund.Instance == null)
            return false;
        player = user;
        owner = bench;
        inventory = FarmFund.Instance.Inventory;
        inventory.inventoryChangedEvent.AddListener(Refresh);
        inventory.chestChangedEvent.AddListener(Refresh);
        activePanel = this;
        IsOpen = true;
        closing = false;
        openedFrame = Time.frameCount;
        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        SuspendGameplay();
        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        SetVisible(true);
        messageLabel.text = "";
        Refresh();
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(closeButton.gameObject);
        PlayPanelSound();
        return true;
    }

    public void Close()
    {
        if (!IsOpen)
            return;
        IsOpen = false;
        closing = true;
        SetVisible(false);
        PlayPanelSound();
        //gameplay stays paused for the rest of this frame, so the key that closed the window does not also act on the farm
    }

    private void Update()
    {
        if (!IsOpen || Time.frameCount == openedFrame)
            return;
        Keyboard keyboard = Keyboard.current;
        bool closeKey = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        if (closeKey || player == null || !player.gameObject.activeInHierarchy || owner == null || !owner.isActiveAndEnabled)
            Close();
    }

    private void LateUpdate()
    {
        if (closing)
            ReleaseControls();
    }

    private void OnDisable()
    {
        ReleaseControls();
    }

    private void OnDestroy()
    {
        ReleaseControls();
    }

    private void SuspendGameplay()
    {
        foreach (GameObject root in player.gameObject.scene.GetRootGameObjects())
            foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component is PlayerMove movement && movement.isActiveAndEnabled && movement.rb != null)
                    movement.StopPlayer();
                if (component is FarmBag bag && bag.isActiveAndEnabled && bag.IsBagOpen())
                    bag.SetBagOpen(false);
                if (component is InteractionPrompt prompt && prompt.isActiveAndEnabled)
                    prompt.Hide();
                if (component is PlayerMove || component is PlayerInteractPoint || component is PlantManager ||
                    component is Hotbar || component is WorldInteractor || component is FarmBag || component is TimeFastForward)
                    Suspend(component);
            }
    }

    private void Suspend(Behaviour control)
    {
        if (control == null || !control.enabled || suspended.Contains(control))
            return;
        suspended.Add(control);
        control.enabled = false;
    }

    private void ReleaseControls()
    {
        if (activePanel != this)
            return;
        IsOpen = false;
        closing = false;
        SetVisible(false);
        foreach (Behaviour control in suspended)
            if (control != null)
                control.enabled = true;
        suspended.Clear();
        if (inventory != null)
        {
            inventory.inventoryChangedEvent.RemoveListener(Refresh);
            inventory.chestChangedEvent.RemoveListener(Refresh);
        }
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
        activePanel = null;
        player = null;
        owner = null;
    }

    private void SetVisible(bool visible)
    {
        if (canvas != null)
            canvas.enabled = visible;
        if (raycaster != null)
            raycaster.enabled = visible;
    }

    private void PlayPanelSound()
    {
        if (player != null && player.TryGetComponent(out FarmPlayerAudio playerAudio))
            playerAudio.PlayUiClick();
    }

    // ---------------------------------------------------------------- crafting

    //what the Craft button does; false (and nothing taken) when the recipe is owned already or the player is short
    public bool Craft(CraftingRecipe recipe)
    {
        if (inventory == null && FarmFund.Instance != null)
            inventory = FarmFund.Instance.Inventory;
        if (inventory == null || recipe == null)
            return false;
        if (inventory.IsCraftedResultOwned(recipe.result))
        {
            ShowMessage("You already have the " + recipe.displayName.ToLower() + ".", Short);
            return false;
        }
        if (!inventory.TryCraft(recipe))
        {
            ShowMessage("Not enough: you need " + Missing(recipe) + ".", Short);
            return false;
        }
        NpcQuestEvents.Crafted(recipe);//NPC quest lines: this recipe was crafted
        if (owner != null)
            owner.PlayCraftSound();
        ShowMessage(recipe.CraftedMessage(), Done);
        Refresh();
        return true;
    }

    //"8 more wood and 3 more stone"
    private string Missing(CraftingRecipe recipe)
    {
        var parts = new List<string>();
        foreach (CraftingRecipe.Ingredient ingredient in recipe.ingredients)
        {
            if (ingredient == null || ingredient.resource == null)
                continue;
            int lacking = ingredient.amount - inventory.GetCraftingStock(ingredient.resource);
            if (lacking > 0)
                parts.Add(lacking + " more " + ingredient.resource.LowerName());
        }
        return parts.Count == 0 ? "more materials" : string.Join(" and ", parts);
    }

    private void ShowMessage(string text, Color color)
    {
        messageLabel.text = text;
        messageLabel.color = color;
    }

    public void Refresh()
    {
        if (inventory == null)
            return;
        for (int i = 0; i < stockResources.Count; i++)
            stockLabels[i].text = inventory.GetCraftingStock(stockResources[i]).ToString();
        foreach (Row row in rows)
        {
            bool owned = inventory.IsCraftedResultOwned(row.recipe.result);
            int n = 0;
            foreach (CraftingRecipe.Ingredient ingredient in row.recipe.ingredients)
            {
                if (ingredient == null || ingredient.resource == null)
                    continue;
                int have = inventory.GetCraftingStock(ingredient.resource);
                TMP_Text label = row.costLabels[n++];
                label.text = have + "/" + ingredient.amount;
                label.color = owned || have >= ingredient.amount ? Wood : Short;//nothing is short of a thing already owned
            }
            row.craftLabel.text = owned ? "Owned" : "Craft";
            row.craftButton.interactable = !owned && inventory.CanCraft(row.recipe);
        }
    }

    // ---------------------------------------------------------------- building the window

    private void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        raycaster = gameObject.AddComponent<GraphicRaycaster>();

        Image dim = MakeImage("Dim", transform, null, new Color(0.055f, 0.045f, 0.025f, 0.6f));
        Stretch(dim.rectTransform, 0f);

        Image window = MakeImage("Window", transform, style.rounded, Wood);
        window.rectTransform.sizeDelta = Vector2.zero;
        VerticalLayoutGroup outer = window.gameObject.AddComponent<VerticalLayoutGroup>();
        outer.padding = new RectOffset(10, 10, 10, 10);
        outer.childControlWidth = true;
        outer.childControlHeight = true;
        outer.childForceExpandWidth = true;
        outer.childForceExpandHeight = true;
        ContentSizeFitter fit = window.gameObject.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Image inner = MakeImage("Inner", window.transform, style.rounded, Parchment);
        Fixed(inner.gameObject, WindowWidth, -1f);
        VerticalLayoutGroup column = inner.gameObject.AddComponent<VerticalLayoutGroup>();
        column.padding = new RectOffset(30, 30, 22, 22);
        column.spacing = 14f;
        column.childControlWidth = true;
        column.childControlHeight = true;
        column.childForceExpandWidth = true;
        column.childForceExpandHeight = false;

        //title row: the name and the close button
        RectTransform titleRow = HRow("Title Row", inner.transform, 56f);
        TMP_Text title = MakeText("Title", titleRow, "Workbench", 42f, Wood, TextAlignmentOptions.Left, FontStyles.Bold);
        Flexible(title.gameObject, 1f);
        Image close = MakeImage("Close", titleRow, style.circle != null ? style.circle : style.rounded, SlotColor);
        Fixed(close.gameObject, 52f, 52f);
        closeButton = close.gameObject.AddComponent<Button>();
        closeButton.onClick.AddListener(Close);
        TMP_Text x = MakeText("X", close.transform, "X", 30f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        Stretch(x.rectTransform, 0f);

        //what the player has to craft with: every resource the recipes use, counted in the bag and the chest
        foreach (CraftingRecipe recipe in recipes)
            if (recipe != null)
                foreach (CraftingRecipe.Ingredient ingredient in recipe.ingredients)
                    if (ingredient != null && ingredient.resource != null && !stockResources.Contains(ingredient.resource))
                        stockResources.Add(ingredient.resource);
        RectTransform stockRow = HRow("Stock Row", inner.transform, 44f);
        stockRow.GetComponent<HorizontalLayoutGroup>().spacing = 10f;
        stockRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
        TMP_Text have = MakeText("Stock Label", stockRow, "You have (bag + chest):", 26f, Wood, TextAlignmentOptions.Left, FontStyles.Bold);
        Fixed(have.gameObject, 330f, 40f);
        foreach (ResourceData resource in stockResources)
        {
            Image icon = MakeImage("Stock Icon " + resource.displayName, stockRow, resource.item != null ? resource.item.itemSprite : null, Color.white);
            icon.preserveAspect = true;
            Fixed(icon.gameObject, 40f, 40f);
            TMP_Text count = MakeText("Stock " + resource.displayName, stockRow, "0", 28f, Wood, TextAlignmentOptions.Left, FontStyles.Bold);
            Fixed(count.gameObject, 90f, 40f);
            stockLabels.Add(count);
        }
        Flexible(new GameObject("Spacer", typeof(RectTransform)), 1f).transform.SetParent(stockRow, false);

        foreach (CraftingRecipe recipe in recipes)
            if (recipe != null)
                rows.Add(MakeRow(inner.transform, recipe));

        messageLabel = MakeText("Message", inner.transform, "", 26f, Done, TextAlignmentOptions.Center, FontStyles.Bold);
        messageLabel.textWrappingMode = TextWrappingModes.Normal;
        Fixed(messageLabel.gameObject, -1f, 64f);
        TMP_Text hint = MakeText("Hint", inner.transform, "Wood and stone come from your bag first, then the chest.     Esc: close",
            22f, SlotColor, TextAlignmentOptions.Center, FontStyles.Normal);
        Fixed(hint.gameObject, -1f, 28f);
    }

    private Row MakeRow(Transform parent, CraftingRecipe recipe)
    {
        var row = new Row { recipe = recipe };
        Image back = MakeImage("Row - " + recipe.displayName, parent, style.rounded, RowColor);
        HorizontalLayoutGroup layout = back.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(14, 18, 10, 10);
        layout.spacing = 18f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        layout.childAlignment = TextAnchor.MiddleLeft;
        Fixed(back.gameObject, -1f, 104f);

        Image frame = MakeImage("Icon Frame", back.transform, style.rounded, SlotColor);
        Fixed(frame.gameObject, 84f, 84f);
        Image icon = MakeImage("Icon", frame.transform, recipe.icon, Color.white);
        icon.preserveAspect = true;
        Stretch(icon.rectTransform, 8f);

        GameObject text = new GameObject("Text", typeof(RectTransform));
        text.transform.SetParent(back.transform, false);
        VerticalLayoutGroup lines = text.AddComponent<VerticalLayoutGroup>();
        lines.childControlWidth = true;
        lines.childControlHeight = true;
        lines.childForceExpandWidth = true;
        lines.childForceExpandHeight = false;
        lines.spacing = 2f;
        Flexible(text, 1f);
        TMP_Text name = MakeText("Name", text.transform, recipe.displayName, 30f, Wood, TextAlignmentOptions.Left, FontStyles.Bold);
        Fixed(name.gameObject, -1f, 38f);
        TMP_Text description = MakeText("Description", text.transform, recipe.description, 22f, SlotColor, TextAlignmentOptions.Left, FontStyles.Normal);
        description.overflowMode = TextOverflowModes.Ellipsis;
        Fixed(description.gameObject, -1f, 30f);

        foreach (CraftingRecipe.Ingredient ingredient in recipe.ingredients)
        {
            if (ingredient == null || ingredient.resource == null)
                continue;
            Image costIcon = MakeImage("Cost Icon " + ingredient.resource.displayName, back.transform,
                ingredient.resource.item != null ? ingredient.resource.item.itemSprite : null, Color.white);
            costIcon.preserveAspect = true;
            Fixed(costIcon.gameObject, 40f, 40f);
            TMP_Text cost = MakeText("Cost " + ingredient.resource.displayName, back.transform, "0/" + ingredient.amount, 26f, Wood,
                TextAlignmentOptions.Left, FontStyles.Bold);
            Fixed(cost.gameObject, 86f, 40f);
            row.costLabels.Add(cost);
        }

        Image button = MakeImage("Craft " + recipe.displayName, back.transform, style.rounded, ButtonColor);
        Fixed(button.gameObject, 170f, 58f);
        row.craftButton = button.gameObject.AddComponent<Button>();
        row.craftButton.onClick.AddListener(() => Craft(recipe));
        row.craftLabel = MakeText("Label", button.transform, "Craft", 28f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        Stretch(row.craftLabel.rectTransform, 4f);
        return row;
    }

    private static RectTransform HRow(string name, Transform parent, float height)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        HorizontalLayoutGroup row = go.AddComponent<HorizontalLayoutGroup>();
        row.childControlWidth = true;
        row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;
        row.childAlignment = TextAnchor.MiddleCenter;
        Fixed(go, -1f, height);
        return (RectTransform)go.transform;
    }

    private Image MakeImage(string name, Transform parent, Sprite sprite, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        image.color = color;
        return image;
    }

    private TMP_Text MakeText(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align, FontStyles fontStyle)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI label = go.AddComponent<TextMeshProUGUI>();
        if (style.font != null)
            label.font = style.font;
        label.text = text;
        label.fontSize = size;
        label.color = color;
        label.alignment = align;
        label.fontStyle = fontStyle;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
        return label;
    }

    private static void Stretch(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, inset);
        rect.offsetMax = new Vector2(-inset, -inset);
    }

    private static void Fixed(GameObject go, float width, float height)
    {
        LayoutElement element = go.GetComponent<LayoutElement>();
        if (element == null)
            element = go.AddComponent<LayoutElement>();
        if (width >= 0f)
            element.preferredWidth = element.minWidth = width;
        if (height >= 0f)
            element.preferredHeight = element.minHeight = height;
    }

    private static GameObject Flexible(GameObject go, float weight)
    {
        LayoutElement element = go.GetComponent<LayoutElement>();
        if (element == null)
            element = go.AddComponent<LayoutElement>();
        element.flexibleWidth = weight;
        return go;
    }
}