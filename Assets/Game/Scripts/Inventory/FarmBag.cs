using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

//links the instructor's inventory bag to the farm.
//Money is physical too: the Farm Fund's coins lie in the bag as Coin items, up to 1000 in one slot (a bigger fund
//fills more slots). They replace the old "Fund: $" label in the top right. The Farm Fund's inventory keeps the counts (so they carry from scene
//to scene and come back with Try Again); this script makes the bag show them: every time the inventory changes it adds
//or removes items through the InventoryManager's AddItem / RemoveItem API, the same calls the testing canvas makes,
//until the bag holds the tools, the seeds and the harvested plants the player owns.
//In a farming level the inventory bar shows from the start; the main bag (B or the bag button) only opens once the
//player has bought the bag. Without a hotbar (the store) the whole bag stays hidden until it is bought.
//In a farming level the inventory bar is the hotbar: 1-8 or the mouse wheel select a slot (Hotbar), and the item in the
//selected slot moves to the hand slot at the bottom left (HoldingUI) by changing its parent. A faded copy marks the bar
//slot it came from, and the item goes back there when another slot is selected.
[DefaultExecutionOrder(50)]//after the InventoryManager has collected its slots in Start
public class FarmBag : MonoBehaviour
{
    [SerializeField]
    private InventoryManager inventoryManager;
    [SerializeField]
    private Canvas bagCanvas;//hidden until the player owns the bag
    [SerializeField]
    private GameObject background;//dark screen behind the open main bag
    [SerializeField]
    private GameObject bagButton;//the bag button that opens the main bag
    [SerializeField]
    private Key openKey = Key.B;

    [Header("Items")]
    [SerializeField]
    private InventoryItemData hoeItem;
    [SerializeField]
    private InventoryItemData wateringCanItem;
    [SerializeField]
    private InventoryItemData sickleItem;
    [SerializeField]
    private InventoryItemData fishingRodItem;
    [SerializeField]
    private InventoryItemData pickaxeItem;
    [SerializeField]
    private InventoryItemData axeItem;
    [SerializeField]
    private InventoryItemData bucketItem;
    [SerializeField]
    private InventoryItemData shearsItem;
    [Tooltip("The coins of the Farm Fund (stackable, Max Stack 1000)")]
    [SerializeField]
    private InventoryItemData coinItem;
    [Tooltip("The seeds of these plants go into the bag in this order (after the hoe and the can, before the sickle), their harvest last")]
    [SerializeField]
    private PlantData[] crops;
    [Tooltip("Wood and stone go into the bag in this order after the harvest (any other resource the player has after them)")]
    [SerializeField]
    private ResourceData[] resources;

    [Header("Farming level (leave empty in the store)")]
    [Tooltip("The hoe, the watering can and the sickle are given to the player when the level starts")]
    [SerializeField]
    private bool giveToolsAtStart = false;
    [SerializeField]
    private Hotbar hotbar;//selects the bar slot whose item is in the hand
    [SerializeField]
    private GameObject holdingUI;//bottom left: what the farmer holds
    [SerializeField]
    private Transform handSlot;//the item in the farmer's hand
    [SerializeField]
    private Image handFrame;//gold outline on the hand slot while it holds something
    [SerializeField]
    private GameObject barNumbers;//1-8 on the bar slots
    [SerializeField]
    private RectTransform selectedFrame;//gold outline on the selected bar slot
    [SerializeField]
    private TMP_Text itemNameLabel;//the name of the item just selected, above the bar
    [SerializeField]
    private float itemNameSeconds = 1.6f;
    [SerializeField]
    private float placeholderAlpha = 0.3f;

    //this event gets fired after the bag has redrawn its items or the player has moved items between slots
    public UnityEvent bagChangedEvent = new UnityEvent();
    //this event gets fired when the main bag is opened or closed (the farmer then holds the bag)
    public UnityEvent bagOpenChangedEvent = new UnityEvent();

    //an item taken out of the bag into the hand slot
    private class Held
    {
        public GameObject item;
        public GameObject placeholder;//faded copy in the bag slot the item came from
        public TMP_Text placeholderCount;//the stack's count on the faded copy (seeds and crops stay counted in the bar)
    }
    private readonly Held held = new Held();
    private FarmInventory inventory;
    private FarmFund farmFund;
    private FishingControl fishing;//no bait is loaded into the rod while the line is out
    private GraphicRaycaster raycaster;
    private bool owned = false;//the player has bought the bag
    private int barSlots = 0;
    private GameObject[] barBefore;
    private float itemNameLeft = 0f;

