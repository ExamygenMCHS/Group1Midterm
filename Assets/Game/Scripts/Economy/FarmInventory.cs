using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

//what the player owns besides money - seeds and harvested crops of every kind of plant, and the upgrades
//bought in the store, and the tools picked up from the ground. It sits on the "Farm Fund" object, so it travels from scene to scene together with the fund.
public class FarmInventory : MonoBehaviour
{
    [Serializable]
    public class CropStock
    {
        public PlantData crop;
        public int seeds;//seeds ready to plant
        public int harvested;//harvested plants in storage, ready to sell in the store
    }

    public List<CropStock> crops = new List<CropStock>();
    public bool speedBoots = false;//upgrade from the second store visit: the player walks faster
    public bool bag = false;//bought in the third store visit: from then on the inventory bag shows everything the player owns

    public bool ownsSouthwestField;
    public bool ownsWell;//bought at the trader or built at the workbench: the well by the cabin stands on the farm (WellUpgrade)

    public enum Meal { PotatoChowder, TomatoSkillet }
    [SerializeField] private List<Meal> lunchbox = new List<Meal>();
    public int PackedMeals => lunchbox.Count;

    public static string MealName(Meal meal)
    {
        return meal == Meal.PotatoChowder ? "Potato fish chowder" : "Tomato fish skillet";
    }

    // The tools picked up on the farm travel with the player.
    public bool hoe = false;
    public bool wateringCan = false;
    public bool sickle = false;
    public int canWater = 0;//waterings left in the watering can (it is found empty)

    //the storage chest in the cabin: seeds and harvested crops put away there. They are not in the bag, so the
    //trader's store and the wholesale truck (which only read 'crops') never see or sell them.
    public List<CropStock> chest = new List<CropStock>();

    //wood and stone gathered from the trees and rocks (in the bag)
    [Serializable]
    public class ResourceStock
    {
        public ResourceData resource;
        public int count;
    }
    public List<ResourceStock> resources = new List<ResourceStock>();

    //trees, rocks and bushes the farmer has cleared: they stay gone across scene loads until they regrow
    [Serializable]
    public class ClearedHarvestable
    {
        public string id;
        public int clearedDay;
    }
    public List<ClearedHarvestable> clearedHarvestables = new List<ClearedHarvestable>();
    //in-game days passed since the game began; unlike the scene's day count it does not restart when The Farm loads,
    //so the regrow days of cleared objects are counted right across trips to other scenes
    public int farmDaysPassed = 0;

    //the rest of what lies in the chest besides seeds and crops: everything the bag can hold except the coins.
    //Fish keep their weights (the species records 'best' and 'caught' stay with the bag's stock), lures their durabilities.
    public List<ResourceStock> chestResources = new List<ResourceStock>();
    public List<FishStock> chestFish = new List<FishStock>();
    public List<BaitStock> chestBaits = new List<BaitStock>();
    public List<ToolManager.ToolType> chestTools = new List<ToolManager.ToolType>();

    //fishing: the rod and an old lure are picked up by the pond, bait is bought from the trader. A bait is loaded into
    //the rod (dragged onto it in the bag): it leaves the bag and stays in the rod until another bait takes its place.
    [Serializable]
    public class BaitStock
    {
        public BaitData bait;
        public int count;//in the bag: worms; for a bait that wears, how many of it (one entry in 'durabilities' each)
        public List<int> durabilities = new List<int>();//a bait that wears: casts left on each one in the bag, in the bag's order
    }
    //what happens to the loaded bait when the line is back
    public enum BaitSettle
    {
        None,//still good
        WornOut,//a worn lure turned into its worn version (the lure into an old lure)
        Broke,//a worn lure with nothing to turn into is gone
        RanOut//the last worm was eaten
    }
    [Serializable]
    public class FishStock
    {
        public FishData fish;
        public List<float> weights = new List<float>();//pounds of every fish in the bag, one entry each
        public float best;//the heaviest one ever caught
        public int caught;//how many were caught in all
    }
    public bool fishingRod = false;
    public bool pickaxe = false;//bought at the trader, swings at nothing yet
    public bool axe = false;//bought at the trader, chops at nothing yet
    public List<BaitStock> baits = new List<BaitStock>();//in the bag
    public BaitData loadedBait;//in the rod (null: the rod is empty)
    public int loadedAmount;//worms in the rod; 1 for a lure
    public int loadedDurability;//casts left on the lure in the rod
    public List<FishStock> fish = new List<FishStock>();
    //things in the world that can be picked up once per game (the old lure by the pond)
    public List<string> takenPickups = new List<string>();

