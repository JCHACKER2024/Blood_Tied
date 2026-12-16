using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ButtonSound : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
{
    [SerializeField] private AudioClip hoverClip;
    [SerializeField] private AudioClip clickClip;
    [Range(0f, 1f)]
    [SerializeField] private float volume = 1f;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        Play(hoverClip);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        Play(clickClip);
    }

    private void Play(AudioClip clip)
    {
        if (clip == null) return;
        if (button != null && !button.interactable) return;

        // Toca numa fonte própria do AudioSettingsManager: continua a tocar mesmo que o painel deste botão seja desligado
        if (AudioSettingsManager.Instance != null)
        {
            AudioSettingsManager.Instance.PlayUiClip(clip, volume);
            return;
        }

        // Cena aberta diretamente, sem AudioSettingsManager
        Vector3 pos = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        AudioSource.PlayClipAtPoint(clip, pos, volume);
    }
}