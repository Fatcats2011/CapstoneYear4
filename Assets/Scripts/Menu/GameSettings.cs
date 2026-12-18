using System.Globalization;
using UnityEngine;

/// <summary>
/// Values saved by the options menu, stored as plain "key=value" lines so a damaged
/// or outdated file only loses the lines that can't be read.
/// </summary>
public class GameSettings
{
    /// <summary>The file the settings are saved in, in Application.persistentDataPath</summary>
    public const string FILE_NAME = "settings.cfg";

    public const int MAX_VOLUME_POSITION = 11;

    public int bgmPosition;
    public int sfxPosition;
    public int fullscreenPosition;
    public int qualityLevel;

    // Display (rows on the Options pages' DISPLAY page). See docs/controls.md
    public const int MIN_WIDTH = 640;
    public const int MIN_HEIGHT = 360;
    public const int MAX_SIZE = 16384;
    public const int MIN_FRAME_CAP = 30;
    public const int MAX_FRAME_CAP = 500;

    /// <summary>1: fullscreen is exclusive; 0: borderless (the fullscreen row picks windowed or fullscreen)</summary>
    public int exclusiveFullscreen = 0;
    /// <summary>The window or screen size; 0 means the desktop's</summary>
    public int width = 0;
    public int height = 0;
    public int vsync = 1;
    /// <summary>Frames per second at most; 0 means no cap</summary>
    public int frameCap = 0;

    // The Options pages' rows (docs/superpowers/specs/2026-10-24-options-pages-design.md)
    public const int MAX_MASTER_POSITION = 10;

    /// <summary>Overall volume in tenths (AudioVolume)</summary>
    public int masterPosition = MAX_MASTER_POSITION;
    /// <summary>1: silent while the window isn't focused; 0: keeps playing (as the game always has)</summary>
    public int backgroundMute = 0;
    /// <summary>How two players share the screen (SplitLayout)</summary>
    public int splitLayout = (int)SplitLayout.Boxed;
    /// <summary>Button prompts' art: a PromptMode, 0 auto (the device in use), 1 Xbox, 2 PlayStation, 3 keyboard (GlyphRules)</summary>
    public int promptMode = (int)PromptMode.Auto;
    /// <summary>1: names (a remote player's Steam picture, the highlight reel's tags) float over ghosts (PlayerNames.Floating)</summary>
    public int playerNames = 1;
    /// <summary>1: an offline match pauses when the window loses focus (PauseOnFocusLoss)</summary>
    public int pauseOnFocusLoss = 0;
    /// <summary>1: no boost FOV kick and no speed lines (Comfort)</summary>
    public int reduceMotion = 0;
    /// <summary>Distances: 0 metres, 1 feet (Units)</summary>
    public int units = 0;
    /// <summary>1: pads shake (Haptics); 0: never. Older builds read only this line</summary>
    public int rumble = 1;
    /// <summary>How hard pads shake when they do: a RumbleLevel, LOW to STRONG (HapticRules.LevelFromSaved)</summary>
    public int rumbleStrength = (int)RumbleLevel.Normal;
    /// <summary>1: each player's shape badge and the colourblind-safe player colours (Colourblind)</summary>
    public int colourblind = 0;
    /// <summary>All text's size: an index into TextSize.SCALES (0 is 100%)</summary>
    public int textSize = 0;

    // The match rules (HouseRules): normal is today's game
    /// <summary>MatchLength: 0 short, 1 normal, 2 long</summary>
    public int matchLength = (int)MatchLength.Normal;
    /// <summary>1: boosting into a rival steals</summary>
    public int steals = 1;
    /// <summary>1: the match ends with the golden round</summary>
    public int goldenOrder = 1;
    /// <summary>1: an online match fills its empty seats with CPU bots</summary>
    public int bots = 1;
    /// <summary>GameMode (docs/game-modes-ideas.md)</summary>
    public int mode = (int)GameMode.Standard;
    /// <summary>How many waves (HouseRules.WaveChoices)</summary>
    public int waves = HouseRules.DEFAULT_WAVES;
    /// <summary>Driving speed in percent (HouseRules.SpeedChoices)</summary>
    public int speed = HouseRules.DEFAULT_SPEED;
    /// <summary>1: half gravity</summary>
    public int lowGravity = 0;
    /// <summary>1: 1.6 times gravity (never with lowGravity)</summary>
    public int highGravity = 0;
    /// <summary>BounceLevel: 0 low, 1 normal, 2 high: how hard players bounce off walls</summary>
    public int bounce = (int)BounceLevel.Normal;
    /// <summary>Minutes of a match without waves (HouseRules.RoundChoices)</summary>
    public int roundMinutes = HouseRules.DEFAULT_ROUND;
    /// <summary>1: a local match opens with the tutorial</summary>
    public int tutorial = 1;

    /// <summary>The language picked on Options → LANGUAGE (a locale code); "" until picked: Steam's then (LanguageRules)</summary>
    public string language = "";