    //sprinklers: bought from the trader once the well stands, in the bag (or the chest) until placed on a corner point
    //between the plots. A placed one is remembered by its corner, so The Farm puts it back after a trip.
    [Serializable]
    public class SprinklerStock
    {
        public SprinklerData sprinkler;
        public int count;
    }
    [Serializable]
    public class SprinklerSpot
    {
        public SprinklerData sprinkler;
        public string corner;//SprinklerField.CornerKey of the corner point it stands on
    }
    public List<SprinklerStock> sprinklers = new List<SprinklerStock>();//in the bag
    public List<SprinklerStock> chestSprinklers = new List<SprinklerStock>();
    public List<SprinklerSpot> placedSprinklers = new List<SprinklerSpot>();

    //the animal pen: the herd (babies included), the food waiting in the trough, the eggs lying on the ground and the
    //day each kind last had a baby. Kept here so The Farm finds its animals again after a trip (AnimalHerd).
    [Serializable]
    public class AnimalRecord
    {
        public AnimalData kind;
        public int coat;
        public int bornDay = LongAgo;
        public int producedDay = LongAgo;//the day it was last milked or shorn
    }
    [Serializable]
    public class BirthRecord
    {
        public AnimalData kind;
        public int day;
    }
    public const int LongAgo = -1000;
    public bool herdStarted = false;
    public List<AnimalRecord> animals = new List<AnimalRecord>();
    public List<CropStock> trough = new List<CropStock>();//only 'harvested' is used
    public List<Vector3> eggs = new List<Vector3>();
    public List<BirthRecord> births = new List<BirthRecord>();
    public bool bucket = false;//bought at the trader, milks the cows
    public bool shears = false;//bought at the trader, shears the sheep

    public int GetTrough(PlantData food)
    {
        return food == null ? 0 : StockIn(trough, food).harvested;
    }

    //one or more harvested crops go from the bag into the trough; false (and no change) when the bag holds fewer
    public bool TryFillTrough(PlantData food, int amount)
    {
        if (!TryRemoveHarvested(food, amount))
            return false;
        StockIn(trough, food).harvested += amount;
        return true;
    }

    public bool TryEatFromTrough(PlantData food, int amount)
    {
        if (food == null || amount <= 0 || GetTrough(food) < amount)
            return false;
        StockIn(trough, food).harvested -= amount;
        return true;
    }

    //this event gets fired every time a seed, crop or upgrade count changes, so the GUI can update
    public UnityEvent inventoryChangedEvent = new UnityEvent();
    //this event gets fired every time something goes into or comes out of the chest
    public UnityEvent chestChangedEvent = new UnityEvent();

    private CropStock StockOf(PlantData crop)
    {
        return StockIn(crops, crop);
    }

    public int GetSeeds(PlantData crop)
    {
        return crop == null ? 0 : StockOf(crop).seeds;
    }
    public int GetHarvested(PlantData crop)
    {
        return crop == null ? 0 : StockOf(crop).harvested;
    }
    public int GetTotalSeeds()
    {
        int total = 0;
        foreach (CropStock stock in crops)
            total += stock.seeds;
        return total;
    }

    public void AddSeeds(PlantData crop, int amount)
    {
        if (crop == null || amount <= 0 || amount > int.MaxValue - GetSeeds(crop))
            return;
        StockOf(crop).seeds += amount;
        inventoryChangedEvent.Invoke();
    }

    //returns false (and changes nothing) when there is no seed of this crop left
    public bool TryUseSeed(PlantData crop)
    {
        if (crop == null)
            return false;
        CropStock stock = StockOf(crop);
        if (stock.seeds <= 0)
            return false;
        stock.seeds--;
        inventoryChangedEvent.Invoke();
        return true;
    }

    public void AddHarvested(PlantData crop, int amount)
    {
        if (crop == null || amount <= 0 || amount > int.MaxValue - GetHarvested(crop))
            return;
        StockOf(crop).harvested += amount;
        inventoryChangedEvent.Invoke();
    }

    //returns false (and changes nothing) when fewer than 'amount' harvested plants are in storage
    public bool TryRemoveHarvested(PlantData crop, int amount)
    {
        if (crop == null)
            return false;
        CropStock stock = StockOf(crop);
        if (amount <= 0 || stock.harvested < amount)
            return false;
        stock.harvested -= amount;
        inventoryChangedEvent.Invoke();
        return true;
    }

    // ---- Storage chest: a second store of seeds and crops, kept apart from the bag

    private static CropStock StockIn(List<CropStock> list, PlantData crop)
    {
        foreach (CropStock stock in list)
            if (stock.crop == crop)
                return stock;
        CropStock added = new CropStock { crop = crop };
        list.Add(added);
        return added;
    }

