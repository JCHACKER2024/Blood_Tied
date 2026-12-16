using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class ItemViewer : MonoBehaviour
{
    public static ItemViewer Instance { get; private set; }
    public static bool IsOpen { get; private set; }

    public static bool ChangedThisFrame => lastChangeFrame == Time.frameCount;
    private static int lastChangeFrame = -1;

    [Header("UI")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Image itemImage;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text descriptionText;

    [Header("Ações ao apanhar (ícones E e F)")]
    [Tooltip("Pai das duas linhas. Só aparece quando se está a apanhar um item no mundo.")]
    [SerializeField] private GameObject actionsRoot;
    [Tooltip("Linha com o ícone do E e o texto.")]
    [SerializeField] private GameObject keepRow;
    [SerializeField] private TMP_Text keepLabel;
    [Tooltip("Linha com o ícone do F e o texto.")]
    [SerializeField] private GameObject hideRow;
    [SerializeField] private TMP_Text hideLabel;
    [SerializeField] private string keepText = "Keep";
    [SerializeField] private string photoText = "Photo";
    [SerializeField] private string hideText = "Hide";

    [Header("Ícones das teclas")]
    [Tooltip("Componente Image (UI) dentro da linha do E. Tem de ser UI > Image, não Sprite Renderer.")]
    [SerializeField] private Image keepKeyImage;
    [Tooltip("Sprite da tecla E.")]
    [SerializeField] private Sprite keySpriteE;
    [Tooltip("Componente Image (UI) dentro da linha do F.")]
    [SerializeField] private Image hideKeyImage;
    [Tooltip("Sprite da tecla F.")]
    [SerializeField] private Sprite keySpriteF;

    [Header("Examinar")]
    [Tooltip("Ampliação usada nos itens sem frames extra (só ao ver um item do inventário).")]
    [SerializeField] private float zoomScale = 1.3f;

    private ItemInfo current;
    private int frameIndex;
    private bool zoomed;
    private bool warnedMissingIcons;

    private bool pickupMode;
    private bool currentIsPhoto;
    private bool canKeep;
    private bool canHide;
    private PlayerController actingPlayer;
    private Action onKeep;
    private Action onHide;

    private void Awake()
    {
        Instance = this;
        IsOpen = false;
        lastChangeFrame = -1;
    }

    private void Start()
    {
        if (panel != null) panel.SetActive(false);
        if (actionsRoot != null) actionsRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        IsOpen = false;
    }

    private void Update()
    {
        if (!IsOpen) return;

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.escapeKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
        {
            Close();
            return;
        }

        if (ChangedThisFrame) return;

        if (pickupMode)
        {
            if (canKeep && kb.eKey.wasPressedThisFrame)
            {
                TriggerKeepWithAnimation();
                return;
            }

            if (canHide && kb.fKey.wasPressedThisFrame)
            {
                Choose(onHide);
                return;
            }

            if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame)
                CycleFrame(1);
            else if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame)
                CycleFrame(-1);
        }
        else if (kb.eKey.wasPressedThisFrame)
        {
            Examine();
        }
    }

    // ---------- Abrir ----------

    public void Show(ItemInfo item)
    {
        if (item == null) return;

        pickupMode = false;
        currentIsPhoto = false;
        actingPlayer = null;
        onKeep = null;
        onHide = null;

        Open(item);

        if (actionsRoot != null) actionsRoot.SetActive(false);
    }

    public void ShowPickup(
        ItemInfo item,
        bool isPhoto,
        bool canKeepItem,
        bool canHideItem,
        Action keepAction,
        Action hideAction,
        PlayerController player = null)
    {
        if (item == null) return;

        pickupMode = true;
        currentIsPhoto = isPhoto;
        canKeep = canKeepItem;
        canHide = canHideItem;
        actingPlayer = player;
        onKeep = keepAction;
        onHide = hideAction;

        Open(item);

        if (actionsRoot != null) actionsRoot.SetActive(true);

        if (keepRow != null) keepRow.SetActive(canKeep);
        if (keepLabel != null) keepLabel.text = isPhoto ? photoText : keepText;

        if (hideRow != null) hideRow.SetActive(canHide);
        if (hideLabel != null) hideLabel.text = hideText;

        ApplyKeyIcon(keepKeyImage, keySpriteE, "Keep Key Image (E)");
        ApplyKeyIcon(hideKeyImage, keySpriteF, "Hide Key Image (F)");
    }

    private void TriggerKeepWithAnimation()
    {
        Action actionToRun = onKeep;
        bool isPhotoAction = currentIsPhoto;
        PlayerController playerToAnimate = actingPlayer;

        Close();

        if (GameAudioManager.Instance != null)
        {
            if (isPhotoAction)
                GameAudioManager.Instance.PlayTakePhoto();
            else
                GameAudioManager.Instance.PlayPickupItem();
        }

        if (playerToAnimate != null)
            playerToAnimate.PlayActionAnimation(isPhotoAction, actionToRun);
        else
            actionToRun?.Invoke();
    }

    private void ApplyKeyIcon(Image image, Sprite sprite, string fieldName)
    {
        if (image == null)
        {
            if (!warnedMissingIcons)
            {
                warnedMissingIcons = true;
                Debug.LogWarning($"ItemViewer: falta atribuir o campo '{fieldName}'. Tem de ser um UI > Image dentro do Canvas (um Sprite Renderer não aparece aqui).", this);
            }
            return;
        }

        if (sprite != null) image.sprite = sprite;

        image.gameObject.SetActive(true);
        image.enabled = image.sprite != null;
        image.color = Color.white;
        image.preserveAspect = true;
    }

    private void Open(ItemInfo item)
    {
        current = item;
        frameIndex = 0;
        zoomed = false;

        IsOpen = true;
        lastChangeFrame = Time.frameCount;

        if (panel != null) panel.SetActive(true);
        Refresh();
    }

    // ---------- Fechar ----------

    public void Close()
    {
        IsOpen = false;
        lastChangeFrame = Time.frameCount;

        current = null;
        pickupMode = false;
        currentIsPhoto = false;
        actingPlayer = null;
        onKeep = null;
        onHide = null;

        if (panel != null) panel.SetActive(false);
        if (actionsRoot != null) actionsRoot.SetActive(false);
    }

    private void Choose(Action action)
    {
        Close();
        action?.Invoke();
    }

    // ---------- Examinar ----------

    private void Examine()
    {
        if (current == null) return;

        if (current.FrameCount > 1)
            frameIndex = (frameIndex + 1) % current.FrameCount;
        else
            zoomed = !zoomed;

        Refresh();
    }

    private void CycleFrame(int direction)
    {
        if (current == null || current.FrameCount <= 1) return;

        frameIndex = (frameIndex + direction + current.FrameCount) % current.FrameCount;
        Refresh();
    }

    private void Refresh()
    {
        Sprite sprite = current.GetFrame(frameIndex);

        if (itemImage != null)
        {
            itemImage.sprite = sprite;
            itemImage.enabled = sprite != null;
            itemImage.rectTransform.localScale = zoomed ? Vector3.one * zoomScale : Vector3.one;
        }

        if (nameText != null) nameText.text = current.name;
        if (descriptionText != null) descriptionText.text = current.description;
    }
}