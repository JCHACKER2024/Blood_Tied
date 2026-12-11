using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class PickupItem : Interactable
{
    [Header("Sprites no Mapa")]
    [Tooltip("Opcional: SpriteRenderer do item. Se ficar vazio, procura neste objeto ou nos filhos.")]
    [SerializeField] private SpriteRenderer targetRenderer;
    [Tooltip("Sprite normal do item no mapa. Se ficar vazio, usa o que já está no SpriteRenderer.")]
    [SerializeField] private Sprite normalSprite;
    [Tooltip("Sprite quando o jogador está perto e pode interagir.")]
    [SerializeField] private Sprite highlightedSprite;

    [Header("Info do item")]
    [SerializeField] private string itemName = "Pista";

    [Tooltip("Descrição que fica guardada no inventário / câmara.")]
    [TextArea]
    [SerializeField] private string inventoryDescription;

    [Tooltip("Pensamento do Axel ao inspecionar no mapa (antes de apanhar).")]
    [TextArea]
    [FormerlySerializedAs("description")]
    [FormerlySerializedAs("axelDescription")]
    [SerializeField] private string axelThoughts;

    [Tooltip("Pensamento do Mike ao inspecionar no mapa (antes de apanhar).")]
    [TextArea]
    [FormerlySerializedAs("mikeDescription")]
    [SerializeField] private string mikeThoughts;

    [Header("Sprites por Personagem (Inventário e Vista Grande)")]
    [Tooltip("Imagem que o Axel vê e guarda no inventário (ex.: o objeto).")]
    [FormerlySerializedAs("icon")]
    [SerializeField] private Sprite axelIcon;
    [Tooltip("Imagem que o Mike vê e guarda no inventário (ex.: foto do objeto). Se ficar vazio, usa a do Axel.")]
    [SerializeField] private Sprite mikeIcon;
    [Tooltip("Frames extra ao examinar. Vazio = sem frames extra.")]
    [SerializeField] private Sprite[] examineFrames;

    [Header("Esconder")]
    [Tooltip("Tempo em segundos para esconder o item.")]
    [SerializeField] private float hideDuration = 5f;

    [Header("Detetar testemunha (mesma sala)")]
    [Tooltip("Distância em unidades na Unity para considerar que o parceiro está na mesma sala.")]
    [SerializeField] private float witnessRadius = 9f;

    [Header("UI de Progresso")]
    [SerializeField] private GameObject progressContainer;
    [SerializeField] private Slider progressSlider;

    private bool isBeingHidden;

    public string ItemName => itemName;

    private void Awake()
    {
        if (progressContainer != null)
            progressContainer.SetActive(false);

        if (targetRenderer == null)
            targetRenderer = GetComponentInChildren<SpriteRenderer>();

        if (targetRenderer != null && normalSprite == null)
            normalSprite = targetRenderer.sprite;
    }

    public override void SetHighlighted(bool highlighted, PlayerController player)
    {
        base.SetHighlighted(highlighted, player);

        if (targetRenderer == null) return;

        bool canShowHighlight = highlighted && highlightedSprite != null && CanInteract(player);
        targetRenderer.sprite = canShowHighlight ? highlightedSprite : normalSprite;
    }

    // Cria a info com os THOUGHTS para mostrar na inspeção antes de apanhar
    private ItemInfo CreateInspectInfo(CharacterType who)
    {
        string text = who == CharacterType.Mike ? mikeThoughts : axelThoughts;
        Sprite chosenIcon = (who == CharacterType.Mike && mikeIcon != null) ? mikeIcon : axelIcon;
        return new ItemInfo(itemName, text, chosenIcon, examineFrames);
    }

    // Cria a info com a DESCRIPTION para guardar no inventário
    private ItemInfo CreateInventoryInfo(CharacterType who)
    {
        // Se te esqueceres de preencher a inventoryDescription num item, usa os thoughts como fallback
        string text = !string.IsNullOrWhiteSpace(inventoryDescription)
            ? inventoryDescription
            : (who == CharacterType.Mike ? mikeThoughts : axelThoughts);

        Sprite chosenIcon = (who == CharacterType.Mike && mikeIcon != null) ? mikeIcon : axelIcon;
        return new ItemInfo(itemName, text, chosenIcon, examineFrames);
    }

    public override string GetInteractPrompt(PlayerController player)
    {
        return string.Empty;
    }

    public override string GetSecondaryInteractPrompt(PlayerController player)
    {
        return string.Empty;
    }

    private bool CanKeep(PlayerController player)
    {
        return Inventory.Instance == null || !Inventory.Instance.Has(player.Character, itemName);
    }

    private bool CanHide()
    {
        return !GameSession.IsHidden(itemName) && !GameSession.HasBeenProcessed(itemName);
    }

    public override bool CanInteract(PlayerController player)
    {
        if (player == null || isBeingHidden) return false;
        return CanKeep(player) || CanHide();
    }

    public override void Interact(PlayerController player)
    {
        if (!CanInteract(player)) return;

        if (ItemViewer.Instance == null)
        {
            Debug.LogWarning("PickupItem: não há ItemViewer na cena.", this);
            return;
        }

        CharacterType who = player.Character;

        // Mostra os Thoughts ao inspecionar no mapa
        ItemViewer.Instance.ShowPickup(
            CreateInspectInfo(who),
            who == CharacterType.Mike,
            CanKeep(player),
            CanHide(),
            () => Keep(player),
            () => TryHide(player));
    }

    private void Keep(PlayerController player)
    {
        if (this == null || !gameObject.activeInHierarchy) return;
        if (!CanKeep(player)) return;

        if (Inventory.Instance == null)
        {
            Debug.LogWarning("PickupItem: não há Inventory na cena.", this);
            return;
        }

        // Guarda a Description no inventário
        Inventory.Instance.Add(player.Character, CreateInventoryInfo(player.Character));
        GameSession.RegisterCollected(itemName);

        bool removed = player.Character == CharacterType.Axel;

        ItemNetworkSync.NotifyCollected(itemName, removed);

        if (removed)
        {
            Destroy(gameObject);
        }
        else if (targetRenderer != null && !CanInteract(player))
        {
            targetRenderer.sprite = normalSprite;
        }
    }

    // Escolha "Hide"
    private void TryHide(PlayerController player)
    {
        if (this == null || !gameObject.activeInHierarchy) return;
        if (isBeingHidden || !CanHide()) return;

        StartHideProcess(player);
    }

    private void StartHideProcess(PlayerController player)
    {
        if (IsPartnerNearby(player.Character))
        {
            CaughtInTheAct(player.Character);
            return;
        }

        StartCoroutine(HideRoutine(player));
    }

    private IEnumerator HideRoutine(PlayerController player)
    {
        isBeingHidden = true;
        if (targetRenderer != null) targetRenderer.sprite = normalSprite;

        Vector3 startPos = player.transform.position;
        float elapsed = 0f;

        bool showUI = player.IsControlled;

        if (showUI && progressContainer != null)
        {
            progressContainer.SetActive(true);
            if (progressSlider != null) progressSlider.value = 1f;
        }

        while (elapsed < hideDuration)
        {
            if (IsPartnerNearby(player.Character))
            {
                CancelHide(caught: true, hider: player.Character);
                yield break;
            }

            if (Vector2.Distance(startPos, player.transform.position) > 0.25f)
            {
                CancelHide(caught: false, hider: player.Character);
                yield break;
            }

            elapsed += Time.deltaTime;

            if (showUI && progressSlider != null)
                progressSlider.value = 1f - Mathf.Clamp01(elapsed / hideDuration);

            yield return null;
        }

        FinishHide(player.Character);
    }

    private bool IsPartnerNearby(CharacterType hider)
    {
        PlayerController[] foundPlayers = FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude);
        foreach (PlayerController p in foundPlayers)
        {
            if (p != null && p.Character != hider)
            {
                if (Vector2.Distance(transform.position, p.transform.position) <= witnessRadius)
                    return true;
            }
        }
        return false;
    }

    private void CancelHide(bool caught, CharacterType hider)
    {
        isBeingHidden = false;
        if (progressContainer != null) progressContainer.SetActive(false);

        if (caught)
        {
            CaughtInTheAct(hider);
        }
        else
        {
            Debug.Log($"[Co-op] {hider} interrompeu a ação de esconder {itemName}.");
        }
    }

    private void CaughtInTheAct(CharacterType hider)
    {
        GameSession.HideItem(itemName, hider);
        GameSession.ExposeItem(itemName);
        gameObject.SetActive(true);

        ItemNetworkSync.NotifyHidden(itemName, hider, true);

        Debug.Log($"[Co-op] {hider} foi apanhado em flagrante pelo parceiro a tentar esconder {itemName}!");
    }

    private void FinishHide(CharacterType hider)
    {
        isBeingHidden = false;
        if (progressContainer != null) progressContainer.SetActive(false);

        GameSession.HideItem(itemName, hider);

        ItemNetworkSync.NotifyHidden(itemName, hider, false);

        gameObject.SetActive(false);
        Debug.Log($"[Co-op] {hider} escondeu {itemName} com sucesso!");
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, witnessRadius);
    }
}