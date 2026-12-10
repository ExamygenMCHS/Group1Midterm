using UnityEngine;

//which painted coat an animal wears (the chickens: white, brown or red), one material per coat
public class CoatLook : MonoBehaviour
{
    [SerializeField] private Renderer body;
    [SerializeField] private Material[] coats = new Material[0];
    [SerializeField] private int coat;

    public int Coat { get { return coat; } }

    private void Awake()
    {
        Wear(coat);
    }

    public void Wear(int index)
    {
        if (body == null || coats.Length == 0)
            return;
        coat = Mathf.Clamp(index, 0, coats.Length - 1);
        body.sharedMaterial = coats[coat];
    }
}
