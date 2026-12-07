using System;
using System.Collections.Generic;
using UnityEngine;

//one thing the workbench in the cabin can make: what it costs in wood, stone and the like, and what it gives.
//The workbench window builds one row per recipe in its list, so a new recipe is a new asset added to that list
//(and, for a new kind of result, a new Result value handled in FarmInventory).
[CreateAssetMenu(fileName = "New Crafting Recipe", menuName = "Farm Game/Crafting Recipe")]
public class CraftingRecipe : ScriptableObject
{
    [Serializable]
    public class Ingredient
    {
        public ResourceData resource;
        public int amount;
    }

    //what crafting gives (new kinds go at the end: assets store the value as a number)
    public enum Result
    {
        FieldDeed,//the southwest field, the same deed the trader sells
        Well//the well by the cabin, the same one the trader sells
    }

    public string displayName;
    [TextArea]
    public string description;//one line under the name in the workbench window
    public Sprite icon;
    public List<Ingredient> ingredients = new List<Ingredient>();
    public Result result;
    [TextArea]
    public string craftedMessage;//shown in the window after crafting; empty: "Crafted <name>!"

    public string CraftedMessage()
    {
        return string.IsNullOrEmpty(craftedMessage) ? "Crafted " + displayName + "!" : craftedMessage;
    }
}