    private void Awake()
    {
        if (bagCanvas != null)
            raycaster = bagCanvas.GetComponent<GraphicRaycaster>();
    }

    private void Start()
    {
        foreach (GameObject slot in inventoryManager.inventorySlots)
            if (!slot.transform.IsChildOf(inventoryManager.inventoryMain.transform))
                barSlots++;
        barBefore = new GameObject[barSlots];
        bool level = hotbar != null;
        if (holdingUI != null)
            holdingUI.SetActive(level);
        if (barNumbers != null)
            barNumbers.SetActive(level);
        if (selectedFrame != null)
            selectedFrame.gameObject.SetActive(level);
        if (itemNameLabel != null)
            itemNameLabel.text = "";
        if (level)
        {
            hotbar.selectedSlotChangedEvent.AddListener(OnSelectedSlotChanged);
            fishing = hotbar.GetComponent<FishingControl>();
        }
        if (FarmFund.Instance != null)
        {
            inventory = FarmFund.Instance.Inventory;
            if (giveToolsAtStart)//before listening: the bag is filled once, in order
                GiveTools();
            inventory.inventoryChangedEvent.AddListener(OnInventoryChanged);
            farmFund = FarmFund.Instance;
            farmFund.fundChangedEvent.AddListener(OnInventoryChanged);//coins earned or spent
        }
        OnInventoryChanged();
    }

