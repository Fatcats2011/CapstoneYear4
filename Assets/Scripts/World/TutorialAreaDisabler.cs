using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Removes the tutorial's area (its lanes, walls, arrows and triggers) when it's not in use: as the match opens when this
/// match has no tutorial (TutorialManager.Skipping: off in MATCH RULES, a rematch, online), else once the first wave starts
/// </summary>
public class TutorialAreaDisabler : MonoBehaviour
{
    [Tooltip("Area to be disabled.")]
    [SerializeField] private GameObject TutorialGO;

    private void OnEnable()
    {
        GameManager.Instance.OnSwapStartingCutscene += DisableUnused;
        GameManager.Instance.OnSwapBegin += DisableGround;
    }

    private void OnDisable()
    {
        GameManager.Instance.OnSwapStartingCutscene -= DisableUnused;
        GameManager.Instance.OnSwapBegin -= DisableGround;
    }

    // Before the opening cutscene shows it. Nobody stands there: without the tutorial everyone starts in the city
    // (SpawnManager.PlacePlayersAtStart)
    private void DisableUnused()
    {
        if (TutorialManager.Skipping)
            TutorialGO.SetActive(false);
    }

    private void DisableGround()
    {
        StartCoroutine(DisableCountdown());
    }

    private IEnumerator DisableCountdown()
    {
        yield return new WaitForSeconds(1f);
        TutorialGO.SetActive(false);
    }
}