    /// <summary>The first-time hints this machine has shown, one bit each (Hints, HintRules)</summary>
    public int hintsSeen = 0;

    /// <summary>How many online matches this machine has played to the results (BoostPrompts)</summary>
    public int onlineMatches = 0;

    public GameSettings(int bgmPosition, int sfxPosition, int fullscreenPosition, int qualityLevel = GraphicsQuality.HIGH)
    {
        this.bgmPosition = bgmPosition;
        this.sfxPosition = sfxPosition;
        this.fullscreenPosition = fullscreenPosition;
        this.qualityLevel = qualityLevel;
    }

    ///<summary>
    /// Converts the settings to the text saved on disk
    ///</summary>
    public string ToText()
    {
        return $"bgm={bgmPosition}\nsfx={sfxPosition}\nfullscreen={fullscreenPosition}\nquality={qualityLevel}\n"
            + $"exclusive={exclusiveFullscreen}\nwidth={width}\nheight={height}\nvsync={vsync}\nframecap={frameCap}\n"
            + $"master={masterPosition}\nbgmute={backgroundMute}\nsplit={splitLayout}\nreducemotion={reduceMotion}\nunits={units}\n"
            + $"rumble={rumble}\nrumblestrength={rumbleStrength}\ncolourblind={colourblind}\ntextsize={textSize}\n"
            + $"length={matchLength}\nsteals={steals}\ngolden={goldenOrder}\nbots={bots}\n"
            + $"mode={mode}\nwaves={waves}\nspeed={speed}\nlowgravity={lowGravity}\nround={roundMinutes}\n"
            + $"highgravity={highGravity}\nbounce={bounce}\ntutorial={tutorial}\n"
            + $"prompts={promptMode}\nplayernames={playerNames}\npausefocus={pauseOnFocusLoss}\n"
            + $"language={language}\n" + $"hints={hintsSeen}\n" + $"onlineMatches={onlineMatches}\n";
    }

    ///<summary>
    /// The saved text with one line set to the value and every other line kept as it is (a match can save when no menu is
    /// alive to write the whole file)
    ///</summary>
    public static string WithLine(string text, string key, int value)
    {
        System.Text.StringBuilder result = new System.Text.StringBuilder();
        foreach (string line in (text ?? "").Split('\n'))
        {
            string kept = line.TrimEnd('\r');
            if (kept.Length > 0 && kept.Split('=')[0].Trim() != key)
                result.Append(kept).Append('\n');
        }
        return result.Append(key).Append('=').Append(value.ToString(CultureInfo.InvariantCulture)).Append('\n').ToString();
    }

    ///<summary>The saved text with its hints line set to the mask (WithLine)</summary>
    public static string WithHints(string text, int mask)
    {
        return WithLine(text, "hints", mask);
    }

    ///<summary>
    /// A copy with the Options rows' positions replaced, keeping the display keys the menu has no rows for
    ///</summary>
    public GameSettings WithMenuPositions(int bgm, int sfx, int fullscreen, int quality)
    {
        GameSettings copy = Copy();
        copy.bgmPosition = bgm;
        copy.sfxPosition = sfx;
        copy.fullscreenPosition = fullscreen;
        copy.qualityLevel = quality;
        return copy;
    }

    GameSettings Copy()
    {
        GameSettings copy = new GameSettings(bgmPosition, sfxPosition, fullscreenPosition, qualityLevel);
        copy.exclusiveFullscreen = exclusiveFullscreen;
        copy.width = width;
        copy.height = height;
        copy.vsync = vsync;
        copy.frameCap = frameCap;
        copy.masterPosition = masterPosition;
        copy.backgroundMute = backgroundMute;
        copy.splitLayout = splitLayout;
        copy.reduceMotion = reduceMotion;
        copy.units = units;
        copy.rumble = rumble;
        copy.rumbleStrength = rumbleStrength;
        copy.colourblind = colourblind;
        copy.textSize = textSize;
        copy.matchLength = matchLength;
        copy.steals = steals;
        copy.goldenOrder = goldenOrder;
        copy.bots = bots;
        copy.mode = mode;
        copy.waves = waves;
        copy.speed = speed;
        copy.lowGravity = lowGravity;
        copy.highGravity = highGravity;
        copy.bounce = bounce;
        copy.tutorial = tutorial;
        copy.roundMinutes = roundMinutes;
        copy.promptMode = promptMode;
        copy.playerNames = playerNames;
        copy.pauseOnFocusLoss = pauseOnFocusLoss;
        copy.language = language;
        copy.hintsSeen = hintsSeen;
        copy.onlineMatches = onlineMatches;
        return copy;
    }

    // 0 stays 0 (the desktop's size); any other size is clamped into its range
    static int ClampSize(int value, int min)
    {
        return value == 0 ? 0 : Mathf.Clamp(value, min, MAX_SIZE);
    }

    // 0 or less is no cap; any other cap is clamped into its range
    static int ClampFrameCap(int value)
    {
        return value <= 0 ? 0 : Mathf.Clamp(value, MIN_FRAME_CAP, MAX_FRAME_CAP);
    }