    private void OnDestroy()
    {
        if (inventory != null)
            inventory.inventoryChangedEvent.RemoveListener(OnInventoryChanged);
        if (farmFund != null)
            farmFund.fundChangedEvent.RemoveListener(OnInventoryChanged);
        if (hotbar != null)
            hotbar.selectedSlotChangedEvent.RemoveListener(OnSelectedSlotChanged);
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current[openKey].wasPressedThisFrame)
        {
            if (IsShown())
                SetBagOpen(!IsBagOpen());
            else if (hotbar != null)
                hotbar.TellRejection("Buy the bag from the trader to open it.");
        }
        if (itemNameLabel != null && itemNameLeft > 0f)
        {
            itemNameLeft -= Time.unscaledDeltaTime;
            itemNameLabel.alpha = Mathf.Clamp01(itemNameLeft / 0.4f);
        }
    }

    //the player drags items between slots (the instructor's drag and drop): when a drag ends, the bar may hold other items
    private void LateUpdate()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame)
            CheckBarChanged();
    }

    //the level gives the three tools to the player directly (they land in the inventory bar)
    private void GiveTools()
    {
        foreach (ToolManager.ToolType tool in new[] { ToolManager.ToolType.Hoe, ToolManager.ToolType.WateringCan, ToolManager.ToolType.Sickle })
            if (!inventory.OwnsTool(tool))//a tool put away in the chest is not given again
                inventory.AddTool(tool);
    }

    // ---------------------------------------------------------------- the bag follows the inventory

    //called by the Farm Fund's inventory every time a tool, seed, harvest or upgrade count changes, and by the fund
    //every time coins are earned or spent
    private void OnInventoryChanged()
    {
        ShowBag(inventory != null && inventory.bag);
        if (inventory != null)
        {
            //the order of the hotbar in the levels before: hoe, watering can, the seeds, sickle; the harvest after them
            List<PlantData> allCrops = AllCrops();
            SyncItem(hoeItem, inventory.hoe ? 1 : 0);
            SyncItem(wateringCanItem, inventory.wateringCan ? 1 : 0);
            foreach (PlantData crop in allCrops)
                SyncItem(crop.seedItem, inventory.GetSeeds(crop));
            SyncItem(sickleItem, inventory.sickle ? 1 : 0);
            SyncItem(fishingRodItem, inventory.fishingRod ? 1 : 0);
            SyncItem(pickaxeItem, inventory.pickaxe ? 1 : 0);
            SyncItem(axeItem, inventory.axe ? 1 : 0);
            SyncItem(bucketItem, inventory.bucket ? 1 : 0);
            SyncItem(shearsItem, inventory.shears ? 1 : 0);
            //the bait in the bag (the bait loaded into the rod is not a bag item): worms as one stack, every lure an item
            //of its own. A lure only leaves the bag through TryLoadBait, which removes that very item first, so the
            //lures keep the order of the inventory's list of durabilities
            foreach (FarmInventory.BaitStock stock in inventory.baits)
                if (stock.bait != null && stock.bait.item != null)
                    SyncItem(stock.bait.item, inventory.GetBait(stock.bait));
            foreach (PlantData crop in allCrops)
                SyncItem(crop.harvestItem, inventory.GetHarvested(crop));
            //wood and stone from the trees and rocks
            foreach (ResourceData resource in AllResources())
                SyncItem(resource.item, inventory.GetResource(resource));
            //sprinklers not placed yet (selected in the hotbar, they are placed with a click)
            foreach (FarmInventory.SprinklerStock stock in inventory.sprinklers)
                if (stock.sprinkler != null)
                    SyncItem(stock.sprinkler.item, stock.count);
            //the fish caught, one item per fish
            foreach (FarmInventory.FishStock stock in inventory.fish)
                if (stock.fish != null)
                    SyncItem(stock.fish.item, stock.weights.Count);
            if (farmFund != null)
                SyncItem(coinItem, farmFund.fund);
        }
        RememberBar();
        bagChangedEvent.Invoke();//make announcement to all listeners (the hotbar reads the bar again)
        UpdateHand();
    }

    //adds or removes items through the instructor's API until the bag holds 'wanted' of it (in as many stacks as it needs)
    private void SyncItem(InventoryItemData item, int wanted)
    {
        if (item == null)
            return;
        int have = inventoryManager.GetAmount(item.itemName);
        if (have < wanted)
            inventoryManager.AddItems(item, wanted - have);
        else if (have > wanted)
            inventoryManager.RemoveItems(item.itemName, have - wanted);
    }

    //the plants listed here first, then any other plant the player has seeds or harvest of
    private List<PlantData> AllCrops()
    {
        List<PlantData> all = new List<PlantData>();
        if (crops != null)
            foreach (PlantData crop in crops)
                if (crop != null && !all.Contains(crop))
                    all.Add(crop);
        foreach (FarmInventory.CropStock stock in inventory.crops)
            if (stock.crop != null && !all.Contains(stock.crop))
                all.Add(stock.crop);
        return all;
    }

    //the resources listed here first, then any other resource the player has gathered
    private List<ResourceData> AllResources()
    {
        List<ResourceData> all = new List<ResourceData>();
        if (resources != null)
            foreach (ResourceData resource in resources)
                if (resource != null && !all.Contains(resource))
                    all.Add(resource);
        foreach (FarmInventory.ResourceStock stock in inventory.resources)
            if (stock.resource != null && !all.Contains(stock.resource))
                all.Add(stock.resource);
        return all;
    }

    // ---------------------------------------------------------------- what lies in the bar (the hotbar's slots)

    //the item in a bag slot: the item lying there, or the item in the hand when the slot holds its faded copy
    private GameObject ItemIn(int index)
    {
        if (inventoryManager.inventorySlots == null || index < 0 || index >= inventoryManager.inventorySlots.Length)
            return null;
        foreach (Transform child in inventoryManager.inventorySlots[index].transform)
        {
            if (held.placeholder != null && child.gameObject == held.placeholder)
                return InBag(held.item) ? held.item : null;
            if (child.GetComponent<InventoryItem>() != null && InBag(child.gameObject))
                return child.gameObject;
        }
        return null;
    }

    private bool InBag(GameObject item)
    {
        return inventoryManager.Contains(item);//an item may lie in several stacks (coins), so look for this one
    }

    //what a bar slot holds, as the hotbar sees it: a tool, seeds of a plant, or a harvested plant (no tool)
    public Hotbar.Slot GetBarSlot(int index)
    {
        Hotbar.Slot slot = new Hotbar.Slot();
        if (index >= barSlots)
            return slot;
        GameObject item = ItemIn(index);
        if (item == null)
            return slot;
        InventoryItemData data = item.GetComponent<InventoryItem>().itemData;
        slot.item = data;
        if (data == hoeItem)
            slot.tool = ToolManager.ToolType.Hoe;
        else if (data == wateringCanItem)
            slot.tool = ToolManager.ToolType.WateringCan;
        else if (data == sickleItem)
            slot.tool = ToolManager.ToolType.Sickle;
        else if (data == fishingRodItem)
            slot.tool = ToolManager.ToolType.FishingRod;
        else if (data == pickaxeItem)
            slot.tool = ToolManager.ToolType.Pickaxe;
        else if (data == axeItem)
            slot.tool = ToolManager.ToolType.Axe;
        else if (data == bucketItem)
            slot.tool = ToolManager.ToolType.Bucket;
        else if (data == shearsItem)
            slot.tool = ToolManager.ToolType.Shears;
        else
            foreach (PlantData crop in AllCrops())
                if (crop.seedItem == data)
                {
                    slot.tool = ToolManager.ToolType.SeedBag;
                    slot.crop = crop;
                }
        return slot;
    }

    //true when the tool (or any seeds) lies in the main bag, outside the bar
    public bool HasInMainBag(ToolManager.ToolType tool)
    {
        for (int i = barSlots; i < inventoryManager.inventorySlots.Length; i++)
        {
            GameObject item = ItemIn(i);
            if (item == null)
                continue;
            InventoryItemData data = item.GetComponent<InventoryItem>().itemData;
            if (data == ToolItem(tool))
                return true;
            if (tool == ToolManager.ToolType.SeedBag)
                foreach (PlantData crop in AllCrops())
                    if (crop.seedItem == data)
                        return true;
        }
        return false;
    }

    //the hotbar reads changed slots again; the hand also needs restoring when a drag returns to its source
    public void CheckBarChanged()
    {
        for (int i = 0; i < barSlots; i++)
            if (ItemIn(i) != barBefore[i])
            {
                RememberBar();
                bagChangedEvent.Invoke();
                break;
            }
        UpdateHand();
    }

    private void RememberBar()
    {
        for (int i = 0; i < barSlots; i++)
            barBefore[i] = ItemIn(i);
    }

    // ---------------------------------------------------------------- showing and opening the bag

    private void ShowBag(bool ownsBag)
    {
        owned = ownsBag;
        bool barShown = owned || hotbar != null;//in a farming level the bar is the hotbar, bag or not
        if (bagCanvas != null)
            bagCanvas.enabled = barShown;
        if (raycaster != null)
            raycaster.enabled = barShown;
        if (!owned && IsBagOpen())
            SetBagOpen(false);
        if (bagButton != null)
            bagButton.SetActive(owned && !IsBagOpen());
    }

    //true once the player owns the bag (the main bag can be opened)
    public bool IsShown()
    {
        return bagCanvas == null || owned;
    }

    public bool IsBagOpen()
    {
        return inventoryManager.inventoryMain.activeSelf;
    }

    public void PlayItemMoved(InventoryItemData item)
    {
        if (hotbar != null && hotbar.TryGetComponent(out FarmPlayerAudio playerAudio))
            playerAudio.PlayItemSound(item);
    }

    //opens or closes the main bag (what the bag button and the dark background do)
    public void SetBagOpen(bool open)
    {
        bool changed = open != IsBagOpen();
        inventoryManager.inventoryMain.SetActive(open);
        if (background != null)
            background.SetActive(open);
        if (bagButton != null)
            bagButton.SetActive(!open && IsShown());
        if (changed)
            bagOpenChangedEvent.Invoke();//make announcement to all listeners
    }

    // ---------------------------------------------------------------- the hand slot at the bottom left

    private void OnSelectedSlotChanged()
    {
        UpdateHand();
        ShowItemName();
    }

    //the item of the selected bar slot goes into the hand slot (called after every change of the bar or the selection)
    public void UpdateHand()
    {
        if (hotbar == null || handSlot == null)
            return;
        int selected = hotbar.GetSelectedSlot();
        Hold(selected < barSlots ? ItemIn(selected) : null);
        if (held.placeholderCount != null && held.item != null)
            held.placeholderCount.text = held.item.GetComponent<InventoryItem>().counterText.text;
        if (handFrame != null)
            handFrame.enabled = held.item != null;
        if (selectedFrame != null && selected < barSlots)
        {
            RectTransform slot = (RectTransform)inventoryManager.inventorySlots[selected].transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)slot.parent);//the bar's grid has placed its slots
            selectedFrame.position = slot.TransformPoint(slot.rect.center);
        }
    }

    //moves 'item' into the hand slot by changing its parent; the item that was there goes back into the bag
    private void Hold(GameObject item)
    {
        if (held.item == item && (item == null || item.transform.parent == handSlot))
            return;
        PutBack();
        if (item == null)
            return;
        held.item = item;
        held.placeholder = MakePlaceholder(item, item.transform.parent);
        //the count stays on the bar slot too, in full colour on the faded copy (a copy of the item's own counter)
        TMP_Text counter = item.GetComponent<InventoryItem>().counterText;
        if (held.placeholder != null && counter != null)
        {
            held.placeholderCount = Instantiate(counter, held.placeholder.transform, false);
            held.placeholderCount.name = counter.name;
        }
        item.transform.SetParent(handSlot, false);
        item.transform.localScale = Vector3.one;
        SetDraggable(item, false);
    }

    private void PutBack()
    {
        GameObject item = held.item;
        Transform home = held.placeholder != null ? held.placeholder.transform.parent : null;
        if (held.placeholder != null)
        {
            held.placeholder.SetActive(false);
            held.placeholder.transform.SetParent(transform, false);//the slot is empty again right now, not at the end of the frame
            Destroy(held.placeholder);
        }
        held.item = null;
        held.placeholder = null;
        held.placeholderCount = null;
        if (!InBag(item))
            return;//used up while it was in the hand (the bag removed it)
        if (home == null || !home.GetComponent<InventorySlot>().IsEmpty())
            home = FirstEmptySlot();
        if (home == null)
            return;
        item.transform.SetParent(home, false);
        item.transform.localScale = Vector3.one;
        SetDraggable(item, true);
    }

    //a faded copy of the item keeps its bag slot, so new items do not fill it while the item is in the hand
    private GameObject MakePlaceholder(GameObject item, Transform home)
    {
        if (home == null || home.GetComponent<InventorySlot>() == null)
            return null;
        GameObject placeholder = new GameObject(item.name + " (in hand)", typeof(RectTransform), typeof(Image));
        placeholder.transform.SetParent(home, false);
        Image source = item.GetComponent<Image>();
        Image image = placeholder.GetComponent<Image>();
        image.sprite = source.sprite;
        image.preserveAspect = source.preserveAspect;
        image.color = new Color(1f, 1f, 1f, placeholderAlpha);
        image.raycastTarget = false;
        return placeholder;
    }

    private Transform FirstEmptySlot()
    {
        foreach (GameObject slot in inventoryManager.inventorySlots)
            if (slot != null && slot.GetComponent<InventorySlot>().IsEmpty())
                return slot.transform;
        return null;
    }

    //an item in the hand cannot be dragged (it would leave the hand slot behind)
    private static void SetDraggable(GameObject item, bool draggable)
    {
        InventoryItemDrag drag = item.GetComponent<InventoryItemDrag>();
        if (drag != null)
            drag.enabled = draggable;
        Image image = item.GetComponent<Image>();
        if (image != null)
            image.raycastTarget = draggable;
    }

    //"Watering Can", "Sunflower Seeds  x4", "Pumpkin  x2" above the bar for a moment, like the hotbar did
    private void ShowItemName()
    {
        if (itemNameLabel == null)
            return;
        Hotbar.Slot slot = hotbar.GetSlot(hotbar.GetSelectedSlot());
        string text = "Empty hand";
        if (slot.item != null)
        {
            text = slot.item.itemName;
            GameObject stack = ItemIn(hotbar.GetSelectedSlot());
            if (slot.item.stackable && stack != null)
                text += "  x" + stack.GetComponent<InventoryItem>().GetAmount();//this slot's stack (coins: up to 1000)
        }
        itemNameLabel.text = text;
        itemNameLeft = itemNameSeconds;
    }

    //the bag item of a tool (null for the seed bag and empty hands)
    public InventoryItemData ToolItem(ToolManager.ToolType tool)
    {
        switch (tool)
        {
            case ToolManager.ToolType.Hoe: return hoeItem;
            case ToolManager.ToolType.WateringCan: return wateringCanItem;
            case ToolManager.ToolType.Sickle: return sickleItem;
            case ToolManager.ToolType.FishingRod: return fishingRodItem;
            case ToolManager.ToolType.Pickaxe: return pickaxeItem;
            case ToolManager.ToolType.Axe: return axeItem;
            case ToolManager.ToolType.Bucket: return bucketItem;
            case ToolManager.ToolType.Shears: return shearsItem;
        }
        return null;
    }

    // ---------------------------------------------------------------- bait dropped on the fishing rod

    //a slot's OnDrop asks this first: bait dropped on the fishing rod (or on the rod's faded copy while the rod is in
    //the hand) is loaded into the rod instead of moving. Returns true when the drop was handled here.
    public bool TryDropOnSlotItem(InventorySlot slot, GameObject dragged)
    {
        int index = System.Array.IndexOf(inventoryManager.inventorySlots, slot.gameObject);
        return IsFishingRod(ItemIn(index)) && TryLoadBait(dragged);
    }

    //bait dropped on the hand slot at the bottom left while the farmer holds the rod
    public bool TryDropOnHand(GameObject dragged)
    {
        return IsFishingRod(held.item) && TryLoadBait(dragged);
    }

    //loads a bait item of the bag into the rod: the worm stack, or this very lure (the other lures keep their slots).
    //The bait that was in the rod comes back into the bag, into the slot the dragged item came from when it is free.
    //Returns false when the item is no bait (the drop goes on as usual); while the line is out the bait snaps back.
    public bool TryLoadBait(GameObject dragged)
    {
        if (inventory == null || !inventory.fishingRod || !InBag(dragged))
            return false;
        InventoryItemData data = dragged.GetComponent<InventoryItem>().itemData;
        BaitData bait = BaitOf(data);
        if (bait == null)
            return false;
        if (fishing != null && fishing.IsLineOut())
        {
            if (hotbar != null)
                hotbar.TellRejection("Reel the line in before you change the bait.");
            return true;//handled: the bait goes back to its slot
        }
        InventoryItemDrag drag = dragged.GetComponent<InventoryItemDrag>();
        Transform source = drag != null ? drag.getParentAfterDrag() : dragged.transform.parent;
        List<GameObject> same = inventoryManager.GetItems(data.itemName);
        int index = same.IndexOf(dragged);
        BaitData before = inventory.HasLoadedBait() ? inventory.loadedBait : null;
        int beforeItems = before != null && before.item != null ? inventoryManager.GetItems(before.item.itemName).Count : 0;
        if (bait.Wears())
            inventoryManager.RemoveItem(dragged);//this lure leaves, not the newest one (the inventory removes the same entry)
        if (!inventory.LoadBait(bait, index))
            return true;
        //the bait that came out of the rod takes the dragged item's slot
        if (before != null && before.item != null && source != null)
        {
            List<GameObject> back = inventoryManager.GetItems(before.item.itemName);
            InventorySlot home = source.GetComponent<InventorySlot>();
            GameObject added = back.Count > beforeItems ? back[back.Count - 1] : null;
            if (added != null && home != null && home.IsEmpty() && added.transform.parent != source)
            {
                added.transform.SetParent(source, false);
                added.transform.localScale = Vector3.one;
                CheckBarChanged();
            }
        }
        return true;
    }

    private BaitData BaitOf(InventoryItemData data)
    {
        if (data == null || inventory == null)
            return null;
        foreach (FarmInventory.BaitStock stock in inventory.baits)
            if (stock.bait != null && stock.bait.item == data)
                return stock.bait;
        return null;
    }

    private bool IsFishingRod(GameObject item)
    {
        return item != null && fishingRodItem != null && item.GetComponent<InventoryItem>().itemData == fishingRodItem;
    }

    // ---------------------------------------------------------------- API for the tests and the HUD

    //the bag item in the hand slot at the bottom left (null when the hand is empty)
    public GameObject GetItemInHand()
    {
        return held.item;
    }
    //the item in a bag slot (the item in the hand for the slot that holds its faded copy)
    public GameObject GetItemInSlot(int index)
    {
        return ItemIn(index);
    }
    //the faded copy of the item in the hand (null when the hand is empty)
    public GameObject GetPlaceholder()
    {
        return held.placeholder;
    }
    public Transform GetHandSlot()
    {
        return handSlot;
    }
    public InventoryItemData GetFishingRodItem()
    {
        return fishingRodItem;
    }
    public int GetBarSlotCount()
    {
        return barSlots;
    }
    public InventoryManager GetInventoryManager()
    {
        return inventoryManager;
    }
}
