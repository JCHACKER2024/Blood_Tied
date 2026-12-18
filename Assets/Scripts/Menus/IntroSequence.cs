using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;
using UnityEngine.Video;

public class IntroSequence : NetworkBehaviour
{
    [Header("Ecrã dos vídeos")]
    [SerializeField] private GameObject introRoot;
    [FormerlySerializedAs("videoPlayer")]
    [SerializeField] private VideoPlayer newspaperPlayer;
    [SerializeField] private VideoPlayer secondPlayer;
    [SerializeField] private RawImage videoImage;
    [Tooltip("Opcional. Vazio = usa a textura do próprio Video Player. Se usares: 1920x1080, sem depth, e Aspect Ratio = Stretch nos Video Players.")]
    [SerializeField] private RenderTexture introRenderTexture;
    [SerializeField] private VideoClip newspaperClip;
    [SerializeField] private VideoClip secondClip;

    [Header("Indicação para continuar")]
    [SerializeField] private GameObject continueHint;
    [SerializeField] private float hintDelay = 3f;

    [Header("Espera pelo outro jogador (co-op)")]
    [SerializeField] private GameObject waitingPanel;
    [SerializeField] private TMP_Text waitingText;
    [SerializeField] private string waitingMessage = "Waiting for the other player...";
    [SerializeField] private string lostMessage = "Connection lost. Press Esc to go back to the menu.";

    [Header("Cenas")]
    [SerializeField] private string menuSceneName = "Main_Menu";

    [Header("Vídeos")]
    [Tooltip("Segundos a esperar que cada vídeo fique pronto (portáteis lentos precisam de mais).")]
    [SerializeField] private float prepareTimeout = 30f;

    private readonly HashSet<ulong> doneClients = new HashSet<ulong>();
    private VideoPlayer activePlayer;
    private string gameSceneName = "Game";
    private bool started;
    private bool clipEnded;
    private bool lostConnection;
    private bool leaving;

    private void Start()
    {
        if (introRoot != null) introRoot.SetActive(false);

        if (newspaperPlayer == null || secondPlayer == null)
        {
            Debug.LogError("IntroSequence: faltam os dois Video Players (jornal e segundo vídeo).", this);
            return;
        }

        ConfigurePlayer(newspaperPlayer, newspaperClip, true);
        ConfigurePlayer(secondPlayer, secondClip, false);

        secondPlayer.loopPointReached += _ => clipEnded = true;
        secondPlayer.errorReceived += (vp, message) =>
        {
            Debug.LogWarning($"IntroSequence: erro no vídeo 2: {message}", this);
            clipEnded = true;
        };
        newspaperPlayer.errorReceived += (vp, message) =>
            Debug.LogWarning($"IntroSequence: erro no vídeo 1: {message}", this);

        if (newspaperClip != null) newspaperPlayer.Prepare();
        if (secondClip != null) secondPlayer.Prepare();
    }

    private void ConfigurePlayer(VideoPlayer player, VideoClip clip, bool loop)
    {
        player.playOnAwake = false;
        player.source = VideoSource.VideoClip;
        player.audioOutputMode = VideoAudioOutputMode.Direct;
        player.isLooping = loop;
        player.clip = clip;

        if (introRenderTexture != null)
        {
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = introRenderTexture;
        }
        else
        {
            player.renderMode = VideoRenderMode.APIOnly;
        }
    }