    public int GetChestSeeds(PlantData crop)
    {
        return crop == null ? 0 : StockIn(chest, crop).seeds;
    }
    public int GetChestHarvested(PlantData crop)
    {
        return crop == null ? 0 : StockIn(chest, crop).harvested;
    }
    public int GetChestTotal()
    {
        int total = 0;
        foreach (CropStock stock in chest)
            total += stock.seeds + stock.harvested;
        foreach (ResourceStock stock in chestResources)
            total += stock.count;
        foreach (FishStock stock in chestFish)
            total += stock.weights.Count;
        foreach (BaitStock stock in chestBaits)
            total += stock.count;
        foreach (SprinklerStock stock in chestSprinklers)
            total += stock.count;
        total += chestTools.Count;
        return total;
    }

    //moves seeds (harvest false) or harvested crops (harvest true) from the bag into the chest.
    //Returns false (and changes nothing) when the bag holds fewer than 'amount'.
    public bool StoreInChest(PlantData crop, bool harvest, int amount)
    {
        return Move(crops, chest, crop, harvest, amount);
    }

    //moves seeds or harvested crops from the chest back into the bag
    public bool TakeFromChest(PlantData crop, bool harvest, int amount)
    {
        return Move(chest, crops, crop, harvest, amount);
    }

    private bool Move(List<CropStock> from, List<CropStock> to, PlantData crop, bool harvest, int amount)
    {
        if (crop == null || amount <= 0)
            return false;
        CropStock source = StockIn(from, crop);
        CropStock target = StockIn(to, crop);
        int have = harvest ? source.harvested : source.seeds;
        int already = harvest ? target.harvested : target.seeds;
        if (have < amount || amount > int.MaxValue - already)
            return false;
        if (harvest)
        {
            source.harvested -= amount;
            target.harvested += amount;
        }
        else
        {
            source.seeds -= amount;
            target.seeds += amount;
        }
        ChestMoved();
        return true;
    }

    //every move between the bag and the chest tells both the bag and the chest window
    private void ChestMoved()
    {
        inventoryChangedEvent.Invoke();
        chestChangedEvent.Invoke();
    }

    // ---- Chest: wood and stone

    public int GetChestResource(ResourceData resource)
    {
        return resource == null ? 0 : ResourceIn(chestResources, resource).count;
    }

    //moves wood or stone from the bag into the chest; false (and no change) when the bag holds fewer than 'amount'
    public bool StoreResourceInChest(ResourceData resource, int amount)
    {
        return MoveResource(resources, chestResources, resource, amount);
    }

    public bool TakeResourceFromChest(ResourceData resource, int amount)
    {
        return MoveResource(chestResources, resources, resource, amount);
    }

    private bool MoveResource(List<ResourceStock> from, List<ResourceStock> to, ResourceData resource, int amount)
    {
        if (resource == null || amount <= 0)
            return false;
        ResourceStock source = ResourceIn(from, resource);
        ResourceStock target = ResourceIn(to, resource);
        if (source.count < amount || amount > int.MaxValue - target.count)
            return false;
        source.count -= amount;
        target.count += amount;
        ChestMoved();
        return true;
    }

    // ---- Chest: fish, each with its weight (the heaviest move first)

    public int GetChestFishCount(FishData kind)
    {
        return kind == null ? 0 : FishIn(chestFish, kind).weights.Count;
    }

    //pounds of every fish of this kind in the chest, heaviest first
    public IReadOnlyList<float> GetChestFishWeights(FishData kind)
    {
        return kind == null ? new List<float>() : FishIn(chestFish, kind).weights;
    }

    //moves the 'amount' heaviest fish of this kind from the bag into the chest
    public bool StoreFishInChest(FishData kind, int amount)
    {
        return MoveFish(fish, chestFish, kind, amount);
    }

    //moves the 'amount' heaviest fish of this kind from the chest back into the bag
    public bool TakeFishFromChest(FishData kind, int amount)
    {
        return MoveFish(chestFish, fish, kind, amount);
    }

    private bool MoveFish(List<FishStock> from, List<FishStock> to, FishData kind, int amount)
    {
        if (kind == null || amount <= 0)
            return false;
        List<float> source = FishIn(from, kind).weights;
        if (source.Count < amount)
            return false;
        List<float> target = FishIn(to, kind).weights;
        target.AddRange(source.GetRange(0, amount));
        source.RemoveRange(0, amount);
        target.Sort((a, b) => b.CompareTo(a));//heaviest first on both sides
        ChestMoved();
        return true;
    }

