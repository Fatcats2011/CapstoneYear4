using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// DoA/Setup/Options Lift Show puts OptionsLiftShow on the Options screen's car-lift picture ("Options Canvas/Selector
/// Ghost Image" in the open scene, Alex Player Testing) and hands it the layer sprites (Assets/Sprites/OptionsLift, cut
/// from Options02.png). Running it again only refreshes the sprites. Save the scene afterwards
/// </summary>
public static class OptionsLiftSetup
{
    public const string FOLDER = "Assets/Sprites/OptionsLift/";
    public const string ART = "Assets/Sprites/Options02.png";
    const string CANVAS = "Options Canvas";
    const string PICTURE = "Selector Ghost Image";

    /// <summary>The layers bottom to top, and the OptionsLiftShow field each goes in</summary>
    public static readonly string[] LAYERS = { "Lift_Back", "Yellow_Body", "Yellow_Wrench", "Green_Body", "Green_Eyes", "Lift_Front", "Green_Arm" };
    static readonly string[] FIELDS = { "liftBack", "yellowBody", "yellowWrench", "greenBody", "greenEyes", "liftFront", "greenArm" };

    [MenuItem("DoA/Setup/Options Lift Show")]
    static void Run()
    {
        GameObject picture = FindPicture(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        if (picture == null)
        {
            Debug.LogError("Options lift: no " + CANVAS + "/" + PICTURE + " in the open scene");
            return;
        }
        OptionsLiftShow show = picture.GetComponent<OptionsLiftShow>();
        if (show == null)
            show = Undo.AddComponent<OptionsLiftShow>(picture);
        Assign(show);
        EditorSceneManager.MarkSceneDirty(picture.scene);
        Selection.activeGameObject = picture;
        Debug.Log("Options lift: set up on " + CANVAS + "/" + PICTURE + " (save the scene)");
    }

    /// <summary>Hands a show the layer sprites; false when one is missing</summary>
    public static bool Assign(OptionsLiftShow show)
    {
        SerializedObject fields = new SerializedObject(show);
        bool all = true;
        for (int i = 0; i < LAYERS.Length; i++)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(FOLDER + LAYERS[i] + ".png");
            all &= sprite != null;
            fields.FindProperty(FIELDS[i]).objectReferenceValue = sprite;
        }
        fields.ApplyModifiedPropertiesWithoutUndo();
        return all;
    }

    static GameObject FindPicture(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != CANVAS)
                continue;
            Transform picture = root.transform.Find(PICTURE);
            if (picture != null)
                return picture.gameObject;
        }
        return null;
    }
}
