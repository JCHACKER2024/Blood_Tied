using System.Collections.Generic;
using UnityEngine;

public enum GameMode { Solo, Host, Client }
public enum GameOutcome { AxelWins, MikeWins, BothJailed }

public static class GameSession
{
    public static CharacterType? SelectedCharacter { get; private set; }
    public static GameMode Mode { get; private set; } = GameMode.Solo;

    private static readonly Dictionary<CharacterType, List<ItemInfo>> items =
        new Dictionary<CharacterType, List<ItemInfo>>
        {
            { CharacterType.Axel, new List<ItemInfo>() },
            { CharacterType.Mike, new List<ItemInfo>() }
        };

    // Regista quem escondeu o item
    private static readonly Dictionary<string, CharacterType> hiddenItemsBy = new Dictionary<string, CharacterType>();

    // Evita spam/loops de tentar esconder várias vezes o mesmo item
    private static readonly HashSet<string> processedHideAttempts = new HashSet<string>();

    // Itens recolhidos (apanhados ou fotografados)
    private static readonly HashSet<string> collectedItems = new HashSet<string>();

    // Pontos configurados por item
    private static readonly Dictionary<string, (int axel, int mike)> itemPoints =
        new Dictionary<string, (int axel, int mike)>();

    // Itens que já deram os seus pontos no interrogatório (cada item só conta uma vez)
    private static readonly HashSet<string> awardedItems = new HashSet<string>();

    public static void Select(CharacterType character) => SelectedCharacter = character;
    public static void SetMode(GameMode mode) => Mode = mode;
    public static void Clear() => SelectedCharacter = null;

    public static IReadOnlyList<ItemInfo> GetItems(CharacterType character) => items[character];

    public static void AddItem(CharacterType character, ItemInfo item)
    {
        items[character].Add(item);
    }

    public static bool HasItem(CharacterType character, string itemName)
    {
        return items[character].Exists(i => i.name == itemName);
    }

    public static void HideItem(string itemName, CharacterType hider)
    {
        hiddenItemsBy[itemName] = hider;
        processedHideAttempts.Add(itemName);
    }

    public static bool IsHidden(string itemName)
    {
        return hiddenItemsBy.ContainsKey(itemName) && !processedHideAttempts.Contains(itemName + "_exposed");
    }

    // Regista que o item foi visto a ser escondido (ficando exposto no cenário)
    public static void ExposeItem(string itemName)
    {
        processedHideAttempts.Add(itemName + "_exposed");
    }

    public static bool IsExposed(string itemName)
    {
        return processedHideAttempts.Contains(itemName + "_exposed");
    }

    public static bool HasBeenProcessed(string itemName)
    {
        return processedHideAttempts.Contains(itemName);
    }

    public static bool WasSuccessfullyHiddenBy(string itemName, CharacterType character)
    {
        if (string.IsNullOrWhiteSpace(itemName)) return false;
        string key = itemName.Trim();
        return hiddenItemsBy.TryGetValue(key, out CharacterType hider)
            && hider == character
            && !IsExposed(key);
    }

    // ---------- Pontos ----------

    public static void RegisterCollected(string itemName)
    {
        if (string.IsNullOrWhiteSpace(itemName)) return;
        collectedItems.Add(itemName);
    }

    public static bool IsCollected(string itemName)
    {
        return collectedItems.Contains(itemName);
    }

    public static void SetItemPoints(string itemName, int axelPoints, int mikePoints)
    {
        if (string.IsNullOrWhiteSpace(itemName)) return;
        itemPoints[itemName] = (axelPoints, mikePoints);
    }

    public static bool AwardPoints(string itemName)
    {
        if (string.IsNullOrWhiteSpace(itemName)) return false;
        if (!itemPoints.ContainsKey(itemName)) return false;
        return awardedItems.Add(itemName);
    }

    public static bool IsAwarded(string itemName)
    {
        return awardedItems.Contains(itemName);
    }

    public static int GetScore(CharacterType character)
    {
        int total = 0;

        foreach (string name in awardedItems)
        {
            if (!itemPoints.TryGetValue(name, out var pts)) continue;
            total += character == CharacterType.Axel ? pts.axel : pts.mike;
        }

        return total;
    }

    public static GameOutcome GetOutcome()
    {
        int axel = Mathf.Max(0, GetScore(CharacterType.Axel));
        int mike = Mathf.Max(0, GetScore(CharacterType.Mike));

        if (mike > axel && mike > 0) return GameOutcome.MikeWins;
        if (axel > mike && axel > 0) return GameOutcome.AxelWins;
        return GameOutcome.BothJailed;
    }

    public static void ResetItems()
    {
        foreach (List<ItemInfo> list in items.Values)
            list.Clear();

        hiddenItemsBy.Clear();
        processedHideAttempts.Clear();
        collectedItems.Clear();
        itemPoints.Clear();
        awardedItems.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        SelectedCharacter = null;
        Mode = GameMode.Solo;
        ResetItems();
    }
}