    ///<summary>
    /// Reads saved settings on top of the defaults. Unreadable lines are skipped and values are
    /// clamped, in case the file was edited or damaged
    ///</summary>
    public static GameSettings Parse(string text, GameSettings defaults)
    {
        GameSettings settings = defaults.Copy();

        foreach (string line in (text ?? "").Split('\n'))
        {
            string[] pair = line.Split('=');
            // The one key that isn't a number: kept as written (LanguageRules.Pick checks it)
            if (pair.Length == 2 && pair[0].Trim() == "language")
            {
                settings.language = pair[1].Trim();
                continue;
            }
            if (pair.Length != 2 || !int.TryParse(pair[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                continue;

            switch (pair[0].Trim())
            {
                case "bgm":
                    settings.bgmPosition = Mathf.Clamp(value, 0, MAX_VOLUME_POSITION);
                    break;
                case "sfx":
                    settings.sfxPosition = Mathf.Clamp(value, 0, MAX_VOLUME_POSITION);
                    break;
                case "fullscreen":
                    settings.fullscreenPosition = Mathf.Clamp(value, 0, 1);
                    break;
                case "quality":
                    settings.qualityLevel = Mathf.Clamp(value, 0, GraphicsQuality.LEVEL_COUNT - 1);
                    break;
                case "exclusive":
                    settings.exclusiveFullscreen = Mathf.Clamp(value, 0, 1);
                    break;
                case "width":
                    settings.width = ClampSize(value, MIN_WIDTH);
                    break;
                case "height":
                    settings.height = ClampSize(value, MIN_HEIGHT);
                    break;
                case "vsync":
                    settings.vsync = Mathf.Clamp(value, 0, 1);
                    break;
                case "framecap":
                    settings.frameCap = ClampFrameCap(value);
                    break;
                case "master":
                    settings.masterPosition = Mathf.Clamp(value, 0, MAX_MASTER_POSITION);
                    break;
                case "bgmute":
                    settings.backgroundMute = Mathf.Clamp(value, 0, 1);
                    break;
                case "split":
                    settings.splitLayout = Mathf.Clamp(value, 0, (int)SplitLayout.SideBySide);
                    break;
                case "reducemotion":
                    settings.reduceMotion = Mathf.Clamp(value, 0, 1);
                    break;
                case "units":
                    settings.units = Mathf.Clamp(value, 0, 1);
                    break;
                case "rumble":
                    settings.rumble = Mathf.Clamp(value, 0, 1);
                    break;
                case "rumblestrength":
                    settings.rumbleStrength = Mathf.Clamp(value, (int)RumbleLevel.Low, (int)RumbleLevel.Strong);
                    break;
                case "colourblind":
                    settings.colourblind = Mathf.Clamp(value, 0, 1);
                    break;
                case "textsize":
                    settings.textSize = Mathf.Clamp(value, 0, TextSize.SCALES.Length - 1);
                    break;
                case "length":
                    settings.matchLength = Mathf.Clamp(value, 0, (int)MatchLength.Long);
                    break;
                case "steals":
                    settings.steals = Mathf.Clamp(value, 0, 1);
                    break;
                case "golden":
                    settings.goldenOrder = Mathf.Clamp(value, 0, 1);
                    break;
                case "bots":
                    settings.bots = Mathf.Clamp(value, 0, 1);
                    break;
                case "mode":
                    settings.mode = Mathf.Clamp(value, 0, (int)GameMode.HotPotato);
                    break;
                case "waves":
                    settings.waves = HouseRules.Nearest(HouseRules.WaveChoices, value);
                    break;
                case "speed":
                    settings.speed = HouseRules.Nearest(HouseRules.SpeedChoices, value);
                    break;
                case "lowgravity":
                    settings.lowGravity = Mathf.Clamp(value, 0, 1);
                    break;
                case "highgravity":
                    settings.highGravity = Mathf.Clamp(value, 0, 1);
                    break;
                case "bounce":
                    settings.bounce = Mathf.Clamp(value, (int)BounceLevel.Low, (int)BounceLevel.High);
                    break;
                case "tutorial":
                    settings.tutorial = Mathf.Clamp(value, 0, 1);
                    break;
                case "round":
                    settings.roundMinutes = HouseRules.Nearest(HouseRules.RoundChoices, value);
                    break;
                case "prompts":
                    settings.promptMode = Mathf.Clamp(value, (int)PromptMode.Auto, (int)PromptMode.Keyboard);
                    break;
                case "playernames":
                    settings.playerNames = Mathf.Clamp(value, 0, 1);
                    break;
                case "pausefocus":
                    settings.pauseOnFocusLoss = Mathf.Clamp(value, 0, 1);
                    break;
                case "hints":
                    settings.hintsSeen = Mathf.Max(value, 0);
                    break;
                case "onlineMatches":
                    settings.onlineMatches = Mathf.Max(value, 0);
                    break;
            }
        }

        return settings;
    }
}
