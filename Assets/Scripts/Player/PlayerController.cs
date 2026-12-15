using System;
using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public enum CharacterType { Axel, Mike }

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : NetworkBehaviour
{
    public enum Scheme { WASD, Arrows }

    [Header("Personagem")]
    [SerializeField] private CharacterType character = CharacterType.Axel;

    [Header("Controls")]
    [SerializeField] private Scheme scheme = Scheme.WASD;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 3f;

    [Header("Visuals")]
    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [Tooltip("Só usado se 'Use Flip For Walk' ou 'Use Flip For Idle' estiver ativo.")]
    [SerializeField] private bool spriteFacesRight = false;
    [Tooltip("Desliga quando tens animações separadas de Walk para esquerda e direita.")]
    [SerializeField] private bool useFlipForWalk = false;
    [Tooltip("Desliga quando tens animações separadas de Idle para esquerda e direita.")]
    [SerializeField] private bool useFlipForIdle = false;

    [Header("Animation States")]
    [SerializeField] private string idleLeftStateName = "Idle_Left";
    [SerializeField] private string idleRightStateName = "Idle_Right";
    [SerializeField] private string walkLeftStateName = "Walk_Left";
    [SerializeField] private string walkRightStateName = "Walk_Right";

    [Header("Action Animation States")]
    [SerializeField] private string pickupLeftStateName = "Pickup_Left";
    [SerializeField] private string pickupRightStateName = "Pickup_Right";
    [SerializeField] private string photoLeftStateName = "Photo_Left";
    [SerializeField] private string photoRightStateName = "Photo_Right";
    [SerializeField] private float fallbackActionDuration = 0.6f;

    [Header("Animation Speed")]
    [SerializeField] private float idleAnimSpeed = 1f;
    [SerializeField] private float walkAnimSpeed = 1f;
    [SerializeField] private float actionAnimSpeed = 1f;

    private Rigidbody2D rb;
    private NetworkObject netObject;
    private Vector2 moveInput;
    private string currentState = "";
    private bool controlled = true;
    private bool facingLeft = false;
    private bool actionPlaying = false;

    private Vector3 lastRemotePos;
    private float remoteMoveTimer;
    private Vector2 remoteDirection = Vector2.right;

    public CharacterType Character => character;

    private bool IsNetworked => GameSession.Mode != GameMode.Solo && netObject != null && netObject.IsSpawned;
    private bool OwnedLocally => !IsNetworked || netObject.IsOwner;

    public bool IsControlled => controlled && OwnedLocally && !InventoryUI.IsOpen && !actionPlaying;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.gravityScale = 0f;
        rb.freezeRotation = true;

        netObject = GetComponent<NetworkObject>();

        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        lastRemotePos = transform.position;
    }

    public void SetControlled(bool value)
    {
        controlled = value;

        if (!value)
        {
            moveInput = Vector2.zero;
            rb.linearVelocity = Vector2.zero;
            UpdateAnimation();
        }
    }

    public void PlayActionAnimation(bool isPhoto, Action onComplete)
    {
        if (actionPlaying)
        {
            onComplete?.Invoke();
            return;
        }

        if (IsNetworked && OwnedLocally)
        {
            NotifyActionRpc(isPhoto, facingLeft);
        }

        StartCoroutine(PlayActionRoutine(isPhoto, facingLeft, onComplete));
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void NotifyActionRpc(bool isPhoto, bool dirFacingLeft, RpcParams rpcParams = default)
    {
        NotifyActionClientsRpc(isPhoto, dirFacingLeft, rpcParams.Receive.SenderClientId);
    }

    [Rpc(SendTo.ClientsAndHost)]
    private void NotifyActionClientsRpc(bool isPhoto, bool dirFacingLeft, ulong senderClientId)
    {
        if (NetworkManager != null && senderClientId == NetworkManager.LocalClientId)
            return;

        if (actionPlaying) return;

        StartCoroutine(PlayActionRoutine(isPhoto, dirFacingLeft, null));
    }

    private IEnumerator PlayActionRoutine(bool isPhoto, bool dirFacingLeft, Action onComplete)
    {
        actionPlaying = true;
        facingLeft = dirFacingLeft;
        moveInput = Vector2.zero;
        if (rb != null) rb.linearVelocity = Vector2.zero;
        UpdateFacingDirection();

        string desiredState = isPhoto
            ? (dirFacingLeft ? photoLeftStateName : photoRightStateName)
            : (dirFacingLeft ? pickupLeftStateName : pickupRightStateName);

        float waitTime = fallbackActionDuration;

        if (animator != null && animator.runtimeAnimatorController != null)
        {
            int stateHash = Animator.StringToHash(desiredState);
            if (animator.HasState(0, stateHash))
            {
                currentState = desiredState;
                float speed = Mathf.Max(0.01f, actionAnimSpeed);
                animator.speed = speed;
                animator.Play(desiredState, 0, 0f);

                yield return null;

                AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
                if (info.shortNameHash == stateHash && info.length > 0f)
                    waitTime = info.length / speed;
            }
            else
            {
                Debug.LogWarning($"{name}: o estado '{desiredState}' não existe no Animator. Confirma o nome no Player Controller.", this);
            }
        }

        yield return new WaitForSeconds(waitTime);

        actionPlaying = false;
        currentState = "";
        UpdateAnimation();
        onComplete?.Invoke();
    }

    private void Update()
    {
        if (!OwnedLocally)
        {
            UpdateRemote();
            return;
        }

        if (actionPlaying)
        {
            moveInput = Vector2.zero;
            return;
        }

        if (!IsControlled)
        {
            moveInput = Vector2.zero;
            UpdateAnimation();
            return;
        }

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        bool left, right, up, down;

        if (scheme == Scheme.WASD)
        {
            left = kb.aKey.isPressed;
            right = kb.dKey.isPressed;
            up = kb.wKey.isPressed;
            down = kb.sKey.isPressed;
        }
        else
        {
            left = kb.leftArrowKey.isPressed;
            right = kb.rightArrowKey.isPressed;
            up = kb.upArrowKey.isPressed;
            down = kb.downArrowKey.isPressed;
        }

        float x = (right ? 1f : 0f) - (left ? 1f : 0f);
        float y = (up ? 1f : 0f) - (down ? 1f : 0f);
        moveInput = new Vector2(x, y).normalized;

        UpdateFacingDirection();
        UpdateAnimation();
    }

    private void UpdateRemote()
    {
        Vector2 delta = (Vector2)(transform.position - lastRemotePos);
        lastRemotePos = transform.position;

        float dist = delta.magnitude;
        float speed = dist / Mathf.Max(Time.deltaTime, 0.0001f);

        // Ignora saltos grandes (portas) e movimento mínimo
        if (speed > 0.2f && dist < 1f)
        {
            remoteMoveTimer = 0.12f;
            remoteDirection = delta.normalized;
        }
        else
        {
            remoteMoveTimer -= Time.deltaTime;
        }

        moveInput = remoteMoveTimer > 0f ? remoteDirection : Vector2.zero;

        UpdateFacingDirection();
        UpdateAnimation();
    }

    private void UpdateFacingDirection()
    {
        if (Mathf.Abs(moveInput.x) >= 0.01f)
            facingLeft = moveInput.x < 0f;

        if (spriteRenderer == null) return;

        bool isMoving = moveInput.sqrMagnitude > 0.001f;
        bool useFlip = isMoving ? useFlipForWalk : useFlipForIdle;

        if (!useFlip)
        {
            spriteRenderer.flipX = false;
            return;
        }

        spriteRenderer.flipX = spriteFacesRight ? facingLeft : !facingLeft;
    }

    private void UpdateAnimation()
    {
        if (actionPlaying) return;
        if (animator == null || animator.runtimeAnimatorController == null) return;

        bool isMoving = moveInput.sqrMagnitude > 0.001f;
        string walkState = facingLeft ? walkLeftStateName : walkRightStateName;
        string idleState = facingLeft ? idleLeftStateName : idleRightStateName;
        string desired = isMoving ? walkState : idleState;
        if (desired == currentState) return;

        currentState = desired;

        if (!animator.HasState(0, Animator.StringToHash(desired)))
        {
            Debug.LogWarning($"{name}: o estado '{desired}' não existe no Animator. Confirma o nome no Player Controller.", this);
            return;
        }

        animator.speed = isMoving ? walkAnimSpeed : idleAnimSpeed;
        animator.Play(desired, 0, 0f);
    }

    private void FixedUpdate()
    {
        if (!OwnedLocally) return;

        if (actionPlaying)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        rb.linearVelocity = moveInput * moveSpeed;
    }
}