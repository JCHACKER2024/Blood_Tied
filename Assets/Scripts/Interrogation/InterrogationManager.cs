using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[Serializable]
public class InterrogationEnding
{
    public string title;
    [TextArea] public string text;
}

public class InterrogationManager : MonoBehaviour
{
    public const string BurntFlowersName = "Burnt Flowers";
    public const int MaxStrikes = 3;

    [Header("Personagem")]
    [Tooltip("Usado apenas se abrires a cena diretamente no editor sem seleção prévia.")]
    [SerializeField] private CharacterType fallbackCharacter = CharacterType.Axel;

    [Header("Teste rápido (sem itens no inventário)")]
    [Tooltip("Se ativo e o inventário estiver vazio, adiciona itens de teste para poderes testar entregas sem sair do interrogatório.")]
    [SerializeField] private bool grantTestItemsIfEmpty = false;
    [SerializeField]
    private string[] testItems =
    {
        "Family Photo (Axel & Parent/s)",
        "Family Photo (Mike & Parent/s)",
        "Dad's Rope",
        "Party Invite",
        "Gasoline Canister",
        "Hand Sanitizer",
        "Antidepressants",
        "Cigar Pack",
        "Axel's Laptop",
        "Torn Photos of Axel",
        BurntFlowersName
    };

    [Header("Personagem Sentado na Mesa (Animação)")]
    [SerializeField] private Image characterInvestigationImage;
    [SerializeField] private Animator characterInvestigationAnimator;
    [SerializeField] private string axelInvestigationStateName = "Axel_Investigation";
    [SerializeField] private string mikeInvestigationStateName = "Mike_Investigation";
    [SerializeField] private Sprite axelFallbackSprite;
    [SerializeField] private Sprite mikeFallbackSprite;

    [Header("Finais")]
    [SerializeField] private InterrogationEnding axelWinsEnding;
    [SerializeField] private InterrogationEnding mikeWinsEnding;
    [SerializeField] private InterrogationEnding bothJailedEnding;

    [Header("Tempo por pergunta (0 = sem limite)")]
    [SerializeField] private float secondsPerQuestion = 30f;
    [SerializeField] private Slider timerBar;

    [Header("Efeito de escrita (Typewriter)")]
    [Tooltip("Caracteres por segundo (0 = aparece logo tudo).")]
    [SerializeField] private float typewriterSpeed = 45f;

    [Header("UI - Interrogatório")]
    [SerializeField] private TMP_Text questionText;
    [SerializeField] private TMP_Text replyText;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private TMP_Text strikesText;
    [SerializeField] private string pointsFormat = "Pontos: {0}";
    [SerializeField] private string strikesFormat = "Strikes: {0}/3";

    [Header("Ações / Seleção de Itens")]
    [Tooltip("Content do ScrollView onde aparecem os botões dos itens do jogador.")]
    [SerializeField] private Transform itemListParent;
    [Tooltip("Prefab de botão/slot para cada item disponível do jogador.")]
    [SerializeField] private Button itemChoiceButtonPrefab;
    [Tooltip("Botão que aparece ao selecionar item(ns) para confirmar a entrega.")]
    [SerializeField] private Button confirmSelectionButton;
    [Tooltip("Botão para ficar calado / avançar.")]
    [SerializeField] private Button silentButton;
    [Tooltip("Botão para avançar.")]
    [SerializeField] private Button continueButton;

    [Header("Espera Multiplayer")]
    [SerializeField] private string waitingMessage = "Waiting for the other person...";

    [Header("UI - Final")]
    [SerializeField] private GameObject endingPanel;
    [SerializeField] private TMP_Text endingTitleText;
    [SerializeField] private TMP_Text endingBodyText;
    [SerializeField] private Button menuButton;
    [SerializeField] private string menuSceneName = "MainMenu";

    private static readonly string[] CorrectReplies =
    {
        "Hm... alright.",
        "I see.",
        "Thanks.",
        "This will be useful."
    };

