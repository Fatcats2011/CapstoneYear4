# Platform and vendor terms for game telemetry, and what the repository already collects

Researched December 2026. Web sources were read through a summarising fetch tool, so re-open a page before quoting it verbatim. Repository facts come from branch `steam-phase1a` (checked against `main` where said).

## 1. Steam / Valve rules on collecting player data

### Takeaway
No public Valve rule found that bans or specifically governs a developer's own in-game telemetry. The explicit public duties are in the Steam Web API Terms (they apply to the Web API and "Steam Data") and in the store process (EULA goes in its own EULA slot; non-Steam accounts must be disclosed).

### Cited Findings
- Web API Terms: "You will post a privacy policy regarding the use of nonpublic end user data", and you must follow it. — [Steam Web API Terms of Use](https://steamcommunity.com/dev/apiterms)
- Web API Terms: Steam data about a user is retrieved only as requested by that end user; you inform the user what Steam Data you store; data is stored in the country or countries your privacy policy names; never intercept or store the Steam password; no unsolicited marketing using the API or Steam Data; Valve may suspend or terminate use at any time without notice. — [Steam Web API Terms](https://steamcommunity.com/dev/apiterms)
- Steam's Privacy Policy tells users that developers and publishers get certain information through the Steamworks API (at minimum, ownership of the game); persona name and avatar are accessible that way; data tied to a Steam ID can be queried. It points users to each game's store page to see which Steamworks services the game uses. — [Steam Privacy Policy](https://store.steampowered.com/privacy_agreement/)
- Steam Subscriber Agreement: subscriptions may carry extra terms, for example a game's own EULA; Valve takes no responsibility for third-party content (subject to mandatory law). — [Steam Subscriber Agreement](https://store.steampowered.com/subscriber_agreement/)
- Store review: a EULA goes in the app admin EULA section, not the Legal Lines field; if players must accept a EULA or terms in game, add it under Installation > EULA; a required non-Steam account must be disclosed under 3rd Party Accounts; an online server or login needs test details for reviewers. The page says nothing about privacy policies or data collection. — [Steamworks Review Process](https://partner.steamgames.com/doc/store/review_process)
- Store descriptions may not link to other websites; there are dedicated link fields, including for your own website. — [Steamworks store page editing](https://partner.steamgames.com/doc/store/editing)
- Valve ended Google Analytics support on Steam store pages (1 July 2023) on customer-privacy grounds. This concerns store pages, not in-game telemetry. — [Steamworks Google Analytics page](https://partner.steamgames.com/doc/marketing/google_analytics)
- Some developers publish a combined EULA and privacy policy in the Steam EULA slot (developer practice, not a Valve rule). — [example EULA](https://store.steampowered.com/eula/5185890_eula_0)

### Inferences
- The game calls the Steamworks SDK, not the Web API (no HTTP client code found). The Web API Terms would bite if a backend calls the Web API (for example to validate auth tickets or fetch player summaries). Using them as the minimum standard for Steam names/IDs anyway is prudent.
- Likely missteps: uploading Steam ID, persona name or avatar without saying so; reusing them for marketing; keeping them after they are no longer needed; publishing a leaderboard or heat map with names; storing data somewhere other than the policy says; putting the EULA/policy text in the store description or Legal Lines.

### Gaps
- The Steam Distribution Agreement is not public; no public statement of its data clauses was found. The developer should search their own signed copy and the Steamworks SDK Access Agreement for "personal", "data", "privacy".
- No Steamworks page was found defining a store-page "privacy policy URL" field or requiring opt-in consent for in-game analytics. Not proof that none exists; check the logged-in Steamworks admin and docs.

## 2. Cloudflare (Workers + D1 on the free plan)

### Takeaway
The DPA is incorporated into the self-serve agreement, but the developer remains the controller. The main traps are Workers Logs keeping request metadata (possibly client IPs) by default, D1 jurisdiction being fixed at creation, and free-plan limits causing errors (not charges) with Free Services terminable at any time.

### Cited Findings
- Self-Serve Subscription Agreement section 6.1: Cloudflare handles Personal Data under its DPA, "hereby incorporated by reference"; covers EU/UK data protection law personal data and CCPA personal information. — [Cloudflare Self-Serve Subscription Agreement](https://www.cloudflare.com/terms/)
- DPA (v6.4, effective 3 April 2026): the customer is Controller and has sole responsibility for accuracy, quality and legality of Personal Data; processing may occur outside the EEA; SCCs apply to restricted transfers; Cloudflare states it complies with the Data Privacy Framework. The DPA page itself does not mention free accounts. — [Cloudflare DPA](https://www.cloudflare.com/cloudflare-customer-dpa/)
- Free Services end at Cloudflare's termination "in our sole discretion", with no liability for harm arising from Free Services; suspension may be with or without notice. Also prohibited: collecting credit card information on web properties on Free Services, and storing protected health information without written consent. — [Self-Serve Agreement](https://www.cloudflare.com/terms/)
- Observability is enabled by default on all newly created Workers. Each invocation logs request URL (with query string after redaction), method, request headers and selected `request.cf` properties. Redaction is heuristic: "Logs can retain client IP addresses in headers such as cf-connecting-ip", and unmatched query values. Request bodies are not in invocation logs. — [Workers Logs](https://developers.cloudflare.com/workers/observability/logs/workers-logs/)
- Controls: `observability.enabled: false`, or `logs.invocation_logs: false`, `redact_query_string: true`, sampling. Anything passed to `console.log` is stored. Maximum retention 7 days; free ingestion 500 MB/day. Without a Customer Metadata Boundary setting, logs may be stored in Cloudflare core data centers globally. — [Workers Logs](https://developers.cloudflare.com/workers/observability/logs/workers-logs/), [Wrangler configuration](https://developers.cloudflare.com/workers/wrangler/configuration/)
- D1 jurisdictions `eu`, `us`, `fedramp` restrict where the database runs and persists; set only at creation, cannot be added or changed later. Location hints are not guarantees. Default location is near where the create request came from. Jurisdiction does not stop Workers elsewhere from accessing the database. — [D1 data location](https://developers.cloudflare.com/d1/configuration/data-location/)
- D1 free plan: since 1 September 2026, exceeding daily row read/write limits makes queries fail until 00:00 UTC; stored data unaffected; email alert. At the storage limit, inserts fail until data is deleted. Overage billing is described for the paid tier. — [D1 limit enforcement](https://developers.cloudflare.com/changelog/post/2026-09-01-d1-free-tier-limit-enforcement/), [D1 pricing FAQ](https://developers.cloudflare.com/d1/platform/pricing/)
- Workers free: 100,000 requests/day, then Error 1027; routes can be set fail open or fail closed. — [Workers limits](https://developers.cloudflare.com/workers/platform/limits/)
- WAF rate limiting rules on Free: 1 rule, IP characteristic only, 10 s counting period, 10 s block. — [Rate limiting rules](https://developers.cloudflare.com/waf/rate-limiting-rules/)
- Workers Rate Limiting binding: periods of 10 or 60 s; counts are approximate, eventually consistent and per Cloudflare location. — [Rate limit binding](https://developers.cloudflare.com/workers/runtime-apis/bindings/rate-limit/)
- D1 can undelete a deleted database for up to 7 days. — [D1 changelog](https://developers.cloudflare.com/changelog/product/d1/)

### Inferences
- A privacy notice saying "we do not collect IP addresses" would likely be false with default logging on. Either turn invocation logs off or disclose them.
- IP-based rate limiting is itself processing of IP addresses and belongs in the notice.
- Choose D1 jurisdiction before the first write. A deletion promise should account for any platform backup/restore window as well as the live tables.
- With no payment method on the free plan the risk is data loss/outage rather than a bill, since over-limit events are dropped with errors.
- Rate limiting rules are zone-scoped in the docs' setup guides, so a `workers.dev` URL probably cannot use them; the binding is the alternative.

### Gaps
- No page read confirms whether the Rate Limiting binding is included on Workers Free.
- The rate limiting page does not state outright that a custom domain is required.
- D1 point-in-time recovery (Time Travel) retention was not checked; it matters for deletion requests.
- Cloudflare's own network-level retention of IPs (outside Workers Logs) was not researched.
- A search result showed a Self-Serve Agreement version dated effective 15 January 2027; check it ([terms-update](https://www.cloudflare.com/terms-update/)).

## 3. Unity 2022.3: data the player sends by default and the developer's duties

### Takeaway
The project has every Unity cloud service switched off, but `submitAnalytics: 1` (the hardware statistics flag) is set and the legacy analytics module is included. Whether a shipped build actually contacts Unity is unconfirmed; only a network capture of a release build settles it.

### Cited Findings
- Repo: `UnityAnalyticsSettings`, `CrashReportingSettings`, `PerformanceReportingSettings`, ads, purchasing and the top-level connect switch are all `m_Enabled: 0`. — [UnityConnectSettings.asset](file:///D:/.PersonalWork/DoA/CapstoneYear4/ProjectSettings/UnityConnectSettings.asset)
- Repo: `submitAnalytics: 1`, `usePlayerLog: 1`, `enableCrashReportAPI: 0`, `cloudEnabled: 0`, but a `cloudProjectId` and organization ID are set. Editor version 2022.3.62f3. — [ProjectSettings.asset](file:///D:/.PersonalWork/DoA/CapstoneYear4/ProjectSettings/ProjectSettings.asset)
- Repo: `manifest.json` includes `com.unity.modules.unityanalytics` and `unitywebrequest`; no Unity Analytics, Cloud Diagnostics or other Unity Gaming Services package is listed. — [manifest.json](file:///D:/.PersonalWork/DoA/CapstoneYear4/Packages/manifest.json)
- `Analytics.deviceStatsEnabled` controls whether device stats are sent at runtime; setting it false "has no effect while either the Analytics or PerformanceReporting services are still enabled", so all must be disabled. — [Unity 2022.3 scripting reference](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Analytics.Analytics-deviceStatsEnabled.html)
- Unity's player/app-user privacy policy covers Unity's role as a controller and leaves developers to tell players how their own app uses personal data. It lists device information, IP address and log information (including installation IDs) for Unity services. Only the first ~100k of ~136k characters were read. — [Unity Game Player and App User Privacy Policy](https://unity.com/legal/game-player-and-app-user-privacy-policy)
- For Unity Diagnostics (not enabled here): the developer is GDPR controller / CCPA business, must determine legal basis, handle access and deletion requests by installation ID, write their own privacy policy (not reuse Unity's; linking is fine), and disable collection without a legal basis. Retention 90 days. — [Unity developer data privacy overview](https://docs.unity.com/en-us/cloud/developer-data/privacy-overview)
- The Unity Editor Software Terms contain no runtime data-collection or end-user consent clause. — [Unity software terms](https://unity.com/legal/editor-terms-of-service/software)
- Forum reports (anecdotal): a build with no services still contacted `config.uca.cloud.unity3d.com`, traced to leftover legacy Analytics; disabling analytics in code may not stop every core event. — [Unity Discussions](https://discussions.unity.com/t/why-is-my-game-connecting-to-config-uca-cloud-unity3d-com-on-startup-after-recent-unity-update/184385), [another thread](https://discussions.unity.com/t/app-for-kids-how-to-totally-disable-hw-stats-and-analytics/892637)

### Inferences
- Steps to close this off: capture a release build's traffic; set `submitAnalytics` to 0 (via the Player Settings option if 2022.3 shows it, otherwise the serialized asset); optionally remove the unused analytics module and set `Analytics.enabled`, `Analytics.deviceStatsEnabled` and `PerformanceReporting.enabled` false at startup (guarded to compile without the module).
- Until tested, a "this game sends nothing to third parties" statement is unsafe.

### Gaps
- No official 2022.3 source found listing the hardware statistics payload, its endpoint, or whether a Personal licence can disable it. Sources conflict on the Personal licence point.
- The remaining third of the Unity player privacy policy was not read.
- Unity Terms of Service clauses on developer disclosure for the runtime were not located.

## 4. Repository: PlaytestLog

### Takeaway
It compiles into release builds with no guard and is on `main`, so every shipped copy silently writes gameplay and PC-spec CSVs to the player's disk. It sends nothing off the PC and writes no names or Steam IDs.

### Cited Findings
- No `#if` anywhere in the file; `[RuntimeInitializeOnLoadMethod]` creates it in every launch. No `.asmdef` was found under `Assets/Scripts`, so it goes into the main assembly. The header calls it "TEMPORARY", to be removed after the playtest. — [PlaytestLog.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Temp/PlaytestLog/PlaytestLog.cs)
- Committed on `steam-phase1a` and present on `main` (main's copy differs by 5 lines) — `git ls-tree` / `git diff main HEAD`.
- Writes to `%USERPROFILE%\AppData\LocalLow\<company>\<game>\PlaytestData`: `matches.csv` (date/time, build, online, rules, player/bot counts, length, outcome), `players.csv` (seat P1.., human/bot, local, score, actions), `events.csv` (timed events with map position), `positions.csv` (per-seat position each second), `perf.csv` (frame rates, resolution, settings, GPU, graphics API, VRAM, CPU, threads, RAM, OS, platform), `rules.csv` (host rule changes with time). — [PlaytestLog.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Temp/PlaytestLog/PlaytestLog.cs)
- Match files are written only by the authority (offline PC or online host); the host's file covers remote players' seats by number. `rules.csv` is not authority-gated. Files are appended and never cleared (no size cap). — same file
- Steam Cloud is documented as syncing only `settings.cfg`. — [docs/steam/in-game-features.md](file:///D:/.PersonalWork/DoA/CapstoneYear4/docs/steam/in-game-features.md)

### Inferences
- Local-only files the developer never receives are a much smaller legal issue than upload, but an undisclosed temporary logger in a retail build is poor practice. It should be removed or made opt-in before release, and must not be turned into an uploader as is (it would send data about other players in the host's match without their notice).
- "PC specs + position trace + timestamps" becomes linkable data once uploaded with an IP address or ID.

### Gaps
- Did not inspect a built player or the live Steam Auto-Cloud configuration to verify what is shipped and synced.

## 5. Repository: MatchRecorder and other logs

### Takeaway
MatchRecorder is inert in release builds unless the player launches with `-recordmatches`. The session log is likewise opt-in (`-sessionlog`). Neither uploads anything.

### Cited Findings
- `MatchRecord.Wanted` is true only in the editor (not batch) or with `-recordmatches`; the object is created in every build but opens no file otherwise. When on, writes `persistentDataPath/matches/*.csv`: 10 samples/s per scooter on this machine (position, velocity, inputs, score), orders, events. No names or IDs; remote scooters are not sampled (their seat numbers can appear in events). — [MatchRecorder.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Management/MatchRecorder.cs)
- Session log: only with `-sessionlog`; errors with stacks plus lines starting `Online:` or `Perf:`; header has version, OS, start time; newest 10 files kept, 5 MB each; documented for players in `docs/steam/in-game-features.md`. — [SessionLog.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Steam/SessionLog.cs), [SessionLogWriter.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Steam/SessionLogWriter.cs)
- A `Perf:` line (player count, FPS, cameras) is logged every 30 s into `Player.log` in every build. — [PerfOverlay.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Management/PerfOverlay.cs)
- The game's `Online:` log lines seen use client/seat numbers and reasons, not names or Steam IDs. — [OnlineSession.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Online/OnlineSession.cs)
- The embedded Steam transport has log lines containing remote players' SteamID64, gated on `NetworkManager.LogLevel <= Developer`. No serialized or code setting of Developer level was found, so the default (Normal) should suppress them. — [SteamNetworkingSocketsTransport.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Packages/com.community.netcode.transport.steamnetworkingsockets/Runtime/SteamNetworkingSocketsTransport.cs)
- The two `Player.log` files on the development PC contained no 17-digit SteamID64; they did contain a user-profile path line and renderer information (counts only were checked). — local check of `AppData/LocalLow`

### Inferences
- If players are ever asked to send `Player.log` or session logs, those can carry the Windows user name in paths; say so when asking. Automatic upload of raw logs would be a misstep.
- Setting the network log level to Developer in a release would start writing other players' Steam IDs to disk.

### Gaps
- Exceptions and third-party package messages can put arbitrary strings into logs; not exhaustively audited. Persona names were not traced through every log call.

## 6. Repository: what already leaves the PC

### Takeaway
No code was found that sends data to the developer or to any analytics or crash service. Data does leave through Steam and to other players in online matches.

### Cited Findings
- A search of `Assets/Scripts` for `UnityWebRequest`, `HttpClient`, `WebClient` and `UnityEngine.Analytics` found no use. — [Assets/Scripts](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts)
- The persona name is read and cleaned, and sent to other players as `OnlinePlayer.displayName` (readable by everyone in the session); SteamID is read for the lobby and icons. — [OnlineGame.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Online/OnlineGame.cs), [OnlinePlayer.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Online/OnlinePlayer.cs)
- Steam services used: names, friend avatars, friend check, invite overlay, lobbies, Rich Presence, achievements, Steam networking sockets transport. — [Assets/Scripts/Steam](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Steam), [SteamLobbyService.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Online/SteamLobbyService.cs)
- Unity crash reporting and analytics services are disabled (section 3); no Sentry folder found.
- The development plan records that an older QA telemetry sender (`QAManager.SendData`, heatmap writes) was to be disabled or removed for release; marked done. — [plan](file:///D:/.PersonalWork/DoA/CapstoneYear4/docs/superpowers/plans/2026-09-22-steam-split-screen-and-online.md)

### Inferences
- Adding a Cloudflare endpoint would be the game's first developer-received data flow, which is the point at which a privacy notice, retention period and deletion route become necessary.

### Gaps
- Third-party assets/packages under `Assets/Plugins` were not audited for network calls; a traffic capture would cover this.

## 7. Existing privacy policy, EULA or credits notice

### Takeaway
No privacy policy or EULA was found in the repository. There is an in-game credits screen and a third-party licence inventory.

### Cited Findings
- A search for privacy/EULA/terms/GDPR/telemetry text found no policy or agreement document. — repository search
- `LICENSES.md` inventories third-party licences and asset provenance, with open items before release (fonts, sounds, parody brand names, team agreements). It says nothing about player data. — [LICENSES.md](file:///D:/.PersonalWork/DoA/CapstoneYear4/LICENSES.md)
- A credits menu exists. — [CreditsMenu.cs](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Menu/CreditsMenu.cs)
- The store page draft lists Steam features; no privacy or EULA entry was found in it. — [store-page-draft.md](file:///D:/.PersonalWork/DoA/CapstoneYear4/docs/steam/store-page-draft.md)

### Inferences
- A privacy notice (hosted page, linked in game and, if wanted, in the Steam EULA slot) needs writing before any upload ships.
- `LICENSES.md` flags parody delivery-app names and unlicensed fonts/sounds; unrelated to telemetry but relevant to a broader legal review.

### Gaps
- The live Steamworks app settings (whether a EULA or website link is already set) cannot be seen from the repository.
