// NpcQuestEvents.cs
// A tiny message bus: your game scripts say "this just happened" and any NPC quest line that
// is waiting for it counts it. Each call is one line, placed where the action happens:
//
//   NpcQuestEvents.FishCaught(fishData);          // a fish was landed (only for "Catch" steps)
//   NpcQuestEvents.Foraged(resourceData, amount); // resources were gathered (for "Forage" steps)
//   NpcQuestEvents.Crafted(craftingRecipe);       // the workbench made something (for "Craft" steps)
//   NpcQuestEvents.MealCooked(dish.ToString());   // a meal was packed at the stove (for "Cook" steps)
//
// Plant / Harvest / Sell still come from QuestBoard.Report(...) as before.
// "DeliverFish" and "Deliver" steps need no hook at all: they look in your inventory.

using System;

public static class NpcQuestEvents
{
    public static event Action<NpcStepKind, UnityEngine.Object, int, string> Reported;

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Reported = null;
    }

    public static void Report(NpcStepKind kind, UnityEngine.Object what, int amount, string tag)
    {
        if (amount > 0 && Reported != null) Reported(kind, what, amount, tag);
    }

    public static void FishCaught(FishData fish, int amount = 1)
    {
        Report(NpcStepKind.Catch, fish, amount, null);
    }

    public static void Foraged(ResourceData resource, int amount = 1)
    {
        Report(NpcStepKind.Forage, resource, amount, null);
    }

    public static void Crafted(CraftingRecipe recipe)
    {
        Report(NpcStepKind.Craft, recipe, 1, null);
    }

    public static void MealCooked(string mealName, int amount = 1)
    {
        Report(NpcStepKind.Cook, null, amount, mealName);
    }
}