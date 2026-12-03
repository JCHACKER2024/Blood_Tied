using UnityEngine;

[RequireComponent(typeof(Camera))]
public class CameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private float smoothTime = 0.15f;
    [SerializeField] private float offsetX = 0f;

    [Header("Tamanho consistente em build")]
    [SerializeField] private bool lockOrthographicSize = true;
    [SerializeField] private float targetOrthographicSize = 5f;
    [Tooltip("Mantém a mesma relação de aspeto (ex.: 16:9 = 1.777) para não mudar o campo de visão entre ecrãs.")]
    [SerializeField] private bool useFixedAspect = false;
    [SerializeField] private float fixedAspect = 16f / 9f;

    private Camera cam;
    private RoomBounds[] rooms;
    private float velocityX;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        rooms = FindObjectsByType<RoomBounds>();
        ApplyCameraSize();
        EnsureTarget();
    }

    private void Start()
    {
        EnsureTarget();
        Snap();
    }

    private void ApplyCameraSize()
    {
        if (cam == null || !cam.orthographic) return;
        if (lockOrthographicSize)
            cam.orthographicSize = targetOrthographicSize;
    }

    private float GetEffectiveAspect()
    {
        if (useFixedAspect && fixedAspect > 0.01f)
            return fixedAspect;
        return cam != null ? cam.aspect : (16f / 9f);
    }

    private void EnsureTarget()
    {
        if (target != null) return;

        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsInactive.Include);
        if (players == null || players.Length == 0) return;

        CharacterType? wanted = GameSession.SelectedCharacter;
        if (wanted.HasValue)
        {
            foreach (PlayerController p in players)
            {
                if (p != null && p.Character == wanted.Value)
                {
                    target = p.transform;
                    return;
                }
            }
        }

        foreach (PlayerController p in players)
        {
            if (p != null && p.gameObject.activeInHierarchy)
            {
                target = p.transform;
                return;
            }
        }
    }

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
    }

    public void Snap()
    {
        EnsureTarget();
        if (target == null) return;

        ApplyCameraSize();
        velocityX = 0f;
        Vector3 pos = transform.position;
        pos.x = GetTargetX();
        pos.y = GetTargetY(pos.y);
        transform.position = pos;
    }

    private void LateUpdate()
    {
        EnsureTarget();
        if (target == null) return;

        ApplyCameraSize();

        Vector3 pos = transform.position;
        pos.x = Mathf.SmoothDamp(pos.x, GetTargetX(), ref velocityX, smoothTime);
        pos.y = GetTargetY(pos.y);
        transform.position = pos;
    }

    private float GetTargetX()
    {
        float x = target.position.x + offsetX;

        RoomBounds room = GetRoom(target.position);
        if (room == null) return x;

        float halfWidth = cam.orthographicSize * GetEffectiveAspect();
        float min = room.MinX + halfWidth;
        float max = room.MaxX - halfWidth;

        if (min > max) return (room.MinX + room.MaxX) * 0.5f;

        return Mathf.Clamp(x, min, max);
    }

    private float GetTargetY(float currentY)
    {
        RoomBounds room = GetRoom(target.position);
        return room != null ? room.CenterY : currentY;
    }

    private RoomBounds GetRoom(Vector2 position)
    {
        foreach (RoomBounds r in rooms)
        {
            if (r != null && r.Contains(position)) return r;
        }
        return null;
    }
}