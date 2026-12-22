using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The loading canvas's old pieces (the painted picture, the leaderboard, the old ready prompt and buttons): hidden while
/// the live page shows and put back as they were when it clears. The player strip draws the ready press meanwhile
/// (LoadingScreenManager hands it over). They also come back when the page's code fails, so the load still shows something
/// </summary>
public sealed class OldLoadingPieces
{
    readonly Transform canvas, page;
    readonly List<(GameObject piece, bool wasActive)> hidden = new List<(GameObject, bool)>();
    bool isHidden;

    public OldLoadingPieces(Transform canvas, Transform page)
    {
        this.canvas = canvas;
        this.page = page;
    }

    /// <summary>Hides every child of the canvas but the page (once until Restore)</summary>
    public void Hide()
    {
        if (isHidden)
            return;
        isHidden = true;
        foreach (Transform child in canvas)
        {
            if (child == page)
                continue;
            hidden.Add((child.gameObject, child.gameObject.activeSelf));
            child.gameObject.SetActive(false);
        }
    }

    /// <summary>Puts the hidden pieces back as they were</summary>
    public void Restore()
    {
        foreach ((GameObject piece, bool wasActive) old in hidden)
            if (old.piece != null)
                old.piece.SetActive(old.wasActive);
        hidden.Clear();
        isHidden = false;
    }
}
