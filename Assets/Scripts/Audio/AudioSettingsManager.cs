using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class AudioSettingsManager : MonoBehaviour
{
    public static AudioSettingsManager Instance { get; private set; }

    private const string MusicPrefKey = "Audio_MusicVol";
    private const string SfxPrefKey = "Audio_SfxVol";
    private const string MusicParam = "MusicVolume";
    private const string SfxParam = "SFXVolume";

    [Header("Audio Mixer")]
    [SerializeField] private AudioMixer audioMixer;
    [SerializeField] private AudioMixerGroup musicGroup;
    [SerializeField] private AudioMixerGroup sfxGroup;

    public AudioMixerGroup MusicGroup => musicGroup;
    public AudioMixerGroup SfxGroup => sfxGroup;

    [Header("Sliders do Menu Opções (Main Menu)")]
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;

    private float musicLinear = 0.8f;
    private float sfxLinear = 0.8f;

    // Fonte de som da UI que sobrevive a painéis desligados e a mudanças de cena
    private AudioSource uiSource;
    private bool isDuplicate;
    private readonly HashSet<string> warnedParams = new HashSet<string>();

    private void Awake()
    {
        if (transform.parent != null)
            transform.SetParent(null);

        if (Instance != null && Instance != this)
        {
            // Voltámos ao menu: entrega os sliders desta cena ao original e desaparece
            isDuplicate = true;
            Instance.AdoptSliders(musicSlider, sfxSlider);
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        musicLinear = PlayerPrefs.GetFloat(MusicPrefKey, 0.8f);
        sfxLinear = PlayerPrefs.GetFloat(SfxPrefKey, 0.8f);

        uiSource = gameObject.AddComponent<AudioSource>();
        uiSource.playOnAwake = false;
        uiSource.loop = false;
        uiSource.spatialBlend = 0f;
        uiSource.outputAudioMixerGroup = sfxGroup;
    }

    private void OnEnable()
    {
        if (isDuplicate) return;

        SceneManager.sceneLoaded += OnSceneLoaded;
        BindSliders();
        ApplyVolumes();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Start()
    {
        if (isDuplicate) return;

        BindSliders();
        ApplyVolumes();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (musicSlider == null || sfxSlider == null)
            FindSlidersInScene();

        BindSliders();
        ApplyVolumes();
    }

    // Chamado pelo duplicado do menu para entregar os sliders da cena nova
    public void AdoptSliders(Slider music, Slider sfx)
    {
        if (music != null) musicSlider = music;
        if (sfx != null) sfxSlider = sfx;

        BindSliders();
        ApplyVolumes();
    }

    // Som de botões e de UI: toca numa fonte que não depende do botão
    public void PlayUiClip(AudioClip clip, float volume = 1f)
    {
        if (clip == null || uiSource == null) return;

        if (uiSource.outputAudioMixerGroup == null && sfxGroup != null)
            uiSource.outputAudioMixerGroup = sfxGroup;

        uiSource.PlayOneShot(clip, Mathf.Clamp01(volume));
    }

    private void FindSlidersInScene()
    {
        Slider[] sliders = FindObjectsByType<Slider>(FindObjectsInactive.Include);
        foreach (Slider s in sliders)
        {
            if (s == null) continue;
            string n = s.name.ToLowerInvariant();
            if (musicSlider == null && n.Contains("music"))
                musicSlider = s;
            else if (sfxSlider == null && (n.Contains("sfx") || n.Contains("sound") || n.Contains("effect")))
                sfxSlider = s;
        }
    }

    private void BindSliders()
    {
        if (musicSlider != null)
        {
            musicSlider.minValue = 0f;
            musicSlider.maxValue = 1f;
            musicSlider.SetValueWithoutNotify(musicLinear);
            musicSlider.onValueChanged.RemoveListener(SetMusicVolume);
            musicSlider.onValueChanged.AddListener(SetMusicVolume);
        }

        if (sfxSlider != null)
        {
            sfxSlider.minValue = 0f;
            sfxSlider.maxValue = 1f;
            sfxSlider.SetValueWithoutNotify(sfxLinear);
            sfxSlider.onValueChanged.RemoveListener(SetSfxVolume);
            sfxSlider.onValueChanged.AddListener(SetSfxVolume);
        }
    }

    public void SetMusicVolume(float value)
    {
        musicLinear = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(MusicPrefKey, musicLinear);
        PlayerPrefs.Save();
        ApplyMixerParam(MusicParam, musicLinear);
    }

    public void SetSfxVolume(float value)
    {
        sfxLinear = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(SfxPrefKey, sfxLinear);
        PlayerPrefs.Save();
        ApplyMixerParam(SfxParam, sfxLinear);
    }

    public void ApplyVolumes()
    {
        ApplyMixerParam(MusicParam, musicLinear);
        ApplyMixerParam(SfxParam, sfxLinear);
    }

    private void ApplyMixerParam(string paramName, float linearValue)
    {
        if (audioMixer == null) return;

        float dB = linearValue <= 0.0001f
            ? -80f
            : Mathf.Log10(Mathf.Clamp(linearValue, 0.0001f, 1f)) * 20f;

        bool ok = audioMixer.SetFloat(paramName, dB);

        // Se o parâmetro não estiver exposto no Audio Mixer, o slider não faz nada
        if (!ok && warnedParams.Add(paramName))
            Debug.LogWarning($"AudioSettingsManager: o parâmetro '{paramName}' não está exposto no Audio Mixer (com este nome exato), por isso o slider não muda nada.", this);
    }
}