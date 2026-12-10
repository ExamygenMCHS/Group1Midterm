using System.Collections.Generic;
using UnityEngine;

//the animal pen's feeding trough. E puts in one meal (enough for one birth) of every favorite crop in the bag; the
//herd eats it overnight and a baby arrives. Each press adds one more meal, up to MealsHeld per kind.
public class FeedingTrough : WorldInteractable
{
    private const int MealsHeld = 3;

    [SerializeField] private AnimalHerd herd;
    [SerializeField, Min(0.2f)] private float reachRadius = 1.4f;
    [Tooltip("The food lying in the trough, one object per kind of animal, in the herd's order")]
    [SerializeField] private GameObject[] piles = new GameObject[0];

    private FarmInventory inventory;

    private void Start()
    {
        inventory = AnimalHerd.Inventory();
        if (inventory != null)
            inventory.inventoryChangedEvent.AddListener(Refresh);
        if (herd != null)
            herd.herdChangedEvent.AddListener(Refresh);
        Refresh();
    }

    private void OnDestroy()
    {
        if (inventory != null)
            inventory.inventoryChangedEvent.RemoveListener(Refresh);
        if (herd != null)
            herd.herdChangedEvent.RemoveListener(Refresh);
    }

    private void Refresh()
    {
        if (herd == null || inventory == null)
            return;
        for (int i = 0; i < piles.Length && i < herd.Kinds.Length; i++)
            if (piles[i] != null)
                piles[i].SetActive(inventory.GetTrough(herd.Kinds[i].food) > 0);
    }

    //what one press would put in: a meal of every favorite crop the bag holds enough of and the trough has room for
    private List<AnimalData> Offer()
    {
        List<AnimalData> offer = new List<AnimalData>();
        FarmInventory bag = AnimalHerd.Inventory();
        if (herd == null || bag == null)
            return offer;
        foreach (AnimalData kind in herd.Kinds)
            if (bag.GetHarvested(kind.food) >= kind.foodPerBirth
                && bag.GetTrough(kind.food) + kind.foodPerBirth <= kind.foodPerBirth * MealsHeld
                && herd.Count(kind) < kind.maxInPen)
                offer.Add(kind);
        return offer;
    }

    public override float DistanceOutsideReach(Vector3 playerPosition)
    {
        Vector3 offset = playerPosition - transform.position;
        offset.y = 0f;
        return offset.magnitude - reachRadius;
    }

    public override string GetPrompt(WorldInteractor player)
    {
        FarmInventory bag = AnimalHerd.Inventory();
        if (herd == null || bag == null)
            return null;
        List<AnimalData> offer = Offer();
        if (offer.Count > 0)
            return "Fill the trough (" + List(offer, k => k.foodPerBirth) + ")";
        List<AnimalData> inside = new List<AnimalData>();
        foreach (AnimalData kind in herd.Kinds)
            if (bag.GetTrough(kind.food) > 0)
                inside.Add(kind);
        if (inside.Count > 0)
            return "In the trough: " + List(inside, k => bag.GetTrough(k.food));
        string wanted = "";
        foreach (AnimalData kind in herd.Kinds)
            wanted += (wanted.Length > 0 ? ", " : "") + kind.foodPerBirth + " " + kind.food.cropName.ToLower();
        return "Empty trough: they like " + wanted;
    }

    private static string List(List<AnimalData> kinds, System.Func<AnimalData, int> amount)
    {
        string text = "";
        foreach (AnimalData kind in kinds)
            text += (text.Length > 0 ? ", " : "") + amount(kind) + " " + kind.food.cropName.ToLower();
        return text;
    }

    public override bool CanInteract(WorldInteractor player)
    {
        return Offer().Count > 0;
    }

    public override void Interact(WorldInteractor player)
    {
        List<AnimalData> offer = Offer();
        FarmInventory bag = AnimalHerd.Inventory();
        if (offer.Count == 0 || bag == null)
            return;
        string added = List(offer, k => k.foodPerBirth);
        foreach (AnimalData kind in offer)
            bag.TryFillTrough(kind.food, kind.foodPerBirth);
        Hotbar hotbar = player != null ? player.GetHotbar() : null;
        if (hotbar != null)
            hotbar.Tell("Put in the trough: " + added);
    }
}
