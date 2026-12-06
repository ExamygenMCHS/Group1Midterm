using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using TMPro;

//placing sprinklers, aimed like the fishing cast: with a sprinkler in the hand (selected in the hotbar) the mouse aims
//at the ground, the aim snaps to the nearest corner point between the plots, and a see-through copy of the sprinkler
//with its footprint (the plots it will water) shows there. Green: a left click places it. Red: it cannot go there (no
//well, too far from the farmer, a sprinkler already stands there); a click then says why.
//X picks up the placed sprinkler nearest the farmer (within pickupReach). X is not E or Space on purpose, so a
//sprinkler never takes tilling, watering, planting or harvesting away from the plots around it. A small hint line
//("X  Pick up sprinkler") shows above the E prompt and never replaces it.
//It sits on the "Sprinklers" object of The Farm next to the SprinklerField.
[DefaultExecutionOrder(-5)]//after the Hotbar has read the number keys this frame
public class SprinklerPlacer : MonoBehaviour
{
    [SerializeField]
    private SprinklerField field;
    [SerializeField]
    private Hotbar hotbar;
    [SerializeField]
    private PlayerStateControl playerStateControl;
    [SerializeField]
    private PlayerMove playerMove;
    [Tooltip("Empty: the main camera")]
    [SerializeField]
    private Camera aimCamera;

    [Header("Aim")]
    [SerializeField]
    private float reach = 3f;//metres from the farmer to the corner
    [SerializeField]
    private float snapRadius = 1.2f;//the aim snaps to a corner this close to the mouse on the ground
    [SerializeField]
    private float showWithin = 10f;//no hologram out in the fields far away from the farmer

    [Header("Pick up")]
    [SerializeField]
    private Key pickupKey = Key.X;//F fast-forwards the clock, Q, R, G and C are taken too
    [SerializeField]
    private float pickupReach = 0.9f;//metres from the farmer: standing on any of the 4 plots around the corner
    [Tooltip("Empty: made at Play above the E prompt")]
    [SerializeField]
    private TMP_Text pickupHint;
    [SerializeField]
    private Vector2 hintOffset = new Vector2(0f, 72f);//above the E prompt's box

    [Header("Hologram")]
    [SerializeField]
    private Material hologramMaterial;//see-through, tinted with the colours below
    [SerializeField]
    private Transform footprint;//a flat square one unit across, lying on the ground
    [SerializeField]
    private Renderer footprintRenderer;
    [SerializeField]
    private Color goodColor = new Color(0.35f, 1.0f, 0.45f, 0.55f);
    [SerializeField]
    private Color badColor = new Color(1.0f, 0.22f, 0.2f, 0.6f);
    [SerializeField]
    private float footprintAlpha = 0.45f;//the footprint is fainter than the sprinkler
    [SerializeField]
    private float lift = 0.07f;//the footprint floats just above the plots