    private static readonly string[] IncorrectReplies =
    {
        "I don't really see how this would help with the investigation.",
        "Did you get proper sleep?",
        "What am I supposed to do with this?",
        "I guess..."
    };

    private static readonly string[] PunishableReplies =
    {
        "You do realize this doesn't look good on your end, right?",
        "Is this some kind of joke?",
        "Are you trying to get yourself locked up?",
        "W-What!?"
    };

    private static readonly string[] Questions =
    {
        "You are part of the Flint family, right?",
        "Tell me what you know about the incident.",
        "Alright, so, do you know what caused the fire?",
        "I'm sure that after that experience you haven't rested much, yeah? I must ask. Did you use to, or still do, take any kind of medicine?",
        "What about your brother? What do you think of him?",
        "And what else?"
    };

    private readonly List<Button> spawnedItemButtons = new List<Button>();
    private readonly List<string> selectedItems = new List<string>();
    private readonly HashSet<string> usedOnceItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private CharacterType character;
    private int axelScore;
    private int mikeScore;
    private int strikes;
    private int burntFlowerUses;
    private int questionIndex;
    private bool inIntroduction;
    private bool inAndWhatElseLoop;
    private bool answered;
    private bool autoGuiltyByStrikes;
    private float timeLeft;
    private bool timerRunning;
    private bool waitingForPartner;
    private bool finishedQuestions;
    private bool sentFinishedNotify;
    private bool endingShown;

    private Coroutine questionTypingRoutine;
    private Coroutine replyTypingRoutine;

    public bool AllowMultipleSelection => inAndWhatElseLoop || questionIndex >= 4;
    public bool CanAcceptInput => !endingShown && !waitingForPartner && !inIntroduction && !answered;

    private void Start()
    {
        Time.timeScale = 1f;

        character = GameSession.SelectedCharacter ?? fallbackCharacter;
        axelScore = Mathf.Max(0, GameSession.GetScore(CharacterType.Axel));
        mikeScore = Mathf.Max(0, GameSession.GetScore(CharacterType.Mike));

        if (grantTestItemsIfEmpty && GameSession.GetItems(character).Count == 0 && testItems != null)
        {
            foreach (string tName in testItems)
            {
                if (!string.IsNullOrWhiteSpace(tName))
                    GameSession.AddItem(character, new ItemInfo(tName.Trim(), "Item de teste", null, null));
            }
        }

        SetupInvestigationCharacter();

        if (confirmSelectionButton != null)
        {
            confirmSelectionButton.onClick.RemoveAllListeners();
            confirmSelectionButton.onClick.AddListener(ConfirmSelectedItems);
        }

        if (silentButton != null)
        {
            silentButton.interactable = true;
            silentButton.onClick.RemoveAllListeners();
            silentButton.onClick.AddListener(StaySilent);
        }

        if (continueButton != null)
        {
            continueButton.onClick.RemoveAllListeners();
            continueButton.onClick.AddListener(OnContinueClicked);
        }

        if (menuButton != null)
        {
            menuButton.onClick.RemoveAllListeners();
            menuButton.onClick.AddListener(BackToMenu);
        }

        if (endingPanel != null)
            endingPanel.SetActive(false);

        RefreshStatsUI();
        ShowIntroduction();
    }

    private void SetupInvestigationCharacter()
    {
        if (characterInvestigationImage != null)
        {
            characterInvestigationImage.gameObject.SetActive(true);
            Sprite fallback = character == CharacterType.Mike ? mikeFallbackSprite : axelFallbackSprite;
            if (fallback != null)
                characterInvestigationImage.sprite = fallback;
        }

        if (characterInvestigationAnimator != null && characterInvestigationAnimator.runtimeAnimatorController != null)
        {
            string targetState = character == CharacterType.Mike
                ? mikeInvestigationStateName
                : axelInvestigationStateName;

            if (!string.IsNullOrWhiteSpace(targetState) &&
                characterInvestigationAnimator.HasState(0, Animator.StringToHash(targetState)))
            {
                characterInvestigationAnimator.Play(targetState, 0, 0f);
            }
        }
    }

