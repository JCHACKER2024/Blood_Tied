using System;
using System.Collections.Generic;
using UnityEngine;

public class ItemSpawner : MonoBehaviour
{
    [Header("Origem dos Itens e Pontos")]
    [Tooltip("Objeto vazio (Empty) que contém os PickupItem como filhos. Se vazio, usa os PickupItem da cena.")]
    [SerializeField] private Transform itemsParent;

    [Tooltip("Lista de pontos no mapa. Podes pôr aqui todos os pontos das salas.")]
    [SerializeField] private Transform[] globalSpawnPoints;

    [Tooltip("Opcional: objeto vazio cujos filhos são pontos de spawn (soma-se à lista acima).")]
    [SerializeField] private Transform spawnPointsParent;

    [Header("Regras")]
    [Tooltip("Se ligado, dois itens nunca ficam no mesmo ponto.")]
    [SerializeField] private bool uniquePoints = true;

    [Tooltip("Nomes de itens que NÃO devem ser movidos pelo spawner (ex.: Burnt Flowers).")]
    [SerializeField] private string[] ignoredItemNames = { "Burnt Flowers" };

    private bool spawned;

    private void Awake()
    {
        // Solo: sorteia logo. Online: espera pela semente do host (o GameNetworkSetup chama Spawn).
        if (GameSession.Mode == GameMode.Solo)
            Spawn(UnityEngine.Random.Range(int.MinValue, int.MaxValue));
    }

    // Com a mesma semente, os dois PCs chegam exatamente ao mesmo resultado.
    public void Spawn(int seed)
    {
        if (spawned) return;
        spawned = true;

        List<PickupItem> items = CollectItems();
        List<Transform> points = CollectSpawnPoints();

        if (items.Count == 0)
        {
            Debug.LogWarning("ItemSpawner: nenhum PickupItem encontrado para spawnar.", this);
            return;
        }

        if (points.Count == 0)
        {
            Debug.LogWarning("ItemSpawner: nenhum ponto de spawn válido configurado.", this);
            return;
        }

        System.Random rng = new System.Random(seed);

        // Baralha os itens e os pontos
        Shuffle(items, rng);
        Shuffle(points, rng);

        HashSet<Transform> usedPoints = new HashSet<Transform>();
        int unassignedCount = 0;
        List<string> missingNames = new List<string>();

        foreach (PickupItem item in items)
        {
            if (item == null) continue;

            Transform chosen = null;

            if (!uniquePoints)
            {
                chosen = points[rng.Next(0, points.Count)];
            }
            else
            {
                foreach (Transform p in points)
                {
                    if (p != null && !usedPoints.Contains(p))
                    {
                        chosen = p;
                        usedPoints.Add(p);
                        break;
                    }
                }
            }

            if (chosen == null)
            {
                unassignedCount++;
                missingNames.Add(item.name);
                continue;
            }

            Vector3 pos = chosen.position;
            pos.z = item.transform.position.z;
            item.transform.position = pos;

            Debug.Log($"ItemSpawner: {item.name} -> {chosen.name} ({chosen.position.x:0.0}, {chosen.position.y:0.0})");
        }

        if (unassignedCount > 0)
        {
            Debug.LogWarning(
                $"ItemSpawner: faltaram {unassignedCount} ponto(s) para [{string.Join(", ", missingNames)}]. " +
                $"Itens: {items.Count} | Pontos únicos: {points.Count}.",
                this);
        }
    }

    private List<PickupItem> CollectItems()
    {
        List<PickupItem> result = new List<PickupItem>();
        PickupItem[] found;

        if (itemsParent != null)
            found = itemsParent.GetComponentsInChildren<PickupItem>(includeInactive: true);
        else
            found = FindObjectsOfType<PickupItem>(includeInactive: true);

        HashSet<string> ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (ignoredItemNames != null)
        {
            foreach (string n in ignoredItemNames)
            {
                if (!string.IsNullOrWhiteSpace(n))
                    ignored.Add(n.Trim());
            }
        }

        foreach (PickupItem item in found)
        {
            if (item == null) continue;
            string itemName = item.name.Trim();
            if (ignored.Contains(itemName) || ignored.Contains(item.name.Trim()))
                continue;

            result.Add(item);
        }

        return result;
    }

    private List<Transform> CollectSpawnPoints()
    {
        List<Transform> result = new List<Transform>();
        HashSet<Transform> seen = new HashSet<Transform>();

        if (globalSpawnPoints != null)
        {
            foreach (Transform p in globalSpawnPoints)
            {
                if (p != null && seen.Add(p))
                    result.Add(p);
            }
        }

        if (spawnPointsParent != null)
        {
            foreach (Transform child in spawnPointsParent)
            {
                if (child != null && seen.Add(child))
                    result.Add(child);
            }
        }

        return result;
    }

    private static void Shuffle<T>(List<T> list, System.Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}