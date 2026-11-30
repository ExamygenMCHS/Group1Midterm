// QuestData.cs
// One quest "template". The board rolls a random target amount between
// amountMin and amountMax each time it picks this quest.
// Create more via: right-click in Project > Create > Game > Quest

using UnityEngine;

public enum QuestType { Harvest, Sell, Plant }

[CreateAssetMenu(menuName = "Game/Quest", fileName = "Quest_")]
public class QuestData : ScriptableObject
{
    [Tooltip("Leave empty to auto-generate, e.g. 'Harvest 5 Tomato'.")]
    public string title;

    public QuestType type = QuestType.Harvest;

    [Tooltip("Which crop counts. Leave empty for ANY crop.")]
    public PlantData crop;

    public int amountMin = 3;
    public int amountMax = 6;

    [Tooltip("Coins paid per unit of the target amount (reward = this x target).")]
    public int rewardPerUnit = 10;
}