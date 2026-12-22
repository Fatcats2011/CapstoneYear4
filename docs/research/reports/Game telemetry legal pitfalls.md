# Ask players first, before uploading anything

**Choose "ask first". "On by default with a notice and an off switch" is defensible in the UK, but not safely across the EU**, where the regulators' reading is that sending a match summary from a player's PC needs consent even with no ID in it. Your location is unknown and Steam sells everywhere, so one ask-first design is the simplest safe choice. The rest of the plan is sound: no Steam ID, names or persistent ID, and no stored IP, keeps the risk low. The likeliest mistakes are a privacy statement that is untrue (Cloudflare logs can keep IPs by default), no privacy notice, identifiers slipping in, and new features added later without a fresh look. Two things already in the project need checking before you write any privacy wording: a temporary logger that ships in release builds, and a Unity statistics flag that is switched on. This is research, not legal advice. Below, **settled** means statute or court ruling, **regulator view** means official guidance, and **my reading** means interpretation.

## Change these five things in the design

**Send nothing until the player says yes.** Show the question before the first upload, including after a tutorial or bot-only match. Give Yes and No equal weight, preselect neither, and put a switch in Options that stops sending and discards anything queued. With a controller, do not let the default focus sit on Yes, or a player mashing A to skip has "agreed" (my reading). Silence, pre-ticked boxes and inactivity are not consent (settled), and an opt-out is never valid consent in the German regulators' view ([DSK guidance](https://datenschutzkonferenz-online.de/media/oh/OH_Digitale_Dienste.pdf)). Burying the choice in an EULA is not a substitute (my reading).

A workable prompt is: "Help balance the game? After each match, send the rules, the result and each seat's stats to the developer. No name or Steam ID is sent. Our server receives your IP address to accept the data; we don't keep it. Yes / No." Use that last sentence only once you have verified it.

