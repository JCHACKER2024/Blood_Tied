using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class CharacterSelect : NetworkBehaviour
{
    [Header("Cenas")]
    [SerializeField] private string nextSceneName = "Game";
    [SerializeField] private string menuSceneName = "MainMenu";
    [SerializeField] private float exitDelay = 0.25f;

    [Header("Vídeos de introdução (opcional)")]
    [Tooltip("Se estiver preenchido, o Pronto mostra os vídeos e só depois carrega o jogo.")]
    [SerializeField] private IntroSequence intro;

    [Header("Botões de Personagem")]
    [SerializeField] private Button axelButton;
    [SerializeField] private Button mikeButton;

    [Header("Botão Pronto & Estado")]
    [SerializeField] private Button readyButton;
    [SerializeField] private TMP_Text statusText;

    private NetworkVariable<int> hostChoice = new NetworkVariable<int>(
        -1,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private int soloChoice = -1;
    private bool leaving;

    private bool IsSolo => GameSession.Mode == GameMode.Solo;


    private void Start()
    {
        if (!IsSolo) return;

        if (axelButton != null) axelButton.interactable = true;
        if (mikeButton != null) mikeButton.interactable = true;

        if (readyButton != null)
        {
            readyButton.gameObject.SetActive(true);
            readyButton.interactable = false;
        }

        UpdateSoloUI();
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        bool isHost = IsServer;

        if (axelButton != null) axelButton.interactable = isHost;
        if (mikeButton != null) mikeButton.interactable = isHost;

        if (readyButton != null)
        {
            readyButton.gameObject.SetActive(isHost);
            readyButton.interactable = false;
        }

        hostChoice.OnValueChanged += OnHostChoiceChanged;
        UpdateUI(hostChoice.Value);
    }

    public override void OnNetworkDespawn()
    {
        hostChoice.OnValueChanged -= OnHostChoiceChanged;
        base.OnNetworkDespawn();
    }
    public void SelectAxel()
    {
        if (leaving) return;

        if (IsSolo)
        {
            soloChoice = 0;
            UpdateSoloUI();
            return;
        }

        if (!IsServer) return;
        hostChoice.Value = 0;
    }

    public void SelectMike()
    {
        if (leaving) return;

        if (IsSolo)
        {
            soloChoice = 1;
            UpdateSoloUI();
            return;
        }

        if (!IsServer) return;
        hostChoice.Value = 1;
    }

    public void ConfirmAndStartGame()
    {
        if (leaving) return;

        if (IsSolo)
        {
            if (soloChoice == -1) return;

            // Com vídeos: mostra-os primeiro e o jogo carrega no fim
            if (intro != null)
            {
                leaving = true;
                intro.BeginLocal(nextSceneName);
                return;
            }

            StartCoroutine(LoadRoutine(nextSceneName));
            return;
        }

        if (!IsServer || hostChoice.Value == -1) return;

        // Com vídeos: arrancam nos dois PCs e o host leva os dois para o jogo no fim
        if (intro != null)
        {
            leaving = true;
            intro.BeginForAll(nextSceneName);
            return;
        }

        StartCoroutine(LoadNetworkSceneRoutine(nextSceneName));
    }

    public void Back()
    {
        if (leaving) return;

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            NetworkManager.Singleton.Shutdown();

        StartCoroutine(LoadRoutine(menuSceneName));
    }

    // ---------- UI ----------

    private void UpdateSoloUI()
    {
        if (soloChoice == -1)
        {
            if (statusText != null) statusText.text = "Choose your character";
            return;
        }

        CharacterType chosen = soloChoice == 0 ? CharacterType.Axel : CharacterType.Mike;
        GameSession.Select(chosen);

        if (readyButton != null) readyButton.interactable = true;
        if (statusText != null) statusText.text = $"You: {chosen} - Press READY";
    }

    private void OnHostChoiceChanged(int oldValue, int newValue)
    {
        UpdateUI(newValue);
    }

    private void UpdateUI(int choice)
    {
        if (choice == -1)
        {
            if (statusText != null)
                statusText.text = IsServer ? "Choose your charather" : "Waiting for the host...";
            return;
        }

        CharacterType myCharacter;
        if (IsServer)
        {
            myCharacter = (choice == 0) ? CharacterType.Axel : CharacterType.Mike;
        }
        else
        {
            myCharacter = (choice == 0) ? CharacterType.Mike : CharacterType.Axel;
        }

        GameSession.Select(myCharacter);

        if (readyButton != null && IsServer)
            readyButton.interactable = true;

        if (statusText != null)
        {
            CharacterType partnerCharacter = (myCharacter == CharacterType.Axel) ? CharacterType.Mike : CharacterType.Axel;
            statusText.text = IsServer
                ? $"You: {myCharacter} | Partner: {partnerCharacter} - Press READY"
                : $"You: {myCharacter} | Host: {partnerCharacter} — Wainting for the host...";
        }
    }

    private IEnumerator LoadNetworkSceneRoutine(string sceneName)
    {
        leaving = true;
        yield return new WaitForSecondsRealtime(exitDelay);

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogWarning($"CharacterSelect: a cena '{sceneName}' não existe nas Build Settings.", this);
            leaving = false;
            yield break;
        }

        NetworkManager.Singleton.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
    }

    private IEnumerator LoadRoutine(string sceneName)
    {
        leaving = true;
        yield return new WaitForSecondsRealtime(exitDelay);

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogWarning($"CharacterSelect: a cena '{sceneName}' não existe nas Build Settings.", this);
            leaving = false;
            yield break;
        }

        SceneManager.LoadScene(sceneName);
    }
}