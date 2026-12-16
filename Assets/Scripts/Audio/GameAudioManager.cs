using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameAudioManager : MonoBehaviour
{
    public static GameAudioManager Instance { get; private set; }

    [Header("5 Sons de Passos")]
    [SerializeField] private AudioClip[] footstepClips = new AudioClip[5];
    [SerializeField][Min(0.05f)] private float stepInterval = 0.35f;
    [SerializeField][Range(0f, 1f)] private float footstepVolume = 0.8f;
    [SerializeField] private Vector2 footstepPitchRange = new Vector2(0.94f, 1.06f);

    [Header("2 Sons Ambientes (por tempo de jogo)")]
    [SerializeField] private AudioClip[] ambientClips = new AudioClip[2];
    [SerializeField][Min(1f)] private float minAmbientDelay = 25f;
    [SerializeField][Min(1f)] private float maxAmbientDelay = 60f;
    [SerializeField][Range(0f, 1f)] private float ambientVolume = 0.65f;

    [Header("Ações de Item (Começa junto com a ação, em segundos)")]
    [SerializeField] private AudioClip pickupItemClip;
    [Tooltip("Segundos após iniciar a ação até tocar o som de apanhar (0 = no mesmo instante).")]
    [SerializeField][Min(0f)] private float pickupDelaySeconds = 0f;

    [SerializeField] private AudioClip takePhotoClip;
    [Tooltip("Segundos após iniciar a ação até tocar o som da foto (0 = no mesmo instante).")]
    [SerializeField][Min(0f)] private float photoDelaySeconds = 0f;

    [SerializeField][Range(0f, 1f)] private float actionVolume = 1f;

    [Header("Cenas onde NÃO tocam passos/ambientes")]
    [SerializeField] private string[] ignoredSceneKeywords = { "Menu", "Interrogation", "Character" };

    private static readonly FieldInfo MoveInputField =
        typeof(PlayerController).GetField("moveInput", BindingFlags.NonPublic | BindingFlags.Instance);

    private AudioSource sfxSource;
    private AudioSource ambientSource;
    private AudioSource actionSource;

    private readonly List<PlayerController> playersCache = new List<PlayerController>();
    private readonly HashSet<string> knownCollectedItems = new HashSet<string>();

    private Coroutine pickupRoutine;
    private Coroutine photoRoutine;

    private float stepTimer;
    private float ambientTimer;
    private float nextPlayerScanTime;
    private int lastFootstepIndex = -1;
    private int lastAmbientIndex = -1;
    private float lastPickupPlayTime = -10f;
    private float lastPhotoPlayTime = -10f;
    private bool initializedSnapshot;

    private void Awake()
    {
        Instance = this;
        SetupSources();
        ResetAmbientTimer();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Start()
    {
        ApplyMixerGroup();
        CaptureSnapshot();
    }

    private void SetupSources()
    {
        sfxSource = CreateSource();
        ambientSource = CreateSource();
        actionSource = CreateSource();
        ApplyMixerGroup();
    }

    private AudioSource CreateSource()
    {
        AudioSource src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = 0f;
        src.mute = false;
        return src;
    }

    private void ApplyMixerGroup()
    {
        if (AudioSettingsManager.Instance == null || AudioSettingsManager.Instance.SfxGroup == null)
            return;

        if (sfxSource != null) sfxSource.outputAudioMixerGroup = AudioSettingsManager.Instance.SfxGroup;
        if (ambientSource != null) ambientSource.outputAudioMixerGroup = AudioSettingsManager.Instance.SfxGroup;
        if (actionSource != null) actionSource.outputAudioMixerGroup = AudioSettingsManager.Instance.SfxGroup;
    }

    private void CaptureSnapshot()
    {
        knownCollectedItems.Clear();

        foreach (CharacterType c in new[] { CharacterType.Axel, CharacterType.Mike })
        {
            IReadOnlyList<ItemInfo> list = GameSession.GetItems(c);
            if (list == null) continue;

            foreach (ItemInfo info in list)
            {
                if (info != null && !string.IsNullOrWhiteSpace(info.name))
                    knownCollectedItems.Add($"{c}:{info.name.Trim()}");
            }
        }

        initializedSnapshot = true;
    }

    private void Update()
    {
        if (sfxSource != null && sfxSource.outputAudioMixerGroup == null)
            ApplyMixerGroup();

        if (!initializedSnapshot)
            CaptureSnapshot();

        if (Time.timeScale <= 0.001f || ScreenFader.Busy || IsInIgnoredScene())
            return;

        // Os sons de apanhar e de foto são chamados pelos Animation Events (PlayPickupItem / PlayTakePhoto),
        // por isso aqui não se tocam outra vez ao entrar um item no inventário.

        HandleFootsteps();
        HandleAmbientSounds();
    }

    private bool IsInIgnoredScene()
    {
        string activeName = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(activeName) || ignoredSceneKeywords == null)
            return false;

        foreach (string kw in ignoredSceneKeywords)
        {
            if (!string.IsNullOrWhiteSpace(kw) &&
                activeName.IndexOf(kw.Trim(), System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }

        return false;
    }

    private void HandleFootsteps()
    {
        if (InventoryUI.IsOpen || ItemViewer.IsOpen || CameraInventoryUI.IsOpen)
        {
            stepTimer = 0f;
            return;
        }

        if (!IsAnyControlledPlayerMoving())
        {
            stepTimer = 0f;
            return;
        }

        stepTimer -= Time.deltaTime;
        if (stepTimer > 0f) return;

        stepTimer = stepInterval;
        PlayRandomClip(sfxSource, footstepClips, ref lastFootstepIndex, footstepVolume, footstepPitchRange.x, footstepPitchRange.y);
    }

    private bool IsAnyControlledPlayerMoving()
    {
        RefreshPlayersIfNeeded();

        foreach (PlayerController p in playersCache)
        {
            if (p == null || !p.IsControlled) continue;

            Rigidbody2D rb = p.GetComponent<Rigidbody2D>();
            if (rb != null && rb.linearVelocity.sqrMagnitude > 0.04f)
                return true;

            if (MoveInputField != null && MoveInputField.GetValue(p) is Vector2 move && move.sqrMagnitude > 0.04f)
                return true;
        }

        return false;
    }

    private void HandleAmbientSounds()
    {
        if (ambientSource != null && ambientSource.isPlaying)
            return;

        ambientTimer -= Time.deltaTime;
        if (ambientTimer > 0f) return;

        PlayRandomClip(ambientSource, ambientClips, ref lastAmbientIndex, ambientVolume, 1f, 1f);
        ResetAmbientTimer();
    }

    private void ResetAmbientTimer()
    {
        float minD = Mathf.Max(1f, minAmbientDelay);
        float maxD = Mathf.Max(minD, maxAmbientDelay);
        ambientTimer = Random.Range(minD, maxD);
    }

    private void CheckCollectedItemsFallback()
    {
        foreach (CharacterType c in new[] { CharacterType.Axel, CharacterType.Mike })
        {
            IReadOnlyList<ItemInfo> list = GameSession.GetItems(c);
            if (list == null) continue;

            foreach (ItemInfo info in list)
            {
                if (info == null || string.IsNullOrWhiteSpace(info.name)) continue;

                string key = $"{c}:{info.name.Trim()}";
                if (knownCollectedItems.Add(key))
                {
                    if (c == CharacterType.Mike && Time.unscaledTime - lastPhotoPlayTime > 0.2f)
                        PlayTakePhoto();
                    else if (c != CharacterType.Mike && Time.unscaledTime - lastPickupPlayTime > 0.2f)
                        PlayPickupItem();
                }
            }
        }
    }

    public void PlayPickupItem()
    {
        if (pickupItemClip == null || actionSource == null) return;
        lastPickupPlayTime = Time.unscaledTime;

        if (pickupRoutine != null)
            StopCoroutine(pickupRoutine);

        pickupRoutine = StartCoroutine(PlayActionRoutine(pickupItemClip, pickupDelaySeconds, isPhoto: false));
    }

    public void PlayTakePhoto()
    {
        if (takePhotoClip == null || actionSource == null) return;
        lastPhotoPlayTime = Time.unscaledTime;

        if (photoRoutine != null)
            StopCoroutine(photoRoutine);

        photoRoutine = StartCoroutine(PlayActionRoutine(takePhotoClip, photoDelaySeconds, isPhoto: true));
    }

    private IEnumerator PlayActionRoutine(AudioClip clip, float delaySeconds, bool isPhoto)
    {
        if (delaySeconds > 0f)
            yield return new WaitForSeconds(delaySeconds);

        if (clip != null && actionSource != null)
        {
            actionSource.Stop();
            actionSource.clip = clip;
            actionSource.pitch = 1f;
            actionSource.volume = actionVolume;
            actionSource.time = 0f;
            actionSource.Play();
        }

        if (isPhoto) photoRoutine = null;
        else pickupRoutine = null;
    }

    private static void PlayRandomClip(
        AudioSource source,
        AudioClip[] clips,
        ref int lastIndex,
        float vol,
        float minPitch,
        float maxPitch)
    {
        if (source == null || clips == null || clips.Length == 0) return;

        List<int> validIndices = new List<int>();
        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] != null)
                validIndices.Add(i);
        }

        if (validIndices.Count == 0) return;

        int chosenIdx = validIndices[Random.Range(0, validIndices.Count)];
        if (validIndices.Count > 1 && chosenIdx == lastIndex)
        {
            int pos = validIndices.IndexOf(chosenIdx);
            chosenIdx = validIndices[(pos + 1) % validIndices.Count];
        }

        lastIndex = chosenIdx;
        source.pitch = Random.Range(Mathf.Min(minPitch, maxPitch), Mathf.Max(minPitch, maxPitch));
        source.PlayOneShot(clips[chosenIdx], vol);
    }

    private void RefreshPlayersIfNeeded()
    {
        if (Time.unscaledTime < nextPlayerScanTime) return;
        nextPlayerScanTime = Time.unscaledTime + 1f;

        playersCache.Clear();
        PlayerController[] found = FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude);
        playersCache.AddRange(found);
    }
}