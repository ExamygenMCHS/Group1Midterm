using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.Events;

//a tree, rock or bush on the farm the player can harvest. Walk up with the right tool in the hand (axe for trees,
//pickaxe for rocks, sickle for bushes) and hold E: every swing costs energy like tilling and gives 1-3 wood, stone or
//seeds at the moment the tool hits. A small one is gone after 1 swing, a medium one after 2, a large one after 3.
//A cleared object is remembered by the Farm Fund's inventory (it outlives scene loads), so it stays gone until it grows
//back a few in-game days later. Which tool, animation and yield each kind has lives in the shared HarvestableSettings.
public class Harvestable : WorldInteractable
{
    public enum Kind //what the object is, decides the tool and what it gives
    {
        Tree, Rock, Bush
    }
    public enum Size //how many swings it takes (the builder sorts each object by its size)
    {
        Small, Medium, Large
    }

    [SerializeField]
    private Kind kind = Kind.Tree;
    [SerializeField]
    private Size size = Size.Medium;
    [SerializeField]
    private HarvestableSettings settings;
    [Tooltip("Stable name for the Farm Fund's list of cleared objects (set by the builder, e.g. Tree@24.6,3.6)")]
    [SerializeField]
    private string id;
    [Tooltip("Optional: found by name (DayNightController) when empty, like the farm tiles do")]
    [SerializeField]
    private DayNightControl dayNightControl;

    //fired at every swing that hits (after the yield went into the inventory), and when the object is cleared
    public UnityEvent harvestHitEvent = new UnityEvent();
    public UnityEvent clearedEvent = new UnityEvent();

