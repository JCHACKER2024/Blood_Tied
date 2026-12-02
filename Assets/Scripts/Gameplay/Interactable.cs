using UnityEngine;
using TMPro;

public abstract class Interactable : MonoBehaviour
{
    // Ligado pelo PlayerInteractor quando o debug está ativo
    public static bool DebugLogs;

    [Tooltip("O GameObject filho que mostra o aviso (pode ser uma imagem ou um TextMeshPro World Space).")]
    [SerializeField] private GameObject prompt;

    private TextMeshPro tmpText;

    protected virtual void Start()
    {
        if (prompt == null)
        {
            Debug.LogWarning($"{name}: o campo Prompt está vazio, por isso nunca aparece nenhum aviso.", this);
        }
        else
        {
            // Se o aviso for só uma imagem, não há TextMeshPro e fica null (sem problema)
            tmpText = prompt.GetComponentInChildren<TextMeshPro>(true);
        }

        SetHighlighted(false, null);
    }

    public virtual void SetHighlighted(bool value, PlayerController player = null)
    {
        if (prompt == null) return;

        if (prompt == gameObject)
        {
            Debug.LogWarning($"{name}: o Prompt não pode ser o próprio objeto.", this);
            return;
        }

        if (value && player != null)
        {
            UpdatePromptText(player);
        }

        prompt.SetActive(value);

        if (DebugLogs && value)
            Debug.Log($"[Prompt] {name}: ligado | '{prompt.name}' ativoNaHierarquia={prompt.activeInHierarchy} posicao={prompt.transform.position}");
    }

    public virtual void UpdatePromptText(PlayerController player)
    {
        if (tmpText == null && prompt != null)
        {
            tmpText = prompt.GetComponentInChildren<TextMeshPro>(true);
        }

        if (tmpText == null) return;

        bool canE = CanInteract(player);
        bool canF = CanSecondaryInteract(player);

        string textE = canE ? GetInteractPrompt(player) : string.Empty;
        string textF = canF ? GetSecondaryInteractPrompt(player) : string.Empty;

        // Se puder fazer as duas ações, junta com \n
        if (!string.IsNullOrEmpty(textE) && !string.IsNullOrEmpty(textF))
        {
            tmpText.text = textE + "\n" + textF;
        }
        else if (!string.IsNullOrEmpty(textE))
        {
            tmpText.text = textE;
        }
        else if (!string.IsNullOrEmpty(textF))
        {
            tmpText.text = textF;
        }
        else
        {
            tmpText.text = string.Empty;
        }
    }

    public virtual string GetInteractPrompt(PlayerController player)
    {
        return "Press E to grab the item!";
    }

    public virtual string GetSecondaryInteractPrompt(PlayerController player)
    {
        return "Press F to hide the item!";
    }

    public virtual bool CanInteract(PlayerController player)
    {
        return true;
    }

    public abstract void Interact(PlayerController player);

    public virtual bool CanSecondaryInteract(PlayerController player)
    {
        return false;
    }

    public virtual void SecondaryInteract(PlayerController player)
    {
    }
}