using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// DoA/Setup/Results Stage builds the results stage (ResultsStage) into Prefabs/Results Stage.prefab: the podium,
/// banner and beam models (tools/results-stage/build_models.py) dressed as an awards stage (polished wood, gold bands
/// and plaques, purple carpet on the steps' tops), the banner's two world-space lines in the screen title's font, the
/// step and roaming spotlights with their beams, the crowd's light, a crowd of twelve of the players' own ghosts off
/// their scooters (the ghost model from PlayerAvatar, in the game's colours and hats), confetti, the step and waiting
/// spots and the camera marks. It then places it in the mansion courtyard (FinalAreaScene) where the old
/// podium stood, deletes the old podium and its grass, stands the mayor and first lady with the crowd, lists the
/// mansion's windows to dim, and lets the results camera draw the stage's darkening volume. It places one in the city too,
/// for a match with no golden round (ResultsCitySetup). Running it again finds what
/// is there and sets it up again, adding nothing twice. The old P1 to P4 spots stay as the no-stage fallback
/// (ResultsMovementController). See docs/superpowers/specs/2026-12-20-results-stage-design.md
/// </summary>
public static class ResultsStageSetup
{
    public const string PREFAB = "Assets/Prefabs/Results Stage.prefab";
    public const string COURTYARD = "Assets/Scenes/FinalAreaScene.unity";

    /// <summary>This build of the stage: a prefab made by an older one is built again by EnsureBuilt</summary>
    internal const int VERSION = 10;

    /// <summary>The show's sounds, one file per ResultsCue in the enum's order (DrumStop makes none), made by tools/results-stage/build_sounds.sh</summary>
    const string SOUNDS = "Assets/Audio/SFX/Results/";
    static readonly string[] CUE_FILES = { "drumroll_loop", "drum_slow", null, "cymbal", "murmur_loop", "cheer", "cheer_big", "spotlight", "tick" };

    /// <summary>The mixer group every game effect plays through: the options' effects volume sets it (SoundManager.SetSFX)</summary>
    const string MIXER = "Assets/Audio/Mixer.mixer";
    internal const string EFFECTS_GROUP = "SFX";

    const string MODELS = "Assets/Models/Results Stage/";
    const string PODIUM_MODEL = MODELS + "Podium.fbx";
    const string BANNER_MODEL = MODELS + "Banner.fbx";
    const string BEAM_MODEL = MODELS + "Beam.fbx";
    const string MATERIALS = MODELS + "Materials/";
    const string TEXTURES = MODELS + "Textures/";
    const string WOOD_TEXTURE = TEXTURES + "Results Wood.png";
    const string CARPET_TEXTURE = TEXTURES + "Results Carpet.png";
    const string WOOD = MATERIALS + "Results Wood.mat";
    const string CARPET = MATERIALS + "Results Carpet.mat";
    const string GOLD = MATERIALS + "Results Gold.mat";
    const string DIGIT = MATERIALS + "Results Digit.mat";
    const string CLOTH = MATERIALS + "Results Banner Cloth.mat";
    const string POSTS = MATERIALS + "Results Banner Posts.mat";
    const string BEAM = MATERIALS + "Results Beam.mat";
    const string BANNER_TEXT = MATERIALS + "Results Banner Text.mat";
    const string BANNER_MODE = MATERIALS + "Results Banner Mode.mat";
    const string CONFETTI = MATERIALS + "Results Confetti.mat";
    const string VOLUME_PROFILE = MATERIALS + "Results Stage Volume.asset";
    const string BEAM_SHADER = "DoA/Results Beam";
    const string CONFETTI_SHADER = "Universal Render Pipeline/Particles/Unlit";
    const string LIT_SHADER = "Universal Render Pipeline/Lit";

    /// <summary>The screen title's font (the courtyard's "Employee of The Month")</summary>
    const string TITLE_FONT = "Assets/Fonts/jcandlestick norm.asset";

    // ---- The awards stage's look: dark polished wood with a soft shine, the carpet the UI's purple family but deeper
    // than a purple ghost, so one still reads on it
    static readonly Color WOOD_COLOUR = new Color(0.5f, 0.28f, 0.14f);
    const float WOOD_SMOOTHNESS = 0.62f;
    static readonly Color CARPET_COLOUR = new Color(0.33f, 0.09f, 0.46f);
    const float CARPET_SMOOTHNESS = 0.08f;

    // ---- The crowd's ghosts: the one a player's scooter carries (its body, rig, hat and animator), in the game's colours
    // and hats (the title screen's lists)
    const string PLAYER_AVATAR = "Assets/Prefabs/Player Prefabs/PlayerAvatar.prefab";
    const string PLAYER_GHOST = ScooterLook.MODEL + "/Player Model";
    const string HATS = "Assets/Scriptable Ojects/Player Hats";
    const string COLOURS = "Assets/Scriptable Ojects/Player Colors";

    // ---- The podium, in metres, by place (0: first); the same as tools/results-stage/build_models.py. The steps stand
    // on a wide base (its top BASE_H up); each step's top is from the ground
    internal static readonly float[] STEP_TOPS = { 2.85f, 2.15f, 1.6f, 1.25f };
    internal static readonly float[] STEP_WIDTHS = { 4.4f, 2.8f, 2.8f, 2.8f };
    internal const float DEPTH = 3.2f;
    const float BASE_H = 0.45f;
    const float BASE_SIDE = 1f, BASE_FRONT = 1.4f, BASE_BACK = 1.6f; // past the steps' sides, front and back
    static readonly int[] COLUMNS = RevealRules.STEPS_FROM_LEFT; // places from the audience's left: second, first, third, fourth

