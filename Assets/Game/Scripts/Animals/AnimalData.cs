using UnityEngine;

//"Animal Data": what makes one kind of farm animal different, one asset per kind (Assets/Game/Data/Animals).
//The herd and the animals work the same for every kind, only these numbers and references change.
[CreateAssetMenu(fileName = "AnimalData", menuName = "Farm Game/Animal Data")]
public class AnimalData : ScriptableObject
{
    public FarmAnimal.Species species;
    public string displayName = "Cow";
    public GameObject prefab;

    [Header("Breeding")]
    [Tooltip("The crop (harvested) this kind eats from the trough before it has a baby")]
    public PlantData food;
    [Tooltip("How many of the crop one birth takes (one for each parent)")]
    public int foodPerBirth = 2;
    [Tooltip("Days between two births of this kind")]
    public int breedCooldownDays = 2;
    [Tooltip("Days until a baby is grown")]
    public int growDays = 2;
    [Tooltip("Most animals of this kind the pen holds")]
    public int maxInPen = 6;

    [Header("Produce")]
    [Tooltip("What it gives: milk, wool or eggs")]
    public ResourceData product;
    [Tooltip("Days until it can give again")]
    public int productDays = 1;
}
