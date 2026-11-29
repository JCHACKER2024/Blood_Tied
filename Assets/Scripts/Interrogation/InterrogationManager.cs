using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[Serializable]
public class QuestionChoice
{
    [TextArea] public string text;
    public bool isCorrect = false;

    [Tooltip("Opcional: nome exato do item necessário para clicar nesta escolha. Vazio = disponível sempre.")]
    public string requiredItem;

    [Header("Pontos ao escolher esta opção")]
    public int axelDelta = 0;
    public int mikeDelta = 0;
}

[Serializable]
public class SimpleQuestion
{
    [Tooltip("Vazio = pergunta aparece sempre. Preenchido = só aparece se este item foi encontrado e não está escondido com sucesso.")]
    public string triggerItem;

    [TextArea] public string question;
    [Tooltip("Até 3 opções de resposta (ex.: 2 erradas e 1 certa).")]
    public QuestionChoice[] choices = new QuestionChoice[3];

    [TextArea] public string goodReply = "Boa resposta.";
    [TextArea] public string badReply = "Isso não faz sentido...";
}

[Serializable]
public class InterrogationEnding
{
    public string title;
    [TextArea] public string text;
}

public class InterrogationManager : MonoBehaviour
{
    [Header("Bónus por esconder item certo")]
    [SerializeField] private int hiddenHideBonus = 2;
    [Tooltip("Nomes exatos dos itens que dão +2 ao Axel se ele os esconder sem ser apanhado.")]
    [SerializeField] private string[] axelGoodHideItems;
    [Tooltip("Nomes exatos dos itens que dão +2 ao Mike se ele os esconder sem ser apanhado.")]
    [SerializeField] private string[] mikeGoodHideItems;

    [Header("Perguntas por personagem")]
    [SerializeField] private SimpleQuestion[] axelQuestions;
    [SerializeField] private SimpleQuestion[] mikeQuestions;
    [Tooltip("Usado se abrires a cena diretamente no editor.")]
    [SerializeField] private CharacterType fallbackCharacter = CharacterType.Axel;

    [Header("Finais")]
    [SerializeField] private InterrogationEnding axelWinsEnding;
    [SerializeField] private InterrogationEnding mikeWinsEnding;
    [SerializeField] private InterrogationEnding bothJailedEnding;

    [Header("Tempo por pergunta (0 = sem limite)")]
    [SerializeField] private float secondsPerQuestion = 15f;
    [SerializeField] private Slider timerBar;
    [TextArea]
    [SerializeField] private string timeoutReply = "Acabou o tempo para responder...";

    [Header("UI - Pergunta")]
    [SerializeField] private TMP_Text questionText;
    [SerializeField] private TMP_Text replyText;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private string pointsFormat = "Pontos: {0}";
    [SerializeField] private Transform choicesParent;
    [SerializeField] private Button choiceButtonPrefab;
    [SerializeField] private Button continueButton;

    [Header("UI - Espera Multiplayer (opcional)")]
    [SerializeField] private GameObject waitingPanel;
    [SerializeField] private TMP_Text waitingText;
    [SerializeField] private string waitingFormat = "À espera de {0}...";

    [Header("UI - Final")]
    [SerializeField] private GameObject endingPanel;
    [SerializeField] private TMP_Text endingTitleText;
    [SerializeField] private TMP_Text endingBodyText;
    [SerializeField] private Button menuButton;
    [SerializeField] private string menuSceneName = "MainMenu";

    private readonly List<Button> spawnedButtons = new List<Button>();
    private readonly List<string> myAwardedItems = new List<string>();

    private SimpleQuestion[] questions;
    private CharacterType character;
    private int axelScore;
    private int mikeScore;
    private int index;
    private bool answered;
    private float timeLeft;
    private bool timerRunning;
    private bool waiting;
    private bool leaving;

    private void Start()
    {
        Time.timeScale = 1f;

        character = GameSession.SelectedCharacter ?? fallbackCharacter;
        SimpleQuestion[] rawQuestions = character == CharacterType.Axel ? axelQuestions : mikeQuestions;
        questions = FilterAvailableQuestions(rawQuestions);

        axelScore = GameSession.GetScore(CharacterType.Axel);
        mikeScore = GameSession.GetScore(CharacterType.Mike);
        ApplySuccessfulHideBonus();

        continueButton.onClick.AddListener(Next);
        menuButton.onClick.AddListener(BackToMenu);

        endingPanel.SetActive(false);
        if (waitingPanel != null) waitingPanel.SetActive(false);

        RefreshPointsUI();

        if (questions == null || questions.Length == 0)
        {
            FinishQuestions();
            return;
        }

        ShowQuestion();
    }

