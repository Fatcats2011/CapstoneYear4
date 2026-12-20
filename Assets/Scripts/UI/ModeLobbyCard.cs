using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The lobby's word on what's about to be played, for everyone in it: a card hanging at the top of player select and
/// Dispatch, "TONIGHT'S SHIFT" over the mode's name, with a gold stamp slapped on for each modifier changed from normal.
/// Online, a client reads the host's rules (OnlineMatch.Rules), which the host shares as it changes them. Made at launch,
/// no scene holds it
/// </summary>
public class ModeLobbyCard : MonoBehaviour
{
    internal const int SORTING_ORDER = 850; // over the lobbies, under MATCH RULES
    const float BELOW_TOP = 14f;
    const float STAMP_SIZE = 26f;
    const int STAMPS_A_ROW = 4; // more start a new row: in one line they ran the width of the screen
    static readonly float[] STAMP_TILTS = { -3f, 2f, -1.5f, 3f, -2.5f, 1.5f, -2f, 2.5f };

    static ModeLobbyCard instance;

    Canvas canvas;
    TMP_Text heading, modeName;
    RectTransform box, stamps;
    readonly List<GameObject> shownRows = new List<GameObject>();
    readonly List<string> shownModifiers = new List<string>();
    int shownRules = int.MinValue;
    string shownLanguage;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (instance != null)
            return;
        GameObject holder = new GameObject(nameof(ModeLobbyCard), typeof(RectTransform));
        DontDestroyOnLoad(holder);
        instance = holder.AddComponent<ModeLobbyCard>();
    }

    void Awake()
    {
        canvas = GameCard.Canvas(gameObject, SORTING_ORDER);
        canvas.enabled = false;
        box = GameCard.Box(transform, "Lobby Card", out RectTransform content);
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 1f);
        box.pivot = new Vector2(0.5f, 1f);
        box.anchoredPosition = new Vector2(0f, -BELOW_TOP);
        box.localRotation = Quaternion.Euler(0f, 0f, 1.2f);
        heading = GameCard.Words(content, "Heading", 24f, Color.white);
        modeName = GameCard.Words(content, "Mode", 58f, GameCard.GOLD);

        stamps = new GameObject("Stamps", typeof(RectTransform)).GetComponent<RectTransform>();
        stamps.SetParent(content, false);
        Fit(stamps.gameObject.AddComponent<VerticalLayoutGroup>(), 6f);
    }

    static void Fit(HorizontalOrVerticalLayoutGroup group, float spacing)
    {
        group.spacing = spacing;
        group.childAlignment = TextAnchor.MiddleCenter;
        group.childControlWidth = group.childControlHeight = true;
        group.childForceExpandWidth = group.childForceExpandHeight = false;
    }

    /// <summary>
    /// How far down the screen the card reaches, as a share of its height (0 while it's away). It grows with its stamps:
    /// player select hangs the MATCH RULES prompt under it (playtest, 2026-12-19: the stamps covered it)
    /// </summary>
    public static float Reach
    {
        get
        {
            if (instance == null || !instance.canvas.enabled)
                return 0f;
            float height = ((RectTransform)instance.transform).rect.height;
            return height <= 0f ? 0f : (BELOW_TOP + instance.box.rect.height) / height;
        }
    }

    // The rules everyone in this lobby will play: the host's
    static HouseRules Rules()
    {
        OnlineGame online = OnlineGame.Playing;
        if (GameAuthority.IsOnline && GameAuthority.Role != NetworkRole.Host && online != null && online.SharedRules.HasValue)
            return HouseRules.Unpack(online.SharedRules.Value);
        return HouseRules.Current.ForMatch(OrderManager.PublicLobby());
    }

    void Update()
    {
        GameManager game = GameManager.Instance;
        bool up = game != null && game.MainState == GameState.PlayerSelect && RulesPanel.Showing == null;
        if (canvas.enabled != up)
            canvas.enabled = up;
        if (!up)
            return;

        HouseRules rules = Rules();
        int packed = rules.Pack();
        if (packed == shownRules && shownLanguage == Loc.Language)
            return;
        shownRules = packed;
        shownLanguage = Loc.Language;

        heading.text = Loc.Get("lobby.tonight");
        modeName.text = Loc.Get(GameModes.Key(rules.Mode));
        ShowStamps(rules.Modifiers);
    }

    void ShowStamps(List<string> modifiers)
    {
        foreach (GameObject row in shownRows)
        {
            row.SetActive(false); // destroyed at the frame's end: out of the layout now
            Destroy(row);
        }
        shownRows.Clear();
        shownModifiers.Clear();
        shownModifiers.AddRange(modifiers);
        stamps.gameObject.SetActive(modifiers.Count > 0);
        for (int i = 0; i < modifiers.Count; i++)
        {
            if (i % STAMPS_A_ROW == 0)
            {
                GameObject row = new GameObject("Row", typeof(RectTransform));
                row.transform.SetParent(stamps, false);
                Fit(row.AddComponent<HorizontalLayoutGroup>(), 10f);
                shownRows.Add(row);
            }
            Stamp(shownRows[shownRows.Count - 1].transform, modifiers[i], STAMP_TILTS[i % STAMP_TILTS.Length]);
        }
    }

    /// <summary>The modifiers stamped on the card now (tests)</summary>
    internal IReadOnlyList<string> Stamped => shownModifiers;

    static void Stamp(Transform row, string words, float tilt)
    {
        Image back = new GameObject("Stamp " + words, typeof(RectTransform)).AddComponent<Image>();
        back.rectTransform.SetParent(row, false);
        back.sprite = GameCard.Rounded();
        back.type = Image.Type.Sliced;
        back.pixelsPerUnitMultiplier = 3f;
        back.color = GameCard.GOLD;
        back.raycastTarget = false;
        back.rectTransform.localRotation = Quaternion.Euler(0f, 0f, tilt);
        HorizontalLayoutGroup pad = back.gameObject.AddComponent<HorizontalLayoutGroup>();
        pad.padding = new RectOffset(12, 12, 3, 3);
        pad.childControlWidth = pad.childControlHeight = true;
        pad.childForceExpandWidth = pad.childForceExpandHeight = false;
        GameCard.Words(back.rectTransform, "Words", STAMP_SIZE, GameCard.FRAME).text = words;
    }
}
