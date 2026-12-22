using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// The results in the city (Design Scene(Main)), for a match with no golden round: the results stage
/// (ResultsStageSetup's prefab) north-west of the market square's fountain, its banner to the south so the clocktower stands
/// behind the first step and the fountain to one side, everything over dry paving clear of the canal. With it the
/// courtyard's results screen (Results Canvas, the courtyard's version of it) and a results camera with the courtyard's
/// settings, off until the results. The stage's show stays hidden while the match plays. Run by ResultsStageSetup:
/// running it again sets the same things up again, adding nothing twice
/// </summary>
internal static class ResultsCitySetup
{
    public const string CITY = "Assets/Scenes/Design Scene(Main).unity";
    internal const string CANVAS = "Assets/Prefabs/UI/Results Canvas.prefab";
    internal const string CLOCKTOWER = "Clock Tower_Textured";
    internal const string FOUNTAIN = "Fountain_Center";

    const string AREA = "Results Area";        // the city's results things, together
    const string CAMERA = "Results Camera";
    const string COURTYARD_CAMERA = "ResutsCamera";

    // The stage's place: on the square's paving (1.04 m up), north-west of the fountain, its banner to the south. Chosen
    // from a survey of the square (drops every 2 m): every spot and mark stands on the paving, the Wide mark 6 m and more
    // short of the canal, the crowd clear of the market stalls and the fountain, the Wide mark clear of the tall
    // building to the west; seen from the marks the clocktower stands behind the first step and the fountain some 20
    // degrees to its left
    static readonly Vector3 POSITION = new Vector3(22f, 1.04f, 5.5f);
    const float YAW = 174f;

    // The results camera draws over every player's view (CameraBudget.Covers), like the courtyard's
    const float CAMERA_DEPTH = 100f;

    /// <summary>Whether the city has its stage, results screen and camera (read from the file: opening the scene is slow)</summary>
    internal static bool SetUp()
    {
        string scene = File.ReadAllText(CITY);
        string stage = AssetDatabase.AssetPathToGUID(ResultsStageSetup.PREFAB);
        string canvas = AssetDatabase.AssetPathToGUID(CANVAS);
        return !string.IsNullOrEmpty(stage) && scene.Contains(stage) && scene.Contains(canvas)
               && scene.Contains("m_Name: " + CAMERA);
    }

    /// <summary>Places the stage, the results screen and the camera in the city, whatever is there</summary>
    internal static void Place()
    {
        Scene city = Open(CITY, out bool cityWasOpen);
        Scene courtyard = Open(ResultsStageSetup.COURTYARD, out bool courtyardWasOpen);
        try
        {
            Transform area = Area(city);

            // The stage, hidden until the results
            ResultsStage stage = Find<ResultsStage>(city);
            if (stage == null)
                stage = ((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ResultsStageSetup.PREFAB), city)).GetComponent<ResultsStage>();
            stage.transform.SetParent(area, false);
            stage.transform.SetPositionAndRotation(POSITION, Quaternion.Euler(0f, YAW, 0f));
            stage.transform.Find("Show").gameObject.SetActive(false);
            SerializedObject crowd = new SerializedObject(stage.GetComponentInChildren<ResultsCrowd>(true));
            crowd.FindProperty("guests").arraySize = 0; // the city has no guests (the courtyard's mayor and first lady)
            crowd.ApplyModifiedPropertiesWithoutUndo();
            SerializedObject fields = new SerializedObject(stage);
            fields.FindProperty("dimWhenOpen").arraySize = 0;
            fields.ApplyModifiedPropertiesWithoutUndo();

            // The camera, set as the courtyard's: off until the results, then over every view with no old camera move
            Camera from = courtyard.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>(true)).First(c => c.name == COURTYARD_CAMERA);
            Transform camAt = area.Find(CAMERA);
            if (camAt == null)
            {
                camAt = new GameObject(CAMERA).transform;
                camAt.SetParent(area, false);
            }
            Camera cam = camAt.GetComponent<Camera>();
            if (cam == null)
                cam = camAt.gameObject.AddComponent<Camera>();
            UnityEditorInternal.ComponentUtility.CopyComponent(from);
            UnityEditorInternal.ComponentUtility.PasteComponentValues(cam);
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            UnityEditorInternal.ComponentUtility.CopyComponent(from.GetUniversalAdditionalCameraData());
            UnityEditorInternal.ComponentUtility.PasteComponentValues(data);
            data.renderPostProcessing = true; // the stage's darkening
            data.volumeTrigger = null;
            cam.enabled = false;
            cam.depth = CAMERA_DEPTH;
            cam.rect = new Rect(0f, 0f, 1f, 1f);
            cam.targetTexture = null;
            foreach (Animator move in camAt.GetComponents<Animator>())
                Object.DestroyImmediate(move);
            Transform wide = stage.Mark(StageShot.Wide);
            camAt.SetPositionAndRotation(wide.position, wide.rotation);
            EditorUtility.SetDirty(cam);
            EditorUtility.SetDirty(data);