    private void ShowIntroduction()
    {
        inIntroduction = true;
        answered = false;
        timerRunning = false;
        selectedItems.Clear();
        ClearItemButtons();

        string intro = $"Detective - \"Alright {character}, I think we both know why you're here, so, let's skip the small talk.\"";
        SetQuestionText(intro, type: true, startTimerAfter: false);
        SetReply("", type: false);

        if (timerBar != null)
            timerBar.gameObject.SetActive(false);

        if (confirmSelectionButton != null)
        {
            confirmSelectionButton.gameObject.SetActive(false);
            confirmSelectionButton.interactable = false;
        }

        if (silentButton != null)
        {
            silentButton.gameObject.SetActive(false);
            silentButton.interactable = false;
        }

        SetContinueVisible(true);
    }

    private void Update()
    {
        if (endingShown) return;

        if (waitingForPartner)
        {
            SetContinueVisible(false);

            InterrogationNetworkSync sync = InterrogationNetworkSync.Instance;
            if (!sentFinishedNotify && sync != null && sync.IsSpawned)
            {
                sentFinishedNotify = true;
                InterrogationNetworkSync.NotifyFinished(axelScore, mikeScore, autoGuiltyByStrikes || strikes >= MaxStrikes);
            }

            bool partnerDone = sync != null && sync.PartnerFinished;
            bool networkInactive = NetworkManager.Singleton == null
                || !NetworkManager.Singleton.IsListening
                || sync == null;

            if (partnerDone || networkInactive)
            {
                waitingForPartner = false;
                if (InterrogationNetworkSync.IsOnline)
                    InterrogationNetworkSync.NotifyShowEnding();
                else
                    ShowEnding();
            }

            return;
        }

        if (inIntroduction || !timerRunning || answered) return;

        timeLeft -= Time.deltaTime;
        if (timerBar != null)
            timerBar.value = Mathf.Clamp01(timeLeft / Mathf.Max(0.01f, secondsPerQuestion));

        if (timeLeft <= 0f)
            StaySilent();
    }

    private string CurrentQuestionText
    {
        get
        {
            if (inAndWhatElseLoop)
                return Questions[Questions.Length - 1];

            int safeIndex = Mathf.Clamp(questionIndex, 0, Questions.Length - 2);
            return Questions[safeIndex];
        }
    }

    private void ShowQuestion()
    {
        inIntroduction = false;
        answered = false;
        timerRunning = false;
        timeLeft = secondsPerQuestion;
        selectedItems.Clear();
        ClearItemButtons();

        SetReply("", type: false);
        BuildPlayerItemChoices();
        RefreshStatsUI();

        if (confirmSelectionButton != null)
        {
            confirmSelectionButton.gameObject.SetActive(false);
            confirmSelectionButton.interactable = false;
        }

        if (silentButton != null)
        {
            silentButton.gameObject.SetActive(true);
            silentButton.interactable = true;
        }

        if (timerBar != null)
        {
            timerBar.gameObject.SetActive(secondsPerQuestion > 0f);
            timerBar.value = 1f;
        }

        SetContinueVisible(false);
        SetQuestionText(CurrentQuestionText, type: true, startTimerAfter: true);
    }

    private void StartQuestionTimer()
    {
        if (inIntroduction || answered || waitingForPartner || endingShown) return;

        if (secondsPerQuestion > 0f)
        {
            timeLeft = secondsPerQuestion;
            timerRunning = true;
            if (timerBar != null)
            {
                timerBar.gameObject.SetActive(true);
                timerBar.value = 1f;
            }
        }
        else
        {
            timerRunning = false;
            if (timerBar != null)
                timerBar.gameObject.SetActive(false);
        }
    }

