// NpcQuestLine.cs
// The story of one NPC: a list of steps, done in order. Edit the dialogue right in the Inspector.
// Create more via: right-click in Project > Create > Game > NPC Quest Line

using System;
using UnityEngine;

public enum NpcStepKind
{
    Plant,     // plant N seeds
    Harvest,   // harvest N crops
    Sell,      // sell N crops at the trader
    Deliver,   // hand N harvested crops to the NPC (they are taken from your inventory)

    // new kinds go at the end: assets store the value as a number
    DeliverFish, // hand N fish of one kind to the NPC (taken from your inventory, no hook needed)
    Catch,       // catch N fish            (needs NpcQuestEvents.FishCaught in your fishing code)
    Forage,      // gather N resources      (needs NpcQuestEvents.Foraged where resources are collected)
    Cook,        // pack N meals at the stove (hooked in CabinStove.cs)
    Craft        // craft something at the workbench (needs NpcQuestEvents.Crafted in the crafting code)
}

[Serializable]
public class NpcStep
{
    [Tooltip("Short objective shown on screen. Leave empty to auto-generate, e.g. 'Plant 3 seeds'.")]
    public string objective;

    public NpcStepKind kind = NpcStepKind.Plant;

    [Tooltip("Which crop counts. Empty = ANY crop. Deliver steps need a specific crop.")]
    public PlantData crop;

    public int amount = 3;

    [Tooltip("DeliverFish / Catch: which fish (Catch: empty = any fish).")]
    public FishData fish;
    [Tooltip("Forage: which resource (empty = any).")]
    public ResourceData resource;
    [Tooltip("Craft: which workbench recipe (empty = any).")]
    public CraftingRecipe recipe;
    [Tooltip("Cook: the meal as written in the code, 'PotatoChowder' or 'TomatoSkillet'. Empty = any meal.")]
    public string mealName;

    [Header("Dialogue (one entry = one page, press the talk key to continue)")]
    [TextArea(2, 4)] public string[] offerLines;       // when the NPC asks you to do it
    [TextArea(2, 4)] public string[] reminderLines;    // if you talk to them before it's done
    [TextArea(2, 4)] public string[] turnInLines;      // when it's done

    [Header("Reward")]
    public int rewardCoins = 50;
    public PlantData rewardSeedCrop;
    public int rewardSeeds;
}

[CreateAssetMenu(menuName = "Game/NPC Quest Line", fileName = "NpcQuestLine_")]
public class NpcQuestLine : ScriptableObject
{
    public string npcName = "Villager";

    [Tooltip("Said after the last step is finished.")]
    [TextArea(2, 4)] public string[] allDoneLines;

    public NpcStep[] steps;
}