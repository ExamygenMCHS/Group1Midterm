using UnityEngine;
using TMPro;

//the store GUI of the wandering trader (the TraderShopCanvas prefab): buy seeds, the bag and the speed boots, sell the harvest.
//Every row shows the price of one item and lets the player choose how many. The trader calls PrepareShop() each time
//the shop opens; the money and the items change only through FarmFund and FarmInventory.
public class StoreControl : MonoBehaviour
{
    [SerializeField, TextArea]
    private string freeplayMessage = "Welcome, farmer! Buy supplies or sell your harvest.";
    [SerializeField]
    private StoreItemRow[] rows;

    [SerializeField]
    private TMP_Text storeMessage;
    [SerializeField]
    private TimedMessage feedbackMessage;

    [Header("Shop sounds")]
    [SerializeField]
    private AudioSource transactionAudio;
    [SerializeField]
    private AudioClip purchaseSound;
    [SerializeField]
    private AudioClip saleSound;

    private FarmFund farmFund;
    private FarmInventory inventory;

    public StoreItemRow[] Rows { get { return rows; } }

    private bool started;
    private bool listening;

    private void Start()
    {
        started = true;
        RefreshShop();
    }

    private void OnEnable()
    {
        if (started)
            RefreshShop();
    }

    private void OnDisable()
    {
        StopListening();
    }

    private void OnDestroy()
    {
        StopListening();
    }

    //The trader calls this before showing its store GUI.
    public void PrepareShop()
    {
        GiveStarterSeedsIfBroke();
        RefreshShop();
    }

    public const int StarterSeedCount = 2;

    //Free-play has no Try Again: a player with no seeds, no harvest to sell and too little money for the cheapest seed
    //(for example after winter withered every crop) gets a few seeds of that crop so the farm can start again.
    private void GiveStarterSeedsIfBroke()
    {
        FarmFund fund = FarmFund.Instance;
        if (fund == null || rows == null)
            return;
        FarmInventory stock = fund.Inventory;
        PlantData cheapest = null;
        foreach (StoreItemRow row in rows)
        {
            PlantData crop = row != null ? row.GetCrop() : null;
            if (crop == null)
                continue;
            if (stock.GetSeeds(crop) > 0 || stock.GetHarvested(crop) > 0)
                return;
            if (cheapest == null || crop.seedPrice < cheapest.seedPrice)
                cheapest = crop;
        }
        if (cheapest == null || fund.fund >= cheapest.seedPrice)
            return;
        stock.AddSeeds(cheapest, StarterSeedCount);
        if (feedbackMessage != null)
            feedbackMessage.Show("The trader hands you " + StarterSeedCount + " " + cheapest.cropName.ToLower() + " seeds to start over.");
    }

    //Rebind each visit: the same panel can be reopened, or the farm session can have been replaced.
    public void RefreshShop()
    {
        StopListening();
        farmFund = FarmFund.Instance;
        inventory = farmFund != null ? farmFund.Inventory : null;
        if (storeMessage != null)
            storeMessage.text = freeplayMessage;

        //An inactive prefab may be configured before its rows' Awake methods have run.
        //Activation and the first Start perform the actual refresh in that case.
        if (!isActiveAndEnabled)
            return;
        if (farmFund != null && inventory != null)
        {
            farmFund.fundChangedEvent.AddListener(Refresh);
            inventory.inventoryChangedEvent.AddListener(Refresh);
            listening = true;
        }
        Refresh();
    }

    private void StopListening()
    {
        if (!listening)
            return;
        if (farmFund != null)
            farmFund.fundChangedEvent.RemoveListener(Refresh);
        if (inventory != null)
            inventory.inventoryChangedEvent.RemoveListener(Refresh);
        listening = false;
    }

    // ---------------------------------------------------------------- buttons

    //API prepared for the "Buy Seed" button's On Click (): buys the chosen number of seeds of the first seed row
    public void BuySeed()
    {
        foreach (StoreItemRow row in rows)
        {
            if (row.isActiveAndEnabled && row.GetKind() == StoreItemRow.RowKind.BuySeeds)
            {
                BuySeeds(row.GetCrop(), row.GetQuantity());
                return;
            }
        }
    }

    public bool BuySeeds(PlantData crop, int amount)
    {
        if (farmFund == null || inventory == null || crop == null || amount <= 0 || crop.seedPrice < 0)
            return false;
        long total = (long)crop.seedPrice * amount;
        if (total > int.MaxValue || amount > int.MaxValue - inventory.GetSeeds(crop))
        {
            feedbackMessage.ShowRejection("Choose a smaller number of seeds.");
            return false;
        }
        int price = (int)total;
        if (!TryPay(price))
            return false;
        inventory.AddSeeds(crop, amount);
        PlaySound(purchaseSound);
        string seeds = amount + " " + crop.cropName.ToLower() + (amount == 1 ? " seed" : " seeds");
        feedbackMessage.Show("Bought " + seeds + " for $ " + price + ".");
        return true;
    }