    private void SetQuestionText(string text, bool type, bool startTimerAfter)
    {
        if (questionText == null)
        {
            if (startTimerAfter)
                StartQuestionTimer();
            return;
        }

        if (questionTypingRoutine != null)
        {
            StopCoroutine(questionTypingRoutine);
            questionTypingRoutine = null;
        }

        if (!type || typewriterSpeed <= 0f || string.IsNullOrEmpty(text))
        {
            questionText.text = text;
            if (startTimerAfter)
                StartQuestionTimer();
            return;
        }

        questionTypingRoutine = StartCoroutine(TypeTextRoutine(
            questionText,
            text,
            isReply: false,
            onComplete: startTimerAfter ? StartQuestionTimer : null));
    }

    private void SetReply(string text, bool type)
    {
        if (replyText == null) return;

        if (replyTypingRoutine != null)
        {
            StopCoroutine(replyTypingRoutine);
            replyTypingRoutine = null;
        }

        if (!type || typewriterSpeed <= 0f || string.IsNullOrEmpty(text))
        {
            replyText.text = text;
            return;
        }

        replyTypingRoutine = StartCoroutine(TypeTextRoutine(replyText, text, isReply: true, onComplete: null));
    }

    private IEnumerator TypeTextRoutine(TMP_Text target, string fullText, bool isReply, Action onComplete)
    {
        target.text = "";
        float delay = 1f / Mathf.Max(1f, typewriterSpeed);

        for (int i = 0; i < fullText.Length; i++)
        {
            target.text += fullText[i];
            yield return new WaitForSeconds(delay);
        }

        if (isReply) replyTypingRoutine = null;
        else questionTypingRoutine = null;

        onComplete?.Invoke();
    }

    private void BuildPlayerItemChoices()
    {
        if (itemListParent == null || itemChoiceButtonPrefab == null) return;

        IReadOnlyList<ItemInfo> owned = GameSession.GetItems(character);
        foreach (ItemInfo info in owned)
        {
            if (info == null || string.IsNullOrWhiteSpace(info.name)) continue;

            string itemName = info.name.Trim();
            bool isFlowers = string.Equals(itemName, BurntFlowersName, StringComparison.OrdinalIgnoreCase);

            if (!isFlowers && usedOnceItems.Contains(itemName))
                continue;

            Button btn = Instantiate(itemChoiceButtonPrefab, itemListParent);
            TMP_Text label = btn.GetComponentInChildren<TMP_Text>();
            if (label != null) label.text = itemName;

            Image iconImg = btn.GetComponentInChildren<Image>();
            if (iconImg != null && info.icon != null && iconImg.gameObject != btn.gameObject)
                iconImg.sprite = info.icon;

            btn.onClick.AddListener(() => OnItemButtonClicked(itemName));
            spawnedItemButtons.Add(btn);
        }
    }

    private void OnItemButtonClicked(string itemName)
    {
        if (!CanAcceptInput) return;

        if (!AllowMultipleSelection)
        {
            if (selectedItems.Contains(itemName))
                selectedItems.Clear();
            else
            {
                selectedItems.Clear();
                selectedItems.Add(itemName);
            }
        }
        else
        {
            if (selectedItems.Contains(itemName))
                selectedItems.Remove(itemName);
            else
                selectedItems.Add(itemName);
        }

        UpdateItemButtonsVisual();

        bool hasSelection = selectedItems.Count > 0;
        if (confirmSelectionButton != null)
        {
            confirmSelectionButton.gameObject.SetActive(hasSelection);
            confirmSelectionButton.interactable = hasSelection;
        }
    }

    private void UpdateItemButtonsVisual()
    {
        foreach (Button btn in spawnedItemButtons)
        {
            if (btn == null || btn.targetGraphic == null) continue;
            TMP_Text label = btn.GetComponentInChildren<TMP_Text>();
            if (label == null) continue;

            bool isSelected = selectedItems.Contains(label.text);
            btn.targetGraphic.color = isSelected
                ? new Color(0.75f, 0.9f, 1f, 1f)
                : Color.white;
        }
    }

    public void ConfirmSelectedItems()
    {
        if (!CanAcceptInput || selectedItems.Count == 0) return;
        PresentItems(selectedItems.ToArray());
    }

