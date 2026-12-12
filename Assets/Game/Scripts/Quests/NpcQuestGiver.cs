// NpcQuestGiver.cs
// Put this on an NPC and give it an NpcQuestLine. Walk up and the normal "E" prompt appears
// (it works through NpcInteractable, like the quest board). Press E to talk. The NPC gives its
// steps one at a time:
//   offer -> (you do it) -> turn in -> reward -> next step ... -> "all done" lines.
//
// A gold "!" floats above the NPC when they have something new for you, and a green "?" when
// you can hand a step in. Progress is counted from the same QuestBoard.Report(...) calls that
// your Plant and StoreControl scripts already make (the QuestBoard does not need to be in the scene).
//
// Progress is NOT saved: quest lines restart every time you press Play.

using TMPro;
using UnityEngine;

public class NpcQuestGiver : MonoBehaviour
{
    [Header("Story")]
    public NpcQuestLine line;

    [Header("Interaction")]
    public float talkDistance = 2.5f;    // how close the player must be for the E prompt
    public float leaveDistance = 3.5f;   // walking farther than this closes the dialogue
    public bool facePlayer = true;

    [Header("Marker (! and ?)")]
    public float markerHeight = 2.5f;

    int stepIndex;
    bool active;     // the current step has been accepted
    int progress;    // progress of Plant / Harvest / Sell steps

    TextMeshPro marker;
    float markerTimer;

    static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
    static readonly Color Green = new Color(0.45f, 0.9f, 0.3f);

    // ------------------------------------------------------------------
    void Awake()
    {
        if (GetComponent<NpcInteractable>() == null)
            gameObject.AddComponent<NpcInteractable>();   // the "E" prompt
    }

    void Start()
    {
        CreateMarker();
        RefreshMarker();
    }

    void OnEnable()
    {
        QuestBoard.ActionReported += OnAction;
        NpcQuestEvents.Reported += OnEvent;
    }

    void OnDisable()
    {
        QuestBoard.ActionReported -= OnAction;
        NpcQuestEvents.Reported -= OnEvent;
        CloseIfMine();
    }

    void OnAction(QuestType type, PlantData crop, int amount)
    {
        if (!active || !HasStep()) return;
        var step = line.steps[stepIndex];
        if (step.kind == NpcStepKind.Deliver) return;
        if (!KindMatches(step.kind, type)) return;
        if (step.crop != null && step.crop != crop) return;

        progress = Mathf.Min(step.amount, progress + amount);
        RefreshMarker();
    }

    // Fish caught, resources foraged, meals cooked, things crafted (see NpcQuestEvents)
    void OnEvent(NpcStepKind kind, UnityEngine.Object what, int amount, string tag)
    {
        if (!active || !HasStep()) return;
        var step = line.steps[stepIndex];
        if (step.kind != kind) return;

        switch (kind)
        {
            case NpcStepKind.Catch:
                if (step.fish != null && step.fish != what) return;
                break;
            case NpcStepKind.Forage:
                if (step.resource != null && step.resource != what) return;
                break;
            case NpcStepKind.Craft:
                if (step.recipe != null && step.recipe != what) return;
                break;
            case NpcStepKind.Cook:
                if (!string.IsNullOrEmpty(step.mealName) && step.mealName != tag) return;
                break;
            default:
                return;
        }

        progress = Mathf.Min(step.amount, progress + amount);
        RefreshMarker();
    }

    // ------------------------------------------------------------------
    void Update()
    {
        if (line == null) return;

        var wi = WorldInteractor.Active;
        if (wi != null)
        {
            Vector3 a = wi.transform.position, b = transform.position;
            Vector3 flat = new Vector3(a.x - b.x, 0f, a.z - b.z);
            float d = flat.magnitude;

            if (facePlayer && d <= talkDistance + 1f && flat.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat),
                                                      6f * Time.deltaTime);
            }