    public bool SellHarvest(PlantData crop, int amount)
    {
        if (farmFund == null || inventory == null || crop == null || amount <= 0 || crop.sellPrice < 0)
            return false;
        int owned = inventory.GetHarvested(crop);
        if (owned < amount)
        {
            feedbackMessage.ShowRejection("You have " + owned + " " + crop.NameFor(owned).ToLower() + ", but tried to sell " + amount + ".");
            return false;
        }
        long total = (long)crop.sellPrice * amount;
        if (total > int.MaxValue - (long)farmFund.fund)
        {
            feedbackMessage.ShowRejection("Sell fewer crops at a time.");
            return false;
        }
        if (!inventory.TryRemoveHarvested(crop, amount))
            return false;
        int earned = (int)total;
        farmFund.AddFund(earned);
        QuestBoard.Report(QuestType.Sell, crop, amount);//quest board: crops were sold
        PlaySound(saleSound);
        feedbackMessage.Show("Sold " + amount + " " + crop.NameFor(amount).ToLower() + " for $ " + earned + ".");
        return true;
    }

    public bool BuySpeedBoots(int price)
    {
        if (inventory == null)
            return false;
        if (inventory.speedBoots)
        {
            feedbackMessage.ShowRejection("You already own the Speed Boots.");
            return false;
        }
        if (!TryPay(price))
            return false;
        inventory.SetSpeedBoots(true);
        PlaySound(purchaseSound);
        feedbackMessage.Show("Speed Boots bought! Your walking speed is upgraded.");
        return true;
    }

    public bool BuyFieldDeed()
    {
        if (farmFund == null)
            return false;
        if (!farmFund.TryBuyFieldDeed())
        {
            feedbackMessage.ShowRejection(inventory.ownsSouthwestField ? "You already own the southwest field." :
                "The southwest field costs $ " + FarmFund.FieldDeedPrice + ".");
            return false;
        }
        PlaySound(purchaseSound);
        feedbackMessage.Show("Southwest field unlocked! Find your 16 new plots southwest of the starting field.");
        return true;
    }

    //the well by the cabin (the workbench can build it instead)
    public bool BuyWell()
    {
        if (farmFund == null || inventory == null)
            return false;
        if (!farmFund.TryBuyWell())
        {
            feedbackMessage.ShowRejection(inventory.ownsWell ? "You already own the well." :
                "The well costs $ " + FarmFund.WellPrice + ".");
            return false;
        }
        PlaySound(purchaseSound);
        feedbackMessage.Show("Well bought! Fill your watering can by the cabin.");
        return true;
    }

    //one-time tools: the pickaxe and the axe go into the hotbar and the bag; they have no work to do yet
    public bool BuyPickaxe(int price)
    {
        return BuyTool(ToolManager.ToolType.Pickaxe, price, "You already own the pickaxe.", "Pickaxe bought! Select it in the hotbar to equip it.");
    }

    public bool BuyAxe(int price)
    {
        return BuyTool(ToolManager.ToolType.Axe, price, "You already own the axe.", "Axe bought! Select it in the hotbar to equip it.");
    }

    public bool BuyBucket(int price)
    {
        return BuyTool(ToolManager.ToolType.Bucket, price, "You already own the bucket.", "Bucket bought! Hold it next to a cow to milk her.");
    }

    public bool BuyShears(int price)
    {
        return BuyTool(ToolManager.ToolType.Shears, price, "You already own the shears.", "Shears bought! Hold them next to a sheep to shear it.");
    }

    private bool BuyTool(ToolManager.ToolType tool, int price, string owned, string bought)
    {
        if (inventory == null)
            return false;
        if (inventory.OwnsTool(tool))//in the bag or put away in the chest
        {
            feedbackMessage.ShowRejection(inventory.IsToolInChest(tool) ? owned + " It is in your chest." : owned);
            return false;
        }
        if (!TryPay(price))
            return false;
        inventory.AddTool(tool);
        PlaySound(purchaseSound);
        feedbackMessage.Show(bought);
        return true;
    }

    public bool BuyBag(int price)
    {
        if (inventory == null)
            return false;
        if (inventory.bag)
        {
            feedbackMessage.ShowRejection("You already own the bag. Open it with B or the bag button.");
            return false;
        }
        if (!TryPay(price))
            return false;
        inventory.SetBag(true);//the main bag can be opened now (the bar at the bottom already showed)
        PlaySound(purchaseSound);
        feedbackMessage.Show("Bag bought! Open it with B or the bag button.");
        return true;
    }