    public void PresentItem(string itemName)
    {
        if (!CanAcceptInput || string.IsNullOrWhiteSpace(itemName)) return;
        PresentItems(new[] { itemName.Trim() });
    }

    public void PresentItems(IEnumerable<string> itemsToPresent)
    {
        if (!CanAcceptInput || itemsToPresent == null) return;

        List<string> validItems = new List<string>();
        foreach (string raw in itemsToPresent)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string name = raw.Trim();

            if (!GameSession.HasItem(character, name)) continue;

            bool isFlowers = string.Equals(name, BurntFlowersName, StringComparison.OrdinalIgnoreCase);
            if (!isFlowers && usedOnceItems.Contains(name)) continue;

            validItems.Add(name);
        }

        if (validItems.Count == 0) return;

        answered = true;
        timerRunning = false;

        if (questionTypingRoutine != null)
        {
            StopCoroutine(questionTypingRoutine);
            questionTypingRoutine = null;
            if (questionText != null) questionText.text = CurrentQuestionText;
        }

        int roundStrikes = 0;
        bool anyCorrect = false;
        bool anyWrongOrPunishable = false;

        foreach (string itemName in validItems)
        {
            bool isFlowers = string.Equals(itemName, BurntFlowersName, StringComparison.OrdinalIgnoreCase);

            if (isFlowers)
            {
                burntFlowerUses++;
                RemoveOneItemFromSession(character, itemName);

                if (burntFlowerUses >= 2)
                {
                    roundStrikes = 1;
                    anyWrongOrPunishable = true;
                }
                continue;
            }

            usedOnceItems.Add(itemName);
            EvaluateItemForCurrentQuestion(itemName, ref roundStrikes, ref anyCorrect, ref anyWrongOrPunishable);
        }

        if (roundStrikes > 0)
            strikes = Mathf.Min(MaxStrikes, strikes + Mathf.Min(1, roundStrikes));

        string chosenReply;
        if (roundStrikes > 0 || (!anyCorrect && anyWrongOrPunishable))
            chosenReply = PickRandom(PunishableReplies);
        else if (anyCorrect)
            chosenReply = PickRandom(CorrectReplies);
        else
            chosenReply = PickRandom(IncorrectReplies);

        SetReply($"Detective: {chosenReply}", type: true);
        RefreshStatsUI();
        DisableQuestionControls();

        if (strikes >= MaxStrikes)
        {
            autoGuiltyByStrikes = true;
            SetContinueVisible(true);
            return;
        }

        if (inAndWhatElseLoop)
            finishedQuestions = true;
        else if (questionIndex >= 4)
            inAndWhatElseLoop = true;