    private static FishStock FishIn(List<FishStock> list, FishData kind)
    {
        foreach (FishStock stock in list)
            if (stock.fish == kind)
                return stock;
        FishStock added = new FishStock { fish = kind };
        list.Add(added);
        return added;
    }

    // ---- Chest: bait (worms counted, every lure with the casts it has left)

    public int GetChestBait(BaitData bait)
    {
        return bait == null ? 0 : BaitIn(chestBaits, bait).count;
    }

    //casts left on each lure of this kind in the chest (empty for worms)
    public IReadOnlyList<int> GetChestBaitDurabilities(BaitData bait)
    {
        return bait == null ? new List<int>() : BaitIn(chestBaits, bait).durabilities;
    }

    //moves bait from the bag into the chest (the bait loaded in the rod stays in the rod).
    //Lures leave from the end of the bag's list, the newest bag items, so the bag's lures keep their order.
    public bool StoreBaitInChest(BaitData bait, int amount)
    {
        return MoveBait(baits, chestBaits, bait, amount);
    }

    public bool TakeBaitFromChest(BaitData bait, int amount)
    {
        return MoveBait(chestBaits, baits, bait, amount);
    }

    private bool MoveBait(List<BaitStock> from, List<BaitStock> to, BaitData bait, int amount)
    {
        if (bait == null || amount <= 0)
            return false;
        BaitStock source = BaitIn(from, bait);
        BaitStock target = BaitIn(to, bait);
        if (source.count < amount || amount > int.MaxValue - target.count)
            return false;
        if (bait.Wears())
        {
            int start = source.durabilities.Count - amount;
            if (start < 0)
                return false;
            target.durabilities.AddRange(source.durabilities.GetRange(start, amount));
            source.durabilities.RemoveRange(start, amount);
            source.count = source.durabilities.Count;
            target.count = target.durabilities.Count;
        }
        else
        {
            source.count -= amount;
            target.count += amount;
        }
        ChestMoved();
        return true;
    }

    private static BaitStock BaitIn(List<BaitStock> list, BaitData bait)
    {
        foreach (BaitStock stock in list)
            if (stock.bait == bait)
                return stock;
        BaitStock added = new BaitStock { bait = bait };
        list.Add(added);
        return added;
    }

    // ---- Chest: sprinklers

    public int GetChestSprinklers(SprinklerData sprinkler)
    {
        return sprinkler == null ? 0 : SprinklerIn(chestSprinklers, sprinkler).count;
    }

    public bool StoreSprinklerInChest(SprinklerData sprinkler, int amount)
    {
        return MoveSprinkler(sprinklers, chestSprinklers, sprinkler, amount);
    }

    public bool TakeSprinklerFromChest(SprinklerData sprinkler, int amount)
    {
        return MoveSprinkler(chestSprinklers, sprinklers, sprinkler, amount);
    }

    private bool MoveSprinkler(List<SprinklerStock> from, List<SprinklerStock> to, SprinklerData sprinkler, int amount)
    {
        if (sprinkler == null || amount <= 0)
            return false;
        SprinklerStock source = SprinklerIn(from, sprinkler);
        SprinklerStock target = SprinklerIn(to, sprinkler);
        if (source.count < amount || amount > int.MaxValue - target.count)
            return false;
        source.count -= amount;
        target.count += amount;
        ChestMoved();
        return true;
    }

    // ---- Chest: tools. A tool in the chest is not in the bag (HasTool is false) but still owned (OwnsTool).
    //The watering can keeps its water ('canWater') and the rod its loaded bait while they lie in the chest.

    public bool IsToolInChest(ToolManager.ToolType tool)
    {
        return chestTools.Contains(tool);
    }

    //the player has the tool, in the bag or in the chest (the trader does not sell it again, its pickup stays away)
    public bool OwnsTool(ToolManager.ToolType tool)
    {
        return HasTool(tool) || IsToolInChest(tool);
    }

    public bool StoreToolInChest(ToolManager.ToolType tool)
    {
        if (!HasTool(tool) || IsToolInChest(tool))
            return false;
        SetToolFlag(tool, false);
        chestTools.Add(tool);
        ChestMoved();
        return true;
    }

    public bool TakeToolFromChest(ToolManager.ToolType tool)
    {
        if (!chestTools.Remove(tool))
            return false;
        SetToolFlag(tool, true);
        ChestMoved();
        return true;
    }

    // ---- Wood and stone in the bag

    private static ResourceStock ResourceIn(List<ResourceStock> list, ResourceData resource)
    {
        foreach (ResourceStock stock in list)
            if (stock.resource == resource)
                return stock;
        ResourceStock added = new ResourceStock { resource = resource };
        list.Add(added);
        return added;
    }

