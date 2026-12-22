using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class LoadingScreenManager : SingletonMonobehaviour<LoadingScreenManager>
{
    [Header("Loading Screen Information")]
    [SerializeField] internal GameObject textConfirm;
    [SerializeField] internal Transform[] buttonPositions;

    [SerializeField] internal GameObject[] ButtonGameobjects;
    [SerializeField] GameObject[] ButtonColors;

    // The live loading page's player strip while one shows: it draws the ready press, and the old objects stay hidden.
    // None (no live page: no loading canvas, or the page failed and fell back): the old objects do
    PlayerStrip LiveStrip()
    {
        Canvas canvas = GetComponent<Canvas>();
        LoadingScreenView view = canvas != null ? LoadingScreenView.Existing(canvas) : null;
        return view != null ? view.LiveStrip : null;
    }

    ///<summary>
    /// Asks every player to ready up: on the live page each person's card shows their ready button; else a confirm button
    /// for every player, packed left to right in slot order
    ///</summary>
    public void InitalizeButtonGameobjects(PlayerRoster roster)
    {
        PlayerStrip strip = LiveStrip();
        if (strip != null)
        {
            strip.PromptReady();
            return;
        }

        int buttons = 0;

        foreach (PlayerSlot player in roster.Players)
        {
            // A CPU driver has no A to press (a local golden round's load)
            if (player.IsBot)
                continue;

            ButtonGameobjects[player.Index].gameObject.transform.position = buttonPositions[buttons].transform.position;

            // Enables buttons required for players
            ButtonGameobjects[player.Index].gameObject.SetActive(true);

            buttons++;
        }

        ButtonGlyphs.AttachUnder(textConfirm); // PRESS A, or the key, of the device in use
        textConfirm.SetActive(true);
    }

    ///<summary>
    /// Disables all buttons after they are not needed
    ///</summary>
    public IEnumerator DisableButtonGameobjects()
    {
        yield return new WaitForSeconds(1f);

        // Set Buttons to false
        for (int i = 0; i < 4; i++)
        {
            ButtonGameobjects[i].gameObject.SetActive(false);
            ButtonColors[i].gameObject.SetActive(false);
        }

        textConfirm.SetActive(false);
    }

    ///<summary>
    /// Confirms button for one player
    ///</summary>
    public void ConfirmButton(int playerPos)
    {
        PlayerStrip strip = LiveStrip();
        if (strip != null)
        {
            strip.MarkReady(playerPos);
            return;
        }

        ButtonColors[playerPos].gameObject.SetActive(true);
    }

}
