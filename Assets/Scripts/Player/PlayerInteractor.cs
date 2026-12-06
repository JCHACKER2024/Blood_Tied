using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

#if UNITY_EDITOR
using System.Text;
#endif

[RequireComponent(typeof(PlayerController))]
public class PlayerInteractor : MonoBehaviour
{
    [Header("Debug (apenas no Editor)")]
    [SerializeField] private bool debugOverlay = false;
    [SerializeField] private bool debugLogs = false;
#if UNITY_EDITOR
    [SerializeField] private float debugScanRadius = 3f;
#endif

    private PlayerController player;
    private readonly List<Interactable> nearby = new List<Interactable>();
    private Interactable current;

#if UNITY_EDITOR
    private readonly StringBuilder sb = new StringBuilder();
    private readonly HashSet<Interactable> scanSeen = new HashSet<Interactable>();
    private string overlayText = "";
    private float nextOverlayTime;
    private GUIStyle boxStyle;
#endif

    private void Awake()
    {
        player = GetComponent<PlayerController>();

        if (debugLogs)
            Interactable.DebugLogs = true;
    }

    private void Start()
    {
#if UNITY_EDITOR
        if (!debugLogs) return;

        Collider2D[] cols = GetComponentsInChildren<Collider2D>();
        Debug.Log($"[Interactor {player.Character}] colliders: {cols.Length} | Rigidbody2D: {GetComponent<Rigidbody2D>() != null}");

        foreach (Collider2D c in cols)
            Debug.Log($"[Interactor {player.Character}]   - {c.name} ({c.GetType().Name}) trigger={c.isTrigger} ativo={c.enabled}");
#endif
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        Interactable i = other.GetComponentInParent<Interactable>();

#if UNITY_EDITOR
        if (debugLogs)
            Debug.Log($"[Interactor {player.Character}] ENTROU em '{other.name}' -> Interactable: {(i != null ? i.name : "NENHUM")}");
#endif

        if (i != null && !nearby.Contains(i)) nearby.Add(i);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        Interactable i = other.GetComponentInParent<Interactable>();

#if UNITY_EDITOR
        if (debugLogs)
            Debug.Log($"[Interactor {player.Character}] SAIU de '{other.name}'");
#endif

        if (i != null) nearby.Remove(i);
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (debugOverlay) RefreshOverlay();
#endif

        if (!player.IsControlled || ScreenFader.Busy)
        {
            SetCurrent(null);
            return;
        }

        SetCurrent(GetClosest());

        if (current == null) return;

        current.UpdatePromptText(player);

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.eKey.wasPressedThisFrame && current.CanInteract(player))
        {
#if UNITY_EDITOR
            if (debugLogs) Debug.Log($"[Interactor {player.Character}] E em '{current.name}'");
#endif
            current.Interact(player);
        }
        else if (kb.fKey.wasPressedThisFrame && current.CanSecondaryInteract(player))
        {
            current.SecondaryInteract(player);
        }
    }

    private Interactable GetClosest()
    {
        nearby.RemoveAll(i => i == null || !i.isActiveAndEnabled);

        Interactable best = null;
        float bestDist = float.MaxValue;

        foreach (Interactable i in nearby)
        {
            if (!i.CanInteract(player) && !i.CanSecondaryInteract(player)) continue;

            float d = Mathf.Abs(i.transform.position.x - transform.position.x);
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }

        return best;
    }

    private void SetCurrent(Interactable next)
    {
        if (next == current) return;

        if (current != null)
        {
            current.SetHighlighted(false, player);
        }

        current = next;

        if (current != null)
        {
            current.SetHighlighted(true, player);
        }
    }

#if UNITY_EDITOR
    private void RefreshOverlay()
    {
        if (Time.unscaledTime < nextOverlayTime) return;
        nextOverlayTime = Time.unscaledTime + 0.2f;

        sb.Clear();
        sb.AppendLine($"[{player.Character}] controlado: {player.IsControlled}");
        sb.AppendLine($"modo: {GameSession.Mode} | escolhido: {GameSession.SelectedCharacter}");
        sb.AppendLine($"viewer: {ItemViewer.IsOpen} | camara: {CameraInventoryUI.IsOpen} | alguma UI aberta: {InventoryUI.IsOpen}");
        sb.AppendLine($"fader ocupado: {ScreenFader.Busy} | pausa: {PauseMenu.IsPaused} | timeScale: {Time.timeScale}");

        foreach (Collider2D c in GetComponentsInChildren<Collider2D>())
            sb.AppendLine($"meu collider: {c.name} trigger={c.isTrigger}");

        sb.AppendLine($"na lista (trigger): {nearby.Count}");
        foreach (Interactable i in nearby)
        {
            if (i == null) continue;
            sb.AppendLine($"  - {i.name} ativo={i.isActiveAndEnabled} E={i.CanInteract(player)}");
        }

        sb.AppendLine($"selecionado: {(current != null ? current.name : "nenhum")}");

        sb.AppendLine($"scan {debugScanRadius}u:");
        scanSeen.Clear();
        Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, debugScanRadius);
        foreach (Collider2D h in hits)
        {
            Interactable it = h.GetComponentInParent<Interactable>();
            if (it == null || !scanSeen.Add(it)) continue;

            sb.AppendLine($"  - {it.name} collider-trigger={h.isTrigger} naLista={nearby.Contains(it)} E={it.CanInteract(player)}");
        }
        if (scanSeen.Count == 0) sb.AppendLine("  (nenhum item com collider por perto)");

        overlayText = sb.ToString();
    }

    private void OnGUI()
    {
        if (!debugOverlay || string.IsNullOrEmpty(overlayText)) return;

        if (boxStyle == null)
        {
            boxStyle = new GUIStyle(GUI.skin.box);
            boxStyle.alignment = TextAnchor.UpperLeft;
            boxStyle.fontSize = 12;
            boxStyle.wordWrap = true;
            boxStyle.normal.textColor = Color.white;
        }

        float x = player.Character == CharacterType.Axel ? 10f : 470f;
        GUI.Box(new Rect(x, 10f, 450f, 330f), overlayText, boxStyle);
    }
#endif
}