**Turn off logging that would make that sentence false.** New Cloudflare Workers have observability on by default, and invocation logs record request headers, which **can retain client IP addresses** ([Workers Logs](https://developers.cloudflare.com/workers/observability/logs/workers-logs/)). Set `observability.enabled` or `logs.invocation_logs` to false, never `console.log` the request, and keep no IP or IP hash in D1. A hashed IP is not anonymous ([FTC staff](https://www.ftc.gov/policy/advocacy-research/tech-at-ftc/2024/07/no-hashing-still-doesnt-make-your-data-anonymous)). If you rate-limit by IP, say so in the notice. Cloudflare's own network-level IP retention was not researched, so promise only what you do.

**Keep the payload closed.** Send fixed fields only: no local player names, free text, lobby ID, install ID or hardware details, and store the date rather than the exact time (my recommendation). A typed name can be a child's real name. Use the data for balance and mode design alone. Reusing it for anti-cheat, marketing or crash reporting can void the analytics exceptions that exist ([DSK](https://datenschutzkonferenz-online.de/media/oh/OH_Digitale_Dienste.pdf), [UK PECR](https://www.legislation.gov.uk/uksi/2003/2426/schedule/A1)).

**Cover every seat.** A host's report includes other people's results. No authority addresses this. My recommendation is to show everyone the question and upload an online match only if every human machine in it said yes. A shared couch gets one prompt.

**Publish a notice the player can reach before choosing.** Link it from the prompt, Options and the store page. Store descriptions cannot contain outside links, so use Steam's [website link field](https://partner.steamgames.com/doc/store/editing) or its [EULA slot](https://partner.steamgames.com/doc/store/review_process). The EU requires who you are and a contact, purpose, legal basis, legitimate interests, recipients (Cloudflare), transfers outside the EU and their safeguard, retention, rights including withdrawal and objection, and the right to complain to a regulator (settled, [Art. 13](https://gdpr-info.eu/art-13-gdpr/)). Say that stored rows cannot be traced back to a person, so you cannot find one player's matches ([Art. 11](https://gdpr-info.eu/art-11-gdpr/)).

## Pre-launch checklist

| Done | Item |
|---|---|
| ☐ | Ask-first prompt, off switch, nothing sent before Yes |
| ☐ | Worker invocation logs off; no IPs in D1 or console output; test by inspecting what Cloudflare holds after a request |
| ☐ | Choose the D1 jurisdiction at creation; it [cannot be changed later](https://developers.cloudflare.com/d1/configuration/data-location/) |
| ☐ | Keep a copy of [Cloudflare's DPA](https://www.cloudflare.com/cloudflare-customer-dpa/); you remain the controller |
| ☐ | Publish the notice, with a contact address and a retention period (12 to 24 months is my suggestion) |
| ☐ | One page recording: why you collect this, why it does not harm players, whether children are likely to play, what you log |
| ☐ | Remove [PlaytestLog](file:///D:/.PersonalWork/DoA/CapstoneYear4/Assets/Scripts/Temp/PlaytestLog/PlaytestLog.cs) from `steam-phase1a` and `main` |
| ☐ | Capture a release build's network traffic, and turn off Unity hardware statistics |

The last two matter because of what is in the project now. PlaytestLog has no release guard and silently writes match, position and PC-spec files to every player's disk. It uploads nothing, but it should not ship and should never be turned into the uploader. All Unity cloud services are off, yet [`submitAnalytics: 1`](file:///D:/.PersonalWork/DoA/CapstoneYear4/ProjectSettings/ProjectSettings.asset) is set. Whether a shipped build contacts Unity is unconfirmed.

## Removing names does not remove the EU consent rule

The EU's device-access rule covers information, not only personal data. The European Data Protection Board says software that sends locally produced results to a server falls within it (regulator view, [Guidelines 2/2023, paragraphs 33, 44 and 52–53](https://edpb.europa.eu/system/files/2024-10/edpb_guidelines_202302_technical_scope_art_53_eprivacydirective_v2_en_0.pdf)). The only exemptions in the law itself are for transmission and for a service the user asked for ([Art. 5(3)](https://www.legislation.gov.uk/eudr/2002/58/article/5), settled), and a match plays the same without the upload (my reading). France has a [narrow audience-measurement exemption](https://www.cnil.fr/fr/cookies-solutions-pour-la-mesure-daudience), and other states are reported to allow similar ones, but none was shown to cover game balance. An EU proposal that would add a consent-free route [is not yet law](https://oeil.europarl.europa.eu/oeil/en/procedure-file/pdf?reference=2025%2F0360%28COD%29).

The UK differs. Since 5 February 2026 it allows statistics-only collection without consent if you give clear information and a free, simple way to object ([PECR Schedule A1](https://www.legislation.gov.uk/uksi/2003/2426/schedule/A1), settled). Your original default-on idea fits that. Running it only for UK players means detecting location, which adds complexity and data.

GDPR applies separately. The server receives an IP address, which **can be personal data** even if never stored (settled, [Breyer](https://www.insideprivacy.com/international/cjeu-confirms-dynamic-ip-addresses-to-be-personal-data/)). For that side, "legitimate interests" with a written assessment fits minimal balance data (my reading, using the [EDPB's three-part test](https://www.edpb.europa.eu/system/files/2026-11/edpb_guidelines_202401_legitimateinterest_v2_en.pdf)).

One problem remains open. Where GDPR consent is used for an online service offered to a child, those under 16 (as low as 13 in some states) need a parent's authorisation ([Art. 8](https://gdpr-info.eu/art-8-gdpr/), settled). Whether and how that reaches the device-access consent here was not resolved by this research. Do not add an age gate to solve it without advice, because asking ages can give you knowledge that brings duties under US law ([FTC](https://www.ftc.gov/legal-library/browse/enforcement-policy-statement-promoting-adoption-age-verification-technology)). A line such as "Under 16? Ask a parent first" is cheap but is not verification.

## Honesty and scope creep are the realistic risks

A cartoon party game can attract children whatever Steam's [13+ account rule](https://store.steampowered.com/subscriber_agreement/) says. Under the US children's law (COPPA), an IP address counts as personal information, but using it only to run and analyse the service needs no parental consent. **It still needs a posted notice** describing that use and how you prevent contact or profiling, linked prominently (settled, [16 CFR 312.5(c)(7)](https://www.law.cornell.edu/cfr/text/16/312.5), [312.4](https://www.law.cornell.edu/cfr/text/16/312.4)). Applying this exception to your design is my reading.

| Risk | How real (my judgement) |
|---|---|
| Claiming "anonymous" or "we collect nothing" while IPs are received or logged | Realistic; the FTC treats false anonymity claims as [potentially deceptive](https://www.ftc.gov/policy/advocacy-research/tech-at-ftc/2024/07/no-hashing-still-doesnt-make-your-data-anonymous) |
| No reachable notice, or sending before the choice | Realistic; a player complaint is the likely trigger |
| Later adding an ID, third-party SDK, chat, ads or loot boxes | Realistic; large game penalties involved [this kind of feature](https://www.ftc.gov/news-events/news/press-releases/2022/12/fortnite-video-game-maker-epic-games-pay-more-half-billion-dollars-over-ftc-allegations) |
| Brazil's child-safety law and Quebec's rules reaching a kid-friendly game | Plausible on paper, low enforcement odds ([Brazil guide summary](https://captaincompliance.com/education/anpd-eca-digital-guide-scope-likely-access-duty-of-prevention/), [Quebec](https://lexstart.ca/en/blog/the-protection-of-personal-information-in-quebec)) |
| California's main privacy law | Theoretical: needs [$26.6M revenue](https://www.acainternational.org/news/california-raises-ccpa-fines-and-revenue-threshold-for-2027/) or [data on 100,000 residents](https://feroot.com/blog/ccpa-applicability-website-california-law/) |
| China or Korea enforcement over IP-only data; Australia under A$3M turnover | Theoretical ([China](https://www.klgates.com/thought-leadership/What-is-Required-Under-The-PIPL-A-PRC-Based-Representative-or-a-Personal-Information-Protection-Officer-1-7-2022), [Australia](https://www.recordinglaw.com/news/australia-childrens-online-privacy-code-registered/)) |

China's law does reach foreign services aimed at people there and asks for a local representative, so a Chinese translation strengthens that link. Headline GDPR maximums, up to [EUR 20M or 4% of turnover](https://gdpr-info.eu/art-83-gdpr/), are very unlikely for a dataset like this.

## Your country decides the remaining paperwork

If you are **outside the EU and selling into it**, GDPR can require a written EU representative unless processing is only occasional ([Art. 27](https://gdpr-info.eu/art-27-gdpr/), settled). Uploads after every match are unlikely to count as occasional (my reading). The Dutch regulator [fined Locatefamily.com EUR 525,000](https://www.twobirds.com/en/insights/2021/netherlands/finding-locatefamily-com-dutch-dpa-imposes-525000-euro-fine-for-not-having-a-gdpr-representative) for having none, though that was a very different business. Enforcement against a small game is improbable, but the duty may exist, and asking first does not remove it. The UK has a [parallel representative rule](https://mishcon.com/uk-gdpr/article-27). Get advice on this one, or accept it as a known gap.

If you are **in the UK**, check whether you owe the [ICO data protection fee](https://ico.org.uk/fee) (lowest tier GBP 52) and provide a [complaints procedure](https://cms.law/en/gbr/legal-updates/data-use-and-access-act-2025-new-statutory-rules-on-handling-data-protection-complaints-from-19th-june-2026). If you are **in the EU**, you need no representative, but keep a short [record of processing](https://gdpr-info.eu/art-30-gdpr/). If you are **in the US**, the children's notice, honest wording and the representative question are your main items.

## Conclusion

Anonymity lowers the harm and the likely penalty, but it does not switch the rules off. The match summary still leaves someone's PC and arrives with an IP address. Spend the effort on a clear question, verified logging and an accurate notice. Expect ask-first to yield fewer and less representative matches (my judgement; no figure was found), so read the balance numbers with that in mind.

Several limits apply. Some court rulings and the UK regulator's guidance were read through law-firm summaries, web pages were read through a summarising tool, and India, Japan and other markets were not researched. Re-open the sources before quoting them, and revisit this report if you add any identifier, service or online social feature.
