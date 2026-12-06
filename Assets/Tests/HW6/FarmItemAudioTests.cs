using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class FarmItemAudioTests : HW6TestBase
{
#if UNITY_EDITOR
    [Test]
    public void EveryFarmAndFishingItemHasItsOwnHandlingSound()
    {
        var uniqueClips = new HashSet<AudioClip>();
        string[] items = UnityEditor.AssetDatabase.FindAssets("t:InventoryItemData", new[] { "Assets/Game/Data" });
        Assert.IsNotEmpty(items);
        foreach (string guid in items)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            var item = UnityEditor.AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
            Assert.IsNotNull(item.handlingSound, item.itemName);
            Assert.Greater(item.handlingSound.samples, 0, item.itemName);
            Assert.IsTrue(uniqueClips.Add(item.handlingSound), item.itemName + " shares another item's sound");
        }
    }
#endif

    [UnityTest]
    public IEnumerator CanSelectionAndRefillPlaySeparateSounds()
    {
        yield return Load(Farm);
        Call(Inventory(), "SetWell", true); // the well is an upgrade: this player owns it
        var hotbar = (global::Hotbar)Hotbar();
        int canSlot = hotbar.SlotOf(ToolManager.ToolType.WateringCan);
        var equip = hotbar.GetSlot(canSlot).item.handlingSound;
        Assert.AreEqual("Refill Can", equip.name, "equipping the can uses the original bucket recording");
        var playerAudio = hotbar.GetComponent<AudioSource>();
        playerAudio.Stop();
        hotbar.SelectSlot(canSlot);
        Assert.IsTrue(playerAudio.isPlaying, "selecting the can plays its handling sound");
        playerAudio.Stop();
        hotbar.SelectSlot(canSlot);
        Assert.IsFalse(playerAudio.isPlaying, "selecting the same slot again stays quiet");

        var interactor = hotbar.GetComponent<WorldInteractor>();
        var tank = hotbar.GetComponent<WateringCanTank>();
        var sources = Object.FindObjectsByType<WaterSource>(FindObjectsSortMode.None);
        Assert.AreEqual(2, sources.Length, "the well and pond both refill the can");
        foreach (var water in sources)
        {
            var fillAudio = (AudioSource)Get(water, "fillSound");
            Assert.AreEqual("Quick Water Slosh", fillAudio.clip.name);
            Assert.AreNotSame(equip, fillAudio.clip);
            if (tank.IsFull())
                tank.TryUseWater();
            Assert.IsTrue(water.CanInteract(interactor));
            water.Interact(interactor);
            Assert.IsTrue(fillAudio.isPlaying, water.name);
            Assert.IsTrue(tank.IsFull());
            Assert.IsFalse(water.CanInteract(interactor));
        }
    }
}