    public int GetResource(ResourceData resource)
    {
        return resource == null ? 0 : ResourceIn(resources, resource).count;
    }

    public void AddResource(ResourceData resource, int amount)
    {
        if (resource == null || amount <= 0 || amount > int.MaxValue - GetResource(resource))
            return;
        ResourceIn(resources, resource).count += amount;
        inventoryChangedEvent.Invoke();
    }

    //returns false (and changes nothing) when the bag holds fewer than 'amount'
    public bool TryRemoveResource(ResourceData resource, int amount)
    {
        if (resource == null || amount <= 0)
            return false;
        ResourceStock stock = ResourceIn(resources, resource);
        if (stock.count < amount)
            return false;
        stock.count -= amount;
        inventoryChangedEvent.Invoke();
        return true;
    }

    // ---- Sprinklers in the bag, and the ones placed on the farm

    private static SprinklerStock SprinklerIn(List<SprinklerStock> list, SprinklerData sprinkler)
    {
        foreach (SprinklerStock stock in list)
            if (stock.sprinkler == sprinkler)
                return stock;
        SprinklerStock added = new SprinklerStock { sprinkler = sprinkler };
        list.Add(added);
        return added;
    }

    //in the bag (not the chest, not the placed ones)
    public int GetSprinklers(SprinklerData sprinkler)
    {
        return sprinkler == null ? 0 : SprinklerIn(sprinklers, sprinkler).count;
    }

    public void AddSprinklers(SprinklerData sprinkler, int amount)
    {
        if (sprinkler == null || amount <= 0 || amount > int.MaxValue - GetSprinklers(sprinkler))
            return;
        SprinklerIn(sprinklers, sprinkler).count += amount;
        inventoryChangedEvent.Invoke();
    }

    //the sprinkler standing on this corner (null when the corner is free)
    public SprinklerSpot SprinklerAt(string corner)
    {
        if (string.IsNullOrEmpty(corner))
            return null;
        foreach (SprinklerSpot spot in placedSprinklers)
            if (spot.corner == corner)
                return spot;
        return null;
    }

    //one sprinkler leaves the bag and stands on the corner; false (and no change) without the well, without one in the
    //bag, or when the corner is taken
    public bool TryPlaceSprinkler(SprinklerData sprinkler, string corner)
    {
        if (!ownsWell || sprinkler == null || string.IsNullOrEmpty(corner) || SprinklerAt(corner) != null)
            return false;
        SprinklerStock stock = SprinklerIn(sprinklers, sprinkler);
        if (stock.count <= 0)
            return false;
        stock.count--;
        placedSprinklers.Add(new SprinklerSpot { sprinkler = sprinkler, corner = corner });
        inventoryChangedEvent.Invoke();
        return true;
    }

    //the sprinkler on this corner goes back into the bag; returns what it was (null when nothing stood there)
    public SprinklerData TryPickUpSprinkler(string corner)
    {
        SprinklerSpot spot = SprinklerAt(corner);
        if (spot == null)
            return null;
        placedSprinklers.Remove(spot);
        if (spot.sprinkler != null)
            SprinklerIn(sprinklers, spot.sprinkler).count++;
        inventoryChangedEvent.Invoke();
        return spot.sprinkler;
    }

    // ---- Crafting at the workbench: the ingredients come from the bag first, then from the chest (it stands next
    // to the bench). Money is never involved.

    //wood or stone the workbench can use: what is in the bag and in the chest
    public int GetCraftingStock(ResourceData resource)
    {
        return GetResource(resource) + GetChestResource(resource);
    }

    //true when the result is a one-time thing the player already has
    public bool IsCraftedResultOwned(CraftingRecipe.Result result)
    {
        switch (result)
        {
            case CraftingRecipe.Result.FieldDeed: return ownsSouthwestField;
            case CraftingRecipe.Result.Well: return ownsWell;
        }
        return false;
    }

    //not owned yet, and the bag and chest together hold every ingredient (one listed twice counts twice)
    public bool CanCraft(CraftingRecipe recipe)
    {
        if (recipe == null || IsCraftedResultOwned(recipe.result))
            return false;
        var needed = new Dictionary<ResourceData, int>();
        foreach (CraftingRecipe.Ingredient ingredient in recipe.ingredients)
            if (ingredient != null && ingredient.resource != null && ingredient.amount > 0)
            {
                needed.TryGetValue(ingredient.resource, out int sum);
                needed[ingredient.resource] = sum + ingredient.amount;
            }
        foreach (KeyValuePair<ResourceData, int> need in needed)
            if (GetCraftingStock(need.Key) < need.Value)
                return false;
        return true;
    }

