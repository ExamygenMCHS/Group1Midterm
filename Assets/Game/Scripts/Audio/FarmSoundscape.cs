using UnityEngine;
using UnityEngine.SceneManagement;

public class FarmSoundscape : MonoBehaviour
{
    [SerializeField] private AudioSource music;
    [SerializeField] private AudioSource birds;
    [SerializeField] private AudioSource wind;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.17f;
    [SerializeField, Range(0f, 1f)] private float birdsVolume = 0.10f;
    [SerializeField, Range(0f, 1f)] private float windVolume = 0.32f;
    [SerializeField, Min(0.1f)] private float fadeSeconds = 2f;

    private bool playMusic;
    private bool outdoors;
    private bool driving;
    private GameCalendar calendar;
    private FarmCabin cabin;
    private BasicCarController truck;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartSoundscape()
    {
        Instantiate(Resources.Load<FarmSoundscape>("Farm Soundscape"));
    }

    private void Awake()
    {
        // FarmTrip parks every active root in the farm. The music needs its own lifetime.
        DontDestroyOnLoad(gameObject);
    }

    private void OnEnable()
    {
        SceneManager.activeSceneChanged += SetScene;
        SetScene(default, SceneManager.GetActiveScene());
    }

    private void OnDisable()
    {
        SceneManager.activeSceneChanged -= SetScene;
    }

    private void SetScene(Scene previous, Scene active)
    {
        bool farm = active.name == FarmTrip.FarmScene;
        outdoors = farm || active.name == "Scene0-Intro";
        driving = active.name == "Mountain Delivery";
        playMusic = outdoors || driving || active.name == "Wholesale Market";

        // On the return trip the farm becomes active just before its roots are switched back on.
        calendar = farm ? FindAnyObjectByType<GameCalendar>(FindObjectsInactive.Include) : null;
        cabin = farm ? FindAnyObjectByType<FarmCabin>(FindObjectsInactive.Include) : null;
        var mission = driving ? FindAnyObjectByType<DeliveryMission>() : null;
        truck = mission != null && mission.Truck != null ? mission.Truck.GetComponent<BasicCarController>() : null;
    }

    private void Update()
    {
        if (AudioListener.pause)
            return;

        float musicTarget = playMusic ? musicVolume : 0f;
        if (driving)
            musicTarget *= 0.55f;
        float speed = truck != null ? Mathf.Clamp01(Mathf.Abs(truck.ForwardSpeedKmh) / Mathf.Max(1f, truck.maxSpeed)) : 0f;
        float windTarget = driving ? windVolume * Mathf.Lerp(0.5f, 1f, speed) : 0f;

        float fade = 1f - Mathf.Exp(-5f * Time.unscaledDeltaTime / fadeSeconds);
        FadeLoop(music, musicTarget, fade);
        FadeLoop(birds, outdoors ? birdsVolume * BirdActivity() : 0f, fade);
        FadeLoop(wind, windTarget, fade);
    }

    private float BirdActivity()
    {
        float activity = 1f;
        if (calendar != null)
        {
            // Fade in around dawn and out around dusk, including while the clock is fast-forwarded.
            int minute = calendar.GetMinutesSinceMidnight();
            activity = Mathf.InverseLerp(5 * 60, 7 * 60, minute) * Mathf.InverseLerp(20 * 60, 18 * 60, minute);
            if (calendar.IsWinter())
                activity *= 0.45f;
        }
        return cabin != null && cabin.PlayerInside ? activity * 0.2f : activity;
    }

    private static void FadeLoop(AudioSource source, float target, float fade)
    {
        if (target > 0f && !source.isPlaying)
            source.Play();

        float level = Mathf.Lerp(source.volume, target, fade);
        source.volume = Mathf.Abs(level - target) < 0.001f ? target : level;
        if (source.volume == 0f && target == 0f && source.isPlaying)
            source.Stop();
    }
}
