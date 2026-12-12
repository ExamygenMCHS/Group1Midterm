using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

// The recipe card appears while the stove owns the player's normal interaction prompt.
public class CabinStove : WorldInteractable
{
    [SerializeField] private PlantData potato;
    [SerializeField] private PlantData tomato;
    [SerializeField] private GameObject recipeCard;
    [SerializeField] private TMP_Text recipeText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private AudioSource stoveAudio;
    [SerializeField] private AudioClip cookingSound;

    private bool skillet;
    private FarmInventory inventory;
    private WorldInteractor visitor;
    private FarmCabin cabin;

    private PlantData Vegetable => skillet ? tomato : potato;
    private FarmInventory.Meal Dish => skillet ? FarmInventory.Meal.TomatoSkillet : FarmInventory.Meal.PotatoChowder;

    private void Awake()
    {
        cabin = GetComponentInParent<FarmCabin>();
        recipeCard.SetActive(false);
    }

    public override float DistanceOutsideReach(Vector3 position)
    {
        Vector3 delta = position - transform.position;
        delta.y = 0f;
        return delta.magnitude - 1.55f;
    }

    public override string GetPrompt(WorldInteractor player)
    {
        if (FarmFund.Instance == null || cabin == null || !cabin.Contains(player.transform.position) ||
            ChestPanel.IsAnyOpen || TraderShopPanel.IsAnyOpen || WorkbenchPanel.IsAnyOpen)
            return null;
        return "Cook and pack a meal";
    }

    public override void SetTargeted(bool targeted)
    {
        if (inventory != null)
            inventory.inventoryChangedEvent.RemoveListener(ShowIngredients);
        inventory = targeted && FarmFund.Instance != null ? FarmFund.Instance.Inventory : null;
        recipeCard.SetActive(inventory != null);
        if (inventory == null)
        {
            visitor = null;
            return;
        }
        visitor = FindAnyObjectByType<WorldInteractor>();
        inventory.inventoryChangedEvent.AddListener(ShowIngredients);
        statusText.text = "R   Change recipe       G   Eat a packed meal";
        ShowIngredients();
    }

    private void Update()
    {
        if (visitor == null)
            return;
        bool visible = visitor.isActiveAndEnabled && visitor.GetTarget() == this;
        if (recipeCard.activeSelf != visible)
            recipeCard.SetActive(visible);
        if (!visible)
            return;
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            ChangeRecipe();
    }

    public void ChangeRecipe()
    {
        if (inventory == null)
            return;
        skillet = !skillet;
        statusText.text = "R   Change recipe       G   Eat a packed meal";
        ShowIngredients();
    }

    public override void Interact(WorldInteractor player)
    {
        if (inventory == null)
            return;
        if (!inventory.TryPackFishMeal(Dish, Vegetable))
        {
            statusText.text = "Bring the ingredients in your bag.    R   Change recipe";
            return;
        }
        NpcQuestEvents.MealCooked(Dish.ToString());//NPC quest lines: a meal was packed
        if (stoveAudio != null && cookingSound != null)
            stoveAudio.PlayOneShot(cookingSound);
        statusText.text = "Meal packed.    G   Eat       R   Change recipe";
    }

    private void ShowIngredients()
    {
        var fish = inventory.SmallestCookingFish();
        string catchName = fish == null ? "none in bag" : fish.fish.fishName + ", " +
            FishData.WeightText(fish.weights[fish.weights.Count - 1]);
        recipeText.text = "<b>" + FarmInventory.MealName(Dish) + "</b>     " + (skillet ? "2 / 2" : "1 / 2") +
            "\n1 fish (" + catchName + ")\n1 harvested " + Vegetable.cropName.ToLower() +
            " (" + inventory.GetHarvested(Vegetable) + " in bag)\nFull energy for 60s   ·   Packed meals: " + inventory.PackedMeals;
    }

    protected override void OnDisable()
    {
        SetTargeted(false);
        base.OnDisable();
    }
}