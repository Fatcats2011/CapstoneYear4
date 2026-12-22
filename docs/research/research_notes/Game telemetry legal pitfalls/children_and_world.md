# Children's privacy law and non-EU national privacy laws for indie game telemetry

Researched December 2026. Design assessed: one summary per match (mode, settings, player/bot counts, version, per-seat placement/score) sent to a Cloudflare Worker and database. No Steam ID, name or persistent ID. IP address is seen in transit but not stored. Not legal advice.

## 1. US COPPA, including the amended Rule

### Takeaway
The planned design is low-risk under COPPA even if the game is found child-directed, because the only identifier is the IP address and it can fit the "support for internal operations" exception. The missteps are: assuming "not child-directed" without assessing it, skipping the online notice the exception still requires, and later adding any ID, SDK, chat or advertising.

### Cited Findings
- The amended Rule took effect 23 June 2025, and regulated entities had until 22 April 2026 to comply (except certain Safe Harbor provisions) — [Federal Register, 90 FR, 22 April 2025](https://www.govinfo.gov/content/pkg/FR-2025-04-22/html/2025-05904.htm)
- Personal information includes a persistent identifier that can be used to recognize a user over time and across different websites or online services; IP address is one of the listed examples — [16 CFR 312.2 (Cornell LII)](https://www.law.cornell.edu/cfr/text/16/312.2)
- "Collects or collection" includes "Passive tracking of a child online" — [16 CFR 312.2](https://www.law.cornell.edu/cfr/text/16/312.2)
- "Support for the internal operations" lists, among others: "Maintain or analyze the functioning of the website or online service", network communications, authentication/personalization, contextual ads, security, legal compliance. Data used this way may not be used to contact a specific individual or build a profile — [16 CFR 312.2](https://www.law.cornell.edu/cfr/text/16/312.2)
- 312.5(c)(7): no prior parental consent is needed where the operator collects a persistent identifier and no other personal information, used for the sole purpose of support for internal operations; the operator must still give notice under 312.4(d)(3) — [16 CFR 312.5](https://www.law.cornell.edu/cfr/text/16/312.5)
- That notice must describe the specific internal operations for which the identifier is collected and the means used to ensure it is not used or disclosed to contact or profile an individual. 312.4(d) requires a prominent, clearly labeled link to the online notice on the home or landing page or screen and where children's information is collected — [16 CFR 312.4](https://www.law.cornell.edu/cfr/text/16/312.4)
- Child-directed factors include subject matter, visual content, animated characters, child-oriented activities, music, age of models, child-appealing celebrities, language, advertising aimed at children, and competent and reliable empirical evidence about audience composition — [16 CFR 312.2](https://www.law.cornell.edu/cfr/text/16/312.2)
- "Mixed audience" means a service that meets the child-directed criteria but does not target children as its primary audience; it must not collect personal information before an age screen except for the limited purposes in 312.5(c) — [16 CFR 312.2](https://www.law.cornell.edu/cfr/text/16/312.2); [Federal Register](https://www.govinfo.gov/content/pkg/FR-2025-04-22/html/2025-05904.htm)
- General-audience services with actual knowledge that a user is a child are covered. An FTC policy statement of 25 February 2026 says the FTC will not enforce against general and mixed audience operators that collect data solely to determine age, on conditions (limited use, prompt deletion, etc.); it also notes an age tool can itself create actual knowledge — [FTC press release](https://www.ftc.gov/news-events/news/press-releases/2026/02/ftc-issues-coppa-policy-statement-incentivize-use-age-verification-technologies-protect-children); [policy statement](https://www.ftc.gov/legal-library/browse/enforcement-policy-statement-promoting-adoption-age-verification-technology)
- Steam: "You may not become a Subscriber if you are under the age of 13", and Valve says it does not target under-13s — [Steam Subscriber Agreement](https://store.steampowered.com/subscriber_agreement/)
- COPPA reaches commercial services involving commerce among states or with foreign nations — [16 CFR 312.2 (operator)](https://www.law.cornell.edu/cfr/text/16/312.2)
- FTC maximum civil penalty for rule violations is reported as $53,088 per violation (2025 figure; no 2026 adjustment) — [JD Supra](https://www.jdsupra.com/legalnews/how-does-the-ftc-calculate-monetary-8223775/); [Federal Register](https://www.federalregister.gov/documents/2025/01/17/2025-01361/adjustments-to-civil-penalty-amounts)

### Inferences
- A cartoon-ghost couch party game has several child-directed factors (animated characters, visual style, playful activity). The safe assumption is "mixed audience or possibly child-directed", not "adults/teens only".
- Steam's 13+ rule does not settle it: a party game is often played on one account by several people, including younger siblings or guests. A platform's age rule is not a COPPA determination by the developer.
- Misstep list: (a) no privacy notice because "we collect nothing" while the server receives IPs; (b) notice not reachable from the game screen or store page; (c) keeping IPs in Worker logs, Logpush, D1 columns or rate-limit stores for other purposes, or for longer than the notice says; (d) adding a persistent install ID and using it for anything outside internal operations; (e) adding a third-party analytics or crash SDK that reuses identifiers; (f) collecting free text, player-typed names (the game has local names), voice or screenshots, which are not covered by the (c)(7) exception; (g) running a playtest or Discord sign-up that asks age and then ignoring under-13 answers (actual knowledge).
- Player-typed local names must be kept out of the payload. A typed name can be a child's real name.
- An age gate is not needed for the planned payload if it stays within 312.5(c)(7). Adding one can create actual knowledge.

### Gaps
- The amended 312.8 (security program) and 312.10 (written retention policy) texts were not retrieved. They apply to operators collecting children's personal information; check whether an IP-only, not-stored flow triggers them.
- Whether a transient, unstored IP counts as "collected" has no specific FTC statement in the sources read. Treat it as collected.
- Whether an offline-installed game client is an "online service" for COPPA once it sends data was not separately sourced; assume yes.

## 2. US state children's laws, state privacy laws, CalOPPA, FTC Act and enforcement

### Takeaway
State comprehensive privacy laws and design codes mostly have size thresholds a tiny developer will not meet; CCPA/CPRA is effectively theoretical. The realistic US risk is a false privacy statement ("anonymous", "we collect no data"), which the FTC Act reaches regardless of size.

### Cited Findings
- CCPA revenue threshold is $26,625,000 for 2026, reported to rise to $28,488,750 from 1 January 2027 — [ACA International](https://www.acainternational.org/news/california-raises-ccpa-fines-and-revenue-threshold-for-2027/)
- CCPA also applies on a non-revenue test of personal information of 100,000 or more California residents or households a year; meeting any one test is enough — [Feroot](https://feroot.com/blog/ccpa-applicability-website-california-law/)
- CalOPPA "operator" means the owner of a commercial website or online service that collects and keeps personally identifiable information from California consumers. PII is name, address, email, phone, SSN, any other identifier permitting physical or online contacting of a specific person, and data kept with those — [Bus. & Prof. Code 22577](https://california.public.law/codes/ca_bus_and_prof_code_section_22577)
- CalOPPA requires a conspicuously posted privacy policy, including how Do Not Track signals are handled and whether third parties track; it does not require honoring DNT — [California AG guide](https://oag.ca.gov/sites/all/files/agweb/pdfs/cybersecurity/making_your_privacy_practices_public.pdf)
- Texas TDPSA has no revenue or volume threshold but largely exempts SBA-defined small businesses, which still need consent to sell sensitive data — [Privacy Patchwork](https://privacypatchwork.com/texas-privacy-law-small-business); [Texas AG](https://www.texasattorneygeneral.gov/consumer-protection/file-consumer-complaint/consumer-privacy-rights/texas-data-privacy-and-security-act)
- Maryland Kids Code (under 18) covers for-profits with over $25M revenue, or data of 50,000+ Maryland residents/households/devices a year, or 50%+ revenue from selling data — [WSGR](https://www.wsgr.com/print/v2/content/49032974/Maryland-Age-Appropriate-Design-Code-Effective-October-1,-2024.pdf). A NetChoice challenge is pending (motion to dismiss denied November 2025) — [Troutman](https://www.troutmanprivacy.com/2025/11/district-court-denies-motion-to-dismiss-challenge-to-marylands-kids-code/)
- Vermont Age-Appropriate Design Code takes effect 1 January 2027. Coverage turns on a majority of revenue coming from online services and on being reasonably likely to be accessed by minors (directed to children, or at least 2% of audience aged 2-17); no dollar or user-count threshold was found — [Hunton](https://www.hunton.com/privacy-and-cybersecurity-law-blog/vermont-enacts-age-appropriate-design-code); AG rules still being drafted — [Mayer Brown, September 2026](https://www.mayerbrown.com/en/insights/publications/2026/09/vermonts-proposed-aadc-rules-would-force-a-redesign-of-how-online-services-present-content-to-minors-reaching-far-beyond-social-media-companies). A tracker reports a NetChoice suit (filing date unclear) — [Reclaim The Net](https://reclaimthenet.org/bill/vermont-age-appropriate-design-code)
- Nebraska's design code (May 2025) uses under 13; South Carolina also has one. California's code: in March 2026 the Ninth Circuit lifted part of the injunction and kept it on vague provisions — [Mayer Brown tracker](https://www.mayerbrown.com/-/media/files/perspectives-events/publications/2026/01/little-users-big-rules-tracking-childrens-privacy-legislation-legal-update.pdf); [JD Supra status](https://www.jdsupra.com/legalnews/us-state-law-status-age-appropriate-1462635/)
- FTC staff: hashed data is not anonymous, and claiming it is can be deceptive; data is anonymous only if it can never be associated back to a person — [FTC Technology blog, July 2024](https://www.ftc.gov/policy/advocacy-research/tech-at-ftc/2024/07/no-hashing-still-doesnt-make-your-data-anonymous). This is staff guidance, not a rule.
- Epic Games (December 2022): $275M COPPA penalty for collecting under-13 data without parental notice or consent; default-on voice/text chat for children and teens was challenged as unfair; separate $245M dark-patterns refunds — [FTC](https://www.ftc.gov/news-events/news/press-releases/2022/12/fortnite-video-game-maker-epic-games-pay-more-half-billion-dollars-over-ftc-allegations)
- Cognosphere/Genshin Impact (January 2025): $20M over COPPA and FTC Act allegations including loot boxes; deletion of under-13 data; no loot box sales to under-16s without parental consent — [NatLawReview](https://natlawreview.com/article/video-game-maker-pay-20-million-settle-ftc-coppa-enforcement-action); [FTC order](https://www.ftc.gov/system/files/ftc_gov/pdf/cognosphere_stiporder.pdf)

### Inferences
- CCPA: the 100,000 test counts personal information, and IP can be personal information. Under this design it would matter only with 100,000+ Californian players a year whose data is processed; even then an IP not retained weakens the point. Theoretical for this game.
- CalOPPA: an IP used only to receive a request, and not kept, probably does not meet "collects and maintains" contact-capable PII. A short policy costs almost nothing and removes the question.
- Vermont is the one state code with no size floor found, but the "majority of revenue from online services" test is unclear for a one-time-purchase game sold online. Watch it; do not assume exempt.
- Wording missteps: "completely anonymous", "we do not collect any data", "we never see your IP". Safer: say what is sent, that the server necessarily receives the IP address to accept the request, that the developer does not store it, and name Cloudflare as processor. Verify Cloudflare's own logging before claiming non-storage.
- Epic and Cognosphere turned on chat, identifiers, ad sharing, loot boxes and dark patterns. None of these is in the planned design; they are warnings about future features.

### Gaps
- State social-media and app-store age-verification laws were not researched; they target platforms and app stores, not this kind of game, but this was not verified.
- Nebraska code's size thresholds and effective/enforcement dates were not confirmed from primary text (sources conflict).
- Washington My Health My Data and state wiretap litigation (CIPA) were not researched.

## 3. GDPR Article 8 and the UK Age Appropriate Design Code

### Takeaway
Article 8 bites only if consent is the legal basis; relying on legitimate interests avoids parental-consent mechanics but requires a real balancing test with children in mind. The likely missteps are: assuming non-EU means exempt, collecting by default with no notice or off switch, and building profiles or persistent IDs.

### Cited Findings
- GDPR applies to non-EU controllers that offer goods or services to people in the Union (paid or free) or monitor their behaviour there — [Art. 3(2)](https://gdpr-info.eu/art-3-gdpr/)
- Where consent is the basis for an information society service offered to a child, under-16s need parental authorisation (member states may lower to 13), and the controller must make reasonable efforts to verify — [Art. 8](https://gdpr-info.eu/art-8-gdpr/)
- Controllers caught by Art. 3(2) must appoint an EU representative, unless processing is occasional, has no large-scale special category/criminal data and is unlikely to risk rights and freedoms — [Art. 27](https://gdpr-info.eu/art-27-gdpr/)
- CJEU, C-413/23 P EDPS v SRB (4 September 2025): pseudonymised data is not necessarily personal data for every recipient; it depends on whether the person is identifiable — [Skadden](https://www.skadden.com/insights/publications/2025/11/in-a-landmark-decision-eu-court-clarifies). The EDPB is reassessing its anonymisation work — [EDPB paper](https://www.edpb.europa.eu/system/files/2025-12/stakeholder-event-20251212-discussion-paper_en.pdf)
- The UK Children's Code applies to online services likely to be accessed by children and requires settings such as profiling off by default unless there is a compelling reason — [ICO Code](https://ico.org.uk/media/for-organisations/uk-gdpr-guidance-and-resources/childrens-information/childrens-code-guidance-and-resources/age-appropriate-design-a-code-of-practice-for-online-services-2-1.pdf)
- The ICO has issued game-specific guidance for designers — [ICO, 2023](https://ico.org.uk/about-the-ico/media-centre/news-and-blogs/2023/02/new-guidance-to-industry-issued-for-game-developers-on-protecting-children)

### Inferences
- The match summary without identifiers is arguably not personal data once stored (especially if rows cannot be linked to a person). The receipt of the IP is still processing of personal data, so a notice and lawful basis are still needed. Do not claim GDPR "does not apply".
- Legitimate interests (game balancing) is the natural basis. Misstep: showing a consent checkbox to children and then needing Art. 8 compliance, or claiming consent from a pre-ticked box.
- A settings toggle to turn telemetry off, data minimisation and short log retention match the Children's Code "high privacy by default" approach. Strictly, the Code's defaults concern profiling, geolocation and optional processing; aggregate balance telemetry with no profile is not profiling. Whether it should be opt-in for UK children is a judgement call to record in a short assessment (DPIA-style).
- The Art. 27 "occasional" exemption probably does not fit telemetry sent after every match (systematic, not occasional). Enforcement against a tiny developer for a missing representative is theoretical; the obligation itself may not be. A representative costs money, so this is a real reason to keep the stored data non-personal.

### Gaps
- UK GDPR representative requirement, the UK child consent age (13) and any changes to the Children's Code under the Data (Use and Access) Act 2025 were not verified in sources.
- The other research stream may cover GDPR core duties and EU ePrivacy Article 5(3) (reading/sending data from a device); it was out of scope here but is relevant to game clients.

## 4. Canada, Brazil, China, South Korea, Australia

### Takeaway
On a tiny foreign Steam developer: Brazil (Digital ECA) and Quebec have the broadest literal reach toward children's games; China and Korea reach extraterritorially on paper but are largely theoretical for identifier-free data; Australia's small business exemption still takes most tiny developers out.

### Cited Findings
Canada
- PIPEDA can apply to foreign organisations with a "real and substantial connection" to Canada (A.T. v Globe24h); factors include marketing to Canadians and processing their data — [Osler](https://www.osler.com/en/insights/reports/osler-privacy-jurisprudence-review-fifth-edition-spring-2026/application-of-privacy-legislation-to-foreign-corporations/); [Gowling](https://gowlingwlg.com/en/insights-resources/articles/2020/canada-s-piece-of-the-regulatory-pie)
- Quebec: parental consent is required to collect from children under 14 (with exceptions, e.g. clear benefit to the child) — [WatchDog Security](https://watchdogsecurity.io/law25/collection-from-minors)
- Law 25 requires highest privacy settings by default for technology offered to the public that has privacy settings (s. 9.1; cookies excluded), and notice where technology identifies, locates or profiles — [Lexstart](https://lexstart.ca/en/blog/the-protection-of-personal-information-in-quebec); [Recording Law](https://www.recordinglaw.com/canada/privacy/quebec-law-25-explained/)
- Law 25 is reported to apply to any organisation processing data on people in Quebec, wherever based, and to require a privacy officer — [Consorm](https://www.consorm.ca/en/quebec-law-25) (vendor source)

Brazil
- Digital ECA (Law 15.211/2025) took effect 17 March 2026; ANPD enforces — [Captain Compliance](https://captaincompliance.com/education/anpd-eca-digital-guide-scope-likely-access-duty-of-prevention/)
- ANPD scope guide of 28 October 2026: covers services children are likely to access even if labelled adults-only; weighs appeal, ease of access and risk; games are named; obligations scale with size, users and activity; no small-business numeric threshold — [same](https://captaincompliance.com/education/anpd-eca-digital-guide-scope-likely-access-duty-of-prevention/)
- ANPD has acted against foreign platforms (TikTok fine under LGPD, Discord proceedings) — [same](https://captaincompliance.com/education/anpd-eca-digital-guide-scope-likely-access-duty-of-prevention/)
- Foreign companies are reported to need a legal representative in Brazil; fines up to 10% of Brazilian group revenue, capped at BRL 50 million per violation — [Legalmondo](https://www.legalmondo.com/2026/05/brazils-new-digital-child-protection-law-implications-foreign-tech-companies/)
- A vendor guide says the law bans loot boxes in games likely accessed by minors and requires protective defaults for chat/interaction — [Advogados eSports](https://www.advogadosesports.com.br/en/eca-digital-games)
- LGPD small-agent relief (Resolution CD/ANPD 2/2022) waives some duties (e.g. DPO, with a contact channel) but not legal bases; not available for high-risk processing — [Mayer Brown](https://www.mayerbrown.com/-/media/files/perspectives-events/publications/2022/02/regulation-for-the-application-of-the-general-data-protection-law-lgpd-for-small-business-data-processing-agents/legal-update--small-agents-regulation-en.pdf)

China
- PIPL applies outside China where processing is to provide products or services to people in China or to analyse/assess their conduct; Art. 53 requires a China representative or entity, regardless of volume — [K&L Gates](https://www.klgates.com/thought-leadership/What-is-Required-Under-The-PIPL-A-PRC-Based-Representative-or-a-Personal-Information-Protection-Officer-1-7-2022); [Conflict of Laws](https://conflictoflaws.net/2021/extraterritorial-application-of-chinese-personal-information-protection-law-a-comparative-study-with-gdpr/)
- March 2024 rules exempt non-critical-infrastructure processors exporting non-sensitive data of fewer than 100,000 individuals a year from security assessment, standard contract and certification; notice, separate consent and impact assessment duties remain — [Mondaq](https://www.mondaq.com/unitedstates/security/1454442/cybersecurity-administration-of-china-issues-relaxed-rules-for-cross-border-data-transfers); [Simmons & Simmons](https://www.simmons-simmons.com/en/publications/clu6e72no00hev8ro5igupnve/china-relaxes-cross-border-data-transfer-regime)

South Korea
- Under-14 data processed on consent needs the legal representative's consent, verified, with child-friendly notices — [PIPA Art. 22-2 (Prighter translation)](https://prighter.com/resources/laws/korean-pipa/main/articles/article-22-2)
- Foreign businesses meeting decree thresholds (revenue, users or data volume) must appoint a domestic representative; an October 2025 amendment tightens who it must be — [Digital Policy Alert](https://digitalpolicyalert.org/event/28704-personal-information-protection-act-no-2208859-enters-into-force-establishing-representative-system-for-overseas-businesses); [MLex](https://www.mlex.com/mlex/articles/2388956/south-korea-s-revised-privacy-decree-tightens-oversight-of-foreign-service-providers)
- 2026 amendments (mostly effective 11 September 2026) allow fines up to 10% of total revenue in severe cases — [Hunton](https://www.hunton.com/privacy-and-cybersecurity-law-blog/south-korea-amends-privacy-law-to-authorize-fines-of-up-to-10-of-total-revenue)

Australia
- Children's Online Privacy Code made 8 December 2026, registered 10 December 2026 (F2026L01709), commences 10 December 2027; binds APP entities providing services likely to be accessed by children; consent from under-15s must come from a parent; default settings limited to what is strictly necessary — [Recording Law](https://www.recordinglaw.com/news/australia-childrens-online-privacy-code-registered/) (secondary; check the Federal Register of Legislation)
- The small business exemption (turnover A$3M or less) still applies, so such businesses are generally not bound — [same](https://www.recordinglaw.com/news/australia-childrens-online-privacy-code-registered/). Removal was agreed in principle but not shown to be enacted — [OAIC exposure draft material](https://www.oaic.gov.au/news/media-centre/oaic-releases-exposure-draft-of-the-childrens-online-privacy-code)

### Inferences
- Quebec: telemetry with no identifier and no profiling poses little risk. Missteps: no French privacy notice (language law, not verified here), no named privacy contact, later adding tracking that is on by default, or sending data outside Quebec without the required assessment (Law 25 transfer assessment; not sourced here).
- Brazil: the game, not the telemetry, is what brings it into the Digital ECA (kid appeal plus availability in Brazil). The telemetry adds little. Watch future loot boxes, online chat, ads and engagement-reward loops. A Portuguese notice and contact channel are cheap; appointing a representative is the item a tiny developer would likely skip, with low practical enforcement odds.
- China: Steam's global client is used by players in China, but a developer who does not localise for, price for, or market to China has a weaker "providing services" link. If the game ships Simplified Chinese (the Steam page and game have translations), that link gets stronger. Practical enforcement against a tiny developer over IP-only data is theoretical.
- Korea: representative thresholds are far above an indie's scale (exact numbers not retrieved). The under-14 rule is consent-based and is not triggered by identifier-free balance data.
- Australia: not realistic unless turnover exceeds A$3M or the developer opts in; a later repeal of the exemption would change this.

### Gaps
- LGPD Art. 3 (territorial scope) and Art. 14 (children, best interest) texts were not retrieved.
- Whether the LGPD small-agent relief is open to a foreign developer was not found.
- China: Regulations on the Protection of Minors Online and PIPL's treatment of under-14 data as sensitive (which would affect the 100,000 exemption) were not verified; from background knowledge PIPL Art. 28 and 31 treat under-14 data as sensitive and require parental consent, and should be checked.
- Korea: numeric domestic-representative thresholds not found.
- Japan, India (DPDP Act, under-18 parental consent), Switzerland, Turkey, Saudi Arabia, Vietnam and others were not researched. India in particular is a gap worth filling.

## 5. Which risks are realistic and which theoretical (ranked)

### Takeaway
Realistic risks are about honesty, notice and scope creep, all cheap to fix. Representative appointments, state thresholds and foreign enforcement are mostly theoretical for identifier-free balance data.

### Cited Findings
- FTC treats false anonymity claims as potentially deceptive — [FTC](https://www.ftc.gov/policy/advocacy-research/tech-at-ftc/2024/07/no-hashing-still-doesnt-make-your-data-anonymous)
- COPPA's IP-only exception still requires a posted notice — [16 CFR 312.5](https://www.law.cornell.edu/cfr/text/16/312.5); [312.4](https://www.law.cornell.edu/cfr/text/16/312.4)

### Inferences
Realistic:
1. A privacy statement that is wrong ("no data collected", "anonymous") or that drifts from what the Worker and Cloudflare actually log.
2. No privacy policy or notice at all, or none reachable in game and on the store page. Include: what is sent, why, IP received and not stored, Cloudflare as processor, retention, contact, how to turn it off.
3. Accidental identifiers: IPs in logs or rate-limit tables, request headers stored whole, player-typed names in the payload, timestamps plus settings that single out a household, crash reports with file paths containing Windows usernames.
4. Scope creep: install ID, Steam ID, third-party analytics, ads, chat, loot boxes. Each changes the COPPA, GDPR and Brazil analysis.
5. Treating "Steam is 13+" as proof no children play.

Plausible but low:
6. GDPR/UK: no documented lawful basis or assessment; no opt-out.
7. Brazil Digital ECA and Quebec: literal reach over a kid-appealing game, low enforcement odds.

Theoretical for this design and size:
8. CCPA/CPRA, Texas and other comprehensive state laws; Maryland Kids Code.
9. EU/China representative appointments and China/Korea enforcement over IP-only data.
10. Australia while under the A$3M exemption.
11. Epic-scale COPPA penalties.

Simplest defensible design: send no identifier; do not log or store IPs (verify Worker logs and any Cloudflare logging settings); keep typed names and free text out; give an in-game toggle and a first-run or menu notice with a link; set a retention period; write one page recording the children's-audience assessment.

### Gaps
- No enforcement action found, or specifically searched for, against a very small developer over identifier-free game telemetry. Low-probability rankings are judgement, not sourced statistics.