    //checks everything first, then takes the ingredients (bag first, then chest) and gives the result;
    //false (and no change) when it cannot be crafted
    public bool TryCraft(CraftingRecipe recipe)
    {
        if (!CanCraft(recipe))
            return false;
        bool chestUsed = false;
        foreach (CraftingRecipe.Ingredient ingredient in recipe.ingredients)
        {
            if (ingredient == null || ingredient.resource == null || ingredient.amount <= 0)
                continue;
            ResourceStock bagStock = ResourceIn(resources, ingredient.resource);
            int fromBag = Mathf.Min(bagStock.count, ingredient.amount);
            bagStock.count -= fromBag;
            int rest = ingredient.amount - fromBag;
            if (rest > 0)
            {
                ResourceIn(chestResources, ingredient.resource).count -= rest;
                chestUsed = true;
            }
        }
        switch (recipe.result)
        {
            case CraftingRecipe.Result.FieldDeed:
                ownsSouthwestField = true;//FarmTIleManager hears the event below and lays out the 16 tiles
                break;
            case CraftingRecipe.Result.Well:
                ownsWell = true;//WellUpgrade hears the event below and puts the well up
                break;
        }
        inventoryChangedEvent.Invoke();
        if (chestUsed)
            chestChangedEvent.Invoke();
        return true;
    }

    // ---- Cleared trees, rocks and bushes (they regrow after some days)

    public void MarkHarvestableCleared(string id, int day)
    {
        if (string.IsNullOrEmpty(id))
            return;
        foreach (ClearedHarvestable cleared in clearedHarvestables)
            if (cleared.id == id)
            {
                cleared.clearedDay = day;
                return;
            }
        clearedHarvestables.Add(new ClearedHarvestable { id = id, clearedDay = day });
    }

    public bool IsHarvestableCleared(string id, out int clearedDay)
    {
        clearedDay = 0;
        if (string.IsNullOrEmpty(id))
            return false;
        foreach (ClearedHarvestable cleared in clearedHarvestables)
            if (cleared.id == id)
            {
                clearedDay = cleared.clearedDay;
                return true;
            }
        return false;
    }

    //called once per in-game day by the calendar
    public void CountFarmDay()
    {
        farmDaysPassed++;
    }

    //it regrew
    public void ForgetHarvestableCleared(string id)
    {
        clearedHarvestables.RemoveAll(cleared => cleared.id == id);
    }

    public void SetSpeedBoots(bool owned)
    {
        speedBoots = owned;
        inventoryChangedEvent.Invoke();
    }

    public void SetBag(bool owned)
    {
        bag = owned;
        inventoryChangedEvent.Invoke();
    }

    public void SetWell(bool owned)
    {
        ownsWell = owned;
        inventoryChangedEvent.Invoke();
    }

    // ---- Hotbar: tools picked up from the ground and the water in the can

    public bool HasTool(ToolManager.ToolType tool)
    {
        switch (tool)
        {
            case ToolManager.ToolType.Hoe: return hoe;
            case ToolManager.ToolType.WateringCan: return wateringCan;
            case ToolManager.ToolType.Sickle: return sickle;
            case ToolManager.ToolType.FishingRod: return fishingRod;
            case ToolManager.ToolType.Pickaxe: return pickaxe;
            case ToolManager.ToolType.Axe: return axe;
            case ToolManager.ToolType.Bucket: return bucket;
            case ToolManager.ToolType.Shears: return shears;
        }
        return false;//seeds are counted per crop, empty hands are not an item
    }

    public void AddTool(ToolManager.ToolType tool)
    {
        if (IsToolInChest(tool))
            return;//already owned: it lies in the chest
        if (SetToolFlag(tool, true))
            inventoryChangedEvent.Invoke();
    }

    //false for what is no tool (seeds, empty hands)
    private bool SetToolFlag(ToolManager.ToolType tool, bool inBag)
    {
        switch (tool)
        {
            case ToolManager.ToolType.Hoe: hoe = inBag; return true;
            case ToolManager.ToolType.WateringCan: wateringCan = inBag; return true;
            case ToolManager.ToolType.Sickle: sickle = inBag; return true;
            case ToolManager.ToolType.FishingRod: fishingRod = inBag; return true;
            case ToolManager.ToolType.Pickaxe: pickaxe = inBag; return true;
            case ToolManager.ToolType.Axe: axe = inBag; return true;
            case ToolManager.ToolType.Bucket: bucket = inBag; return true;
            case ToolManager.ToolType.Shears: shears = inBag; return true;
        }
        return false;
    }