            if (d > leaveDistance) CloseIfMine();   // walked away mid-conversation
        }

        markerTimer -= Time.deltaTime;
        if (markerTimer <= 0f)
        {
            markerTimer = 0.5f;
            RefreshMarker();   // also catches Deliver steps when your inventory changes
        }
    }

    void LateUpdate()
    {
        if (marker == null) return;
        var cam = Camera.main;
        if (cam != null) marker.transform.rotation = cam.transform.rotation;
        marker.transform.localPosition = new Vector3(0f, markerHeight + Mathf.Sin(Time.time * 2.5f) * 0.06f, 0f);
    }

    void CloseIfMine()
    {
        var ui = NpcDialogueUI.Existing;
        if (ui != null && ui.IsOpen && ui.Owner == (object)this) ui.Close();
    }

    // ------------------------------------------------------------------
    // Called by NpcInteractable (your E prompt)
    // ------------------------------------------------------------------
    public string GetPromptText()
    {
        if (line == null) return null;

        var ui = NpcDialogueUI.Existing;
        if (ui != null && ui.IsOpen && ui.Owner == (object)this) return ui.CurrentHint;
        if (ui != null && ui.IsOpen) return null;   // another NPC is talking

        string who = "Talk to " + line.npcName;
        if (!HasStep()) return who;

        var step = line.steps[stepIndex];
        if (!active) return who + "  (new quest)";
        if (IsComplete(step)) return who + "  (quest done)";
        return who + "  -  " + ObjectiveText(step) + " " + ProgressText(step);
    }

    public void Interact()
    {
        var ui = NpcDialogueUI.Instance;
        if (ui.IsOpen)
        {
            if (ui.Owner == (object)this) ui.Advance();
            return;
        }
        Talk();
    }

    // ------------------------------------------------------------------
    // Talking
    // ------------------------------------------------------------------
    void Talk()
    {
        var ui = NpcDialogueUI.Instance;

        if (!HasStep())
        {
            ui.Open(this, line.npcName, Pages(line.allDoneLines, "Thanks for everything!"), "Close", null);
            return;
        }

        var step = line.steps[stepIndex];

        if (!active)
        {
            ui.Open(this, line.npcName, Pages(step.offerLines, "Could you help me out?"), "Accept", () =>
            {
                active = true;
                progress = 0;
                RefreshMarker();
            });
        }
        else if (IsComplete(step))
        {
            string[] pages = WithSuffix(Pages(step.turnInLines, "Thank you!"),
                                        "\n\n<color=#8A5A0A>Reward: " + RewardText(step) + "</color>");
            ui.Open(this, line.npcName, pages, "Hand in", () => TurnIn(step));
        }
        else
        {
            string[] pages = WithSuffix(Pages(step.reminderLines, "Still working on it?"),
                                        "\n\n<color=#8A5A0A>" + ObjectiveText(step) + "  " + ProgressText(step) + "</color>");
            ui.Open(this, line.npcName, pages, "Close", null);
        }
    }

    void TurnIn(NpcStep step)
    {
        if (IsDeliver(step.kind))
        {
            var inv = Inventory();
            bool taken = false;
            if (inv != null)
            {
                if (step.kind == NpcStepKind.Deliver)
                    taken = step.crop != null && inv.TryRemoveHarvested(step.crop, step.amount);
                else
                    taken = step.fish != null && inv.TryRemoveFish(step.fish, step.amount);
            }
            if (!taken)
                return;   // the goods are gone again: nothing is taken, talk to them later
        }

        var fund = FarmFund.Instance;
        if (fund != null)
        {
            if (step.rewardCoins > 0) fund.AddFund(step.rewardCoins);
            if (step.rewardSeedCrop != null && step.rewardSeeds > 0 && fund.Inventory != null)
                fund.Inventory.AddSeeds(step.rewardSeedCrop, step.rewardSeeds);
        }

        stepIndex++;
        active = false;
        progress = 0;
        RefreshMarker();
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------
    bool HasStep()
    {
        return line != null && line.steps != null && stepIndex < line.steps.Length;
    }

    FarmInventory Inventory()
    {
        var fund = FarmFund.Instance;
        return fund != null ? fund.Inventory : null;
    }

    static bool IsDeliver(NpcStepKind kind)
    {
        return kind == NpcStepKind.Deliver || kind == NpcStepKind.DeliverFish;
    }

    // how many of the goods for a Deliver / DeliverFish step the player is carrying
    int HaveCount(NpcStep step)
    {
        var inv = Inventory();
        if (inv == null) return 0;
        if (step.kind == NpcStepKind.Deliver) return step.crop != null ? inv.GetHarvested(step.crop) : 0;
        if (step.kind == NpcStepKind.DeliverFish) return step.fish != null ? inv.GetFishCount(step.fish) : 0;
        return 0;
    }

    static string SpacedName(string s)
    {
        return System.Text.RegularExpressions.Regex.Replace(s, "(?<=[a-z])(?=[A-Z])", " ");
    }

    bool IsComplete(NpcStep step)
    {
        if (IsDeliver(step.kind)) return HaveCount(step) >= step.amount;
        return progress >= step.amount;
    }

    static bool KindMatches(NpcStepKind kind, QuestType type)
    {
        switch (kind)
        {
            case NpcStepKind.Plant: return type == QuestType.Plant;
            case NpcStepKind.Harvest: return type == QuestType.Harvest;
            case NpcStepKind.Sell: return type == QuestType.Sell;
        }
        return false;
    }

    string ObjectiveText(NpcStep step)
    {
        if (!string.IsNullOrEmpty(step.objective)) return step.objective;

        string crop = step.crop != null ? step.crop.NameFor(step.amount).ToLower() : "crops";
        switch (step.kind)
        {
            case NpcStepKind.Plant:
                return "Plant " + step.amount + " " + (step.crop != null ? step.crop.cropName.ToLower() + " " : "") +
                       (step.amount == 1 ? "seed" : "seeds");
            case NpcStepKind.Harvest: return "Harvest " + step.amount + " " + crop;
            case NpcStepKind.Sell: return "Sell " + step.amount + " " + crop;
            case NpcStepKind.DeliverFish:
                return "Bring " + step.amount + " " + (step.fish != null ? step.fish.fishName.ToLower() : "fish");
            case NpcStepKind.Catch:
                return "Catch " + step.amount + " " + (step.fish != null ? step.fish.fishName.ToLower() : "fish");
            case NpcStepKind.Forage:
                return "Forage " + step.amount + " " + (step.resource != null ? step.resource.displayName.ToLower() : "items");
            case NpcStepKind.Cook:
                return "Cook " + step.amount + " " + (string.IsNullOrEmpty(step.mealName)
                    ? (step.amount == 1 ? "meal" : "meals") : SpacedName(step.mealName));
            case NpcStepKind.Craft:
                return step.recipe != null ? "Craft " + step.recipe.displayName : "Craft something at the workbench";
            default: return "Bring " + step.amount + " " + crop;
        }
    }

    string ProgressText(NpcStep step)
    {
        if (IsDeliver(step.kind))
            return "(" + Mathf.Min(HaveCount(step), step.amount) + "/" + step.amount + ")";
        return "(" + progress + "/" + step.amount + ")";
    }

    static string RewardText(NpcStep step)
    {
        string s = "";
        if (step.rewardCoins > 0) s = "$ " + step.rewardCoins;
        if (step.rewardSeedCrop != null && step.rewardSeeds > 0)
        {
            if (s.Length > 0) s += " + ";
            s += step.rewardSeeds + " " + step.rewardSeedCrop.cropName.ToLower() + (step.rewardSeeds == 1 ? " seed" : " seeds");
        }
        return s.Length > 0 ? s : "my thanks";
    }

    static string[] Pages(string[] lines, string fallback)
    {
        return (lines != null && lines.Length > 0) ? lines : new[] { fallback };
    }

    static string[] WithSuffix(string[] pages, string suffix)
    {
        var copy = (string[])pages.Clone();
        copy[copy.Length - 1] += suffix;
        return copy;
    }

    // ------------------------------------------------------------------
    // The floating ! / ? marker
    // ------------------------------------------------------------------
    void CreateMarker()
    {
        var go = new GameObject("QuestMarker");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, markerHeight, 0f);
        marker = go.AddComponent<TextMeshPro>();
        marker.text = "";
        marker.fontSize = 9f;
        marker.fontStyle = FontStyles.Bold;
        marker.alignment = TextAlignmentOptions.Center;
        marker.textWrappingMode = TextWrappingModes.NoWrap;
    }

    void RefreshMarker()
    {
        if (marker == null) return;

        string t = "";
        Color c = Gold;
        if (HasStep())
        {
            var step = line.steps[stepIndex];
            if (!active) { t = "!"; c = Gold; }
            else if (IsComplete(step)) { t = "?"; c = Green; }
        }

        if (marker.text != t) marker.text = t;
        marker.color = c;
    }
}