using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

//one square in the chest window (built by ChestPanel): the icon and count of one stack - seeds, crops, wood or stone,
//fish, bait, a tool or sprinklers. Left click moves the whole stack to the other side (bag <-> chest), right click moves one.
public class ChestSlot : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    //what a stack is made of
    public enum Kind { Empty, Seeds, Harvest, Resource, Fish, Bait, Tool, Sprinkler }

    //one stack as the chest window lists it
    public struct Stack
    {
        public Kind kind;
        public PlantData crop;//seeds and harvest
        public ResourceData resource;
        public FishData fish;
        public BaitData bait;
        public ToolManager.ToolType tool;
        public SprinklerData sprinkler;
        public InventoryItemData item;//its bag item: the icon and the click sound
        public int amount;
    }

    public Image frame;
    public Image icon;
    public TMP_Text count;

    public Stack Contents { get; private set; }
    public Kind StackKind { get { return Contents.kind; } }
    public PlantData Crop { get { return Contents.crop; } }//seed and harvest stacks
    public bool Harvest { get { return Contents.kind == Kind.Harvest; } }//true: harvested crops, false: anything else
    public int Amount { get { return Contents.amount; } }
    public ResourceData Resource { get { return Contents.resource; } }
    public FishData Fish { get { return Contents.fish; } }
    public BaitData Bait { get { return Contents.bait; } }
    public ToolManager.ToolType Tool { get { return Contents.tool; } }
    public SprinklerData Sprinkler { get { return Contents.sprinkler; } }
    public InventoryItemData Item { get { return Contents.item; } }

    public Action<ChestSlot, bool> clicked;//the slot, true = move the whole stack
    public Action<ChestSlot> hovered;//null slot = the pointer left

    private Color frameColor;
    private Color hoverColor;

    public void SetColors(Color normal, Color hover)
    {
        frameColor = normal;
        hoverColor = hover;
        frame.color = normal;
    }

    public void Show(Stack stack)
    {
        if (stack.amount <= 0)
            stack = new Stack();
        Contents = stack;
        Sprite sprite = IconOf(stack);
        icon.sprite = sprite;
        icon.enabled = sprite != null;
        count.text = stack.amount > 1 ? stack.amount.ToString() : "";
    }

    //a stack of seeds or crops (as the chest showed before it held everything)
    public void Show(PlantData crop, bool harvest, int amount)
    {
        Show(crop == null ? new Stack() : new Stack
        {
            kind = harvest ? Kind.Harvest : Kind.Seeds,
            crop = crop,
            item = harvest ? crop.harvestItem : crop.seedItem,
            amount = amount
        });
    }

    private static Sprite IconOf(Stack stack)
    {
        if (stack.kind == Kind.Empty)
            return null;
        if (stack.item != null && stack.item.itemSprite != null)
            return stack.item.itemSprite;
        if (stack.crop != null)//a plant without bag items keeps its own icons
            return stack.kind == Kind.Harvest ? stack.crop.icon : stack.crop.seedIcon;
        return null;
    }

    public bool IsEmpty()
    {
        return Contents.kind == Kind.Empty || Contents.amount <= 0;
    }

    //"Pumpkin Seeds  x4", "Pumpkins  x2", "Wood  x12", "Bluegill  x3", "Axe"
    public string Label()
    {
        if (IsEmpty())
            return "";
        Stack stack = Contents;
        string name;
        switch (stack.kind)
        {
            case Kind.Seeds: name = stack.crop.cropName + (stack.amount == 1 ? " Seed" : " Seeds"); break;
            case Kind.Harvest: name = stack.crop.NameFor(stack.amount); break;
            case Kind.Resource: name = stack.resource != null ? stack.resource.displayName : "?"; break;
            case Kind.Fish: name = stack.fish != null ? stack.fish.fishName : "?"; break;
            case Kind.Bait: name = stack.bait != null ? stack.bait.NameFor(stack.amount) : "?"; break;
            case Kind.Tool: return Hotbar.TitleName(stack.tool);
            case Kind.Sprinkler: name = stack.sprinkler != null ? stack.sprinkler.displayName : "?"; break;
            default: name = stack.item != null ? stack.item.itemName : "?"; break;
        }
        return name + "  x" + stack.amount;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (IsEmpty() || clicked == null)
            return;
        if (eventData.button == PointerEventData.InputButton.Left)
            clicked(this, true);
        else if (eventData.button == PointerEventData.InputButton.Right)
            clicked(this, false);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        frame.color = IsEmpty() ? frameColor : hoverColor;
        if (hovered != null)
            hovered(this);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        frame.color = frameColor;
        if (hovered != null)
            hovered(null);
    }
}
