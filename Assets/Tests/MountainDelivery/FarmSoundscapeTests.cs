using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class FarmSoundscapeTests
{
    [UnityTest]
    public IEnumerator SoundtrackKeepsTimeThroughIntroDeliveryMarketAndReturn()
    {
        SceneManager.LoadScene("Scene0-Intro");
        yield return new WaitForSecondsRealtime(2.5f);
        var soundscape = Object.FindObjectsByType<FarmSoundscape>(FindObjectsInactive.Exclude).Single();
        var sources = soundscape.GetComponentsInChildren<AudioSource>();
        var music = sources.Single(s => s.clip.name == "Etirwer");
        var birds = sources.Single(s => s.clip.name == "Farm Birds");
        var wind = sources.Single(s => s.clip.name == "Mountain Wind");

        Assert.IsTrue(music.loop && music.isPlaying && birds.isPlaying);
        Assert.IsFalse(wind.isPlaying);
        float farmVolume = music.volume;
        // Seeking well into the piece makes a scene change that restarts it easy to detect.
        music.time = 30f;
        yield return null;
        float songTime = music.time;
        double dspTime = AudioSettings.dspTime;
        void CheckPlayhead()
        {
            Assert.AreSame(soundscape, Object.FindObjectsByType<FarmSoundscape>(FindObjectsInactive.Exclude).Single());
            Assert.IsTrue(music.isPlaying);
            float expected = Mathf.Repeat(songTime + (float)(AudioSettings.dspTime - dspTime), music.clip.length);
            Assert.That(music.time, Is.EqualTo(expected).Within(0.35f), SceneManager.GetActiveScene().name);
        }

        Object.FindAnyObjectByType<LoadScene>().LadScenebyName(FarmTrip.FarmScene);
        yield return Arrive(FarmTrip.FarmScene);
        Assert.IsTrue(birds.isPlaying);
        CheckPlayhead();

        FarmTrip.Leave("Mountain Delivery");
        yield return Arrive("Mountain Delivery");
        Assert.IsFalse(birds.isPlaying);
        Assert.IsTrue(wind.isPlaying && wind.loop);
        Assert.That(music.volume, Is.GreaterThan(0f).And.LessThan(farmVolume));
        CheckPlayhead();

        FarmTrip.Continue("Wholesale Market");
        yield return Arrive("Wholesale Market");
        Assert.IsFalse(wind.isPlaying);
        Assert.That(music.volume, Is.EqualTo(farmVolume).Within(0.01f));
        CheckPlayhead();

        FarmTrip.Return();
        yield return Arrive(FarmTrip.FarmScene);
        Assert.IsTrue(birds.isPlaying);
        CheckPlayhead();

        // Cross the end of the imported clip at normal playback speed.
        music.time = music.clip.length - 0.8f;
        yield return new WaitForSecondsRealtime(1.5f);
        Assert.IsTrue(music.isPlaying);
        Assert.That(music.time, Is.InRange(0.1f, 2.5f));
    }

    private static IEnumerator Arrive(string scene)
    {
        double end = Time.realtimeSinceStartupAsDouble + 20;
        while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartupAsDouble < end)
            yield return null;
        Assert.AreEqual(scene, SceneManager.GetActiveScene().name);
        yield return new WaitForSecondsRealtime(2.5f);
    }
}