        SetContinueVisible(true);
    }

    private void EvaluateItemForCurrentQuestion(
        string itemName,
        ref int roundStrikes,
        ref bool anyCorrect,
        ref bool anyWrongOrPunishable)
    {
        int activeQuestion = inAndWhatElseLoop ? 4 : questionIndex;
        CharacterType other = character == CharacterType.Mike ? CharacterType.Axel : CharacterType.Mike;

        switch (activeQuestion)
        {
            case 0:
                if (IsSame(itemName, "Family Photo (Mike & Parent/s)") && character == CharacterType.Mike)
                {
                    AddScore(CharacterType.Mike, 5, itemName);
                    anyCorrect = true;
                }
                else if (IsSame(itemName, "Family Photo (Axel & Parent/s)") && character == CharacterType.Axel)
                {
                    AddScore(CharacterType.Axel, 5, itemName);
                    anyCorrect = true;
                }
                else if (IsSame(itemName, "Dad's Rope"))
                {
                    AddScore(character, 2, itemName);
                    anyCorrect = true;
                }
                else if (IsSame(itemName, "Familiar Photo (Mike & Knox)") || IsSame(itemName, "Family Photo (Mike & Knox)"))
                {
                    AddScore(character, -2, itemName);
                    anyWrongOrPunishable = true;
                }
                else
                {
                    AddScore(character, -1, itemName);
                    roundStrikes = 1;
                    anyWrongOrPunishable = true;
                }
                break;

            case 1:
                if (IsSame(itemName, "Party Invite"))
                {
                    AddScore(character, 5, itemName);
                    anyCorrect = true;
                }
                else
                {
                    AddScore(character, -1, itemName);
                    anyWrongOrPunishable = true;
                }
                break;

            case 2:
                if (character == CharacterType.Mike)
                {
                    if (IsSame(itemName, "Hand Sanitizer") || IsCigarPack(itemName))
                    {
                        AddScore(CharacterType.Mike, 2, itemName);
                        AddScore(CharacterType.Axel, -2, itemName);
                        anyCorrect = true;
                    }
                    else if (IsSame(itemName, "Gasoline Canister")
                        || IsSame(itemName, "Mike's Lighter")
                        || IsSame(itemName, "Mike's Diary")
                        || IsSame(itemName, "Mike's Laptop"))
                    {
                        AddScore(CharacterType.Mike, -2, itemName);
                        roundStrikes = 1;
                        anyWrongOrPunishable = true;
                    }
                    else
                    {
                        AddScore(CharacterType.Mike, -1, itemName);
                        anyWrongOrPunishable = true;
                    }
                }
                else
                {
                    if (IsSame(itemName, "Gasoline Canister") || IsSame(itemName, "Mike's Lighter"))
                    {
                        AddScore(CharacterType.Axel, 2, itemName);
                        AddScore(CharacterType.Mike, -2, itemName);
                        anyCorrect = true;
                    }
                    else if (IsSame(itemName, "Mike's Diary") || IsSame(itemName, "Mike's Laptop"))
                    {
                        AddScore(CharacterType.Axel, 2, itemName);
                        AddScore(CharacterType.Mike, -2, itemName);
                        anyCorrect = true;
                    }
                    else if (IsSame(itemName, "Hand Sanitizer") || IsCigarPack(itemName))
                    {
                        AddScore(CharacterType.Axel, -2, itemName);
                        roundStrikes = 1;
                        anyWrongOrPunishable = true;
                    }
                    else
                    {
                        AddScore(CharacterType.Axel, -1, itemName);
                        anyWrongOrPunishable = true;
                    }
                }
                break;

            case 3:
                if (IsAntidepressants(itemName) || IsCigarPack(itemName))
                {
                    AddScore(character, 2, itemName);
                    anyCorrect = true;
                }
                else if (IsSame(itemName, "Mike's Medical Document (Copy)") && character == CharacterType.Mike)
                {
                    AddScore(CharacterType.Mike, 2, itemName);
                    anyCorrect = true;
                }
                else
                {
                    AddScore(character, -1, itemName);
                    anyWrongOrPunishable = true;
                }
                break;

            default:
                if (character == CharacterType.Mike)
                {
                    if (IsSame(itemName, "Axel's Laptop")
                        || IsSame(itemName, "Axel's Diary")
                        || IsSame(itemName, "Dirty Shovel")
                        || IsSame(itemName, "Knox's Obituary"))
                    {
                        AddScore(CharacterType.Mike, 2, itemName);
                        AddScore(other, -1, itemName);
                        anyCorrect = true;
                    }
                    else
                    {
                        AddScore(CharacterType.Mike, -1, itemName);
                        anyWrongOrPunishable = true;
                    }
                }
                else
                {
                    if (IsSame(itemName, "Torn Photos of Axel") || IsSame(itemName, "Mike's Drawings"))
                    {
                        AddScore(CharacterType.Axel, 2, itemName);
                        AddScore(other, -1, itemName);
                        anyCorrect = true;
                    }
                    else
                    {
                        AddScore(CharacterType.Axel, -1, itemName);
                        anyWrongOrPunishable = true;
                    }
                }
                break;
        }
    }

    public void StaySilent()
    {
        if (!CanAcceptInput) return;

        answered = true;
        timerRunning = false;

        if (questionTypingRoutine != null)
        {
            StopCoroutine(questionTypingRoutine);
            questionTypingRoutine = null;
            if (questionText != null) questionText.text = CurrentQuestionText;
        }

        SetReply($"Detective: {PickRandom(IncorrectReplies)}", type: true);
        RefreshStatsUI();
        DisableQuestionControls();

        if (inAndWhatElseLoop)
            finishedQuestions = true;
        else if (questionIndex >= 4)
            inAndWhatElseLoop = true;

        SetContinueVisible(true);
    }

    private void AddScore(CharacterType target, int delta, string itemName)
    {
        if (!string.IsNullOrWhiteSpace(itemName))
        {
            int axelDelta = target == CharacterType.Axel ? delta : 0;
            int mikeDelta = target == CharacterType.Mike ? delta : 0;
            GameSession.SetItemPoints(itemName, axelDelta, mikeDelta);
            GameSession.AwardPoints(itemName);
        }

        if (target == CharacterType.Axel)
            axelScore = Mathf.Max(0, axelScore + delta);
        else
            mikeScore = Mathf.Max(0, mikeScore + delta);
    }

    private static void RemoveOneItemFromSession(CharacterType owner, string itemName)
    {
        IReadOnlyList<ItemInfo> list = GameSession.GetItems(owner);
        if (list is IList<ItemInfo> mutableList)
        {
            for (int i = mutableList.Count - 1; i >= 0; i--)
            {
                if (mutableList[i] != null && string.Equals(mutableList[i].name, itemName, StringComparison.OrdinalIgnoreCase))
                {
                    mutableList.RemoveAt(i);
                    break;
                }
            }
        }
    }

    private void OnContinueClicked()
    {
        if (endingShown || waitingForPartner) return;

        if (inIntroduction)
        {
            questionIndex = 0;
            ShowQuestion();
            return;
        }

        if (autoGuiltyByStrikes)
        {
            ShowEnding();
            return;
        }

        if (!finishedQuestions)
        {
            if (!inAndWhatElseLoop)
            {
                questionIndex++;
                if (questionIndex >= 4)
                    questionIndex = 4;
            }

            ShowQuestion();
            return;
        }

        EnterWaitingForPartnerState();
    }

    private void EnterWaitingForPartnerState()
    {
        if (waitingForPartner) return;

        waitingForPartner = true;
        timerRunning = false;
        ClearItemButtons();

        if (timerBar != null) timerBar.gameObject.SetActive(false);
        if (confirmSelectionButton != null) confirmSelectionButton.gameObject.SetActive(false);
        if (silentButton != null) silentButton.gameObject.SetActive(false);
        SetQuestionText(waitingMessage, type: false, startTimerAfter: false);
        SetReply("", type: false);
        SetContinueVisible(false);

        InterrogationNetworkSync sync = InterrogationNetworkSync.Instance;
        if (sync != null && sync.IsSpawned)
        {
            sentFinishedNotify = true;
            InterrogationNetworkSync.NotifyFinished(axelScore, mikeScore, autoGuiltyByStrikes || strikes >= MaxStrikes);

            if (sync.PartnerFinished)
            {
                waitingForPartner = false;
                if (InterrogationNetworkSync.IsOnline)
                    InterrogationNetworkSync.NotifyShowEnding();
                else
                    ShowEnding();
            }
        }
        else
        {
            ShowEnding();
        }
    }

    public void TriggerEndingFromNetwork()
    {
        ShowEnding();
    }

    private void ShowEnding()
    {
        if (endingShown) return;
        endingShown = true;

        timerRunning = false;
        if (timerBar != null) timerBar.gameObject.SetActive(false);
        if (confirmSelectionButton != null) confirmSelectionButton.gameObject.SetActive(false);
        if (silentButton != null) silentButton.gameObject.SetActive(false);
        SetContinueVisible(false);
        SetReply("", type: false);

        InterrogationNetworkSync sync = InterrogationNetworkSync.Instance;

        int finalAxel;
        int finalMike;

        if (sync != null && sync.PartnerFinished)
        {
            finalAxel = Mathf.Max(axelScore, sync.PartnerAxelScore);
            finalMike = Mathf.Max(mikeScore, sync.PartnerMikeScore);
        }
        else
        {
            finalAxel = Mathf.Max(0, axelScore);
            finalMike = Mathf.Max(0, mikeScore);
        }

        bool axelGuiltyByStrikes =
            (character == CharacterType.Axel && (autoGuiltyByStrikes || strikes >= MaxStrikes)) ||
            (character == CharacterType.Mike && sync != null && sync.PartnerGuiltyByStrikes);

        bool mikeGuiltyByStrikes =
            (character == CharacterType.Mike && (autoGuiltyByStrikes || strikes >= MaxStrikes)) ||
            (character == CharacterType.Axel && sync != null && sync.PartnerGuiltyByStrikes);

        GameOutcome outcome;

        if (axelGuiltyByStrikes && mikeGuiltyByStrikes)
        {
            outcome = GameOutcome.BothJailed;
        }
        else if (axelGuiltyByStrikes)
        {
            outcome = GameOutcome.MikeWins;
        }
        else if (mikeGuiltyByStrikes)
        {
            outcome = GameOutcome.AxelWins;
        }
        else if (finalMike == finalAxel)
        {
            outcome = GameOutcome.BothJailed;
        }
        else if (finalMike > finalAxel)
        {
            outcome = GameOutcome.MikeWins;
        }
        else
        {
            outcome = GameOutcome.AxelWins;
        }

        InterrogationEnding chosenEnding = outcome switch
        {
            GameOutcome.MikeWins => mikeWinsEnding,
            GameOutcome.AxelWins => axelWinsEnding,
            _ => bothJailedEnding
        };

        if (endingPanel != null)
            endingPanel.SetActive(true);

        if (endingTitleText != null)
            endingTitleText.text = chosenEnding != null && !string.IsNullOrWhiteSpace(chosenEnding.title)
                ? chosenEnding.title
                : outcome.ToString();

        if (endingBodyText != null)
            endingBodyText.text = chosenEnding != null
                ? chosenEnding.text
                : $"Axel: {finalAxel} | Mike: {finalMike}";
    }

    private void DisableQuestionControls()
    {
        ClearItemButtons();

        if (confirmSelectionButton != null)
        {
            confirmSelectionButton.gameObject.SetActive(false);
            confirmSelectionButton.interactable = false;
        }

        if (silentButton != null)
        {
            silentButton.gameObject.SetActive(false);
            silentButton.interactable = false;
        }

        if (timerBar != null)
            timerBar.gameObject.SetActive(false);
    }

    private void SetContinueVisible(bool visible)
    {
        if (continueButton == null) return;
        continueButton.gameObject.SetActive(visible);
        continueButton.interactable = visible;
    }

    private void ClearItemButtons()
    {
        foreach (Button btn in spawnedItemButtons)
        {
            if (btn != null)
                Destroy(btn.gameObject);
        }
        spawnedItemButtons.Clear();
    }

    private void RefreshStatsUI()
    {
        int myScore = character == CharacterType.Mike ? mikeScore : axelScore;
        if (progressText != null)
            progressText.text = string.Format(pointsFormat, myScore);

        if (strikesText != null)
            strikesText.text = string.Format(strikesFormat, strikes);
    }

    private void BackToMenu()
    {
        Time.timeScale = 1f;
        if (!string.IsNullOrWhiteSpace(menuSceneName))
            SceneManager.LoadScene(menuSceneName);
    }

    private static bool IsSame(string a, string b)
    {
        return string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAntidepressants(string name)
    {
        return IsSame(name, "Antidepressants") || IsSame(name, "Anti-Depressants");
    }

    private static bool IsCigarPack(string name)
    {
        return IsSame(name, "Cigar Pack") || IsSame(name, "Cigarette Pack");
    }

    private static string PickRandom(string[] options)
    {
        if (options == null || options.Length == 0) return "";
        return options[UnityEngine.Random.Range(0, options.Length)];
    }
}