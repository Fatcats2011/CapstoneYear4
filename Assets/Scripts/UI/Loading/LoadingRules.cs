/// <summary>The decisions behind the loading screens that are about rules, not drawing</summary>
public static class LoadingRules
{
    /// <summary>
    /// The rules the match about to load plays by. HouseRules.Playing is only set as the match starts, so on a client during
    /// the first load it is the last match's: a client reads the host's shared rules instead (what ModeLobbyCard.Rules
    /// does), and with nothing shared yet, or on the host and offline, the rules picked here (normal in a public lobby)
    /// </summary>
    public static HouseRules ForPreMatch(bool isClient, int? sharedPacked, HouseRules current, bool publicLobby)
    {
        if (isClient && sharedPacked.HasValue)
            return HouseRules.Unpack(sharedPacked.Value);
        return current.ForMatch(publicLobby);
    }
}
