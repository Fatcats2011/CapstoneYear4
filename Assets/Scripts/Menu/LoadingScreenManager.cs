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

    ///<summary>
    /// Shows a confirm button for every player, packed left to right in slot order
    ///</summary>
    public void InitalizeButtonGameobjects(PlayerRoster roster)
    {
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
        ButtonColors[playerPos].gameObject.SetActive(true);
    }

}