    // ---- The banner: behind the podium's middle, standing on the base; its cloth as the model makes it
    const float BANNER_BEHIND = 0.8f;  // from the podium's back edge to the posts
    internal const float CLOTH_W = 10f;
    const float CLOTH_H = 2.5f;
    const float BANNER_BOTTOM = 6.4f;  // above the base
    const float CLOTH_BULGE = 0.06f;
    const float TEXT_IN_FRONT = 0.04f; // the lines float this far in front of the cloth's middle
    const float TEXT_UNITS = 100f;     // canvas units per metre
    const float TEXT_MARGIN = 0.05f;   // each side of the cloth left clear, as a share of its width
    const float TITLE_MAX = 140f, TITLE_MIN = 24f;
    const float MODE_MAX = 80f, MODE_MIN = 16f;
    // As the screen title: a white title, the mode in gold, with an outline and the font's shadow, drawn after the beams
    // so they never wash it. The words are in the world, so the stage's darkening (-0.9 stops) and the Neutral tonemapper
    // reach them: their faces are brighter than white to come out white (TITLE_GLOW), and the mode's gold is deeper and
    // less bright (MODE_GLOW) so the tonemapper's shoulder, which pulls every bright colour towards pale yellow, leaves
    // it the screen's gold (about 1, 0.82, 0.25 on screen). Measured by ResultsStageTests.Banner_ReadsBright_FromTheGroupMark
    static readonly Color TITLE_COLOUR = Color.white;
    static readonly Color MODE_COLOUR = new Color(1f, 0.7f, 0.25f);
    const float TITLE_GLOW = 12f;
    const float MODE_GLOW = 4f;
    const float TEXT_OUTLINE = 0.22f;
    const int TEXT_QUEUE = 3100;       // after the beams (Transparent, 3000)
    const float BEAM_APEX_FADE = 0.4f; // the beams fade in over their top 40 %: soft where they cross the banner

    // ---- The lights: hung high (above the picture) in front of their steps
    const float LIGHT_HEIGHT = 14f;
    const float LIGHT_FORWARD = 4f;    // in front of the podium's front edge
    const float LIGHT_RANGE = 40f;
    const float STEP_SPOT_MARGIN = 0.6f; // the step light's cone reaches this far past its step's half width
    const float ROAM_SPOT_ANGLE = 16f;
    const float ROAM_ACROSS = 6f;      // the roaming lights' distance either side of the middle
    const float ROAM_FORWARD = 7f;
    // The wash: a soft, neutral light from in front on the podium's faces and the crowd, so the wood reads brown and
    // the carpet purple rather than everything taking the night's purple
    const float WASH_HEIGHT = 7f;
    const float WASH_FORWARD = 11f;
    const float WASH_ANGLE = 110f;
    const float WASH_INTENSITY = 95f;
    static readonly Color WASH_COLOUR = new Color(0.93f, 0.94f, 0.9f);

    // ---- The crowd: six either side of the podium in two loose, staggered rows (x out from the base's side, z from the
    // podium's middle), each a little bigger or smaller and hovering a little higher or lower than the next. Each is
    // the players' ghost at its size on a scooter or a little smaller (CROWD_SIZES, never bigger: the players are the
    // stars), its tail CROWD_TAIL_CLEAR (and its lift) over the
    // paving, dressed in a colour and a hat by its place (CROWD_HAT_STEP shares no factor with the eight hats, so the
    // six in a group never repeat a colour or a hat)
    const int CROWD = 12;
    const float CROWD_OUT = 2.2f;      // the nearest one's middle, past the base's side
    const float CROWD_TAIL_CLEAR = 0.15f;
    const int CROWD_HAT_STEP = 5;
    static readonly Vector2[] GROUP_PLACES =
    {
        new Vector2(0f, 0.5f), new Vector2(2.1f, 0.1f), new Vector2(4.2f, 0.6f),
        new Vector2(1.0f, 2.8f), new Vector2(3.1f, 2.5f), new Vector2(5.2f, 3.0f),
    };
    static readonly float[] CROWD_SIZES = { 0.85f, 0.88f, 0.9f, 0.97f, 0.94f, 1f }; // the front row the smaller
    static readonly float[] CROWD_LIFTS = { 0f, 0.15f, 0.04f, 0.22f, 0.08f, 0.3f };
    const float CROWD_TURN_JITTER = 12f; // degrees each looks off the first step, so they don't stand drilled
    static readonly string[] GUESTS = { "Civilia_mayor", "Civilia_first_lady" };
    const float GUEST_HOVER = 1.28f;   // their height above the paving where the scene had them
    const float GUEST_IN = 1.4f;       // past the base's side
    const float GUEST_FORWARD = -2.6f; // in front of the podium's middle

    // ---- Confetti: falling from above the first step over the podium
    const float CONFETTI_HEIGHT = 9.5f;
    const int CONFETTI_MAX = 700;

    // ---- The waiting row, in front of the podium
    const float WAITING_FORWARD = 2.8f; // from the podium's front edge

    // ---- The camera marks: an eye and the point it looks at, in the stage's space
    struct Shot { public Vector3 Eye, At; }
    const float WINNER_TOWARDS = 0.5f; // the Winner shot's middle, from the banner's (0) to the first step's (1)
    static Shot ShotOf(StageShot shot)
    {
        float first = ColumnCentre(0);
        switch (shot)
        {
            case StageShot.Wide: return new Shot { Eye = new Vector3(0f, 6.8f, -21f), At = new Vector3(0f, 3.6f, 0f) };
            // High and looking down, so the waiting row stands above the cards' strip and the banner's top still shows
            case StageShot.Reveal: return new Shot { Eye = new Vector3(0f, 7.5f, -18f), At = new Vector3(0f, 2.2f, -1f) };
            // Pushed in on the winner, halfway to the banner's middle so the whole banner, its top included, stays in
            case StageShot.Winner: return new Shot { Eye = new Vector3(first * WINNER_TOWARDS, 5.4f, -11.5f), At = new Vector3(first * WINNER_TOWARDS, 4.9f, 0f) };
            default: return new Shot { Eye = new Vector3(0f, 5f, -16f), At = new Vector3(0f, 3.3f, 0f) };
        }
    }

