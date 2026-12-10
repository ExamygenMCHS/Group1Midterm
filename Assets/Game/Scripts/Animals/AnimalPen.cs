using System.Collections.Generic;
using UnityEngine;

//the fenced area the farm animals live in. The animals are its children; it knows how big the ground inside the
//fence is (centred on this object) and tells an animal whether a spot is free to walk to.
public class AnimalPen : MonoBehaviour
{
    [Tooltip("Ground inside the fence, in metres: x = width, y = depth. Centred on this object")]
    [SerializeField]
    private Vector2 size = new Vector2(9f, 6f);

    private readonly List<FarmAnimal> animals = new List<FarmAnimal>();

    public Vector2 Size { get { return size; } }
    public IReadOnlyList<FarmAnimal> Animals { get { return animals; } }

    public void Add(FarmAnimal animal)
    {
        if (animal != null && !animals.Contains(animal))
            animals.Add(animal);
    }

    public void Remove(FarmAnimal animal)
    {
        animals.Remove(animal);
    }

    //is a body of this radius at this spot completely inside the fence?
    public bool Contains(Vector3 position, float radius)
    {
        Vector3 offset = position - transform.position;
        return Mathf.Abs(offset.x) <= size.x * 0.5f - radius && Mathf.Abs(offset.z) <= size.y * 0.5f - radius;
    }

    public Vector3 RandomPoint(float radius)
    {
        float x = Mathf.Max(0f, size.x * 0.5f - radius);
        float z = Mathf.Max(0f, size.y * 0.5f - radius);
        return transform.position + new Vector3(Random.Range(-x, x), 0f, Random.Range(-z, z));
    }

    //would an animal stepping from 'from' to 'to' run into another animal or the farmer? Stepping away from a body
    //it already overlaps is allowed, so two animals that start too close can still walk apart.
    public bool IsBlocked(FarmAnimal mover, Vector3 from, Vector3 to, Transform farmer, float farmerRadius)
    {
        foreach (FarmAnimal other in animals)
            if (other != mover && Closes(from, to, other.transform.position, mover.BodyRadius + other.BodyRadius))
                return true;
        return farmer != null && Closes(from, to, farmer.position, mover.BodyRadius + farmerRadius);
    }

    private static bool Closes(Vector3 from, Vector3 to, Vector3 obstacle, float reach)
    {
        from.y = to.y = obstacle.y = 0f;
        float next = (to - obstacle).sqrMagnitude;
        return next < reach * reach && next < (from - obstacle).sqrMagnitude;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.55f, 0.8f, 0.35f);
        Gizmos.DrawWireCube(transform.position, new Vector3(size.x, 0.1f, size.y));
    }
}
