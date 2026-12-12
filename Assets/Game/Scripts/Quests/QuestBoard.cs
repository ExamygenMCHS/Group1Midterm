// QuestBoard.cs
// A sign board with several quest slots. When a quest is completed the reward
// fires, the slot shows "Completed!" briefly, until the player claims it at the board (E), then rolls a NEW quest from the pool
// (never one already showing on another slot).
//
// HOOK IT UP (one line in your own code, where the action happens):
//   QuestBoard.Report(QuestType.Harvest, plantData, 1);   // when a crop is harvested
//   QuestBoard.Report(QuestType.Sell,    plantData, qty); // when crops are sold at the trader
//   QuestBoard.Report(QuestType.Plant,   plantData, 1);   // when a seed is planted
//
// REWARD: use the "On Reward Claimed" event in the Inspector to add coins to your
// fund (it passes the coin amount).

using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

public class QuestBoard : MonoBehaviour
{
    public static QuestBoard Instance { get; private set; }

    [Serializable]
    public class Slot
    {
        public TMP_Text titleText;
        public TMP_Text progressText;
        public TMP_Text rewardText;
        public RectTransform barFill;   // anchors (0,0)-(1,1) with zero offsets; width is driven by progress

        [NonSerialized] public QuestData quest;
        [NonSerialized] public int target;
        [NonSerialized] public int progress;
        [NonSerialized] public bool done;
        [NonSerialized] public bool replacing;

        public int Reward { get { return quest == null ? 0 : quest.rewardPerUnit * target; } }
    }

    [Header("Setup")]
    public List<Slot> slots = new List<Slot>();
    public List<QuestData> pool = new List<QuestData>();

    [Header("Behaviour")]
    public float completedShowSeconds = 2f;
    public bool saveProgress = false;   // nothing else in the game persists between runs, so quests start fresh too
    [Tooltip("Pay quest rewards straight into FarmFund. Untick if you add the money yourself via On Reward Claimed.")]
    public bool payIntoFarmFund = true;
    public string saveKey = "QuestBoard.v1";

    [Header("Events")]
    public UnityEvent<int> onRewardClaimed;   // coins
    public UnityEvent<string> onQuestCompleted; // quest label

    [Serializable] class SaveSlot { public string quest; public int target; public int progress; public bool done; }
    [Serializable] class SaveData { public List<SaveSlot> slots = new List<SaveSlot>(); }

    void Awake()
    {
        Instance = this;
        if (GetComponent<QuestBoardInteractable>() == null)
            gameObject.AddComponent<QuestBoardInteractable>();//the "E" prompt for claiming rewards
    }