    // ---- The courtyard: where the old podium stood, turned this far from facing the old camera (see the marks)
    static readonly Vector3 COURTYARD_POSITION = new Vector3(-92.2f, 39.4f, -1419.1f);
    const float OLD_CAMERA_YAW = 131.4f;
    const float COURTYARD_TURN = 30f;
    const string WINDOW_MATERIAL = "Light";
    const string MANSION = "Mansion";
    const string OLD_PODIUM = "Podium";
    const string OLD_GRASS = "Podium Grass";
    const string OLD_BORDER = "Border"; // the old grass bed's stone rim

    [MenuItem("DoA/Setup/Results Stage")]
    static void Run()
    {
        Build();
        Debug.Log("Results stage: built into " + PREFAB + " and placed in " + COURTYARD + " and " + ResultsCitySetup.CITY);
    }

    /// <summary>Builds the prefab and places it in the courtyard and the city (ResultsCitySetup), whatever is there</summary>
    internal static void Build()
    {
        BuildPrefab();
        PlaceInCourtyard();
        ResultsCitySetup.Place();
    }

    /// <summary>Builds whatever is missing: nothing when the prefab is current and the courtyard and city have the stage</summary>
    public static void EnsureBuilt()
    {
        if (!PrefabCurrent())
            BuildPrefab();
        if (!CourtyardSetUp())
            PlaceInCourtyard();
        if (!ResultsCitySetup.SetUp())
            ResultsCitySetup.Place();
    }