    private void ApplySuccessfulHideBonus()
    {
        if (hiddenHideBonus == 0) return;

        if (axelGoodHideItems != null)
        {
            foreach (string itemName in axelGoodHideItems)
            {
                if (GameSession.WasSuccessfullyHiddenBy(itemName, CharacterType.Axel))
                    axelScore += hiddenHideBonus;
            }
        }

        if (mikeGoodHideItems != null)
        {
            foreach (string itemName in mikeGoodHideItems)
            {
                if (GameSession.WasSuccessfullyHiddenBy(itemName, CharacterType.Mike))
                    mikeScore += hiddenHideBonus;
            }
        }
    }

    private SimpleQuestion[] FilterAvailableQuestions(SimpleQuestion[] source)
    {
        if (source == null) return Array.Empty<SimpleQuestion>();

        List<SimpleQuestion> available = new List<SimpleQuestion>();
        foreach (SimpleQuestion q in source)
        {
            if (q == null) continue;

            if (string.IsNullOrWhiteSpace(q.triggerItem))
            {
                available.Add(q);
                continue;
            }

            string item = q.triggerItem.Trim();

            if (GameSession.IsHidden(item))
                continue;

            bool policeHasEvidence = GameSession.IsCollected(item)
                || GameSession.HasItem(CharacterType.Axel, item)
                || GameSession.HasItem(CharacterType.Mike, item)
                || GameSession.IsExposed(item);

            if (policeHasEvidence)
                available.Add(q);
        }

        return available.ToArray();
    }

    private void Update()
    {
        if (waiting)
        {
            InterrogationNetworkSync sync = InterrogationNetworkSync.Instance;
            if (sync != null && sync.PartnerFinished)
            {
                waiting = false;
                ShowEnding();
            }
            else if (ConnectionLost())
            {
                waiting = false;
                ShowConnectionLost();
            }
            return;
        }

        if (!timerRunning || answered) return;

        timeLeft -= Time.deltaTime;
        if (timerBar != null)
            timerBar.value = Mathf.Clamp01(timeLeft / secondsPerQuestion);

        if (timeLeft <= 0f)
            ResolveTimeout();
    }

    private void ShowQuestion()
    {
        answered = false;
        ClearChoiceButtons();

        SimpleQuestion q = questions[index];
        questionText.text = q.question;
        replyText.text = "";

        if (q.choices != null)
        {
            int max = Mathf.Min(q.choices.Length, 3);
            for (int i = 0; i < max; i++)
            {
                QuestionChoice choice = q.choices[i];
                if (choice == null) continue;

                bool hasRequiredItem = string.IsNullOrWhiteSpace(choice.requiredItem)
                    || GameSession.HasItem(character, choice.requiredItem.Trim());

                Button btn = Instantiate(choiceButtonPrefab, choicesParent);
                TMP_Text label = btn.GetComponentInChildren<TMP_Text>();
                if (label != null) label.text = choice.text;

                btn.interactable = hasRequiredItem;

                QuestionChoice capturedChoice = choice;
                btn.onClick.AddListener(() => SelectChoice(q, capturedChoice));
                spawnedButtons.Add(btn);
            }
        }

        RefreshPointsUI();

        timerRunning = secondsPerQuestion > 0f;
        timeLeft = secondsPerQuestion;
        if (timerBar != null)
        {
            timerBar.gameObject.SetActive(timerRunning);
            timerBar.value = 1f;
        }

        continueButton.gameObject.SetActive(false);
    }

    private void SelectChoice(SimpleQuestion q, QuestionChoice choice)
    {
        if (answered) return;
        answered = true;
        timerRunning = false;

        axelScore += choice.axelDelta;
        mikeScore += choice.mikeDelta;

        if (choice.isCorrect && !string.IsNullOrWhiteSpace(choice.requiredItem))
        {
            string itemName = choice.requiredItem.Trim();
            GameSession.SetItemPoints(itemName, choice.axelDelta, choice.mikeDelta);
            if (GameSession.AwardPoints(itemName))
                myAwardedItems.Add(itemName);
        }

        if (character == CharacterType.Mike)
            replyText.text = choice.isCorrect ? "" : q.badReply;
        else
            replyText.text = choice.isCorrect ? q.goodReply : q.badReply;

        RefreshPointsUI();
        SetChoicesInteractable(false);
        continueButton.gameObject.SetActive(true);
    }