    [Header("Sound")]
    [SerializeField]
    private AudioSource placeAudio;
    [SerializeField]
    private AudioClip placeSound;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private MaterialPropertyBlock block;
    private Transform[] ghosts;//one see-through copy per kind, made the first time it is needed
    private Renderer[][] ghostRenderers;
    private SprinklerData held;
    private bool aimVisible = false;
    private SprinklerField.Corner aimCorner;
    private SprinklerField.Problem aimProblem = SprinklerField.Problem.NoCorner;
    private bool hasOverride = false;
    private Vector3 aimOverride;
    private bool shown = true;//so the first frame hides everything

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (field == null)
            field = GetComponent<SprinklerField>();
    }

    private void Start()
    {
        int count = field != null && field.Kinds != null ? field.Kinds.Length : 0;
        ghosts = new Transform[count];
        ghostRenderers = new Renderer[count][];
        SetShown(-1);
        if (pickupHint == null)
            pickupHint = MakeHint();
        if (pickupHint != null)
            pickupHint.gameObject.SetActive(false);
    }

    private void Update()
    {
        UpdatePickup();
        held = KindInHand();
        UpdateAim();
        if (!aimVisible)
        {
            SetShown(-1);
            return;
        }
        int index = System.Array.IndexOf(field.Kinds, held);
        SetShown(index);
        bool good = aimProblem == SprinklerField.Problem.None;
        Color color = good ? goodColor : badColor;
        Vector3 at = aimCorner.position;
        if (ghosts[index] != null)
        {
            ghosts[index].position = at;
            block.SetColor(BaseColorId, color);
            foreach (Renderer r in ghostRenderers[index])
                if (r != null)
                    r.SetPropertyBlock(block);
        }
        if (footprint != null)
        {
            float size = 2f * held.reach * field.Pitch - 0.06f;
            footprint.position = at + Vector3.up * lift;
            footprint.localScale = new Vector3(size, 1f, size);
            if (footprintRenderer != null)
            {
                Color faint = color;
                faint.a *= footprintAlpha;
                block.SetColor(BaseColorId, faint);
                footprintRenderer.SetPropertyBlock(block);
            }
        }
        if (ClickPressed())
            TryPlaceAtAim();
    }

    // ---------------------------------------------------------------- what is in the hand, where it aims

    //the sprinkler kind of the item in the hand (null: no sprinkler)
    private SprinklerData KindInHand()
    {
        if (hotbar == null || field == null || field.Kinds == null)
            return null;
        InventoryItemData item = hotbar.GetSlot(hotbar.GetSelectedSlot()).item;
        if (item == null)
            return null;
        foreach (SprinklerData kind in field.Kinds)
            if (kind != null && kind.item == item)
                return kind;
        return null;
    }

    private void UpdateAim()
    {
        aimVisible = false;
        if (held == null || MenuOpen() || (playerStateControl != null && !playerStateControl.CanStartAction()))
            return;
        Vector3 point;
        if (hasOverride)
            point = aimOverride;
        else
        {
            Camera cam = aimCamera != null ? aimCamera : Camera.main;
            if (cam == null || Mouse.current == null || PointerOverUi())
                return;
            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter))
                return;
            point = ray.GetPoint(enter);
        }
        Vector3 from = FarmerPosition();
        if (Flat(point - from).magnitude > showWithin)
            return;
        SprinklerField.Corner corner = field.NearestCorner(point, snapRadius);
        if (!corner.IsValid)
            return;
        aimCorner = corner;
        aimProblem = field.ProblemAt(held, corner, from, reach);
        aimVisible = true;
    }

    private Vector3 FarmerPosition()
    {
        return hotbar != null ? hotbar.transform.position : transform.position;
    }

    //the bag or a window is open: the mouse belongs to them
    private bool MenuOpen()
    {
        FarmBag bag = hotbar != null ? hotbar.GetBag() : null;
        return TraderShopPanel.IsAnyOpen || ChestPanel.IsAnyOpen || WorkbenchPanel.IsAnyOpen || (bag != null && bag.IsShown() && bag.IsBagOpen());
    }

    private static bool PointerOverUi()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    private bool ClickPressed()
    {
        return !hasOverride && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !PointerOverUi() && !MenuOpen();
    }

    // ---------------------------------------------------------------- placing

    //what a left click does: places the sprinkler in the hand on the aimed corner, or says why it cannot go there
    public bool TryPlaceAtAim()
    {
        if (!aimVisible || held == null)
            return false;
        if (aimProblem != SprinklerField.Problem.None)
        {
            if (hotbar != null)
                hotbar.TellRejection(SprinklerField.Explain(aimProblem));
            return false;
        }
        PlacedSprinkler placed = field.Place(held, aimCorner);
        if (placed == null)
            return false;
        if (placeAudio != null && placeSound != null)
            placeAudio.PlayOneShot(placeSound);
        if (playerMove != null)
            playerMove.FaceToward(aimCorner.position);
        if (hotbar != null)
            hotbar.Tell(held.displayName + " placed: it waters " + held.PlotsWatered + " plots every morning.");
        aimProblem = field.ProblemAt(held, aimCorner, FarmerPosition(), reach);//the corner is taken now
        return true;
    }

    // ---------------------------------------------------------------- picking up (X)

    //the hint while a placed sprinkler is in reach; X picks it up
    private void UpdatePickup()
    {
        PlacedSprinkler near = SprinklerInReach();
        bool show = near != null;
        if (pickupHint != null && pickupHint.gameObject.activeSelf != show)
            pickupHint.gameObject.SetActive(show);
        if (show && !hasOverride && Keyboard.current != null && Keyboard.current[pickupKey].wasPressedThisFrame)
            near.PickUp(hotbar);
    }

    //the placed sprinkler X would pick up now (null: none in reach, a window or the bag is open, or the farmer is busy)
    public PlacedSprinkler SprinklerInReach()
    {
        if (field == null || field.PlacedCount == 0 || MenuOpen() || (playerStateControl != null && !playerStateControl.CanStartAction()))
            return null;
        return field.NearestPlaced(FarmerPosition(), pickupReach);
    }

    //what X does: picks up the sprinkler in reach (false: none)
    public bool TryPickUp()
    {
        PlacedSprinkler near = SprinklerInReach();
        return near != null && near.PickUp(hotbar);
    }

    //a small line of text on the HUD canvas just above the E prompt (the prompt keeps its own box)
    private TMP_Text MakeHint()
    {
        InteractionPrompt prompt = FindAnyObjectByType<InteractionPrompt>(FindObjectsInactive.Include);
        Canvas canvas = prompt != null ? prompt.GetComponentInParent<Canvas>(true) : null;
        if (canvas == null)
            return null;
        RectTransform anchor = prompt.transform as RectTransform;
        GameObject go = new GameObject("Sprinkler Pickup Hint", typeof(RectTransform));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(anchor != null ? anchor.parent : canvas.transform, false);
        if (anchor != null)
        {
            rect.anchorMin = anchor.anchorMin;
            rect.anchorMax = anchor.anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchor.anchoredPosition + hintOffset;
        }
        rect.sizeDelta = new Vector2(420f, 36f);
        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        text.text = Hotbar.KeyTag(pickupKey.ToString()) + "  Pick up sprinkler";
        text.fontSize = 24f;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.outlineWidth = 0.2f;
        text.outlineColor = new Color32(0, 0, 0, 200);
        return text;
    }

    // ---------------------------------------------------------------- the hologram

    //shows the see-through copy of kind 'index' (-1: nothing)
    private void SetShown(int index)
    {
        bool any = index >= 0;
        if (!any && !shown)
            return;
        shown = any;
        if (footprint != null && footprint.gameObject.activeSelf != any)
            footprint.gameObject.SetActive(any);
        if (ghosts == null)
            return;
        if (any && ghosts[index] == null)
            MakeGhost(index);
        for (int i = 0; i < ghosts.Length; i++)
            if (ghosts[i] != null && ghosts[i].gameObject.activeSelf != (i == index))
                ghosts[i].gameObject.SetActive(i == index);
    }

    //a copy of the kind's model (only its meshes) in the hologram material
    private void MakeGhost(int index)
    {
        SprinklerData kind = field.Kinds[index];
        Transform model = kind != null && kind.prefab != null ? kind.prefab.transform.Find("Model") : null;
        GameObject ghost = model != null ? Instantiate(model.gameObject, transform) : new GameObject();
        ghost.name = "Hologram - " + (kind != null ? kind.displayName : "?");
        Renderer[] renderers = ghost.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in renderers)
        {
            Material[] materials = r.sharedMaterials;
            for (int m = 0; m < materials.Length; m++)
                materials[m] = hologramMaterial;
            r.sharedMaterials = materials;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        ghosts[index] = ghost.transform;
        ghostRenderers[index] = renderers;
    }

    private static Vector3 Flat(Vector3 v)
    {
        return new Vector3(v.x, 0f, v.z);
    }

    // ---------------------------------------------------------------- API for the tests and the HUD

    public bool IsPickupHintShown()
    {
        return pickupHint != null && pickupHint.gameObject.activeInHierarchy;
    }

    public SprinklerData GetKindInHand()
    {
        return held;
    }
    public bool IsAimVisible()
    {
        return aimVisible;
    }
    public bool IsAimGood()
    {
        return aimVisible && aimProblem == SprinklerField.Problem.None;
    }
    public SprinklerField.Problem GetAimProblem()
    {
        return aimProblem;
    }
    public SprinklerField.Corner GetAimCorner()
    {
        return aimCorner;
    }
    public float GetReach()
    {
        return reach;
    }
    //the colour the hologram is tinted with right now
    public Color GetHologramColor()
    {
        return IsAimGood() ? goodColor : badColor;
    }
    public Transform GetHologram()
    {
        int index = held != null && field != null ? System.Array.IndexOf(field.Kinds, held) : -1;
        return index >= 0 && ghosts != null ? ghosts[index] : null;
    }
    //for the tests: aim at this ground point instead of the mouse (a click is then never read from the mouse)
    public void SetAimOverride(Vector3 point)
    {
        hasOverride = true;
        aimOverride = point;
    }
    public void ClearAimOverride()
    {
        hasOverride = false;
    }
    //for the tests: reads the hand and the aim right now (as Update does)
    public void RefreshAim()
    {
        held = KindInHand();
        UpdateAim();
    }
}