    private void Update()
    {
        if (videoImage != null)
        {
            if (introRenderTexture != null && videoImage.texture != introRenderTexture)
                videoImage.texture = introRenderTexture;
            else if (introRenderTexture == null && activePlayer != null && activePlayer.texture != null && videoImage.texture != activePlayer.texture)
                videoImage.texture = activePlayer.texture;
        }

        if (lostConnection)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) StartCoroutine(LeaveToMenu());
        }
    }

    // ---------- Arranque ----------

    public void BeginLocal(string sceneName)
    {
        StartIntro(sceneName);
    }

    public void BeginForAll(string sceneName)
    {
        if (GameSession.Mode == GameMode.Solo || !IsSpawned)
        {
            StartIntro(sceneName);
            return;
        }

        if (!IsServer) return;
        BeginRpc(sceneName);
    }

    [Rpc(SendTo.Everyone)]
    private void BeginRpc(string sceneName)
    {
        StartIntro(sceneName);
    }

    private void StartIntro(string sceneName)
    {
        if (started || newspaperPlayer == null || secondPlayer == null) return;
        started = true;

        gameSceneName = sceneName;

        if (introRoot != null) introRoot.SetActive(true);
        if (continueHint != null) continueHint.SetActive(false);
        if (waitingPanel != null) waitingPanel.SetActive(false);

        if (videoImage != null)
        {
            if (introRenderTexture != null) videoImage.texture = introRenderTexture;
            videoImage.enabled = true;
        }

        StartCoroutine(Run());
    }

    // ---------- Sequência ----------

    private IEnumerator Run()
    {
        yield return PlayNewspaper();

        float t = 0f;
        while (t < hintDelay)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        if (continueHint != null) continueHint.SetActive(true);

        while (!ContinuePressed())
            yield return null;

        if (continueHint != null) continueHint.SetActive(false);

        yield return PlaySecond();
        while (!clipEnded)
            yield return null;

        yield return Finish();
    }

    private static bool ContinuePressed()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return false;

        return kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
    }

    private IEnumerator PlayNewspaper()
    {
        if (newspaperClip == null)
        {
            Debug.LogWarning("IntroSequence: falta o vídeo 1 no Inspector, a saltar.", this);
            yield break;
        }

        yield return WaitPrepared(newspaperPlayer);
        if (!newspaperPlayer.isPrepared) yield break;

        activePlayer = newspaperPlayer;
        newspaperPlayer.Play();
        if (videoImage != null) videoImage.enabled = true;
    }

    private IEnumerator PlaySecond()
    {
        clipEnded = false;

        if (secondClip == null)
        {
            Debug.LogWarning("IntroSequence: falta o vídeo 2 no Inspector, a saltar.", this);
            clipEnded = true;
            yield break;
        }

        yield return WaitPrepared(secondPlayer);
        if (!secondPlayer.isPrepared)
        {
            clipEnded = true;
            yield break;
        }

        secondPlayer.Play();

        float timeout = 3f;
        while ((!secondPlayer.isPlaying || secondPlayer.frame < 1) && timeout > 0f)
        {
            timeout -= Time.unscaledDeltaTime;
            yield return null;
        }

        activePlayer = secondPlayer;
        if (videoImage != null) videoImage.enabled = true;

        newspaperPlayer.Stop();
    }

    private IEnumerator WaitPrepared(VideoPlayer player)
    {
        float timeout = prepareTimeout;
        while (!player.isPrepared && timeout > 0f)
        {
            timeout -= Time.unscaledDeltaTime;
            yield return null;
        }

        if (!player.isPrepared)
            Debug.LogWarning($"IntroSequence: o vídeo não ficou pronto em {prepareTimeout:0}s.", this);
    }

    // ---------- Fim ----------

    private IEnumerator Finish()
    {
        if (!Application.CanStreamedLevelBeLoaded(gameSceneName))
        {
            Debug.LogWarning($"IntroSequence: a cena '{gameSceneName}' não existe nas Build Settings.", this);
            yield break;
        }

        if (GameSession.Mode == GameMode.Solo)
        {
            SceneManager.LoadScene(gameSceneName);
            yield break;
        }

        if (!IsSpawned)
        {
            Debug.LogWarning("IntroSequence: falta o NetworkObject neste objeto. A começar sem esperar pelo outro jogador.", this);
            SceneManager.LoadScene(gameSceneName);
            yield break;
        }

        if (waitingPanel != null) waitingPanel.SetActive(true);
        if (waitingText != null) waitingText.text = waitingMessage;

        DoneServerRpc();

        while (!leaving)
        {
            if (ConnectionLost())
            {
                lostConnection = true;
                if (waitingPanel != null) waitingPanel.SetActive(true);
                if (waitingText != null) waitingText.text = lostMessage;
                yield break;
            }
            yield return null;
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void DoneServerRpc(RpcParams rpcParams = default)
    {
        doneClients.Add(rpcParams.Receive.SenderClientId);

        int needed = NetworkManager.Singleton.ConnectedClientsIds.Count;
        if (doneClients.Count < needed) return;

        if (!Application.CanStreamedLevelBeLoaded(gameSceneName))
        {
            Debug.LogWarning($"IntroSequence: a cena '{gameSceneName}' não existe nas Build Settings.", this);
            return;
        }

        NetworkManager.Singleton.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
    }

    private static bool ConnectionLost()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return true;

        return nm.IsServer ? nm.ConnectedClientsIds.Count < 2 : !nm.IsConnectedClient;
    }

    private IEnumerator LeaveToMenu()
    {
        if (leaving) yield break;
        leaving = true;

        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening)
        {
            nm.Shutdown();
            yield return new WaitUntil(() => nm == null || !nm.ShutdownInProgress);
        }

        GameSession.SetMode(GameMode.Solo);
        SceneManager.LoadScene(menuSceneName);
    }
}