    // ---- Fishing: bait and the fish in the bag

    private BaitStock BaitStockOf(BaitData bait)
    {
        foreach (BaitStock stock in baits)
            if (stock.bait == bait)
                return stock;
        BaitStock added = new BaitStock { bait = bait };
        baits.Add(added);
        return added;
    }

    private FishStock FishStockOf(FishData kind)
    {
        foreach (FishStock stock in fish)
            if (stock.fish == kind)
                return stock;
        FishStock added = new FishStock { fish = kind };
        fish.Add(added);
        return added;
    }

    //how many of this bait lie in the bag: worms, or lures (not the one in the rod)
    public int GetBait(BaitData bait)
    {
        return bait == null ? 0 : BaitStockOf(bait).count;
    }

    //how many the player owns: the bag and the rod together (the trader's "You have")
    public int GetBaitOwned(BaitData bait)
    {
        int owned = GetBait(bait);
        if (bait != null && bait == loadedBait)
            owned += loadedAmount;
        return owned;
    }

    //true when the player has any bait at all, in the bag or in the rod
    public bool HasAnyBait()
    {
        if (HasLoadedBait())
            return true;
        foreach (BaitStock stock in baits)
            if (stock.bait != null && stock.count > 0)
                return true;
        return false;
    }

    //casts left on each lure of this kind in the bag, in the bag's order (empty for worms)
    public IReadOnlyList<int> GetBaitDurabilities(BaitData bait)
    {
        return bait == null ? new List<int>() : BaitStockOf(bait).durabilities;
    }

    public bool HasLoadedBait()
    {
        return loadedBait != null && loadedAmount > 0;
    }

    //bought or picked up: worms add to the stack, each lure is a new one at full durability
    public void AddBait(BaitData bait, int amount)
    {
        if (bait == null || amount <= 0)
            return;
        BaitStock stock = BaitStockOf(bait);
        if (amount > int.MaxValue - stock.count || (bait.Wears() && amount > 10000))
            return;
        stock.count += amount;
        if (bait.Wears())
            for (int i = 0; i < amount; i++)
                stock.durabilities.Add(bait.durability);
        inventoryChangedEvent.Invoke();
    }

    //loads a bait from the bag into the rod: the worm stack (all of it), or the bag's 'index'-th lure of this kind.
    //The bait that was in the rod goes back to the bag, with what is left of it (worms dropped on worms add up).
    //Returns false (and changes nothing) when the bag does not hold it.
    public bool LoadBait(BaitData bait, int index = 0)
    {
        if (bait == null)
            return false;
        BaitStock stock = BaitStockOf(bait);
        if (bait.Wears())
        {
            if (index < 0 || index >= stock.durabilities.Count)
                return false;
            int durability = stock.durabilities[index];
            stock.durabilities.RemoveAt(index);
            stock.count = stock.durabilities.Count;
            UnloadIntoBag();
            loadedBait = bait;
            loadedAmount = 1;
            loadedDurability = durability;
        }
        else
        {
            if (stock.count <= 0)
                return false;
            int worms = stock.count;
            stock.count = 0;
            if (loadedBait == bait && loadedAmount > 0)
                worms += loadedAmount;//more worms on the hook
            else
                UnloadIntoBag();
            loadedBait = bait;
            loadedAmount = worms;
            loadedDurability = 0;
        }
        inventoryChangedEvent.Invoke();
        return true;
    }

    //the bait in the rod goes back into the bag (a lure at the end of its kind's list)
    private void UnloadIntoBag()
    {
        SettleWithoutTelling();//a worn-out lure never goes back into the bag
        if (HasLoadedBait())
        {
            BaitStock back = BaitStockOf(loadedBait);
            if (loadedBait.Wears())
            {
                back.durabilities.Add(loadedDurability);
                back.count = back.durabilities.Count;
            }
            else
                back.count += loadedAmount;
        }
        loadedBait = null;
        loadedAmount = 0;
        loadedDurability = 0;
    }

    //a cast with the bait in the rod: a lure loses one cast of durability. Returns false when the rod is empty.
    public bool SpendLoadedCast()
    {
        if (!HasLoadedBait())
            return false;
        if (loadedBait.Wears() && loadedDurability > 0)
        {
            loadedDurability--;
            inventoryChangedEvent.Invoke();
        }
        return true;
    }

    //the fish that bit ate a worm from the rod: returns false (and changes nothing) when the rod holds no worms
    public bool UseLoadedWorm()
    {
        if (!HasLoadedBait() || loadedBait.reusable)
            return false;
        loadedAmount--;
        inventoryChangedEvent.Invoke();
        return true;
    }

