# EU and UK law on post-match gameplay telemetry to a developer's own server (as of 22 December 2026)

## 1. ePrivacy Art 5(3): does sending telemetry from a game client need consent? Exemptions, member states, opt-out

### Takeaway
In the EU, the client sending a match summary is, on the EDPB's reading, "gaining access" to terminal equipment even with no identifier, so consent is needed unless an exemption applies. The directive itself has no analytics exemption; national practice differs (France has a narrow one, Germany's regulators give none in general), so "on by default with opt-out" is not safe EU-wide.

### Cited Findings
- [SETTLED LAW] Art 5(3) permits storing or accessing information on a user's device only with informed consent, except where needed solely to transmit a communication or to provide a service the user explicitly requested. — [Directive 2002/58/EC art 5, legislation.gov.uk copy of the EU text](https://www.legislation.gov.uk/eudr/2002/58/article/5)
- [REGULATOR VIEW, final] EDPB Guidelines 2/2023, Version 2.0 adopted 7 October 2024, cover technical scope only, not exemptions (paras 40, 56). — [EDPB Guidelines 2/2023](https://edpb.europa.eu/system/files/2024-10/edpb_guidelines_202302_technical_scope_art_53_eprivacydirective_v2_en_0.pdf)
- [REGULATOR VIEW] Para 33: distributing software to the user's device that then calls a network API endpoint is "gaining access". — [same](https://edpb.europa.eu/system/files/2024-10/edpb_guidelines_202302_technical_scope_art_53_eprivacydirective_v2_en_0.pdf)
- [REGULATOR VIEW] Paras 44 and 52-53: information used only inside the device is outside Art 5(3), but once it, "or any derivation" of it, is sent to a server, Art 5(3) applies, even though the information was produced locally. — [same](https://edpb.europa.eu/system/files/2024-10/edpb_guidelines_202302_technical_scope_art_53_eprivacydirective_v2_en_0.pdf)
- [REGULATOR VIEW] Paras 30-32 and 39: storage and access are independent triggers (no cookie or file needs to be written), and "stored information" includes results of programs run on the device. Para 38 includes RAM. — [same](https://edpb.europa.eu/system/files/2024-10/edpb_guidelines_202302_technical_scope_art_53_eprivacydirective_v2_en_0.pdf)
- [REGULATOR VIEW] Paras 54-55: even IP-only collection can engage Art 5(3), unless the entity can ensure the IP does not originate from the user's equipment. — [same](https://edpb.europa.eu/system/files/2024-10/edpb_guidelines_202302_technical_scope_art_53_eprivacydirective_v2_en_0.pdf)
- [SETTLED] Consent cannot be given by silence, pre-ticked boxes or inactivity (CJEU C-673/17 Planet49); the German authorities conclude that opt-out procedures are never suitable to obtain valid consent (paras 43-44). — [DSK Orientierungshilfe Digitale Dienste v1.2, Nov 2024](https://datenschutzkonferenz-online.de/media/oh/OH_Digitale_Dienste.pdf)
- [REGULATOR VIEW, Germany] The DSK deliberately makes no statement that audience measurement is generally consent-free under s 25(2) no. 2 TDDDG (para 87). Exemption can only be judged for a precisely defined configuration and purpose (para 89); even simple visitor counting is not per se part of the basic service and depends on the purpose (para 90). A multi-purpose item is exempt only if every purpose qualifies (para 86). — [DSK OH Digitale Dienste](https://datenschutzkonferenz-online.de/media/oh/OH_Digitale_Dienste.pdf)
- [REGULATOR VIEW, Germany] The TDDDG applies to anyone established in Germany or providing services or placing goods on the market there (market-place principle, para 12). — [DSK OH Digitale Dienste](https://datenschutzkonferenz-online.de/media/oh/OH_Digitale_Dienste.pdf)
- [REGULATOR VIEW, France] CNIL exempts audience measurement (websites and mobile apps) only if it serves solely to measure the audience exclusively for the publisher and produces only anonymous statistics; no cross-referencing with other processing, no passing non-anonymous data to third parties, no cross-site/app tracking. It suggests about 13 months tracker life and at most 25 months data retention, recommends informing users, and provides a self-assessment tool (page dated 4 July 2025). — [CNIL](https://www.cnil.fr/fr/cookies-solutions-pour-la-mesure-daudience)
- [SECONDARY, not verified at regulator level] The Netherlands (Telecommunicatiewet 11.7a, low privacy impact analytics), Italy (Garante guidelines of 10 June 2021) and Spain (AEPD audience-measurement guide) are reported to allow strictly configured first-party analytics without consent. — [Matomo summary](https://matomo.org/faq/general/eprivacy-directive-national-implementations-and-website-analytic); [Statnive country map](https://statnive-website.pages.dev/blog/eu-analytics-rules-country-by-country-2026) (vendor sources)

### Inferences
- [INTERPRETATION] A post-match summary is squarely within EDPB paras 33 and 53. Removing Steam ID, names and persistent ID does not take it outside Art 5(3); Art 5(3) covers "information", not only personal data.
- [INTERPRETATION] The "strictly necessary for a service explicitly requested" exemption is very unlikely to cover balance research: the match plays identically without the upload.
- [INTERPRETATION] CNIL's exemption is framed around audience measurement. Using it for game-balance statistics is an argument by analogy, not something CNIL has said.
- [INTERPRETATION] Conservative EU design: opt-in (off until the player actively says yes, equal-weight "no", changeable in settings, no penalty for refusing), sent only after the choice. Opt-out default is a risk-accepting choice in the EU, defensible mainly in states with an analytics carve-out, and hard to justify for Germany.
- Misstep list: (a) "anonymous, so no consent needed"; (b) "it is not a cookie or a website, so cookie law does not apply"; (c) sending before the player has seen the choice (first launch, tutorial, bot-only match); (d) burying consent in the Steam EULA or privacy policy; (e) pre-ticked toggle presented as "consent"; (f) applying the UK or French exemption to all of the EU; (g) one toggle or payload reused later for a second purpose (crash reports, marketing, anti-cheat), which can void an exemption for the whole thing.

### Gaps
- No regulator guidance found that addresses game telemetry from a PC client specifically.
- Primary texts for the Netherlands, Italy and Spain were not read. Other member states (e.g. Austria, Poland, Ireland, Nordics) not checked.
- Maximum fines under TDDDG and French law for Art 5(3) breaches not verified.

## 2. GDPR: is it personal data, and what duties follow?

### Takeaway
Assume the upload is processing of personal data at least in transit, because the developer's endpoint receives the IP address (Breyer), even if D1 never stores it. Legitimate interest is a realistic GDPR basis for minimal balance statistics, but it does not replace an ePrivacy consent where one is required.

### Cited Findings
Personal data
- [SETTLED LAW] CJEU C-582/14 Breyer (19 Oct 2016): a dynamic IP address is personal data for a website operator that has legal means enabling it to identify the visitor with the access provider's additional data. It is a means-based test, not "every IP always". — [Inside Privacy](https://www.insideprivacy.com/international/cjeu-confirms-dynamic-ip-addresses-to-be-personal-data/); [Osborne Clarke](https://marketinglaw.osborneclarke.com/data-and-privacy/european-court-rules-website-app-operators-must-treat-dynamic-ip-addresses-personal-data/)
- [SETTLED LAW] CJEU C-413/23 P EDPS v SRB (4 Sept 2025, ECLI:EU:C:2025:645): pseudonymised data is not personal data in every case and for every person; it turns on means reasonably likely to be used. — [EUR-Lex case page](https://eur-lex.europa.eu/case/EN/C_413_23_P); [Clifford Chance](https://www.cliffordchance.com/insights/resources/blogs/talking-tech/en/articles/2025/09/pseudonymized-data-after-edps-v-srb.html)
- [SETTLED, decided under the parallel Regulation 2018/1725] The same judgment: the duty to inform is assessed at the time of collection from the controller's perspective, so later de-identification or a recipient's inability to identify does not remove the notice duty. — [Data Protection Report (Norton Rose Fulbright)](https://www.dataprotectionreport.com/2025/09/pseudonymised-data-could-fall-outside-data-protection-law-introducing-the-means-reasonably-likely-assessment/)
- [REGULATOR VIEW] EDPB calls an IP address something that can be a routing identifier within ePrivacy "information" whether or not it is personal data (para 42 and footnote 28). — [EDPB Guidelines 2/2023](https://edpb.europa.eu/system/files/2024-10/edpb_guidelines_202302_technical_scope_art_53_eprivacydirective_v2_en_0.pdf)

Territorial scope and Art 27
- [SETTLED LAW] Art 3(1): applies to EU-established controllers wherever processing happens. Art 3(2): applies to non-EU controllers offering goods or services to people in the EU (paid or free) or monitoring their behaviour in the EU. — [Art 3 GDPR](https://gdpr-info.eu/art-3-gdpr/)
- [SETTLED LAW] Art 27(1) requires a written EU representative where Art 3(2) applies; Art 27(2) exempts processing that is occasional, without large-scale special-category or criminal data, and unlikely to risk rights and freedoms (and public bodies). — [Art 27 GDPR](https://gdpr-info.eu/art-27-gdpr/)
- [ENFORCEMENT] Dutch DPA fined Locatefamily.com EUR 525,000 (2021) for having no EU representative; the "occasional" exception failed because processing through the website was regular. — [Bird & Bird](https://www.twobirds.com/en/insights/2021/netherlands/finding-locatefamily-com-dutch-dpa-imposes-525000-euro-fine-for-not-having-a-gdpr-representative)

Lawful basis
- [REGULATOR VIEW, final and new] EDPB Guidelines 1/2024 on legitimate interests, Version 2.0 adopted 10 November 2026: three cumulative conditions (legitimate interest; necessity, with no less restrictive alternative that is just as effective; data subject's interests do not override), to be assessed and documented before processing. Children need specific protection (para 40). Art 21 right to object on grounds relating to the person's situation applies (para 69). — [EDPB Guidelines 1/2024 v2.0](https://www.edpb.europa.eu/system/files/2026-11/edpb_guidelines_202401_legitimateinterest_v2_en.pdf)
- [SETTLED LAW] CJEU C-621/22 KNLTB (4 Oct 2024): restated the three-step test; purely commercial interests can qualify. — [CMS](https://cms.law/en/nld/legal-updates/european-court-overrules-dutch-data-protection-authority-a-purely-commercial-interest-can-constitute-a-lawful-basis-for-the-processing-of-personal)

Notice, rights, records, processor, transfers
- [SETTLED LAW] Art 13 requires: controller identity and contact (and representative); DPO contact if any; purposes and legal basis; the legitimate interests pursued; recipients; third-country transfers, adequacy or safeguards and how to get a copy; retention period or criteria; rights (access, rectification, erasure, restriction, objection, portability); right to withdraw consent where consent is used; right to complain to a supervisory authority; whether provision is required and consequences of refusal; any automated decision-making. — [Art 13 GDPR](https://gdpr-info.eu/art-13-gdpr/)
- [SETTLED LAW] Art 11: a controller need not collect extra data just to identify people; where it can show it cannot identify them, Arts 15-20 do not apply unless the person supplies identifying information, and it should tell them so where possible. — [Art 11 GDPR](https://gdpr-info.eu/art-11-gdpr/)
- [SETTLED LAW] Art 30(5): the under-250-employee exemption from records of processing does not apply where processing is not occasional, is risky, or involves special/criminal data. — [Art 30 GDPR](https://gdpr-info.eu/art-30-gdpr/)
- [CONTRACT FACT] Cloudflare's DPA (v6.4, effective 3 April 2026) applies to self-serve customers; it covers the EU-US Data Privacy Framework, UK extension and Swiss framework. — [Cloudflare DPA](https://www.cloudflare.com/en-us/dpa/); [Cloudflare GDPR page](https://www.cloudflare.com/trust-hub/gdpr/)
- [REGULATOR VIEW, Germany] A provider that uses the data for its own purposes (or even reserves the right) is outside Art 28 processing, and legitimate interest will generally not support that disclosure, even of an IP alone (para 111). — [DSK OH Digitale Dienste](https://datenschutzkonferenz-online.de/media/oh/OH_Digitale_Dienste.pdf)

Fines
- [SETTLED LAW] Up to EUR 10m or 2% of worldwide turnover (incl. Arts 11, 25-39 such as representative, processor contract, records); up to EUR 20m or 4% (principles, lawful basis, consent, rights incl. notice, transfers), whichever is higher. Art 83(2) factors include gravity, number affected, intent/negligence, mitigation, cooperation, data categories. — [Art 83 GDPR](https://gdpr-info.eu/art-83-gdpr/)

### Inferences
- [INTERPRETATION] Stored rows with no IP, no ID, no names are plausibly anonymous to the developer, but the receipt of IP + payload is still processing. "We don't store IPs" reduces risk; it does not mean "GDPR does not apply".
- [INTERPRETATION] Things that could quietly re-identify: Cloudflare/Worker request logs, observability or logpush settings retaining IPs or headers; rate-limit or abuse tables keyed by IP or IP hash (a hashed IP is still pseudonymous); precise timestamps plus rare settings combinations; free-text fields; online match or lobby IDs that can be joined to Steam lobby data; local/lobby display names leaking into "settings".
- [INTERPRETATION] In online matches, one client reports per-seat results for other players too. The notice and the choice should cover every player whose seat is reported (or the payload should only be sent in a way all participants were told about); one host's consent does not obviously speak for others. Local split-screen has the same issue with one shared machine. No authority found on either.
- [INTERPRETATION] A tiny, ID-free, short-retention balance dataset is a good candidate for Art 6(1)(f), with a written legitimate-interests assessment. If ePrivacy consent is obtained for the upload, using consent for Art 6 too is simpler, but then withdrawal must be offered.
- [INTERPRETATION] Art 27: telemetry from every match is continuous, so the "occasional" exception is unlikely to protect a non-EU developer if Art 3(2) applies and data is personal. Offering the game on Steam to EU buyers points to Art 3(2)(a). An EU-established developer needs no representative.
- [INTERPRETATION] Art 30 records are effectively required (processing is routine, not occasional); a one-page record is enough in practice.
- [INTERPRETATION] Processor setup: accept/keep a copy of Cloudflare's DPA, name Cloudflare as recipient, mention US/global processing and the DPF or SCCs. Check the D1 location setting and DPF listing before publishing the notice.
- [INTERPRETATION] Realistic risk for a small developer is mainly a player complaint leading to a regulator query or order, plus community/reputational backlash; headline maximum fines are very unlikely for minimal anonymous statistics. No source found quantifying enforcement against indie games.
- Misstep list: no privacy notice or one not reachable before collection; copy-pasted notice that claims "we collect no personal data" while processing IPs; no contact address; no legal basis or retention stated; no LIA; IP logging left on; treating Art 11 as a blanket refusal of all requests (objection and complaint routes still need handling); repurposing data later.

### Gaps
- I did not fetch the Breyer or SRB judgment texts (EUR-Lex returned an empty page for Breyer); holdings rest on law-firm summaries.
- Whether collecting anonymous match statistics counts as "monitoring behaviour" under Art 3(2)(b) is unresolved; EDPB Guidelines 3/2018 ([link](https://edpb.europa.eu/sites/edpb/files/files/file1/edpb_guidelines_3_2018_territorial_scope_en.pdf)) were not read.
- Cloudflare's current DPF listing, default IP/log retention for Workers and D1 data location were not verified.
- Children's consent age (Art 8, varies 13-16 by state) was not researched.

## 3. UK: PECR after the Data (Use and Access) Act 2025, UK GDPR, ICO fee, UK representative

### Takeaway
The UK now has an in-force statistical-purposes exception (since 5 February 2026) that fits balance telemetry well: no consent, but clear information and a free, simple opt-out are mandatory. PECR fines now match UK GDPR levels, and UK GDPR, the complaints procedure, the fee and possibly a UK representative still apply separately.

### Cited Findings
- [SETTLED LAW, in force 5 Feb 2026 via SI 2026/82] PECR Schedule A1 para 5: storage/access is allowed without consent if (a) the person provides an information society service; (b) the sole purpose is collecting statistical information about how the service or its website is used, with a view to making improvements; (c) it is not shared except with someone helping make those improvements; (d) clear and comprehensive information is given; (e) the user has a simple, free means of objecting and does not object. "Website" includes a mobile application and any other platform by which the service is provided. — [PECR Schedule A1](https://www.legislation.gov.uk/uksi/2003/2426/schedule/A1); [DUAA Schedule 12](https://www.legislation.gov.uk/ukpga/2025/18/schedule/12)
- [SETTLED LAW] Schedule A1 para 5(2) (checked against the XML text): the "gaining access" covered by the statistical exception does not include collecting or monitoring information automatically emitted by the device. Para 5(3): where the same person repeats the storage or access for the same purpose, the notice and objection conditions need only be met at first use. — [PECR Schedule A1](https://www.legislation.gov.uk/uksi/2003/2426/schedule/A1)
- [REGULATOR VIEW via secondary] The ICO's final storage and access guidance (April 2026) treats default-on with a toggle to switch off as workable for the statistical exception; on objection, collection must stop. — [Womble Bond Dickinson](https://www.womblebonddickinson.com/uk/insights/articles-and-briefings/new-exceptions-non-intrusive-cookies-icos-updated-guidance-has)
- [REGULATOR VIEW via secondary] The exception is about how the service is used, not who uses it, and not for identifying, tracking or monitoring people. — [Hunton](https://www.hunton.com/privacy-and-cybersecurity-law-blog/uk-ico-publishes-guidance-on-storage-and-access-technologies)
- [SETTLED LAW] From 5 February 2026 the maximum PECR fine is the higher of GBP 17.5m or 4% of worldwide turnover (previously GBP 500,000). — [DLA Piper](https://privacymatters.dlapiper.com/?p=7775); [RPC commencement update](https://www.rpclegal.com/snapshots/data-protection/spring-2026/the-data-use-and-access-act-2025-commencement-update/)
- [SETTLED LAW] From 19 June 2026 every UK GDPR controller must operate a data protection complaints procedure (DPA 2018 s 164A, inserted by DUAA s 103). — [CMS](https://cms.law/en/gbr/legal-updates/data-use-and-access-act-2025-new-statutory-rules-on-handling-data-protection-complaints-from-19th-june-2026); [DLA Piper](https://privacymatters.dlapiper.com/2026/06/uk-new-complaints-handling-rules-under-duaa-take-effect-on-19-june-2026-are-you-ready/)
- [SECONDARY] ICO fee: organisations including sole traders that use personal information pay unless exempt; tier 1 is GBP 52 (GBP 47 by direct debit) for turnover up to GBP 632,000 or up to 10 staff. — [ICO fee page](https://ico.org.uk/fee); [government consultation response](https://gov.uk/government/consultations/data-protection-fee-regime-proposed-changes/outcome/data-protection-fee-regime-government-response)
- [REGULATOR VIEW via search summary] For overseas controllers who do not pay, the ICO says it considers enforcement case by case; no location-based exemption was found. — [ICO disclosure](https://ico.org.uk/media2/migrated/4032288/ic-348899-x2d6-disclosure.pdf)
- [SETTLED LAW, read on a law-firm copy of the text] UK GDPR Art 27: where Art 3(2) applies, the controller designates a representative in the UK in writing, except for occasional processing without large-scale special-category/criminal data and unlikely to risk rights (and public bodies). — [Mishcon de Reya](https://mishcon.com/uk-gdpr/article-27)
- [REGULATOR VIEW] ICO's Children's Code covers online games, including those not aimed at children but likely to appeal to them; 2023 ICO games guidance says providers should identify under-18 players and protect them. — [ICO games news release](https://ico.org.uk/about-the-ico/media-centre/news-and-blogs/2023/02/new-guidance-to-industry-issued-for-game-developers-on-protecting-children); [ICO top tips](https://ico.org.uk/for-organisations/childrens-code-hub/top-tips-for-games-designers-how-to-comply-with-the-children-s-code)

### Inferences
- [INTERPRETATION] "Balance and mode popularity" telemetry, not shared, with an in-game notice and a settings toggle, fits para 5 well. Whether a mostly offline or local-multiplayer paid game is an "information society service" is a question to confirm; a game sold and updated online with online play very likely is.
- [INTERPRETATION] Ways to lose the exception: using data for anti-cheat, matchmaking, marketing or publisher reporting (not "sole purpose"); publishing or selling per-match data to third parties; no notice before the first send; an off switch hidden or broken; continuing to queue/retry uploads after objection.
- [INTERPRETATION] A game likely to be played by children should keep the data aggregate, ID-free and unprofiled, and write the notice in plain language; default-on is easier to defend under the statistical exception precisely because no profiling occurs.
- [INTERPRETATION] A UK sole trader processing IPs (even transiently) should run the ICO fee self-assessment. A non-UK developer faces the representative question under the same occasional-processing logic as in the EU.

### Gaps
- ico.org.uk returned HTTP 403 to the fetch tool, so the ICO guidance text was not read directly.
- Whether the DUAA or later instruments altered UK GDPR Art 27: one [Fieldfisher page](https://ukgdpr.fieldfisher.com/chapter-4/article-27-gdpr/) shows it "intentionally left blank", conflicting with other sources (likely because that page's numbering/site is unreliable, but unverified). Check legislation.gov.uk.
- Fee-exemption schedule in SI 2018/480 not read.

## 4. EU Digital Omnibus: status as of December 2026

### Takeaway
Still a proposal. The Council agreed its mandate on 21 October 2026; Parliament has no adopted position that I could find, so current Art 5(3) law applies.

### Cited Findings
- [PROPOSAL] Commission proposal of 19 November 2025 (2025/0360 COD, data/GDPR omnibus) would change terminal-equipment rules. — [EP procedure file](https://oeil.europarl.europa.eu/oeil/en/procedure-file/pdf?reference=2025%2F0360%28COD%29)
- [FACT] Council agreed its negotiating mandate on 21 October 2026; it keeps the current definition of personal data and adds a pseudonymisation provision. — [Council press release](https://www.consilium.europa.eu/en/press/press-releases/2026/10/21/digital-rulebook-council-agrees-position-to-simplify-data-protection-privacy-and-cyber-reporting-rules/) (seen via search summary only)
- [SECONDARY] The Council text keeps cookie rules in ePrivacy Art 5(3) (not a new GDPR Art 88a) and adds a consent-free route for anonymous aggregated audience measurement by the provider (or on its behalf), with no other purpose, sharing or combining; refusal in one click and no re-asking for at least four months; 24 months to apply after adoption. — [Arktis](https://arktis.so/learning-hub/eu-digital-omnibus-cookies); [Inside Privacy, issues for 2027](https://www.insideprivacy.com/artificial-intelligence/the-eu-digital-omnibus-key-issues-to-watch-in-2027/); [Legal247](https://legal247.no/en/insights/digital-omnibus-gdpr/)
- [SECONDARY] Parliament was still in committee stage (draft report 22 June 2026, amendments 27 July 2026); a committee vote and trilogues are expected in 2027. — [EP Legislative Train](https://www.europarl.europa.eu/legislative-train/theme-a-new-plan-for-europe-s-sustainable-prosperity-and-competitiveness/file-digital-package); [Commanders Act](https://www.commandersact.com/the-quantum-lounge/enterprise-tag-manager/digital-omnibus-and-cookies-whats-coming/)

### Inferences
- [INTERPRETATION] If adopted in something like the Council form, ID-free aggregate balance telemetry could become consent-free EU-wide, but not before roughly 2029 given adoption in 2027 plus a transposition/application period. Do not design today's build around it.
- Misstep: relying on vendor articles that describe the Omnibus as if it were law.

### Gaps
- The Council and Parliament sites refused direct fetch (403); the Council text (reported as ST 14756/26) was not read. Secondary sources disagree on details (who may run the measurement, application period).
- Steam/Valve: no Steamworks developer rule on telemetry consent or privacy notices was found in search; check the Steamworks documentation and distribution agreement directly.