    void Start()
    {
        if (payIntoFarmFund)
        {
            if (onRewardClaimed == null) onRewardClaimed = new UnityEvent<int>();
            onRewardClaimed.AddListener(PayFund);
        }

        bool loaded = saveProgress && Load();
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].quest == null) Roll(slots[i]);
            Refresh(slots[i]);
        }
        if (!loaded) Save();
    }

    void PayFund(int amount)
    {
        if (FarmFund.Instance != null) FarmFund.Instance.AddFund(amount);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------------
    // Public API
    // ------------------------------------------------------------------
    // Anyone (e.g. the NPC quest givers) can listen to every reported action.
    public static event Action<QuestType, PlantData, int> ActionReported;

    public static void Report(QuestType type, PlantData crop, int amount = 1)
    {
        if (amount > 0 && ActionReported != null) ActionReported(type, crop, amount);
        if (Instance != null) Instance.AddProgress(type, crop, amount);
    }

    public void AddProgress(QuestType type, PlantData crop, int amount)
    {
        if (amount <= 0) return;
        bool changed = false;

        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            if (s.quest == null || s.done || s.replacing) continue;
            if (s.quest.type != type) continue;
            if (s.quest.crop != null && s.quest.crop != crop) continue;

            s.progress = Mathf.Min(s.target, s.progress + amount);
            changed = true;

            if (s.progress >= s.target) Complete(s);
            else Refresh(s);
        }

        if (changed) Save();
    }

    // ------------------------------------------------------------------
    // Internals
    // ------------------------------------------------------------------
    // Finishing a quest only marks it Completed; the player claims it at the board (Press E).
    void Complete(Slot s)
    {
        s.done = true;
        Refresh(s);
        if (onQuestCompleted != null) onQuestCompleted.Invoke(Label(s.quest, s.target));
    }

    public bool HasClaimable()
    {
        foreach (var s in slots) if (s.quest != null && s.done) return true;
        return false;
    }

    // Pays every completed quest and puts a new quest in its place. Returns the coins paid.
    public int ClaimAll()
    {
        int total = 0;
        foreach (var s in slots)
        {
            if (s.quest == null || !s.done) continue;
            int reward = s.Reward;
            total += reward;
            if (onRewardClaimed != null) onRewardClaimed.Invoke(reward);
            Roll(s);
            Refresh(s);
        }
        if (total > 0) Save();
        return total;
    }

    void Roll(Slot s)
    {
        var previous = s.quest;
        var options = new List<QuestData>();

        // Prefer quests that aren't showing elsewhere and aren't the one just finished.
        foreach (var q in pool)
        {
            if (q == null || q == previous || IsActiveElsewhere(q, s)) continue;
            options.Add(q);
        }
        // Small pool? Allow repeats (but still not an identical immediate repeat if avoidable).
        if (options.Count == 0)
        {
            foreach (var q in pool) if (q != null && q != previous) options.Add(q);
        }
        if (options.Count == 0)
        {
            foreach (var q in pool) if (q != null) options.Add(q);
        }

        s.replacing = false;
        s.done = false;
        s.progress = 0;

        if (options.Count == 0)
        {
            s.quest = null;
            s.target = 0;
            return;
        }

        s.quest = options[UnityEngine.Random.Range(0, options.Count)];
        int lo = Mathf.Max(1, s.quest.amountMin);
        int hi = Mathf.Max(lo, s.quest.amountMax);
        s.target = UnityEngine.Random.Range(lo, hi + 1);
    }

    bool IsActiveElsewhere(QuestData q, Slot except)
    {
        foreach (var other in slots)
            if (other != except && other.quest == q) return true;
        return false;
    }

    static string Label(QuestData q, int target)
    {
        if (q == null) return "";
        if (!string.IsNullOrEmpty(q.title)) return q.title;

        string verb = q.type == QuestType.Harvest ? "Harvest" : q.type == QuestType.Sell ? "Sell" : "Plant";
        string noun = q.crop != null ? q.crop.NameFor(target) : "crops";
        return verb + " " + target + " " + noun;
    }

    // Fired whenever any slot changes (the popup listens to this).
    public event Action Changed;

    // What a slot should currently show. Used by the sign and by QuestBoardPopup.
    public void GetDisplay(Slot s, out string title, out string progress, out string reward, out float fill)
    {
        if (s.quest == null)
        {
            title = "No quests available"; progress = ""; reward = ""; fill = 0f;
            return;
        }

        reward = "+$ " + s.Reward;
        if (s.done)
        {
            title = "Completed!";
            progress = Label(s.quest, s.target);
            fill = 1f;
            return;
        }

        title = Label(s.quest, s.target);
        progress = s.progress + " / " + s.target;
        fill = s.target > 0 ? (float)s.progress / s.target : 0f;
    }

    void Refresh(Slot s)
    {
        string title, progress, reward;
        float fill;
        GetDisplay(s, out title, out progress, out reward, out fill);

        if (s.titleText) s.titleText.text = title;
        if (s.progressText) s.progressText.text = progress;
        if (s.rewardText) s.rewardText.text = reward;
        SetBar(s, fill);

        if (Changed != null) Changed();
    }

    static void SetBar(Slot s, float pct)
    {
        if (s.barFill == null) return;
        s.barFill.anchorMax = new Vector2(Mathf.Clamp01(pct), 1f);
    }

    // ------------------------------------------------------------------
    // Save / load (PlayerPrefs, keyed by quest asset name)
    // ------------------------------------------------------------------
    void Save()
    {
        if (!saveProgress) return;
        var data = new SaveData();
        foreach (var s in slots)
        {
            data.slots.Add(new SaveSlot
            {
                quest = s.quest != null ? s.quest.name : "",
                target = s.target,
                progress = s.progress,
                done = s.done
            });
        }
        PlayerPrefs.SetString(saveKey, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    bool Load()
    {
        if (!PlayerPrefs.HasKey(saveKey)) return false;
        var data = JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(saveKey));
        if (data == null || data.slots == null) return false;

        for (int i = 0; i < slots.Count && i < data.slots.Count; i++)
        {
            var sv = data.slots[i];
            var q = pool.Find(x => x != null && x.name == sv.quest);
            if (q == null || sv.target <= 0) continue; // Start() will roll a fresh quest
            slots[i].quest = q;
            slots[i].target = sv.target;
            slots[i].progress = Mathf.Clamp(sv.progress, 0, sv.target);
            slots[i].done = sv.done;
        }
        return true;
    }

    // Handy while testing: right-click the component header in the Inspector.
    [ContextMenu("Reset All Quests")]
    void ResetAll()
    {
        StopAllCoroutines();
        foreach (var s in slots) { s.quest = null; Roll(s); Refresh(s); }
        Save();
    }
}