    public bool BuyBait(BaitData bait, int amount)
    {
        if (farmFund == null || inventory == null || bait == null || amount <= 0 || bait.price < 0)
            return false;
        long total = (long)bait.price * amount;
        if (total > int.MaxValue || amount > int.MaxValue - inventory.GetBait(bait) || (bait.Wears() && amount > 99))
        {
            feedbackMessage.ShowRejection("Choose a smaller number of " + bait.NameFor(2).ToLower() + ".");
            return false;
        }
        int price = (int)total;
        if (!TryPay(price))
            return false;
        inventory.AddBait(bait, amount);
        PlaySound(purchaseSound);
        feedbackMessage.Show("Bought " + amount + " " + bait.NameFor(amount).ToLower() + " for $ " + price + ".");
        return true;
    }

    //sprinklers go into the bag; the trader sells them only once the well stands
    public bool BuySprinkler(SprinklerData sprinkler, int amount)
    {
        if (farmFund == null || inventory == null || sprinkler == null || amount <= 0 || sprinkler.price < 0)
            return false;
        if (!inventory.ownsWell)
        {
            feedbackMessage.ShowRejection(SprinklerData.WellRequired + ".");
            return false;
        }
        long total = (long)sprinkler.price * amount;
        if (total > int.MaxValue || amount > int.MaxValue - inventory.GetSprinklers(sprinkler))
        {
            feedbackMessage.ShowRejection("Choose a smaller number of sprinklers.");
            return false;
        }
        int price = (int)total;
        if (!TryPay(price))
            return false;
        inventory.AddSprinklers(sprinkler, amount);
        PlaySound(purchaseSound);
        feedbackMessage.Show("Bought " + amount + " " + sprinkler.LowerName(amount) + " for $ " + price
            + ". Hold one and click a corner between the plots.");
        return true;
    }

    public bool SellFish(FishData fish, int amount)
    {
        if (farmFund == null || inventory == null || fish == null || amount <= 0 || fish.pricePerPound < 0)
            return false;
        int owned = inventory.GetFishCount(fish);
        string name = fish.fishName.ToLower();
        if (owned < amount)
        {
            feedbackMessage.ShowRejection("You have " + owned + " " + name + ", but tried to sell " + amount + ".");
            return false;
        }
        long total = inventory.GetFishValue(fish, amount);//the heaviest ones first
        if (total > int.MaxValue - (long)farmFund.fund)
        {
            feedbackMessage.ShowRejection("Sell fewer fish at a time.");
            return false;
        }
        if (!inventory.TryRemoveFish(fish, amount))
            return false;
        int earned = (int)total;
        farmFund.AddFund(earned);
        PlaySound(saleSound);
        feedbackMessage.Show("Sold " + amount + " " + name + " for $ " + earned + ".");
        return true;
    }

    //wood and stone from the bag (never from the chest), 'sellPrice' a piece
    public bool SellResource(ResourceData resource, int amount)
    {
        if (farmFund == null || inventory == null || resource == null || amount <= 0 || resource.sellPrice < 0)
            return false;
        int owned = inventory.GetResource(resource);
        string name = resource.LowerName();
        if (owned < amount)
        {
            feedbackMessage.ShowRejection("You have " + owned + " " + name + ", but tried to sell " + amount + ".");
            return false;
        }
        long total = (long)resource.sellPrice * amount;
        if (total > int.MaxValue - (long)farmFund.fund)
        {
            feedbackMessage.ShowRejection("Sell less " + name + " at a time.");
            return false;
        }
        if (!inventory.TryRemoveResource(resource, amount))
            return false;
        int earned = (int)total;
        farmFund.AddFund(earned);
        PlaySound(saleSound);
        feedbackMessage.Show("Sold " + amount + " " + name + " for $ " + earned + ".");
        return true;
    }

    private bool TryPay(int price)
    {
        if (farmFund == null || price < 0)
            return false;
        if (farmFund.fund < price)
        {
            feedbackMessage.ShowRejection("Not enough fund: this costs $ " + price + ". Sell some harvested crops first.");
            return false;
        }
        return farmFund.TrySpendFund(price);
    }

    private void PlaySound(AudioClip clip)
    {
        if (transactionAudio != null && clip != null)
            transactionAudio.PlayOneShot(clip);
    }

    private void Refresh()
    {
        if (rows == null)
            return;
        //rows on a hidden shop tab refresh too, so switching tabs never shows old prices or counts
        foreach (StoreItemRow row in rows)
            if (row != null)
                row.Refresh();
    }
}
