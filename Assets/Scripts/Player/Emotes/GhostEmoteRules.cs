/// <summary>
/// Which emote may start while another plays, and how soon it can come again
/// </summary>
public static class GhostEmoteRules
{
    /// <summary>Higher wins. Every lobby, countdown and results action is 50</summary>
    public static int Priority(GhostAction action)
    {
        switch (action)
        {
            case GhostAction.FistShake: return 100;
            case GhostAction.Cackle: return 90;
            case GhostAction.SeeingStars: return 80;
            case GhostAction.JumpScare: return 70;
            case GhostAction.DeliveryFlourish:
            case GhostAction.Materialise: return 60;
            // A wall hit cuts into a Wheee or anything lower, never a steal's, a bump's, a scare's or a delivery's
            case GhostAction.WallBump: return 55;
            // A landing's squash cuts the Wheee short as the ghost comes down (it eases out there anyway)
            case GhostAction.Landing: return 51;
            case GhostAction.Wheee: return 50;
            case GhostAction.HoldYourHat: return 40;
            // A rival shaving past cuts into anything calmer than a boost
            case GhostAction.NearMiss: return 35;
            case GhostAction.TreasureHold: return 30;
            case GhostAction.Taunt:
            case GhostAction.BigWave:
            case GhostAction.Raspberry: return 25;
            case GhostAction.SideEye: return 20;
            case GhostAction.Scheme: return 15;
            case GhostAction.Bored: return 10;
            // The driving moves that come by themselves: under everything else. A lean into a turn cuts into the calmer
            // ones (so the ghost always leans with its scooter), a look at a rival into a cruise or a parcel check
            case GhostAction.TurnLean: return 9;
            case GhostAction.LookBack:
            case GhostAction.SideGlance: return 8;
            case GhostAction.Cruise: return 6;
            case GhostAction.ParcelCheck: return 5;
            default: return 50;
        }
    }

    /// <summary>Seconds before the same action can start again</summary>
    public static float Cooldown(GhostAction action)
    {
        switch (action)
        {
            // Short ones, so a button held or mashed can't loop the same emote back to back
            case GhostAction.Taunt:
            case GhostAction.BigWave:
            case GhostAction.Raspberry:
            // Scraping along a wall hits it again and again: one sway, not a stutter
            case GhostAction.WallBump: return 1.5f;
            case GhostAction.Cackle:
            case GhostAction.FistShake:
            case GhostAction.DeliveryFlourish: return 2f;
            case GhostAction.SeeingStars:
            case GhostAction.Wheee: return 3f;
            // Bots and players boost every few seconds: one in every few boosts, not each one
            case GhostAction.HoldYourHat: return 20f;
            case GhostAction.JumpScare: return 5f;
            case GhostAction.TreasureHold:
            case GhostAction.SideEye: return 8f;
            case GhostAction.Scheme: return 10f;
            case GhostAction.Bored: return 12f;
            // The driving moves: a landing at most every few jumps' worth; the rest seldom enough that each still
            // surprises (DrivingEmoteRules also waits for a quiet spell and rolls a chance)
            case GhostAction.Landing: return 2.5f;
            case GhostAction.NearMiss: return 6f;
            case GhostAction.TurnLean: return 6f;
            case GhostAction.SideGlance: return 10f;
            case GhostAction.LookBack: return 12f;
            case GhostAction.Cruise:
            case GhostAction.ParcelCheck: return 14f;
            default: return 0f;
        }
    }

    /// <summary>
    /// False while cooling down. With nothing playing it is true. Otherwise only a higher priority interrupts
    /// </summary>
    public static bool CanStart(GhostAction next, GhostAction? playing, float cooldownLeft)
    {
        if (cooldownLeft > 0f)
        {
            return false;
        }

        if (!playing.HasValue)
        {
            return true;
        }

        return Priority(next) > Priority(playing.Value);
    }
}