    static bool PrefabCurrent()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB);
        ResultsStage stage = prefab != null ? prefab.GetComponent<ResultsStage>() : null;
        return stage != null && stage.Built == VERSION && AssetDatabase.LoadAssetAtPath<Material>(BEAM) != null;
    }

    // The scene names the prefab and has no old podium (read from the file: opening the scene is slow)
    static bool CourtyardSetUp()
    {
        string guid = AssetDatabase.AssetPathToGUID(PREFAB);
        string scene = File.ReadAllText(COURTYARD);
        return !string.IsNullOrEmpty(guid) && scene.Contains(guid)
               && !Regex.IsMatch(scene, "^  m_Name: (" + OLD_PODIUM + "|" + OLD_GRASS + ")\\r?$", RegexOptions.Multiline);
    }

    // ---------------------------------------------------------------- The prefab

    static void BuildPrefab()
    {
        Directory.CreateDirectory(MATERIALS);
        foreach (string model in new[] { PODIUM_MODEL, BANNER_MODEL, BEAM_MODEL })
            MeshesOnly(model);
        Materials();

        bool existing = File.Exists(PREFAB);
        GameObject root = existing ? PrefabUtility.LoadPrefabContents(PREFAB) : new GameObject("Results Stage");
        try
        {
            BuildStage(root);
            PrefabUtility.SaveAsPrefabAsset(root, PREFAB);
        }
        finally
        {
            if (existing)
                PrefabUtility.UnloadPrefabContents(root);
            else
                Object.DestroyImmediate(root);
        }
    }

    static void BuildStage(GameObject root)
    {
        ResultsStage stage = Get<ResultsStage>(root);
        Transform show = Child(root.transform, "Show");
        show.gameObject.SetActive(true);

        // The podium: a mesh per step (with the box a ball stands on), its band, carpet, plaque and digit
        Transform podium = Child(show, "Podium");
        foreach (MeshPart part in Parts(PODIUM_MODEL))
        {
            string material = part.Name.StartsWith("Step") || part.Name == "Base" ? WOOD
                : part.Name.StartsWith("Carpet") ? CARPET
                : part.Name.StartsWith("Plaque") || part.Name.StartsWith("Trim") || part.Name == "Base Trim" ? GOLD
                : DIGIT;
            MeshRenderer renderer = MeshChild(podium, part, material);
            if (part.Name == "Base")
            {
                BoxCollider floor = Get<BoxCollider>(renderer.gameObject);
                floor.center = new Vector3(0f, BASE_H / 2f, (BASE_BACK - BASE_FRONT) / 2f);
                floor.size = new Vector3(STEP_WIDTHS.Sum() + 2f * BASE_SIDE, BASE_H, DEPTH + BASE_FRONT + BASE_BACK);
            }
            if (part.Name.StartsWith("Step"))
            {
                int place = int.Parse(part.Name.Substring(5)) - 1;
                BoxCollider box = Get<BoxCollider>(renderer.gameObject);
                box.center = new Vector3(ColumnCentre(place), STEP_TOPS[place] / 2f, 0f);
                box.size = new Vector3(STEP_WIDTHS[place], STEP_TOPS[place], DEPTH);
            }
        }

        Transform tops = Child(root.transform, "Step Tops");
        Transform[] stepTops = new Transform[STEP_TOPS.Length];
        for (int place = 0; place < stepTops.Length; place++)
        {
            stepTops[place] = Child(tops, "Step " + (place + 1));
            stepTops[place].localPosition = new Vector3(ColumnCentre(place), STEP_TOPS[place], 0f);
        }

        // The banner, behind the first step, and its lines
        Transform banner = Child(show, "Banner");
        banner.localPosition = new Vector3(0f, BASE_H, DEPTH / 2f + BANNER_BEHIND);
        foreach (MeshPart part in Parts(BANNER_MODEL))
            MeshChild(banner, part, part.Name == "Cloth" ? CLOTH : part.Name == "Trim" ? GOLD : POSTS);
        TMP_Text[] lines = BannerText(banner);

        // The lights: one per step, one roaming per player (a stand-off can hold everyone, each under its own), one on the crowd
        Transform lights = Child(show, "Lights");
        Light[] stepLights = new Light[STEP_TOPS.Length];
        Renderer[] stepBeams = new Renderer[STEP_TOPS.Length];
        for (int place = 0; place < stepLights.Length; place++)
        {
            Vector3 at = new Vector3(ColumnCentre(place), STEP_TOPS[place], 0f);
            Vector3 from = new Vector3(ColumnCentre(place), LIGHT_HEIGHT, -DEPTH / 2f - LIGHT_FORWARD);
            float reach = Vector3.Distance(from, at);
            float angle = 2f * Mathf.Atan((STEP_WIDTHS[place] / 2f + STEP_SPOT_MARGIN) / reach) * Mathf.Rad2Deg;
            stepLights[place] = Spot(lights, "Step Light " + (place + 1), from, at, angle);
            stepBeams[place] = BeamOf(stepLights[place].transform, reach, angle);
        }
        Light[] roamLights = new Light[Constants.MAX_PLAYERS];
        Renderer[] roamBeams = new Renderer[Constants.MAX_PLAYERS];
        for (int i = 0; i < roamLights.Length; i++)
        {
            // The first two at the outside (the ones a reveal sweeps with), the others between them
            float across = i < 2 ? (i == 0 ? -1f : 1f) : (i == 2 ? -1f : 1f) / 3f;
            Vector3 from = new Vector3(across * ROAM_ACROSS, LIGHT_HEIGHT, -DEPTH / 2f - ROAM_FORWARD);
            Vector3 at = new Vector3(0f, 0f, -DEPTH / 2f - WAITING_FORWARD);
            roamLights[i] = Spot(lights, "Roam Light " + (i + 1), from, at, ROAM_SPOT_ANGLE);
            roamBeams[i] = BeamOf(roamLights[i].transform, Vector3.Distance(from, at), ROAM_SPOT_ANGLE);
        }
        Light wash = Spot(lights, "Crowd Wash", new Vector3(0f, WASH_HEIGHT, -DEPTH / 2f - WASH_FORWARD), new Vector3(0f, 1.5f, 0f), WASH_ANGLE);
        wash.color = WASH_COLOUR;
        wash.intensity = WASH_INTENSITY;

        ResultsCrowd crowd = Crowd(show);
        ParticleSystem confetti = Confetti(show);

        // Spots and marks: transforms only, outside what is shown
        Transform waiting = Child(root.transform, "Waiting Row");
        waiting.localPosition = new Vector3(0f, 0f, -DEPTH / 2f - WAITING_FORWARD);
        Transform markHolder = Child(root.transform, "Marks");
        StageShot[] shots = (StageShot[])System.Enum.GetValues(typeof(StageShot));
        Transform[] marks = new Transform[shots.Length];
        foreach (StageShot shot in shots)
        {
            Shot pose = ShotOf(shot);
            Transform mark = Child(markHolder, shot.ToString());
            mark.localPosition = pose.Eye;
            mark.localRotation = Quaternion.LookRotation(pose.At - pose.Eye, Vector3.up);
            marks[(int)shot] = mark;
        }

        // The darkening, and the show's sounds (all silent until chosen)
        Volume volume = Get<Volume>(root);
        volume.isGlobal = true;
        volume.priority = 10f;
        volume.weight = 0f;
        volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VOLUME_PROFILE);
        ResultsSound sound = BuildSound(root);

        SerializedObject fields = new SerializedObject(stage);
        fields.FindProperty("show").objectReferenceValue = show.gameObject;
        Set(fields, "stepTops", stepTops);
        fields.FindProperty("waitingRow").objectReferenceValue = waiting;
        Set(fields, "marks", marks);
        Set(fields, "stepLights", stepLights);
        Set(fields, "stepBeams", stepBeams);
        Set(fields, "roamLights", roamLights);
        Set(fields, "roamBeams", roamBeams);
        fields.FindProperty("crowdWash").objectReferenceValue = wash;
        fields.FindProperty("crowd").objectReferenceValue = crowd;
        fields.FindProperty("confetti").objectReferenceValue = confetti;
        fields.FindProperty("sound").objectReferenceValue = sound;
        fields.FindProperty("title").objectReferenceValue = lines[0];
        fields.FindProperty("mode").objectReferenceValue = lines[1];
        fields.FindProperty("volume").objectReferenceValue = volume;
        fields.FindProperty("built").intValue = VERSION;
        fields.ApplyModifiedPropertiesWithoutUndo();

        // Closed: every light as Close leaves it, nothing shown
        for (int place = 0; place < stepLights.Length; place++)
            stage.LightStep(place, false);
        for (int i = 0; i < roamLights.Length; i++)
            stage.Roam(i, Vector3.zero, 0f);
        wash.enabled = false;
        foreach (Renderer beam in stepBeams.Concat(roamBeams))
            beam.SetPropertyBlock(null); // property blocks aren't saved: the beams start as their material has them, hidden
        show.gameObject.SetActive(false);
    }

    /// <summary>A place's step's middle across the podium (the podium centred on 0)</summary>
    internal static float ColumnCentre(int place)
    {
        float x = -STEP_WIDTHS.Sum() / 2f;
        foreach (int column in COLUMNS)
        {
            if (column == place)
                return x + STEP_WIDTHS[column] / 2f;
            x += STEP_WIDTHS[column];
        }
        return 0f;
    }

    static TMP_Text[] BannerText(Transform banner)
    {
        RectTransform canvas = (RectTransform)Child(banner, "Banner Text", true);
        Get<Canvas>(canvas.gameObject).renderMode = RenderMode.WorldSpace;
        canvas.sizeDelta = new Vector2(CLOTH_W, CLOTH_H) * TEXT_UNITS;
        canvas.localScale = Vector3.one / TEXT_UNITS;
        canvas.localPosition = new Vector3(0f, BANNER_BOTTOM + CLOTH_H / 2f, -CLOTH_BULGE - TEXT_IN_FRONT);
        canvas.localRotation = Quaternion.identity; // read by a camera looking along +z: the audience's

        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TITLE_FONT);
        TMP_Text title = Line(canvas, "Title", font, TextMaterial(font, BANNER_TEXT, TITLE_GLOW), new Vector2(TEXT_MARGIN, 0.36f), new Vector2(1f - TEXT_MARGIN, 0.94f), TITLE_MAX, TITLE_MIN, TITLE_COLOUR);
        TMP_Text mode = Line(canvas, "Mode", font, TextMaterial(font, BANNER_MODE, MODE_GLOW), new Vector2(TEXT_MARGIN * 2f, 0.08f), new Vector2(1f - TEXT_MARGIN * 2f, 0.36f), MODE_MAX, MODE_MIN, MODE_COLOUR);
        title.text = "EMPLOYEE OF THE MONTH";
        mode.text = "STANDARD";
        return new[] { title, mode };
    }

    // A banner line's look: the font's own material (its shadow) with a face this much brighter than white (alpha 1,
    // so the background blends as usual) and an outline, drawn late
    static Material TextMaterial(TMP_FontAsset font, string path, float glow)
    {
        Material material = Asset(path, font.material.shader);
        material.CopyPropertiesFromMaterial(font.material);
        material.SetColor("_FaceColor", new Color(glow, glow, glow, 1f));
        material.SetFloat("_OutlineWidth", TEXT_OUTLINE);
        material.SetColor("_OutlineColor", Color.black);
        material.EnableKeyword("OUTLINE_ON");
        material.renderQueue = TEXT_QUEUE;
        EditorUtility.SetDirty(material);
        return material;
    }

    static TMP_Text Line(Transform canvas, string name, TMP_FontAsset font, Material look, Vector2 min, Vector2 max, float largest, float smallest, Color colour)
    {
        RectTransform rect = (RectTransform)Child(canvas, name, true);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        TextMeshProUGUI text = Get<TextMeshProUGUI>(rect.gameObject);
        if (font != null)
            text.font = font;
        text.fontSharedMaterial = look;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.enableAutoSizing = true;
        text.fontSizeMax = largest;
        text.fontSizeMin = smallest;
        text.color = colour;
        text.raycastTarget = false;
        text.overflowMode = TextOverflowModes.Overflow;
        return text;
    }

    static Light Spot(Transform parent, string name, Vector3 from, Vector3 at, float angle)
    {
        Transform holder = Child(parent, name);
        holder.localPosition = from;
        holder.localRotation = Quaternion.LookRotation(at - from, Vector3.up);
        Light light = Get<Light>(holder.gameObject);
        light.type = LightType.Spot;
        light.lightmapBakeType = LightmapBakeType.Realtime;
        light.renderMode = LightRenderMode.ForcePixel;
        light.shadows = LightShadows.None;
        light.range = LIGHT_RANGE;
        light.spotAngle = angle;
        light.innerSpotAngle = angle * 0.6f;
        return light;
    }

    // A light's visible beam: the cone model along the light, reaching what it lights
    static Renderer BeamOf(Transform light, float length, float angle)
    {
        MeshPart cone = Parts(BEAM_MODEL).First();
        cone.Position = Vector3.zero;
        cone.Rotation = Quaternion.FromToRotation(Vector3.down, Vector3.forward); // the cone's down along the light
        MeshRenderer beam = MeshChild(light, cone, BEAM);
        beam.shadowCastingMode = ShadowCastingMode.Off;
        beam.receiveShadows = false;
        beam.lightProbeUsage = LightProbeUsage.Off;
        beam.reflectionProbeUsage = ReflectionProbeUsage.Off;
        ResultsStage.Stretch(beam, length, angle);
        return beam;
    }

    static ResultsCrowd Crowd(Transform show)
    {
        Transform holder = Child(show, "Crowd");
        ResultsCrowd crowd = Get<ResultsCrowd>(holder.gameObject);
        float side = STEP_WIDTHS.Sum() / 2f + BASE_SIDE + CROWD_OUT;
        Vector3 first = new Vector3(ColumnCentre(0), 0f, 0f);
        Transform avatarGhost = AssetDatabase.LoadAssetAtPath<GameObject>(PLAYER_AVATAR).transform.Find(PLAYER_GHOST);
        PlayerColorInformationSO[] colours = All<PlayerColorInformationSO>(COLOURS);
        PlayerHatInformationSO[] hats = All<PlayerHatInformationSO>(HATS);
        Transform[] members = new Transform[CROWD];
        for (int i = 0; i < CROWD; i++)
        {
            string name = "Crowd Ghost " + (i + 1);
            Transform member = Child(holder, name);
            Transform ghost = member.Find("Ghost");
            if (ghost == null)
                ghost = StandingGhost(avatarGhost, member);
            int n = i % GROUP_PLACES.Length;
            ghost.localPosition = Vector3.zero;
            ghost.localRotation = Quaternion.Euler(0f, 90f, 0f); // the model faces its -x (on the scooter, the nose)
            ghost.localScale = avatarGhost.lossyScale;
            Dress(ghost, colours[i % colours.Length], hats[i * CROWD_HAT_STEP % hats.Length]);

            Vector2 place = GROUP_PLACES[n];
            float x = i < CROWD / 2 ? -side - place.x : side + place.x;
            member.localScale = Vector3.one * CROWD_SIZES[n];
            Vector3 look = first - new Vector3(x, 0f, place.y);
            float jitter = ((i * 7) % 5 - 2) / 2f * CROWD_TURN_JITTER;
            member.localRotation = Quaternion.Euler(0f, Quaternion.LookRotation(look).eulerAngles.y + jitter, 0f);
            // Its tail CROWD_TAIL_CLEAR and its lift over the paving, as it stands at rest
            member.localPosition = new Vector3(x, 0f, place.y);
            float tail = holder.InverseTransformPoint(ghost.GetComponentInChildren<SkinnedMeshRenderer>(true).bounds.min).y;
            member.localPosition = new Vector3(x, CROWD_TAIL_CLEAR + CROWD_LIFTS[n] - tail, place.y);
            members[i] = member;
        }
        // Anything else there is from an older build (the city's pedestrians stood here)
        foreach (Transform old in holder.Cast<Transform>().Where(t => !members.Contains(t)).ToArray())
            Object.DestroyImmediate(old.gameObject);
        SerializedObject fields = new SerializedObject(crowd);
        Set(fields, "members", members);
        fields.ApplyModifiedPropertiesWithoutUndo();
        return crowd;
    }

    // The players' ghost on its own: a copy of the one on the scooter (its body, rig, hat holder and animator), and
    // nothing of the game's beyond its looks
    static Transform StandingGhost(Transform avatarGhost, Transform member)
    {
        GameObject ghost = Object.Instantiate(avatarGhost.gameObject, member, false);
        ghost.name = "Ghost";
        System.Reflection.Assembly game = typeof(ResultsStage).Assembly;
        foreach (MonoBehaviour script in ghost.GetComponentsInChildren<MonoBehaviour>(true).Where(s => s.GetType().Assembly == game))
            Object.DestroyImmediate(script);
        foreach (Component part in ghost.GetComponentsInChildren<Collider>(true).Cast<Component>()
                     .Concat(ghost.GetComponentsInChildren<AudioSource>(true)).Concat(ghost.GetComponentsInChildren<Light>(true))
                     .Concat(ghost.GetComponentsInChildren<TrailRenderer>(true)).Concat(ghost.GetComponentsInChildren<ParticleSystem>(true)))
            Object.DestroyImmediate(part);
        return ghost.transform;
    }

    // A colour on its body and a hat, or none (as ScooterLook.ShowColour and ShowHat, with the shared assets)
    static void Dress(Transform ghost, PlayerColorInformationSO colour, PlayerHatInformationSO hat)
    {
        SkinnedMeshRenderer body = ghost.Find(ScooterLook.GHOST.Substring(PLAYER_GHOST.Length + 1)).GetComponent<SkinnedMeshRenderer>();
        Material[] slots = body.sharedMaterials;
        slots[0] = colour.colorMaterial;
        body.sharedMaterials = slots;

        Transform holder = ghost.Find(ScooterLook.HAT.Substring(PLAYER_GHOST.Length + 1));
        holder.gameObject.SetActive(hat.displayHat);
        if (!hat.displayHat)
            return;
        holder.GetComponent<MeshFilter>().sharedMesh = hat.hatMesh;
        holder.GetComponent<MeshRenderer>().sharedMaterial = hat.hatMaterial;
        holder.localPosition = hat.hatPosition;
        holder.localRotation = Quaternion.Euler(hat.hatRotation);
        holder.localScale = hat.hatScale;
    }

    static T[] All<T>(string folder) where T : Object
    {
        return AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { folder })
            .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, System.StringComparer.Ordinal)
            .Select(AssetDatabase.LoadAssetAtPath<T>).Where(a => a != null).ToArray();
    }

    static ParticleSystem Confetti(Transform show)
    {
        Transform holder = Child(show, "Confetti");
        holder.localPosition = new Vector3(ColumnCentre(0), CONFETTI_HEIGHT, 0f);
        holder.localRotation = Quaternion.identity;
        ParticleSystem confetti = Get<ParticleSystem>(holder.gameObject);
        confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = confetti.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 10f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.17f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 0.1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = CONFETTI_MAX;
        Gradient colours = new Gradient();
        colours.SetKeys(new[]
        {
            new GradientColorKey(new Color(1f, 0.8f, 0.2f), 0f), new GradientColorKey(new Color(0.95f, 0.25f, 0.4f), 0.25f),
            new GradientColorKey(new Color(0.3f, 0.85f, 1f), 0.5f), new GradientColorKey(new Color(0.6f, 0.35f, 1f), 0.75f),
            new GradientColorKey(Color.white, 1f),
        }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        main.startColor = new ParticleSystem.MinMaxGradient(colours) { mode = ParticleSystemGradientMode.RandomColor };

        ParticleSystem.EmissionModule emission = confetti.emission;
        emission.rateOverTime = 0f;
        ParticleSystem.ShapeModule shape = confetti.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(CLOTH_W + 2f, 0.2f, DEPTH + 2f);
        ParticleSystem.RotationOverLifetimeModule spin = confetti.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
        ParticleSystem.NoiseModule flutter = confetti.noise;
        flutter.enabled = true;
        flutter.strength = 0.5f;
        flutter.frequency = 0.4f;

        ParticleSystemRenderer renderer = Get<ParticleSystemRenderer>(holder.gameObject);
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(CONFETTI);
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return confetti;
    }

    // The stage's models come in as meshes only: no materials (the setup gives them the game's), cameras, lights or
    // animation. Set here rather than by an import hook, which would have every model in the project imported again
    static void MeshesOnly(string path)
    {
        ModelImporter model = AssetImporter.GetAtPath(path) as ModelImporter;
        if (model == null)
            throw new System.InvalidOperationException("Results stage: no model at " + path + " (run tools/results-stage/build_models.py)");
        if (model.materialImportMode == ModelImporterMaterialImportMode.None && !model.importCameras && !model.importLights
            && !model.importAnimation && model.animationType == ModelImporterAnimationType.None && !model.importBlendShapes)
            return;
        model.materialImportMode = ModelImporterMaterialImportMode.None;
        model.importCameras = false;
        model.importLights = false;
        model.importAnimation = false;
        model.animationType = ModelImporterAnimationType.None;
        model.importBlendShapes = false;
        model.SaveAndReimport();
    }

    // ---------------------------------------------------------------- Materials

    static void Materials()
    {
        Shader lit = Shader.Find(LIT_SHADER);
        Lit(WOOD, lit, WOOD_COLOUR, 0f, WOOD_SMOOTHNESS, ModelTexture(WOOD_TEXTURE));
        Lit(CARPET, lit, CARPET_COLOUR, 0f, CARPET_SMOOTHNESS, ModelTexture(CARPET_TEXTURE));
        Lit(GOLD, lit, new Color(0.86f, 0.63f, 0.22f), 0.85f, 0.6f);
        Lit(DIGIT, lit, new Color(0.09f, 0.06f, 0.05f), 0.2f, 0.4f);
        Lit(CLOTH, lit, new Color(0.38f, 0.05f, 0.2f), 0f, 0.18f);
        Lit(POSTS, lit, new Color(0.07f, 0.07f, 0.08f), 0.6f, 0.45f);
        Material beam = Asset(BEAM, Shader.Find(BEAM_SHADER));
        beam.SetFloat("_ApexFade", BEAM_APEX_FADE);
        EditorUtility.SetDirty(beam);
        Material confetti = Asset(CONFETTI, Shader.Find(CONFETTI_SHADER));
        confetti.SetColor("_BaseColor", Color.white);
        EditorUtility.SetDirty(confetti);

        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VOLUME_PROFILE);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VOLUME_PROFILE);
        }
        if (!profile.TryGet(out ColorAdjustments exposure))
        {
            exposure = profile.Add<ColorAdjustments>();
            exposure.name = nameof(ColorAdjustments);
            AssetDatabase.AddObjectToAsset(exposure, profile);
        }
        exposure.postExposure.Override(-0.9f);
        if (!profile.TryGet(out Vignette vignette))
        {
            vignette = profile.Add<Vignette>();
            vignette.name = nameof(Vignette);
            AssetDatabase.AddObjectToAsset(vignette, profile);
        }
        vignette.intensity.Override(0.4f);
        vignette.smoothness.Override(0.45f);
        EditorUtility.SetDirty(exposure);
        EditorUtility.SetDirty(vignette);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
    }

    static void Lit(string path, Shader shader, Color colour, float metallic, float smoothness, Texture2D texture = null)
    {
        Material material = Asset(path, shader);
        material.SetColor("_BaseColor", colour);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        if (texture != null)
            material.SetTexture("_BaseMap", texture);
        EditorUtility.SetDirty(material);
    }

    // A texture the model script made (tools/results-stage/build_models.py)
    static Texture2D ModelTexture(string path)
    {
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (texture == null)
            throw new System.InvalidOperationException("Results stage: no texture at " + path + " (run tools/results-stage/build_models.py)");
        return texture;
    }

    static Material Asset(string path, Shader shader)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
            material.shader = shader;
        return material;
    }

    // ---------------------------------------------------------------- The courtyard

    static void PlaceInCourtyard()
    {
        Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(COURTYARD);
        bool wasOpen = scene.isLoaded;
        if (!wasOpen)
            scene = EditorSceneManager.OpenScene(COURTYARD, OpenSceneMode.Additive);
        try
        {
            ResultsStage stage = Find<ResultsStage>(scene);
            if (stage == null)
            {
                GameObject made = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB), scene);
                stage = made.GetComponent<ResultsStage>();
            }
            Transform at = stage.transform;
            at.SetPositionAndRotation(COURTYARD_POSITION, Quaternion.Euler(0f, OLD_CAMERA_YAW + COURTYARD_TURN, 0f));

            ResultsMovementController moves = Find<ResultsMovementController>(scene);
            GameObject results = moves != null ? (GameObject)new SerializedObject(moves).FindProperty("enableThisForResults").objectReferenceValue : null;
            if (results != null)
            {
                foreach (string old in new[] { OLD_PODIUM, OLD_GRASS, OLD_BORDER })
                {
                    Transform gone = results.transform.Find(old);
                    if (gone != null)
                        Object.DestroyImmediate(gone.gameObject);
                }
            }

            // The mayor and first lady stand at the front of the crowd, either side
            Transform[] guests = GUESTS.Select(name => results != null ? results.transform.Find(name) : null).Where(t => t != null).ToArray();
            float side = STEP_WIDTHS.Sum() / 2f + BASE_SIDE + GUEST_IN;
            Vector3 first = at.TransformPoint(new Vector3(ColumnCentre(0), 0f, 0f));
            for (int i = 0; i < guests.Length; i++)
            {
                Vector3 spot = at.TransformPoint(new Vector3(i == 0 ? -side : side, 0f, GUEST_FORWARD));
                Vector3 look = first - spot;
                look.y = 0f;
                guests[i].SetPositionAndRotation(spot + Vector3.up * GUEST_HOVER, Quaternion.LookRotation(look, Vector3.up));
            }
            SerializedObject crowd = new SerializedObject(stage.GetComponentInChildren<ResultsCrowd>(true));
            Set(crowd, "guests", guests);
            crowd.ApplyModifiedPropertiesWithoutUndo();

            // The mansion's glowing windows
            Renderer[] windows = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(true))
                .Where(r => PathOf(r.transform).Contains(MANSION) && r.sharedMaterials.Any(m => m != null && m.name == WINDOW_MATERIAL))
                .ToArray();
            SerializedObject fields = new SerializedObject(stage);
            Set(fields, "dimWhenOpen", windows);
            fields.ApplyModifiedPropertiesWithoutUndo();

            // The results camera draws post-processing, so the stage's darkening shows
            Camera results3d = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>(true)).FirstOrDefault(c => c.name == "ResutsCamera");
            if (results3d != null)
            {
                UniversalAdditionalCameraData data = results3d.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                EditorUtility.SetDirty(data);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        finally
        {
            if (!wasOpen)
                EditorSceneManager.CloseScene(scene, true);
        }
    }

    // ---------------------------------------------------------------- Helpers

    struct MeshPart
    {
        public string Name;
        public Mesh Mesh;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;
    }

    // A model's meshes, each with its place in the model
    static MeshPart[] Parts(string model)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(model);
        if (asset == null)
            throw new System.InvalidOperationException("Results stage: no model at " + model + " (run tools/results-stage/build_models.py)");
        return asset.GetComponentsInChildren<MeshFilter>(true).Select(f => new MeshPart
        {
            Name = f.name,
            Mesh = f.sharedMesh,
            Position = asset.transform.InverseTransformPoint(f.transform.position),
            Rotation = Quaternion.Inverse(asset.transform.rotation) * f.transform.rotation,
            Scale = f.transform.lossyScale,
        }).ToArray();
    }

    static MeshRenderer MeshChild(Transform parent, MeshPart part, string material)
    {
        Transform child = Child(parent, part.Name);
        child.localPosition = part.Position;
        child.localRotation = part.Rotation;
        child.localScale = part.Scale;
        Get<MeshFilter>(child.gameObject).sharedMesh = part.Mesh;
        MeshRenderer renderer = Get<MeshRenderer>(child.gameObject);
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(material);
        return renderer;
    }

    // A child by name, made when missing (as a UI object when ui)
    // The show's sounds: the root's own source for the one-shots, a looping one each for the drum and the murmur, all on the
    // effects mixer group, and the clips by cue
    static ResultsSound BuildSound(GameObject root)
    {
        AudioMixerGroup effects = null;
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(MIXER))
        {
            AudioMixer mixer = asset as AudioMixer;
            if (mixer != null && mixer.FindMatchingGroups(EFFECTS_GROUP).Length > 0)
                effects = mixer.FindMatchingGroups(EFFECTS_GROUP)[0];
        }

        AudioSource shots = Voice(Get<AudioSource>(root), false, effects);
        AudioSource drum = Voice(Get<AudioSource>(Child(root.transform, "Drum").gameObject), true, effects);
        AudioSource murmur = Voice(Get<AudioSource>(Child(root.transform, "Murmur").gameObject), true, effects);

        ResultsSound sound = Get<ResultsSound>(root);
        SerializedObject fields = new SerializedObject(sound);
        fields.FindProperty("shots").objectReferenceValue = shots;
        fields.FindProperty("drum").objectReferenceValue = drum;
        fields.FindProperty("murmur").objectReferenceValue = murmur;
        SerializedProperty clips = fields.FindProperty("clips");
        clips.arraySize = CUE_FILES.Length;
        for (int cue = 0; cue < CUE_FILES.Length; cue++)
        {
            if (CUE_FILES[cue] != null)
                Import(SOUNDS + CUE_FILES[cue] + ".ogg");
            clips.GetArrayElementAtIndex(cue).objectReferenceValue = CUE_FILES[cue] != null
                ? AssetDatabase.LoadAssetAtPath<AudioClip>(SOUNDS + CUE_FILES[cue] + ".ogg") : null;
        }
        fields.ApplyModifiedPropertiesWithoutUndo();
        return sound;
    }

    // A clip's import: decoded and loaded with the scene so the first cue never stalls on it (the longest, the murmur,
    // is 12 s: about 2 MB decoded, and a test reads every clip's samples, which only a decoded clip gives)
    static void Import(string path)
    {
        AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
        if (importer == null)
            return;
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        AudioClipLoadType load = AudioClipLoadType.DecompressOnLoad;
        if (settings.loadType == load && settings.preloadAudioData && !importer.loadInBackground)
            return;
        settings.loadType = load;
        settings.preloadAudioData = true;
        importer.defaultSampleSettings = settings;
        importer.loadInBackground = false;
        importer.SaveAndReimport();
    }

    static AudioSource Voice(AudioSource source, bool loop, AudioMixerGroup group)
    {
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.loop = loop;
        source.volume = 1f;
        source.outputAudioMixerGroup = group;
        return source;
    }

    static Transform Child(Transform parent, string name, bool ui = false)
    {
        Transform child = parent.Find(name);
        if (child == null)
        {
            GameObject made = ui ? new GameObject(name, typeof(RectTransform)) : new GameObject(name);
            child = made.transform;
            child.SetParent(parent, false);
        }
        return child;
    }

    static T Get<T>(GameObject on) where T : Component
    {
        T found = on.GetComponent<T>();
        return found != null ? found : on.AddComponent<T>();
    }

    static T Find<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T found = root.GetComponentInChildren<T>(true);
            if (found != null)
                return found;
        }
        return null;
    }

    static void Set(SerializedObject fields, string name, Object[] values)
    {
        SerializedProperty list = fields.FindProperty(name);
        list.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    static string PathOf(Transform t)
    {
        string path = t.name;
        for (Transform p = t.parent; p != null; p = p.parent)
            path = p.name + "/" + path;
        return path;
    }
}
