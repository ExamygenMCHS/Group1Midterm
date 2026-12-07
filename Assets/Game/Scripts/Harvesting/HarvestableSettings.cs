using System;
using UnityEngine;

//how the trees, rocks and bushes on the farm are harvested: which tool and animation each kind needs, what one swing
//gives, how many swings each size takes and how many days a cleared one needs to grow back. One asset is shared by
//every Harvestable in the scene.
[CreateAssetMenu(fileName = "HarvestableSettings", menuName = "Farm Game/Harvestable Settings")]
public class HarvestableSettings : ScriptableObject
{
    [Serializable]
    public class KindSettings
    {
        public ToolManager.ToolType tool = ToolManager.ToolType.Axe;
        public PlayerStateControl.PlayerState action = PlayerStateControl.PlayerState.Chopping;
        [Tooltip("What E does, for the prompt: \"Chop the tree\"")]
        public string verb = "Chop the tree";
        [Tooltip("What one swing gives (null for bushes, which give seeds)")]
        public ResourceData resource;
        [Tooltip("Bushes: each seed is a random one of these crops")]
        public PlantData[] seedPool = new PlantData[0];
        [Min(0)]
        public int minPerRun = 1;
        [Min(0)]
        public int maxPerRun = 3;
        [Min(1)]
        public int regrowDays = 4;
        [Min(1)]
        public int smallRuns = 1;
        [Min(1)]
        public int mediumRuns = 2;
        [Min(1)]
        public int largeRuns = 3;
        [Tooltip("Trees topple over when cleared; the others shrink away")]
        public bool fallsOver = false;
    }

    public KindSettings tree = new KindSettings
    {
        tool = ToolManager.ToolType.Axe,
        action = PlayerStateControl.PlayerState.Chopping,
        verb = "Chop the tree",
        regrowDays = 4,
        fallsOver = true,
    };
    public KindSettings rock = new KindSettings
    {
        tool = ToolManager.ToolType.Pickaxe,
        action = PlayerStateControl.PlayerState.Mining,
        verb = "Break the rock",
        regrowDays = 5,
    };
    public KindSettings bush = new KindSettings
    {
        tool = ToolManager.ToolType.Sickle,
        action = PlayerStateControl.PlayerState.Harvesting,
        verb = "Cut the bush",
        regrowDays = 2,
    };

    [Tooltip("Metres from the edge of the object's footprint the player can still work it from")]
    [Min(0.1f)]
    public float reach = 0.9f;

    public KindSettings For(Harvestable.Kind kind)
    {
        switch (kind)
        {
            case Harvestable.Kind.Rock: return rock;
            case Harvestable.Kind.Bush: return bush;
        }
        return tree;
    }

    //how many swings an object of this kind and size takes before it is gone
    public int RunsFor(Harvestable.Kind kind, Harvestable.Size size)
    {
        KindSettings k = For(kind);
        switch (size)
        {
            case Harvestable.Size.Small: return Mathf.Max(1, k.smallRuns);
            case Harvestable.Size.Medium: return Mathf.Max(1, k.mediumRuns);
        }
        return Mathf.Max(1, k.largeRuns);
    }
}