            // The results screen, as the courtyard has it, made again each time
            ResultsMenu old = Find<ResultsMenu>(city);
            if (old != null)
                Object.DestroyImmediate(PrefabUtility.GetOutermostPrefabInstanceRoot(old.gameObject) ?? old.gameObject);
            ResultsMenu theirs = Find<ResultsMenu>(courtyard);
            GameObject screen = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CANVAS), city);
            screen.transform.SetParent(area, false);
            CopyInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(theirs.gameObject), screen);
            ResultsMenu menu = screen.GetComponentInChildren<ResultsMenu>(true);
            SerializedObject menuFields = new SerializedObject(menu);
            menuFields.FindProperty("cam").objectReferenceValue = cam;
            menuFields.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(city);
            EditorSceneManager.SaveScene(city);
        }
        finally
        {
            if (!courtyardWasOpen)
                EditorSceneManager.CloseScene(courtyard, true);
            if (!cityWasOpen)
                EditorSceneManager.CloseScene(city, true);
        }
    }

    // A prefab instance made like another of the same prefab: its overrides (none pointing into the other's scene), the
    // objects it took out, and the objects it added
    static void CopyInstance(GameObject from, GameObject to)
    {
        PropertyModification[] mods = PrefabUtility.GetPropertyModifications(from)
            .Where(m => m.objectReference == null || EditorUtility.IsPersistent(m.objectReference)).ToArray();
        PrefabUtility.SetPropertyModifications(to, mods);

        List<KeyValuePair<Object, Transform>> mine = to.GetComponentsInChildren<Transform>(true)
            .Select(t => new KeyValuePair<Object, Transform>(PrefabUtility.GetCorrespondingObjectFromSource(t), t))
            .Where(p => p.Key != null).ToList();
        HashSet<Object> kept = new HashSet<Object>(from.GetComponentsInChildren<Transform>(true)
            .Select(t => (Object)PrefabUtility.GetCorrespondingObjectFromSource(t)).Where(s => s != null));
        foreach (KeyValuePair<Object, Transform> pair in mine)
            if (pair.Value != null && !kept.Contains(pair.Key))
                Object.DestroyImmediate(pair.Value.gameObject);

        Dictionary<Object, Transform> bySource = mine.Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value);
        foreach (Transform added in from.GetComponentsInChildren<Transform>(true))
        {
            if (PrefabUtility.GetCorrespondingObjectFromSource(added) != null || added.parent == null)
                continue;
            Object parentSource = PrefabUtility.GetCorrespondingObjectFromSource(added.parent);
            if (parentSource == null || !bySource.TryGetValue(parentSource, out Transform under))
                continue; // inside an added object: copied with it
            GameObject copy = Object.Instantiate(added.gameObject, under, false);
            copy.name = added.name;
            copy.transform.SetSiblingIndex(added.GetSiblingIndex());
        }
    }

    static Scene Open(string path, out bool wasOpen)
    {
        Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
        wasOpen = scene.isLoaded;
        return wasOpen ? scene : EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
    }

    static Transform Area(Scene city)
    {
        GameObject area = city.GetRootGameObjects().FirstOrDefault(r => r.name == AREA);
        if (area == null)
        {
            area = new GameObject(AREA);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(area, city);
        }
        return area.transform;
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
}