    private static DayNightControl sharedClock;//one lookup per scene instead of one per object
    private static readonly WaitForSeconds RegrowRetry = new WaitForSeconds(0.5f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetHarvestableStatics()
    {
        sharedClock = null;
    }

    private Renderer[] renderers;
    private Collider[] colliders;
    private Vector3 footprintCenter;
    private float footprintRadius;
    private float reachRadius;
    private Vector3 homePosition;
    private Quaternion homeRotation;
    private Vector3 homeScale;

    private bool cleared = false;
    private int clearedDay;
    private int runsDone = 0;
    private bool waitingToRegrow = false;
    private Coroutine anim;
    private WorldInteractor worker;//the player who swings at it (for the "+2 Wood" message)
    private UnityAction hitAction;//cached so a swing does not allocate a delegate

    //prompts, rebuilt only when the swing count changes (GetPrompt is asked every frame while in reach)
    private string actionPrompt;
    private int actionPromptRuns = -1;
    private string hintPrompt;

    private void Awake()
    {
        hitAction = OnHit;
        renderers = GetComponentsInChildren<Renderer>(true);
        colliders = GetComponentsInChildren<Collider>(true);
        homePosition = transform.position;
        homeRotation = transform.rotation;
        homeScale = transform.localScale;

        //the footprint on the ground: the solid colliders, or the renderers when there are none
        bool found = false;
        Bounds bounds = new Bounds(transform.position, Vector3.zero);
        foreach (Collider c in colliders)
        {
            if (c.isTrigger)
                continue;
            if (!found)
                bounds = c.bounds;
            else
                bounds.Encapsulate(c.bounds);
            found = true;
        }
        if (!found)
        {
            foreach (Renderer r in renderers)
            {
                if (!found)
                    bounds = r.bounds;
                else
                    bounds.Encapsulate(r.bounds);
                found = true;
            }
        }
        footprintCenter = bounds.center;
        footprintRadius = Mathf.Max(bounds.extents.x, bounds.extents.z);
        reachRadius = footprintRadius + (settings != null ? settings.reach : 0.9f);

        if (string.IsNullOrEmpty(id))//not set by the builder: made from the position, which is stable as long as nothing moves
            id = kind + "@" + homePosition.x.ToString("0.0", CultureInfo.InvariantCulture) + "," + homePosition.z.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private void Start()
    {
        if (dayNightControl == null)
        {
            if (sharedClock == null)
            {
                GameObject controller = GameObject.Find("DayNightController");
                if (controller != null)
                    sharedClock = controller.GetComponent<DayNightControl>();
            }
            dayNightControl = sharedClock;
        }
        if (dayNightControl != null)
            dayNightControl.dayPassedEvent.AddListener(OnDayPassed);

        //cleared on an earlier visit: start hidden, or grow back now if its days are up
        FarmInventory inventory = Inventory();
        if (inventory != null && inventory.IsHarvestableCleared(id, out int day))
        {
            int today = Today();
            if (today < day)//the day count went back (a new Farm Fund): count the regrow days from today
            {
                inventory.ForgetHarvestableCleared(id);
                inventory.MarkHarvestableCleared(id, today);
                day = today;
            }
            cleared = true;
            clearedDay = day;
            SetColliders(false);
            SetRenderers(false);
            CheckRegrow();
        }
    }

    private void OnDestroy()
    {
        if (dayNightControl != null)
            dayNightControl.dayPassedEvent.RemoveListener(OnDayPassed);
    }

    // ---------------------------------------------------------------- WorldInteractable

    public override bool RepeatsWhileHeld => true;

    public override float DistanceOutsideReach(Vector3 playerPosition)
    {
        if (cleared)
            return float.MaxValue;
        float dx = playerPosition.x - footprintCenter.x;
        float dz = playerPosition.z - footprintCenter.z;
        float outside = Mathf.Sqrt(dx * dx + dz * dz) - reachRadius;
        //in reach it ranks behind anything else in reach (a tool on the ground, the chest, the trader stand next to a
        //tree), so the 234 trees, rocks and bushes never steal E from them: squeezed into -0.05..0
        return outside > 0f ? outside : 0.05f * outside / reachRadius;
    }

    public override string GetPrompt(WorldInteractor player)
    {
        if (cleared || settings == null)
            return null;
        if (!CanInteract(player))
            return HintPrompt();
        return ActionPrompt();
    }

    //with the seeds in the hand, or the sickle next to a tree or rock, E stays with the field (planting, harvesting):
    //the prompt is then only a hint which tool to hold
    public override bool CanInteract(WorldInteractor player)
    {
        Hotbar hotbar = player != null ? player.GetHotbar() : null;
        if (hotbar == null || settings == null)
            return true;
        if (hotbar.IsHolding(settings.For(kind).tool))
            return true;
        ToolManager.ToolType held = hotbar.GetSelectedTool();
        return held != ToolManager.ToolType.SeedBag && held != ToolManager.ToolType.Sickle;
    }

    public override void Interact(WorldInteractor player)
    {
        if (cleared || settings == null || player == null)
            return;
        HarvestableSettings.KindSettings k = settings.For(kind);
        Hotbar hotbar = player.GetHotbar();
        if (hotbar == null || !hotbar.RequireInHand(k.tool, Purpose(k)))//tells which key selects the tool
            return;
        PlayerStateControl state = player.GetPlayerStateControl();
        if (state == null || !state.CanStartAction())
            return;
        //out of energy, no swing starts (PlayerEnergy announces it)
        PlayerEnergy energy = player.GetPlayerEnergy();
        if (energy != null && !energy.TrySpendEnergy(energy.GetTileInteractionCost()))
            return;
        worker = player;
        if (!state.StartAction(k.action, hitAction))
            return;
        PlayerMove move = player.GetPlayerMove();
        if (move != null)
            move.FaceToward(footprintCenter);//the player keeps facing it while the swing plays
    }

    // ---------------------------------------------------------------- swings

    //the tool hits: the yield goes into the inventory, the object shakes, and after the last swing it is gone
    private void OnHit()
    {
        if (cleared || settings == null)
            return;
        HarvestableSettings.KindSettings k = settings.For(kind);
        int amount = Random.Range(Mathf.Min(k.minPerRun, k.maxPerRun), Mathf.Max(k.minPerRun, k.maxPerRun) + 1);
        string gained = Give(k, amount);
        runsDone++;
        Hotbar hotbar = worker != null ? worker.GetHotbar() : null;
        if (hotbar != null && gained != null)
            hotbar.Tell(gained);
        harvestHitEvent.Invoke();
        if (runsDone >= settings.RunsFor(kind, size))
            Clear(k);
        else
            StartAnim(Shake());
    }

    //puts the swing's yield into the Farm Fund's inventory; returns the message ("+2 Wood")
    private string Give(HarvestableSettings.KindSettings k, int amount)
    {
        FarmInventory inventory = Inventory();
        if (inventory == null || amount <= 0)
            return null;
        if (k.resource != null)
        {
            inventory.AddResource(k.resource, amount);
            NpcQuestEvents.Foraged(k.resource, amount);//NPC quest lines: something was foraged
            return "+" + amount + " " + k.resource.displayName;
        }
        if (k.seedPool == null || k.seedPool.Length == 0)
            return null;
        //every seed is a random crop of the pool; the same crop rolled twice is counted together in the message
        PlantData[] rolled = new PlantData[amount];
        int[] counts = new int[amount];
        int kinds = 0;
        for (int i = 0; i < amount; i++)
        {
            PlantData crop = k.seedPool[Random.Range(0, k.seedPool.Length)];
            if (crop == null)
                continue;
            inventory.AddSeeds(crop, 1);
            int slot = System.Array.IndexOf(rolled, crop, 0, kinds);
            if (slot < 0)
            {
                slot = kinds++;
                rolled[slot] = crop;
            }
            counts[slot]++;
        }
        string message = null;
        for (int i = 0; i < kinds; i++)
        {
            string part = "+" + counts[i] + " " + rolled[i].cropName.ToLower() + (counts[i] == 1 ? " seed" : " seeds");
            message = message == null ? part : message + "  " + part;
        }
        return message;
    }

    //the last swing: the object falls or shrinks away, and the Farm Fund remembers it is gone
    private void Clear(HarvestableSettings.KindSettings k)
    {
        cleared = true;
        runsDone = 0;
        clearedDay = Today();
        SetColliders(false);//the player can walk through at once
        FarmInventory inventory = Inventory();
        if (inventory != null)
            inventory.MarkHarvestableCleared(id, clearedDay);
        StartAnim(k.fallsOver ? Fall() : ShrinkAway());
        clearedEvent.Invoke();
    }

    // ---------------------------------------------------------------- growing back

    private void OnDayPassed()
    {
        if (cleared)
            CheckRegrow();
    }

    private void CheckRegrow()
    {
        if (!cleared || waitingToRegrow || settings == null)
            return;
        if (Today() - clearedDay < Mathf.Max(1, settings.For(kind).regrowDays))
            return;
        waitingToRegrow = true;
        StartCoroutine(RegrowWhenFree());
    }

    //it does not grow back around the player: wait until they stepped away
    private IEnumerator RegrowWhenFree()
    {
        while (PlayerInside())
            yield return RegrowRetry;
        waitingToRegrow = false;
        cleared = false;
        runsDone = 0;
        FarmInventory inventory = Inventory();
        if (inventory != null)
            inventory.ForgetHarvestableCleared(id);
        SetRenderers(true);
        SetColliders(true);
        StartAnim(GrowIn());
    }

    private bool PlayerInside()
    {
        WorldInteractor player = WorldInteractor.Active;
        if (player == null)
            return false;
        Vector3 p = player.transform.position;
        float dx = p.x - footprintCenter.x;
        float dz = p.z - footprintCenter.z;
        float r = footprintRadius + 0.5f;
        return dx * dx + dz * dz < r * r;
    }

    // ---------------------------------------------------------------- animations (short, only while they play)

    private void StartAnim(IEnumerator routine)
    {
        if (anim != null)
            StopCoroutine(anim);
        RestoreTransform();
        anim = StartCoroutine(routine);
    }

    private void RestoreTransform()
    {
        transform.SetPositionAndRotation(homePosition, homeRotation);
        transform.localScale = homeScale;
    }

    //tips away from the player (the axis the swing pushes it around)
    private Vector3 PushAxis()
    {
        Vector3 away = footprintCenter - (worker != null ? worker.transform.position : footprintCenter - Vector3.forward);
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f)
            away = Vector3.forward;
        return Vector3.Cross(Vector3.up, away.normalized);
    }

    private IEnumerator Shake()
    {
        Vector3 axis = PushAxis();
        float amplitude = kind == Kind.Rock ? 2.5f : kind == Kind.Bush ? 9f : 5f;
        const float seconds = 0.35f;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float k = t / seconds;
            float angle = Mathf.Sin(k * Mathf.PI * 4f) * amplitude * (1f - k);
            transform.rotation = Quaternion.AngleAxis(angle, axis) * homeRotation;
            if (kind == Kind.Rock)//a rock squashes a little instead of swaying
                transform.localScale = homeScale * (1f - 0.05f * Mathf.Sin(k * Mathf.PI) * (1f - k));
            yield return null;
        }
        RestoreTransform();
        anim = null;
    }