    //the line is back: a worn-out lure turns into its worn version (at full durability) or breaks, and a rod without
    //worms left is empty. Returns what happened so the player can be told.
    public BaitSettle SettleLoadedBait()
    {
        BaitSettle result = SettleWithoutTelling();
        if (result != BaitSettle.None)
            inventoryChangedEvent.Invoke();
        return result;
    }

    private BaitSettle SettleWithoutTelling()
    {
        if (loadedBait == null)
            return BaitSettle.None;
        BaitSettle result = BaitSettle.None;
        if (loadedBait.Wears() && loadedDurability <= 0)
        {
            BaitData worn = loadedBait.wornInto;
            result = worn != null ? BaitSettle.WornOut : BaitSettle.Broke;
            loadedBait = worn;
            loadedAmount = worn != null ? 1 : 0;
            loadedDurability = worn != null ? Mathf.Max(1, worn.durability) : 0;
        }
        else if (loadedAmount <= 0)
        {
            result = BaitSettle.RanOut;
            loadedBait = null;
            loadedAmount = 0;
            loadedDurability = 0;
        }
        return result;
    }

    // ---- Pickups that are taken once per game

    public bool IsPickupTaken(string id)
    {
        return !string.IsNullOrEmpty(id) && takenPickups.Contains(id);
    }

    public void MarkPickupTaken(string id)
    {
        if (!string.IsNullOrEmpty(id) && !takenPickups.Contains(id))
            takenPickups.Add(id);
    }

    public int GetFishCount(FishData kind)
    {
        return kind == null ? 0 : FishStockOf(kind).weights.Count;
    }

    public float GetBestFish(FishData kind)
    {
        return kind == null ? 0f : FishStockOf(kind).best;
    }

    //a caught fish goes into the bag; returns true when it is the heaviest of its kind so far
    public bool AddFish(FishData kind, float weight)
    {
        if (kind == null || weight <= 0f)
            return false;
        FishStock stock = FishStockOf(kind);
        stock.weights.Add(weight);
        stock.weights.Sort((a, b) => b.CompareTo(a));//heaviest first: the trader buys them in that order
        stock.caught++;
        bool best = weight > stock.best;
        if (best)
            stock.best = weight;
        inventoryChangedEvent.Invoke();
        return best;
    }

    //what the trader pays for the 'amount' heaviest fish of this kind in the bag
    public int GetFishValue(FishData kind, int amount)
    {
        if (kind == null)
            return 0;
        List<float> weights = FishStockOf(kind).weights;
        long total = 0;
        for (int i = 0; i < amount && i < weights.Count; i++)
            total += kind.PriceFor(weights[i]);
        return (int)Math.Min(total, int.MaxValue);
    }

    //takes the 'amount' heaviest fish of this kind out of the bag; returns false (and changes nothing) when it holds fewer
    public bool TryRemoveFish(FishData kind, int amount)
    {
        if (kind == null || amount <= 0)
            return false;
        List<float> weights = FishStockOf(kind).weights;
        if (weights.Count < amount)
            return false;
        weights.RemoveRange(0, amount);
        inventoryChangedEvent.Invoke();
        return true;
    }

    // Cooking uses the smallest fish in the bag. Species records and chest supplies are kept.
    public FishStock SmallestCookingFish()
    {
        FishStock smallest = null;
        float weight = float.PositiveInfinity;
        foreach (FishStock stock in fish)
        {
            if (stock.fish == null || stock.weights.Count == 0)
                continue;
            float candidate = stock.weights[stock.weights.Count - 1];
            if (candidate < weight)
            {
                smallest = stock;
                weight = candidate;
            }
        }
        return smallest;
    }

    public bool TryPackFishMeal(Meal meal, PlantData vegetable)
    {
        if (vegetable == null || GetHarvested(vegetable) < 1)
            return false;
        FishStock ingredient = SmallestCookingFish();
        if (ingredient == null)
            return false;

        ingredient.weights.RemoveAt(ingredient.weights.Count - 1);
        StockOf(vegetable).harvested--;
        lunchbox.Add(meal);
        inventoryChangedEvent.Invoke();
        return true;
    }

    internal Meal TakePackedMeal()
    {
        // Eat the oldest serving first. The caller checks the count before consuming one.
        Meal meal = lunchbox[0];
        lunchbox.RemoveAt(0);
        inventoryChangedEvent.Invoke();
        return meal;
    }

    public void SetCanWater(int water)
    {
        canWater = Mathf.Max(0, water);
        inventoryChangedEvent.Invoke();
    }
}
