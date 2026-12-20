using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Local player select's name row, above the colour and hat rows (playtest, 2026-12-19): X (Q) starts spelling. On a
/// pad, up and down change the underlined letter (LocalNames.LETTERS), left and right move along, and X, A or B finish.
/// A keyboard player types: letters and digits go in, Backspace deletes, Enter or Space finishes. Finishing keeps the
/// name for the player's number (LocalNames). Built by code under the customization sliders; hidden online, where names
/// are Steam's. MenuInteractions drives it
/// </summary>
public class NameRow : MonoBehaviour
{
    // Sizes in the sliders' space (their rows are 960 × 220 at 0.74, centred 100 above and below the middle)
    const float WIDTH = 712f;
    const float HEIGHT = 104f;
    const float Y = 252f;
    const float CELL = 92f;
    const float CELL_GAP = 10f;
    const float BUTTON = 74f;
    const float LETTER_SIZE = 66f;
    const float EDGE = 6f;
    static readonly Color CELL_COLOUR = new Color(0.13f, 0.12f, 0.15f, 0.55f);
    static readonly Color STAND_IN = new Color(1f, 1f, 1f, 0.45f);

    readonly char[] buffer = new char[LocalNames.MAX];
    TMP_Text[] letters;
    Image underline;
    Image frame;
    Keyboard typing;   // the keyboard typed on while spelling, if the player plays on one
    int begunFrame = -1;

    /// <summary>Where the player's seat (from 0) is read: a joining player gets theirs after player select opens</summary>
    public System.Func<int> SeatOf { get; set; }

    /// <summary>The player's seat (from 0): whose name it shows and keeps</summary>
    public int Seat => SeatOf != null ? SeatOf() : 0;

    int shownSeat = -1;

    /// <summary>Whether the player is spelling now</summary>
    public bool Editing { get; private set; }

    /// <summary>Which letter is underlined (0 to MAX - 1)</summary>
    public int Cursor { get; private set; }

    /// <summary>Whether the player plays on a keyboard: they type rather than step through letters</summary>
    public bool Typed => typing != null;

    /// <summary>What the row reads now, trimmed: the name being spelled, else the kept one ("" for none)</summary>
    public string Shown => Editing ? LocalNames.Clean(new string(buffer)) : LocalNames.Get(Seat);

