using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public class GamepadLogitechSupport : MonoBehaviour
{
    [Header("Configuração")]
    [Tooltip("Se ativo, seleciona automaticamente o primeiro botão visível em menus/interrogatório quando nada está selecionado.")]
    [SerializeField] private bool autoSelectUIButtons = true;

    [Tooltip("Deadzone do analógico esquerdo para evitar drift.")]
    [SerializeField][Range(0.05f, 0.6f)] private float stickDeadzone = 0.25f;

    private static readonly FieldInfo MoveInputField =
        typeof(PlayerController).GetField("moveInput", BindingFlags.NonPublic | BindingFlags.Instance);

    private static readonly FieldInfo FacingLeftField =
        typeof(PlayerController).GetField("facingLeft", BindingFlags.NonPublic | BindingFlags.Instance);

    private static readonly MethodInfo UpdateFacingMethod =
        typeof(PlayerController).GetMethod("UpdateFacingDirection", BindingFlags.NonPublic | BindingFlags.Instance);

    private static readonly MethodInfo UpdateAnimMethod =
        typeof(PlayerController).GetMethod("UpdateAnimation", BindingFlags.NonPublic | BindingFlags.Instance);

    private static readonly MethodInfo CanAcceptInputProp =
        typeof(InterrogationManager).GetProperty("CanAcceptInput", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();

    private static readonly MethodInfo ConfirmItemsMethod =
        typeof(InterrogationManager).GetMethod("ConfirmSelectedItems", BindingFlags.Public | BindingFlags.Instance);

    private static readonly MethodInfo StaySilentMethod =
        typeof(InterrogationManager).GetMethod("StaySilent", BindingFlags.Public | BindingFlags.Instance);

    private readonly List<PlayerController> playersCache = new List<PlayerController>();
    private float nextPlayerScanTime;
    private GameObject lastAutoSelected;

    private void Awake()
    {
        EnsureInputSystemUIModule();
    }

    private void Update()
    {
        Gamepad pad = Gamepad.current;
        if (pad == null) return;

        bool southPressed = pad.buttonSouth.wasPressedThisFrame; // A (Xbox) / X (PlayStation) -> E / Confirmar
        bool westPressed = pad.buttonWest.wasPressedThisFrame;   // X (Xbox) / Quadrado -> F / Ação secundária
        bool northPressed = pad.buttonNorth.wasPressedThisFrame; // Y (Xbox) / Triângulo -> I (Inventário)
        bool eastPressed = pad.buttonEast.wasPressedThisFrame;   // B (Xbox) / Círculo -> Fechar / Voltar

        HandleInventoryAndViewer(northPressed, eastPressed, southPressed, westPressed, pad);
        HandleGameplayMovementAndInteract(pad, southPressed, westPressed);
        HandleInterrogationShortcuts(southPressed, westPressed, eastPressed);

        if (autoSelectUIButtons)
            HandleAutoUISelection();
    }

    private void EnsureInputSystemUIModule()
    {
        EventSystem es = EventSystem.current;
        if (es == null) return;

        if (es.GetComponent<InputSystemUIInputModule>() == null)
        {
            StandaloneInputModule legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null)
                Destroy(legacy);

            es.gameObject.AddComponent<InputSystemUIInputModule>();
        }
    }

    private void HandleInventoryAndViewer(bool northPressed, bool eastPressed, bool southPressed, bool westPressed, Gamepad pad)
    {
        InventoryUI invUI = FindAnyObjectByType<InventoryUI>();
        ItemViewer viewer = ItemViewer.Instance;

        if (viewer != null && ItemViewer.IsOpen && !ItemViewer.ChangedThisFrame)
        {
            if (eastPressed)
            {
                viewer.Close();
                return;
            }

            if (southPressed)
            {
                // No ItemViewer: em modo pickup confirma keep/photo (se disponível), no inventário examina
                bool pickupMode = GetPrivateBool(viewer, "pickupMode");
                bool canKeep = GetPrivateBool(viewer, "canKeep");

                if (pickupMode)
                {
                    if (canKeep)
                        InvokePrivate(viewer, "TriggerKeepWithAnimation");
                }
                else
                {
                    InvokePrivate(viewer, "Examine");
                }
                return;
            }

            if (westPressed)
            {
                bool pickupMode = GetPrivateBool(viewer, "pickupMode");
                bool canHide = GetPrivateBool(viewer, "canHide");
                if (pickupMode && canHide)
                {
                    object onHide = GetPrivateField(viewer, "onHide");
                    if (onHide is System.Action act)
                        InvokePrivate(viewer, "Choose", act);
                }
                return;
            }

            if (pad.dpad.right.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame)
                InvokePrivate(viewer, "CycleFrame", 1);
            else if (pad.dpad.left.wasPressedThisFrame || pad.leftStick.left.wasPressedThisFrame)
                InvokePrivate(viewer, "CycleFrame", -1);

            return;
        }

        if (invUI != null)
        {
            if (northPressed && !ItemViewer.ChangedThisFrame && !CameraInventoryUI.ChangedThisFrame)
            {
                bool isOpen = InventoryUI.IsOpen && !ItemViewer.IsOpen && !CameraInventoryUI.IsOpen;
                if (isOpen)
                {
                    invUI.Close();
                }
                else if (!ScreenFader.Busy && TryGetControlledCharacter(out CharacterType c))
                {
                    CameraInventoryUI camUI = GetPrivateField(invUI, "cameraUI") as CameraInventoryUI;
                    if (c == CharacterType.Mike && camUI != null)
                        camUI.Open(null);
                    else
                        invUI.Open(c, null);
                }
                return;
            }

            bool isInvOpen = InventoryUI.IsOpen && !ItemViewer.IsOpen && !CameraInventoryUI.IsOpen;
            if (isInvOpen)
            {
                if (eastPressed)
                {
                    invUI.Close();
                    return;
                }

                if (southPressed && viewer != null)
                {
                    object selectedItem = GetPrivateField(invUI, "selected");
                    if (selectedItem != null)
                        viewer.Show((ItemInfo)selectedItem);
                }
            }
        }
    }

    private void HandleGameplayMovementAndInteract(Gamepad pad, bool southPressed, bool westPressed)
    {
        RefreshPlayersIfNeeded();

        foreach (PlayerController p in playersCache)
        {
            if (p == null || !p.IsControlled || ScreenFader.Busy) continue;

            Vector2 stick = pad.leftStick.ReadValue();
            Vector2 dpad = pad.dpad.ReadValue();
            Vector2 combined = stick.magnitude >= stickDeadzone ? stick : dpad;

            if (combined.sqrMagnitude > 0.001f && MoveInputField != null)
            {
                Vector2 norm = combined.normalized;
                MoveInputField.SetValue(p, norm);

                if (Mathf.Abs(norm.x) >= 0.01f && FacingLeftField != null)
                    FacingLeftField.SetValue(p, norm.x < 0f);

                UpdateFacingMethod?.Invoke(p, null);
                UpdateAnimMethod?.Invoke(p, null);
            }

            if (southPressed || westPressed)
            {
                PlayerInteractor interactor = p.GetComponent<PlayerInteractor>();
                if (interactor != null)
                {
                    Interactable current = GetPrivateField(interactor, "current") as Interactable;
                    if (current != null)
                    {
                        if (southPressed && current.CanInteract(p))
                            current.Interact(p);
                        else if (westPressed && current.CanSecondaryInteract(p))
                            current.SecondaryInteract(p);
                    }
                }
            }
        }
    }

    private void HandleInterrogationShortcuts(bool southPressed, bool westPressed, bool eastPressed)
    {
        InterrogationManager manager = FindAnyObjectByType<InterrogationManager>();
        if (manager == null) return;

        bool canAccept = CanAcceptInputProp != null && (bool)CanAcceptInputProp.Invoke(manager, null);
        if (!canAccept) return;

        if (westPressed)
        {
            Button confirmBtn = GetPrivateField(manager, "confirmSelectionButton") as Button;
            if (confirmBtn != null && confirmBtn.gameObject.activeInHierarchy && confirmBtn.interactable)
                ConfirmItemsMethod?.Invoke(manager, null);
        }
        else if (eastPressed)
        {
            Button silentBtn = GetPrivateField(manager, "silentButton") as Button;
            if (silentBtn != null && silentBtn.gameObject.activeInHierarchy && silentBtn.interactable)
                StaySilentMethod?.Invoke(manager, null);
        }
    }

    private void HandleAutoUISelection()
    {
        EventSystem es = EventSystem.current;
        if (es == null) return;

        GameObject current = es.currentSelectedGameObject;
        if (current != null && current.activeInHierarchy)
        {
            Selectable sel = current.GetComponent<Selectable>();
            if (sel != null && sel.interactable)
                return;
        }

        Button target = FindBestButtonForContext();
        if (target != null && target.gameObject != lastAutoSelected)
        {
            lastAutoSelected = target.gameObject;
            es.SetSelectedGameObject(target.gameObject);
        }
        else if (target != null && es.currentSelectedGameObject == null)
        {
            es.SetSelectedGameObject(target.gameObject);
        }
    }

    private Button FindBestButtonForContext()
    {
        InterrogationManager manager = FindAnyObjectByType<InterrogationManager>();
        if (manager != null)
        {
            GameObject endingPanel = GetPrivateField(manager, "endingPanel") as GameObject;
            if (endingPanel != null && endingPanel.activeInHierarchy)
            {
                Button menuBtn = GetPrivateField(manager, "menuButton") as Button;
                if (IsInteractableActive(menuBtn)) return menuBtn;
            }

            Button continueBtn = GetPrivateField(manager, "continueButton") as Button;
            if (IsInteractableActive(continueBtn)) return continueBtn;

            List<Button> itemBtns = GetPrivateField(manager, "spawnedItemButtons") as List<Button>;
            if (itemBtns != null)
            {
                foreach (Button b in itemBtns)
                {
                    if (IsInteractableActive(b)) return b;
                }
            }

            Button silentBtn = GetPrivateField(manager, "silentButton") as Button;
            if (IsInteractableActive(silentBtn)) return silentBtn;
        }

        Button[] allButtons = FindObjectsByType<Button>(FindObjectsInactive.Exclude);
        foreach (Button b in allButtons)
        {
            if (IsInteractableActive(b))
                return b;
        }

        return null;
    }

    private static bool IsInteractableActive(Button btn)
    {
        return btn != null && btn.gameObject.activeInHierarchy && btn.interactable;
    }

    private void RefreshPlayersIfNeeded()
    {
        if (Time.unscaledTime < nextPlayerScanTime) return;
        nextPlayerScanTime = Time.unscaledTime + 1f;

        playersCache.Clear();
        PlayerController[] found = FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude);
        playersCache.AddRange(found);
    }

    private bool TryGetControlledCharacter(out CharacterType character)
    {
        RefreshPlayersIfNeeded();
        foreach (PlayerController p in playersCache)
        {
            if (p != null && p.IsControlled)
            {
                character = p.Character;
                return true;
            }
        }

        character = CharacterType.Axel;
        return false;
    }

    private static object GetPrivateField(object target, string fieldName)
    {
        if (target == null) return null;
        FieldInfo fi = target.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
        return fi?.GetValue(target);
    }

    private static bool GetPrivateBool(object target, string fieldName)
    {
        object val = GetPrivateField(target, fieldName);
        return val is bool b && b;
    }

    private static void InvokePrivate(object target, string methodName, params object[] args)
    {
        if (target == null) return;
        MethodInfo mi = target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance);
        mi?.Invoke(target, args);
    }
}