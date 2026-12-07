using UnityEngine;
using TMPro;

//a small tip on the HUD that tells the player the next step with the tools, until they have them all:
//pick up the hoe, get the watering can, fill it at the well or the pond, get the sickle (in the harvest levels, to harvest).
//Hidden once there is nothing left to learn.
//With Show On Hud off, the tip stays off the HUD and only shows in the controls window (L, ControlsPanel).
public class ToolGuide : MonoBehaviour
{
    [SerializeField]
    private Hotbar hotbar;
    [SerializeField]
    private WateringCanTank wateringCanTank;
    [SerializeField]
    private GameObject panel;
    [SerializeField]
    private TMP_Text label;
    [Tooltip("Off: the tip only shows in the controls window (L), not on the HUD")]
    [SerializeField]
    private bool showOnHud = true;

    private string shownTip = "-";//not a tip: the first update always shows or hides the panel (no tip: an empty panel stayed up)

    private void Start()
    {
        UpdateTip();
    }

    private void Update()
    {
        UpdateTip();
    }

    //checked every frame, so the list is made once
    private static readonly ToolManager.ToolType[] FirstTools = { ToolManager.ToolType.Hoe, ToolManager.ToolType.WateringCan };

    //the next thing to do, or null
    public string CurrentTip()
    {
        //tools first, in the order the level needs them
        foreach (ToolManager.ToolType tool in FirstTools)
        {
            ToolPickup pickup = ToolPickup.Find(tool);
            if (pickup != null && !hotbar.HasItem(tool))
                return pickup.GetGuideText();
        }
        if (wateringCanTank != null && hotbar.HasItem(ToolManager.ToolType.WateringCan) && wateringCanTank.IsEmpty())
            return FillTip();
        ToolPickup sickle = ToolPickup.Find(ToolManager.ToolType.Sickle);
        if (sickle != null && !hotbar.HasItem(ToolManager.ToolType.Sickle))
            return sickle.GetGuideText();
        return null;
    }

    //"Fill the watering can at the pond" (just the pond until the farm has a well); made again only when that changes,
    //since the tip is asked for every frame
    private string fillPlace, fillTip;
    private string FillTip()
    {
        string place = WaterSource.WhereToFill();
        if (place != fillPlace)
        {
            fillPlace = place;
            fillTip = "Fill the watering can at " + place;
        }
        return fillTip;
    }

    private void UpdateTip()
    {
        string tip = CurrentTip();
        if (tip == shownTip)
            return;
        shownTip = tip;
        panel.SetActive(tip != null && showOnHud);
        if (tip != null)
            label.text = tip;
    }
}
