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

// Vídeo 1 (jornal, em loop) -> tecla para continuar -> vídeo 2 (uma vez) -> jogo.
// Vive na cena do Character Select. Em co-op, o jogo só começa quando os dois jogadores acabam.
public class IntroSequence : NetworkBehaviour
{
    [Header("Ecrã dos vídeos")]
    [Tooltip("Raiz do ecrã inteiro (o Canvas dos vídeos). Fica desligada até se carregar em Pronto. Este script NÃO pode estar dentro dela.")]
    [SerializeField] private GameObject introRoot;
    [Tooltip("Video Player do vídeo 1 (o jornal).")]
    [FormerlySerializedAs("videoPlayer")]
    [SerializeField] private VideoPlayer newspaperPlayer;
    [Tooltip("Segundo Video Player, num objeto à parte (por exemplo filho do Intro). Carrega o vídeo 2 em segundo plano para não haver pausa na troca.")]
    [SerializeField] private VideoPlayer secondPlayer;
    [Tooltip("RawImage em ecrã inteiro onde o vídeo aparece.")]
    [SerializeField] private RawImage videoImage;
    [Tooltip("Vídeo 1: o jornal. Fica em loop até o jogador continuar.")]
    [SerializeField] private VideoClip newspaperClip;
    [Tooltip("Vídeo 2: toca uma vez e depois começa o jogo.")]
    [SerializeField] private VideoClip secondClip;

    [Header("Indicação para continuar")]
    [Tooltip("Objeto com o texto, por exemplo 'Press SPACE to continue'.")]
    [SerializeField] private GameObject continueHint;
    [Tooltip("Segundos até a indicação aparecer. Antes disso a tecla não faz nada.")]
    [SerializeField] private float hintDelay = 3f;

    [Header("Espera pelo outro jogador (co-op)")]
    [SerializeField] private GameObject waitingPanel;
    [SerializeField] private TMP_Text waitingText;
    [SerializeField] private string waitingMessage = "Waiting for the other player...";
    [SerializeField] private string lostMessage = "Connection lost. Press Esc to go back to the menu.";

    [Header("Cenas")]
    [SerializeField] private string menuSceneName = "MainMenu";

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

        // Prepara os dois já, enquanto o jogador escolhe a personagem
        if (newspaperClip != null) newspaperPlayer.Prepare();
        if (secondClip != null) secondPlayer.Prepare();
    }

    private static void ConfigurePlayer(VideoPlayer player, VideoClip clip, bool loop)
    {
        player.playOnAwake = false;
        player.source = VideoSource.VideoClip;
        player.renderMode = VideoRenderMode.APIOnly;
        player.audioOutputMode = VideoAudioOutputMode.Direct;
        player.isLooping = loop;
        player.clip = clip;
    }

    private void Update()
    {
        // O RawImage acompanha a textura do vídeo que está ativo
        if (videoImage != null && activePlayer != null && activePlayer.texture != null && videoImage.texture != activePlayer.texture)
            videoImage.texture = activePlayer.texture;

        if (lostConnection)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) StartCoroutine(LeaveToMenu());
        }
    }

    // ---------- Arranque ----------

    // Solo: começa logo neste PC
    public void BeginLocal(string sceneName)
    {
        StartIntro(sceneName);
    }

    // Co-op: só o host chama, e os vídeos arrancam nos dois PCs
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
        if (videoImage != null) videoImage.enabled = false;

        StartCoroutine(Run());
    }

    // ---------- Sequência ----------

    private IEnumerator Run()
    {
        // Vídeo 1: jornal em loop
        yield return PlayNewspaper();

        // Espera um pouco (para dar tempo de ler) e só depois aceita a tecla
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

        // Vídeo 2: já está preparado, por isso a troca é instantânea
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

        // O jornal só pára quando o vídeo 2 já mostra o primeiro frame (sem ecrã preto)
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
        float timeout = 10f;
        while (!player.isPrepared && timeout > 0f)
        {
            timeout -= Time.unscaledDeltaTime;
            yield return null;
        }

        if (!player.isPrepared)
            Debug.LogWarning("IntroSequence: o vídeo não ficou pronto a tempo.", this);
    }

    // ---------- Fim ----------

    private IEnumerator Finish()
    {
        if (!Application.CanStreamedLevelBeLoaded(gameSceneName))
        {
            Debug.LogWarning($"IntroSequence: a cena '{gameSceneName}' não existe nas Build Settings.", this);
            yield break;
        }

        // Solo: começa logo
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

        // Co-op: avisa o host e espera que a cena mude para os dois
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

    // Cada jogador avisa o host quando acabou; quando todos acabaram, o host leva-os para o jogo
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