    private IEnumerator Fall()
    {
        Vector3 axis = PushAxis();
        const float fallSeconds = 0.7f;
        for (float t = 0f; t < fallSeconds; t += Time.deltaTime)
        {
            float k = t / fallSeconds;
            transform.rotation = Quaternion.AngleAxis(85f * k * k, axis) * homeRotation;
            yield return null;
        }
        Quaternion down = Quaternion.AngleAxis(85f, axis) * homeRotation;
        const float shrinkSeconds = 0.3f;
        for (float t = 0f; t < shrinkSeconds; t += Time.deltaTime)
        {
            transform.rotation = down;
            transform.localScale = homeScale * (1f - t / shrinkSeconds);
            yield return null;
        }
        Hide();
    }

    private IEnumerator ShrinkAway()
    {
        const float seconds = 0.35f;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float k = t / seconds;
            transform.localScale = homeScale * (1f - k * k);
            transform.position = homePosition + Vector3.down * 0.15f * k;
            yield return null;
        }
        Hide();
    }

    private IEnumerator GrowIn()
    {
        const float seconds = 0.5f;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float k = t / seconds;
            float ease = 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f);//ease out with a little overshoot
            transform.localScale = homeScale * ease;
            yield return null;
        }
        RestoreTransform();
        anim = null;
    }

    private void Hide()
    {
        SetRenderers(false);
        RestoreTransform();
        anim = null;
    }

    private void SetRenderers(bool on)
    {
        foreach (Renderer r in renderers)
            if (r != null)
                r.enabled = on;
    }

    private void SetColliders(bool on)
    {
        foreach (Collider c in colliders)
            if (c != null)
                c.enabled = on;
    }

    // ---------------------------------------------------------------- texts

    private string ActionPrompt()
    {
        if (actionPromptRuns != runsDone || actionPrompt == null)
        {
            actionPromptRuns = runsDone;
            int total = settings.RunsFor(kind, size);
            string text = "Hold to " + LowerFirst(settings.For(kind).verb);
            actionPrompt = total > 1 ? text + " (" + runsDone + "/" + total + ")" : text;
        }
        return actionPrompt;
    }

    private string HintPrompt()
    {
        if (hintPrompt == null)
        {
            HarvestableSettings.KindSettings k = settings.For(kind);
            hintPrompt = "Hold the " + Hotbar.ItemName(k.tool) + " " + Purpose(k);
        }
        return hintPrompt;
    }

    //"Chop the tree" -> "to chop the tree" (completes the hotbar's "Hold the axe ...")
    private static string Purpose(HarvestableSettings.KindSettings k)
    {
        return "to " + LowerFirst(k.verb);
    }

    private static string LowerFirst(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        return char.ToLowerInvariant(text[0]) + text.Substring(1);
    }

    //the Farm Fund's day count (it keeps counting across scene loads); the scene's clock only without a Farm Fund
    private int Today()
    {
        FarmInventory inventory = Inventory();
        if (inventory != null)
            return inventory.farmDaysPassed;
        return dayNightControl != null ? dayNightControl.Get_DaysPassedInGame() : 0;
    }

    private static FarmInventory Inventory()
    {
        return FarmFund.Instance != null ? FarmFund.Instance.Inventory : null;
    }

    // ---------------------------------------------------------------- API (tests, the builder)

    public Kind GetKind()
    {
        return kind;
    }
    public Size GetSize()
    {
        return size;
    }
    public string GetId()
    {
        return id;
    }
    public bool IsCleared()
    {
        return cleared;
    }
    public int GetRunsDone()
    {
        return runsDone;
    }
    public int GetRunsNeeded()
    {
        return settings != null ? settings.RunsFor(kind, size) : 1;
    }
}