    /// <summary>The row under a player's sliders, its prompt following their device</summary>
    public static NameRow Build(Transform sliders, PlayerInput input, System.Func<int> seatOf)
    {
        RectTransform rect = new GameObject("Name Row", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.gameObject.layer = sliders.gameObject.layer;
        rect.SetParent(sliders, false);
        rect.sizeDelta = new Vector2(WIDTH, HEIGHT);
        rect.anchoredPosition = new Vector2(0f, Y);
        NameRow row = rect.gameObject.AddComponent<NameRow>();
        row.SeatOf = seatOf;
        row.Lay(input);
        return row;
    }

    void Lay(PlayerInput input)
    {
        frame = Card(transform, "Frame", new Vector2(WIDTH, HEIGHT), GameCard.FRAME);
        Card(frame.transform, "Panel", new Vector2(WIDTH - 2 * EDGE, HEIGHT - 2 * EDGE), GameCard.PANEL);

        float lettersWidth = LocalNames.MAX * CELL + (LocalNames.MAX - 1) * CELL_GAP;
        float left = -(BUTTON + 24f + lettersWidth) / 2f;
        Image button = ButtonPrompt.Button(transform, ButtonPrompt.Art("MenUI_Buttons_2"), BUTTON);
        if (button != null)
        {
            ((RectTransform)button.transform).anchoredPosition = new Vector2(left + BUTTON / 2f, 0f);
            ButtonGlyph glyph = button.GetComponent<ButtonGlyph>();
            if (input != null)
                glyph.Follow(input);
        }

        letters = new TMP_Text[LocalNames.MAX];
        float x = left + BUTTON + 24f + CELL / 2f;
        for (int i = 0; i < LocalNames.MAX; i++)
        {
            Image cell = Card(transform, "Cell " + (i + 1), new Vector2(CELL, CELL - 8f), CELL_COLOUR);
            ((RectTransform)cell.transform).anchoredPosition = new Vector2(x, 0f);
            letters[i] = GameCard.Words(cell.transform, "Letter", LETTER_SIZE, Color.white);
            letters[i].rectTransform.sizeDelta = new Vector2(CELL, CELL);
            letters[i].enableWordWrapping = false;
            x += CELL + CELL_GAP;
        }
        underline = Card(transform, "Underline", new Vector2(CELL - 16f, 8f), GameCard.GOLD);
        Show();
    }

    static Image Card(Transform parent, string name, Vector2 size, Color colour)
    {
        Image image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.gameObject.layer = parent.gameObject.layer;
        image.rectTransform.SetParent(parent, false);
        image.rectTransform.sizeDelta = size;
        image.sprite = GameCard.Rounded();
        image.type = Image.Type.Sliced;
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>Starts spelling, from the kept name. keys: the player's keyboard, if they play on one</summary>
    public void Begin(Keyboard keys = null)
    {
        if (Editing)
            return;
        string name = LocalNames.Get(Seat);
        for (int i = 0; i < buffer.Length; i++)
            buffer[i] = i < name.Length ? name[i] : ' ';
        Editing = true;
        begunFrame = Time.frameCount;
        typing = keys;
        if (typing != null)
        {
            typing.onTextInput += OnText;
            Cursor = name.Length;
        }
        else
        {
            Cursor = Mathf.Min(name.Length, LocalNames.MAX - 1);
        }
        Show();
    }

    /// <summary>Stops spelling and keeps the name (only spaces: no name)</summary>
    public void Finish()
    {
        if (!Editing)
            return;
        Editing = false;
        StopTyping();
        LocalNames.Set(Seat, new string(buffer));
        Show();
    }

    void StopTyping()
    {
        if (typing != null)
            typing.onTextInput -= OnText;
        typing = null;
    }

    void OnDisable()
    {
        Finish(); // leaving player select keeps what was spelled
    }

    void OnDestroy()
    {
        StopTyping();
    }

    /// <summary>Moves the underline along (a pad's left and right)</summary>
    public void Move(int by)
    {
        if (!Editing)
            return;
        Cursor = Mathf.Clamp(Cursor + by, 0, LocalNames.MAX - 1);
        Show();
    }

    /// <summary>Changes the underlined letter (a pad's up is +1)</summary>
    public void Change(int by)
    {
        if (!Editing)
            return;
        int at = Mathf.Min(Cursor, LocalNames.MAX - 1);
        buffer[at] = LocalNames.Step(buffer[at], by);
        Show();
    }

    /// <summary>A typed character goes in at the underline (letters and digits only)</summary>
    public void Type(char c)
    {
        if (!Editing || Cursor >= LocalNames.MAX || LocalNames.Clean(c.ToString()).Length == 0)
            return;
        buffer[Cursor] = char.ToUpperInvariant(c);
        Cursor++;
        Show();
    }

    /// <summary>Takes back the last letter typed</summary>
    public void Delete()
    {
        if (!Editing || Cursor <= 0)
            return;
        Cursor--;
        buffer[Cursor] = ' ';
        Show();
    }

    void OnText(char c)
    {
        // The Q that began spelling arrives as text too
        if (Time.frameCount == begunFrame && char.ToUpperInvariant(c) == 'Q')
            return;
        Type(c);
    }

    void Update()
    {
        // Online, names are Steam's: the row is Local Play's
        if (Seat != shownSeat)
            Show();
        bool shown = !GameAuthority.IsOnline;
        for (int i = 0; i < transform.childCount; i++)
        {
            GameObject child = transform.GetChild(i).gameObject;
            if (child.activeSelf != shown)
                child.SetActive(shown);
        }
    }

    // The letters, the stand-in "P2" with no name, and the underline while spelling
    void Show()
    {
        if (letters == null)
            return;
        shownSeat = Seat;
        string kept = LocalNames.Get(Seat);
        bool standIn = !Editing && kept.Length == 0;
        string text = Editing ? new string(buffer) : standIn ? LocalNames.Short(Seat) : kept;
        for (int i = 0; i < letters.Length; i++)
        {
            letters[i].text = i < text.Length ? text[i].ToString() : "";
            letters[i].color = standIn ? STAND_IN : Color.white;
        }
        frame.color = Editing ? GameCard.GOLD : GameCard.FRAME;
        underline.enabled = Editing;
        if (Editing)
        {
            Vector2 cell = ((RectTransform)letters[Mathf.Min(Cursor, LocalNames.MAX - 1)].transform.parent).anchoredPosition;
            underline.rectTransform.anchoredPosition = new Vector2(cell.x, cell.y - CELL / 2f + 6f);
        }
    }
}
