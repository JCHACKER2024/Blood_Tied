using UnityEngine;

public class RoomBounds : MonoBehaviour
{
    [Header("Paredes / Limites da sala")]
    [SerializeField] private Transform leftWall;
    [SerializeField] private Transform rightWall;
    [SerializeField] private Transform topWall;
    [SerializeField] private Transform bottomWall;

    // Limites interiores onde o jogador pode andar
    public float MinX => GetBounds(leftWall).max.x;
    public float MaxX => GetBounds(rightWall).min.x;
    public float MinY => GetBounds(bottomWall).max.y;
    public float MaxY => GetBounds(topWall).min.y;

    public float CenterX => Area.center.x;
    public float CenterY => Area.center.y;

    private Bounds Area
    {
        get
        {
            Bounds b = GetBounds(leftWall);
            EncapsulateIfPresent(ref b, rightWall);
            EncapsulateIfPresent(ref b, topWall);
            EncapsulateIfPresent(ref b, bottomWall);
            return b;
        }
    }

    // Indica se uma posição está dentro desta sala (paredes incluídas)
    public bool Contains(Vector2 position)
    {
        Bounds a = Area;
        return position.x >= a.min.x && position.x <= a.max.x &&
               position.y >= a.min.y && position.y <= a.max.y;
    }

    // Útil para manter um ponto ou câmara dentro da área jogável
    public Vector2 ClampInside(Vector2 position, float padding = 0f)
    {
        float clampedX = Mathf.Clamp(position.x, MinX + padding, MaxX - padding);
        float clampedY = Mathf.Clamp(position.y, MinY + padding, MaxY - padding);
        return new Vector2(clampedX, clampedY);
    }

    private static void EncapsulateIfPresent(ref Bounds bounds, Transform target)
    {
        if (target != null)
            bounds.Encapsulate(GetBounds(target));
    }

    private static Bounds GetBounds(Transform t)
    {
        if (t == null) return new Bounds(Vector3.zero, Vector3.zero);

        Collider2D c = t.GetComponent<Collider2D>();
        if (c != null) return c.bounds;

        SpriteRenderer sr = t.GetComponent<SpriteRenderer>();
        if (sr != null) return sr.bounds;

        return new Bounds(t.position, Vector3.zero);
    }
}