    private void ResolveTimeout()
    {
        if (answered) return;
        answered = true;
        timerRunning = false;

        replyText.text = timeoutReply;
        RefreshPointsUI();
        SetChoicesInteractable(false);
        continueButton.gameObject.SetActive(true);
    }

    private void Next()
    {
        index++;
        if (index >= questions.Length)
            FinishQuestions();
        else
            ShowQuestion();
    }

    private void FinishQuestions()
    {
        timerRunning = false;
        ClearChoiceButtons();
        if (timerBar != null) timerBar.gameObject.SetActive(false);
        continueButton.gameObject.SetActive(false);

        if (GameSession.Mode == GameMode.Solo)
        {
            ShowEnding();
            return;
        }

        InterrogationNetworkSync sync = InterrogationNetworkSync.Instance;
        if (sync == null || !sync.IsSpawned)
        {
            ShowEnding();
            return;
        }

        InterrogationNetworkSync.NotifyFinished(myAwardedItems);

        if (sync.PartnerFinished)
            ShowEnding();
        else
            ShowWaiting();
    }

    private void ShowWaiting()
    {
        waiting = true;
        string partner = character == CharacterType.Axel ? "Mike" : "Axel";
        string msg = string.Format(waitingFormat, partner);

        if (waitingPanel != null)
        {
            waitingPanel.SetActive(true);
            if (waitingText != null) waitingText.text = msg;
        }
        else
        {
            questionText.text = msg;
            replyText.text = "";
        }
    }

    private void ShowConnectionLost()
    {
        if (waitingPanel != null) waitingPanel.SetActive(false);
        endingPanel.SetActive(true);
        endingTitleText.text = "Ligação perdida";
        endingBodyText.text = "O outro jogador saiu. Volta ao menu.";
    }

    private void ShowEnding()
    {
        timerRunning = false;
        if (timerBar != null) timerBar.gameObject.SetActive(false);
        if (waitingPanel != null) waitingPanel.SetActive(false);

        int finalAxel = Mathf.Max(axelScore, GameSession.GetScore(CharacterType.Axel));
        int finalMike = Mathf.Max(mikeScore, GameSession.GetScore(CharacterType.Mike));

        GameOutcome outcome;
        if (finalAxel > finalMike && finalAxel > 0) outcome = GameOutcome.AxelWins;
        else if (finalMike > finalAxel && finalMike > 0) outcome = GameOutcome.MikeWins;
        else outcome = GameOutcome.BothJailed;

        InterrogationEnding ending;
        string defaultTitle;

        switch (outcome)
        {
            case GameOutcome.AxelWins:
                ending = axelWinsEnding;
                defaultTitle = "O Axel vence";
                break;
            case GameOutcome.MikeWins:
                ending = mikeWinsEnding;
                defaultTitle = "O Mike vence";
                break;
            default:
                ending = bothJailedEnding;
                defaultTitle = "Os dois são presos";
                break;
        }

        string title = (ending != null && !string.IsNullOrEmpty(ending.title)) ? ending.title : defaultTitle;
        string body = ending != null ? ending.text : "";

        endingPanel.SetActive(true);
        endingTitleText.text = title;
        endingBodyText.text = body + $"\n\nPontos - Axel: {finalAxel} | Mike: {finalMike}";
    }

    private void RefreshPointsUI()
    {
        if (progressText == null) return;
        int current = character == CharacterType.Axel ? axelScore : mikeScore;
        progressText.text = string.Format(pointsFormat, current);
    }

    private void ClearChoiceButtons()
    {
        foreach (Button btn in spawnedButtons)
        {
            if (btn != null) Destroy(btn.gameObject);
        }
        spawnedButtons.Clear();
    }

    private void SetChoicesInteractable(bool value)
    {
        foreach (Button btn in spawnedButtons)
        {
            if (btn != null && btn.interactable)
                btn.interactable = value;
        }
    }

    private static bool ConnectionLost()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return true;
        if (nm.IsServer) return nm.ConnectedClientsIds.Count < 2;
        return !nm.IsConnectedClient;
    }

    private void BackToMenu()
    {
        if (leaving) return;
        if (!Application.CanStreamedLevelBeLoaded(menuSceneName)) return;

        if (GameSession.Mode != GameMode.Solo)
        {
            StartCoroutine(LeaveNetworkAndLoad());
            return;
        }

        SceneManager.LoadScene(menuSceneName);
    }

    private IEnumerator LeaveNetworkAndLoad()
    {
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