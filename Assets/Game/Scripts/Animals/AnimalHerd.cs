using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

//looks after the animal pen's herd. The Farm Fund's inventory remembers every animal, the eggs on the ground and the
//trough, so the pen is the same after a trip. Every new day babies grow, chickens lay eggs, the wool grows back and
//each kind with food in the trough has a baby.
[DefaultExecutionOrder(20)]//after the Farm Fund and the calendar are set up
public class AnimalHerd : MonoBehaviour
{
    private const float BabySpacing = 0.5f;
    private const int MostEggs = 12;//lying on the ground at once

    [SerializeField] private AnimalPen pen;
    [Tooltip("Cow, sheep, chicken: the trough's food piles follow this order")]
    [SerializeField] private AnimalData[] kinds = new AnimalData[0];
    [SerializeField] private DayNightControl dayNight;
    [SerializeField] private EggPickup eggPrefab;

    //fired after a new day changed the herd
    public UnityEvent herdChangedEvent = new UnityEvent();

    private readonly List<FarmAnimal> herd = new List<FarmAnimal>();

    public AnimalData[] Kinds { get { return kinds; } }
    public IReadOnlyList<FarmAnimal> Herd { get { return herd; } }

    public static FarmInventory Inventory()
    {
        return FarmFund.Instance != null ? FarmFund.Instance.Inventory : null;
    }

    //the farm's day count, which carries on across scene loads
    public static int Today()
    {
        FarmInventory inventory = Inventory();
        return inventory != null ? inventory.farmDaysPassed : 0;
    }

    private void Start()
    {
        FarmInventory inventory = Inventory();
        if (inventory == null)
            return;
        if (pen == null)
            pen = GetComponent<AnimalPen>();
        if (inventory.herdStarted)
            Restore(inventory);
        else
            Remember(inventory);
        foreach (Vector3 spot in inventory.eggs)
            ShowEgg(spot);
        if (dayNight != null)
            dayNight.dayPassedEvent.AddListener(OnDayPassed);
        herdChangedEvent.Invoke();
    }

    private void OnDestroy()
    {
        if (dayNight != null)
            dayNight.dayPassedEvent.RemoveListener(OnDayPassed);
    }

    //a new game: the animals standing in the scene are the herd
    private void Remember(FarmInventory inventory)
    {
        inventory.herdStarted = true;
        inventory.animals.Clear();
        foreach (FarmAnimal animal in GetComponentsInChildren<FarmAnimal>())
        {
            AnimalData kind = KindOf(animal.Kind);
            if (kind == null)
                continue;
            var record = new FarmInventory.AnimalRecord { kind = kind, coat = CoatOf(animal) };
            inventory.animals.Add(record);
            animal.Join(kind, record);
            herd.Add(animal);
        }
    }

    //back on the farm: the scene's starting animals make way for the ones the inventory remembers
    private void Restore(FarmInventory inventory)
    {
        foreach (FarmAnimal animal in GetComponentsInChildren<FarmAnimal>())
        {
            animal.gameObject.SetActive(false);
            Destroy(animal.gameObject);
        }
        foreach (FarmInventory.AnimalRecord record in inventory.animals)
            if (record.kind != null)
                Spawn(record, FreeSpot());
    }

    private FarmAnimal Spawn(FarmInventory.AnimalRecord record, Vector3 position)
    {
        if (record.kind.prefab == null)
            return null;
        GameObject made = Instantiate(record.kind.prefab, position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), pen.transform);
        made.name = record.kind.displayName;
        SetCoat(made, record.coat);
        FarmAnimal animal = made.GetComponent<FarmAnimal>();
        animal.Join(record.kind, record);
        herd.Add(animal);
        return animal;
    }

    //a spot in the pen away from the other animals
    private Vector3 FreeSpot()
    {
        Vector3 spot = pen.RandomPoint(BabySpacing);
        for (int attempt = 0; attempt < 20; attempt++)
        {
            bool free = !pen.InObstacle(spot, BabySpacing);
            foreach (FarmAnimal other in herd)
                if (other != null && (other.transform.position - spot).sqrMagnitude < 1.4f)
                    free = false;
            if (free)
                break;
            spot = pen.RandomPoint(BabySpacing);
        }
        return spot;
    }

    public int Count(AnimalData kind)
    {
        int count = 0;
        foreach (FarmAnimal animal in herd)
            if (animal != null && animal.Data == kind)
                count++;
        return count;
    }

    private void OnDayPassed()
    {
        FarmInventory inventory = Inventory();
        if (inventory == null)
            return;
        foreach (FarmAnimal animal in herd)
        {
            if (animal == null)
                continue;
            animal.Grow();
            AnimalProduce produce = animal.GetComponent<AnimalProduce>();
            if (produce != null)
                produce.Refresh();
            else
                LayEgg(inventory, animal);
        }
        foreach (AnimalData kind in kinds)
            Breed(inventory, kind);
        herdChangedEvent.Invoke();
    }

    //an animal without a produce action lays what it gives on the ground
    private void LayEgg(FarmInventory inventory, FarmAnimal animal)
    {
        if (!animal.IsAdult || inventory.eggs.Count >= MostEggs || Today() - animal.ProducedDay < animal.Data.productDays)
            return;
        animal.ProducedDay = Today();
        Vector3 spot = animal.transform.position;
        spot.y = pen.transform.position.y;
        inventory.eggs.Add(spot);
        ShowEgg(spot);
    }

    private void ShowEgg(Vector3 spot)
    {
        if (eggPrefab == null)
            return;
        EggPickup egg = Instantiate(eggPrefab, transform);
        egg.Lay(spot);
    }

    //two grown animals, room in the pen, food in the trough and enough days since the last baby
    private void Breed(FarmInventory inventory, AnimalData kind)
    {
        int adults = 0;
        foreach (FarmAnimal animal in herd)
            if (animal != null && animal.Data == kind && animal.IsAdult)
                adults++;
        if (adults < 2 || Count(kind) >= kind.maxInPen)
            return;
        FarmInventory.BirthRecord birth = inventory.births.Find(b => b.kind == kind);
        if (birth != null && Today() - birth.day < kind.breedCooldownDays)
            return;
        if (!inventory.TryEatFromTrough(kind.food, kind.foodPerBirth))
            return;
        if (birth == null)
        {
            birth = new FarmInventory.BirthRecord { kind = kind };
            inventory.births.Add(birth);
        }
        birth.day = Today();
        var record = new FarmInventory.AnimalRecord { kind = kind, coat = Random.Range(0, 3), bornDay = Today() };
        inventory.animals.Add(record);
        Spawn(record, FreeSpot());
    }

    private AnimalData KindOf(FarmAnimal.Species species)
    {
        foreach (AnimalData kind in kinds)
            if (kind != null && kind.species == species)
                return kind;
        return null;
    }

    //the chickens' breed (white, brown or black); the other animals have one look
    private static int CoatOf(FarmAnimal animal)
    {
        CoatLook look = animal.GetComponent<CoatLook>();
        return look != null ? look.Coat : 0;
    }

    private static void SetCoat(GameObject animal, int coat)
    {
        CoatLook look = animal.GetComponent<CoatLook>();
        if (look != null)
            look.Wear(coat);
    }
}
