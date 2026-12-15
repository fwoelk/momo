# Appraisal-based computational emotion models as alternatives to WASABI (state as of Nov 2026)

Scope: OCC, EMA, FAtiMA / FAtiMA-Toolkit, Soar-Emote (PEACTIDM), Scherer CPM / GENESE, ALMA (Gebhard), Lazarus. Only claims I read in a fetched source or in a search result are cited. Items I could not verify are in the Gaps sections. Papers I read in full text (via PDF extraction): EMA 2009, Marinier/Laird/Lewis 2009, Gratch et al. ACII 2009, FAtiMA Toolkit arXiv v1 (2021). Everything else is from abstracts or search snippets.

## Q1. How does each model's theory basis differ from WASABI's PAD / valence-mood dynamics?

### Takeaway
WASABI is dimensional: the whole affect state is one point in PAD space, with categorical emotions read off regions of that space. The appraisal models are the reverse. They represent discrete, event- or goal-linked appraisals (desirability, likelihood, causal attribution, coping potential) and derive emotion labels and intensities from them. Mood is a secondary aggregate, or in ALMA a PAD point, not the core state. The closest bridge is ALMA (OCC emotions feeding a PAD mood). EMA and FAtiMA keep multiple concurrent appraised emotions; EMA's mood is a label-intensity vector. Marinier's mood is an appraisal frame.

### Cited Findings

**WASABI baseline (as described by FAtiMA authors)**
- WASABI simulates the agent's whole emotional state as a point in the continuous 3-D PAD space. Pleasure is the intrinsic contribution of an event to wellbeing. Arousal is reactivity. Dominance is the perceived capability to change the environment or the cause of the event. An appraised event gives an impulse in pleasure and arousal that decays slowly towards neutral. Dominance comes from the cognitive layer. — [FAtiMA Toolkit paper, arXiv 2103.03020](https://arxiv.org/pdf/2103.03020v1.pdf)
- The same paper contrasts this with FAtiMA's categorical approach. It names the advantage that several emotions of different intensities can co-exist, and that thresholds and decay rates can be set per emotion type. — [arXiv 2103.03020](https://arxiv.org/pdf/2103.03020v1.pdf)

**OCC (Ortony, Clore, Collins 1988)**
- OCC is an appraisal theory of emotion types. FAtiMA implements all 22 OCC emotions. A positive desirability yields Joy with intensity linearly proportional to desirability, and the emotion stays active until its intensity decays below a minimum. — [arXiv 2103.03020](https://arxiv.org/pdf/2103.03020v1.pdf)
- OCC is a structural theory of emotion types and has no dynamics (mood, decay) of its own. This is my reading: the dynamics in FAtiMA, EM and ALMA are implementer choices. The ACII 2009 paper's remark that appraisal theory gives "at best, a high-level specification" supports this. — [Gratch et al. ACII 2009](https://people.ict.usc.edu/~nwang/PDF/ACII09-appraisal.pdf)
- GAMYGDALA is an OCC-based engine built for game developers (accessibility). It is mentioned in the FAtiMA paper, and I did not look at its code. — [arXiv 2103.03020](https://arxiv.org/pdf/2103.03020v1.pdf)

**EMA (Marsella & Gratch 2009, Cognitive Systems Research 10(1):70-90)**
- EMA is a "process model of appraisal dynamics" aiming to explain both the rapid dynamics of some emotional reactions and the slower responses that follow deliberation. — [Northeastern abstract page](https://www.khoury.northeastern.edu/home/marsella/publications/abstracts/MarsellaCSR09-abstract.html)
- Appraisal runs over a causal interpretation of the agent-environment relationship (beliefs, desires, plans, intentions). Appraisal variables include relevance, valence and intensity, desirability, causal attribution, and controllability (low or high). Example mapping: Desirability(self) < 0, attribution = other, controllability low gives Anger. EMA also has a set of coping strategies (Section 2.3) that act on the causal interpretation. — [Marsella & Gratch 2009 PDF](https://www.cs.uky.edu/~sgware/reading/papers/marsella2009ema.pdf) (read via text extraction)
- Two-level emotional state: appraisal level (individual appraisal frames that drive coping) plus mood. Mood is an aggregate of appraisal frames, disassociated from the eliciting event, and "tends to change slowly over time". It is held as emotion labels (Hope, Joy, Fear, ...) with [0..1] intensity, computed by summing the frame intensities of that type and passing them through a sigmoid. — same PDF
- Mood feeds back indirectly: a frame's mood-adjusted intensity = X + Mood(label). The frame with the highest mood-adjusted intensity wins focus of attention for coping. — same PDF
- EMA derives intensity from a decision-theoretic calculus (utility and probability), per the same paper (Section "Emotions, mood, and focus of attention", and the discussion). — same PDF
- EMA explicitly does not model bodily arousal. It treats mood as a proxy for sub-symbolic processes it cannot yet model, and mentions core affect (Barrett) as related. — same PDF
- The ACII 2009 paper describes the "expected utility" intensity family as the common choice (it cites EM, EMA and others). — [Gratch et al. ACII 2009](https://people.ict.usc.edu/~nwang/PDF/ACII09-appraisal.pdf)

**FAtiMA / FAtiMA-Toolkit (Dias & Paiva; Mascarenhas, Guimarães, Prada, Santos, Dias)**
- FAtiMA ("FearNot! AffecTIve Mind Architecture") was first built around 2005 for a serious game about bullying. Its distinguishing feature then was a computational model of OCC that affected planning and behaviour. Empathy, drives and culture were added later. — [arXiv 2103.03020](https://arxiv.org/pdf/2103.03020v1.pdf)
- In the Toolkit, appraisal derivation (which appraisal variables an event affects) is followed by affect derivation (which emotions result, with intensity and mood). Rules are logic-style, using beliefs and substitutions. Emotions have per-type thresholds and decay rates. Prospect-based emotions use goals as the tuple (goal, significance, likelihood), which is a deliberate departure from OCC. — same paper
- Mood in the Toolkit is a single meta-belief `Mood(agent)` in the range -10 to 10, updated each time an emotion is added, raised by positive emotions and lowered by negative ones in proportion to intensity. Mood is a valence scalar; there is no arousal or dominance. — same paper
- Mood can be used in authoring conditions, for example `Mood(SELF) < 0` to select a "Rude" speaking style, or to parametrise a chess search. — same paper

**Soar-Emote / PEACTIDM (Marinier, Laird, Lewis 2009, Cognitive Systems Research 10:48-69)**
- It unifies PEACTIDM (Perceive, Encode, Attend, Comprehend, Tasking, Intend, Decode, Motor), an abstract theory of cognitive control, with an appraisal theory of emotion, implemented in Soar. The appraisal basis is Scherer's. The paper's background section is titled "Emotion modeling (including Scherer's appraisal theory)". — [Marinier et al. 2009 PDF](https://public.websites.umich.edu/~rickl/pubs/marinier-laird-lewis-2008-cogsys.pdf), [search abstract (dblp/catalog)](https://dblp1.uni-trier.de/rec/journals/cogsr/MarinierLL09.html)
- Appraisals arise as by-products of the PEACTIDM cognitive steps and are held in an appraisal frame (for example Suddenness, goal relevance, discrepancy, and others). Emotion is the current frame. Mood is another appraisal frame that "moves" a fixed percentage towards the emotion each cycle. Feeling is a combination of emotion and mood, with a stated combination function (symmetric, bounded). Feeling intensity then influences behaviour; the demonstrated effect is the agent giving up on goals. — same PDF (read via text extraction)
- Mood dynamics: in the current model mood moves x% of the distance towards the emotion per cycle (experimental value 10%) and decays by y% per cycle (experimental value 1%), so influence decays exponentially. These are the authors' "experimental values", not empirically fitted. — same PDF
- The model has a single theoretical basis; a later review describes Soar-Emote as bound to assumptions stemming from a single theory of emotion. — [search result summary (not read at source)](https://iccm-conference.neocities.org/2004/proceedings/papers/Marinier.pdf)

**Scherer CPM and GENESE**
- CPM treats emotion as a dynamic process with five interrelated components: cognitive appraisal, expression, motivation, physiology and feeling. Appraisal is a sequence of checks (novelty with suddenness, familiarity and predictability, then intrinsic pleasantness, and further checks), processed at several levels. — [Scherer 2009, Phil Trans R Soc B, PMC2781886](https://pmc.ncbi.nlm.nih.gov/articles/PMC2781886), [Scherer 2009 Cognition and Emotion](https://informahealthcare.com/doi/abs/10.1080/02699930902928969) (known from search snippets only)
- Scherer 2009 argues emotions are emergent processes needing a dynamic computational architecture, and suggests a nonlinear dynamic systems approach. — [PMC2781886](https://pmc.ncbi.nlm.nih.gov/articles/PMC2781886) (search snippet)
- GENESE is an early expert-system implementation of Scherer's appraisal theory. Chwelos and Oatley (1994) critiqued it and Wehrle and Scherer (1995) replied. — [Wehrle & Scherer 1995 reply](https://informahealthcare.com/doi/abs/10.1080/02699939408408940) (search snippet only)
- Wehrle & Scherer (2001), "Toward computational modeling of appraisal theories", is chapter 20 of *Appraisal Processes in Emotion* (OUP). I could not read it. — [search result](https://archive-ouverte.unige.ch/unige:102032)

**ALMA (Gebhard 2005), the closest hybrid to WASABI**
- Three time scales: emotion (short term, OCC-based), mood (medium term, PAD space), personality (long term, five-factor). A default mood is derived from personality mapped to PAD, and emotions push the mood. — [Gebhard 2005 ALMA, AAMAS '05](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf), [ALMA page](https://alma.dfki.de/) (via search summary; exact update equations were not read)

**Lazarus**
- Lazarus's transactional appraisal theory (primary appraisal, secondary appraisal, coping, reappraisal) is the basis of the 2025 LLM "Third-Person Appraisal Agent". — [EMNLP 2025 Findings 1288](https://aclanthology.org/2025.findings-emnlp.1288/) (search summary)
- I did not verify in a source how strongly EMA's coping structure derives from Lazarus. The EMA paper's text I extracted mentions emotion-focused coping. The Lazarus lineage in EMA is therefore treated here as common knowledge, not a cited fact.

### Inferences
- The main contrast with WASABI: appraisal models have a causal, event-and-goal-indexed layer (why an emotion exists, who is blamed, whether it can be coped with). WASABI's PAD point only has valence, arousal and dominance impulses, so it needs a separate cognitive layer for "why". For an LLM-driven agent that already produces reasons in natural language, an appraisal-style record such as an event, a goal affected and an attribution is a closer match to what the LLM can output than a PAD impulse.
- Mood dynamics differ in kind. WASABI: PAD point with decay and a mood/emotion pairing. EMA: sigmoid-summed label intensities with additive mood bias. Marinier: percentage-based drift and decay per cycle. FAtiMA: scalar -10..10 valence that moves on emotion arrival. ALMA: PAD mood with personality baseline. If PAD output is required (for example to drive an avatar via PAD-indexed expressions), only ALMA and WASABI natively give it.
- Marinier's mood constants (10% and 1% per cycle) are per cognitive cycle, not per second, so they would need re-timing for a real-time agent.

### Gaps
- I did not read the primary text of the OCC book, Lazarus 1991, Scherer's CPM chapters, GENESE, or ALMA's equations. Statements about them are from abstracts or secondary summaries.
- I did not verify the exact decay function in the FAtiMA Toolkit source (the paper only states per-type thresholds and decay rates).
- I did not verify EMA's own decay of appraisal frames or mood over wall-clock time; the 2009 text I extracted describes frame addition/removal as the driver of change.

---

## Q2. What validation studies exist (user studies, human data)?

### Takeaway
Only EMA has human-data validation of its core intensity mechanism, and it is mixed: expected-utility (EMA-style) intensities fit hope/fear well, while the PEACTIDM-style expectation-change model did not. Marinier's model was evaluated only against design properties and its own behaviour. FAtiMA has application-level user studies (the toolkit paper cites a robot study with over 100 participants), not a validation of the emotion dynamics. ALMA has a plausibility study with text dialogues. CPM/GENESE's validation is mostly via Scherer's own empirical programme, which I did not verify.

### Cited Findings
- **EMA / intensity models (Gratch, Marsella, Wang, Stankovic, ACII 2009; Best Paper Award):** 107 people were recruited (41% women) for a competitive board game with monetary stakes of up to $10 and a manipulation of win likelihood; data from 101 participants were analysed. Expected-utility models gave "an excellent fit" for hope and fear intensity. Joy and sadness were fit by expected utility but with exponents far from 1 (sadness grew with roughly the cube of probability), suggesting they lie between a threshold and an expected-utility model. The expectation-change model (PEACTIDM-style) fit worse than simply using the mean for some measures. The authors state "clear differences" between models. — [ACII 2009 PDF](https://people.ict.usc.edu/~nwang/PDF/ACII09-appraisal.pdf) (read via text extraction); award: [ICT news](https://ict.usc.edu/?p=1688)
- The study found that hope did not drop to zero when the game was won, contrary to most appraisal models' assumption (fear did drop). The authors suggest hope about receiving payment as a possible explanation. — same PDF
- **EMA 2009:** the abstract states the model "was consistent with subjective report data of human subjects imagining how they would respond to a slowly evolving situation". That is self-report on imagined scenarios, not interaction with an agent. — [Marsella & Gratch abstract page](https://www.khoury.northeastern.edu/home/marsella/publications/abstracts/MarsellaCSR09-abstract.html) (via search summary)
- Other EMA validation (Gratch & Marsella, "Evaluating a general model of emotional appraisal and coping", and the "Appraisal Equivalence Hypothesis" study) exist at the ICT site. I found the titles only: [Evaluating a General Model](https://ict.usc.edu/pubs/Evaluating%20a%20General%20Model%20of%20Emotional%20Appraisal%20and%20Coping.pdf), [Appraisal Equivalence Hypothesis](https://www.khoury.northeastern.edu/home/marsella/publications/abstracts/gratchmarsella_acii15.pdf-abstract.html). I did not read them.
- **Soar-Emote:** the authors write that, "given the lack of human data or existing systems to compare to", their quantitative results can only support claims about the system itself. They evaluate against Picard's (1997) five properties of an emotional system and against agent behaviour in maze tasks (an impossible maze triggers giving up). — [Marinier et al. 2009 PDF](https://public.websites.umich.edu/~rickl/pubs/marinier-laird-lewis-2008-cogsys.pdf)
- **FAtiMA Toolkit:** the paper describes case studies. One robot card-game study reports that a robot with group-based emotions was perceived as more likeable and more trustworthy than one with individual emotions, and says together with its follow-up study, over 100 participants interacted with the robots. — [arXiv 2103.03020](https://arxiv.org/pdf/2103.03020v1.pdf). The paper also notes a user study where emotion-related authoring concepts were less easily understood by authors (from the search summary of the AAMAS 2019 toolkit paper: [AAMAS 2019](https://ifaamas.csc.liv.ac.uk/Proceedings/aamas2019/pdfs/p2357.pdf), not read at source).
- **ALMA:** Gebhard & Kipp (2006) "Are computer-generated emotions and moods plausible to humans?" had participants read text dialogues between characters; the authors conclude the emotions and moods are authentic and believable. Participant numbers and statistics were not available (paywall). — [Springer chapter listing](https://www.springerprofessional.de/are-computer-generated-emotions-and-moods-plausible-to-humans/1232988)
- **CPM:** Scherer 2009 (Cognition and Emotion) claims "evidence for the component process model", especially for the sequence of appraisal checks. — [T&F abstract](https://informahealthcare.com/doi/abs/10.1080/02699930902928969) (search snippet)
- **WASABI comparison:** I found no head-to-head validation of any of these against WASABI.

### Inferences
- If the XR project needs an empirically supported intensity function, the ACII 2009 result is the strongest verified evidence: use expected-utility style (utility times probability) for prospect emotions such as hope and fear. Treat joy/sadness as nonlinear.
- Almost nothing validates mood dynamics (decay constants) against human data. The Marinier and FAtiMA constants are design choices.
- None of the verified studies tests an LLM-driven agent in conversation.

### Gaps
- No human-data validation found for FAtiMA's emotion dynamics themselves, or for the Toolkit's mood meta-belief.
- Participant numbers and statistics for ALMA's study not available.
- GENESE/CPM empirical validation: I did not read Wehrle/Scherer sources.
- The FearNot! / FAtiMA early studies (bullying game, empathy) were not searched.

---

## Q3. Which have maintained implementations (Unity / C# / Java), and what is the suitability for a real-time XR conversational agent with LLM integration?

### Takeaway
FAtiMA-Toolkit is the only one with a clearly available, open-source, C#/Unity-compatible implementation (Apache-2.0, repo with 1,174 commits). It is rule-based and has no LLM integration in the sources I found. EMA and Soar-Emote have no open-source release that I could confirm. ALMA is a Java library from DFKI, with maintenance status unverified. Recent LLM work on appraisal (2023-2026) is mostly prompt-level and research-grade; no verified work ties EMA or FAtiMA to an LLM in real time.

### Cited Findings
- **FAtiMA-Toolkit:** C# (ported from Java), Apache-2.0 license, 1,174 commits, 76 stars, 16 forks, 12 watchers (as of the GitHub page I fetched; dates of last commit not shown, releases section empty, latest release linked from [fatima-toolkit.eu](https://fatima-toolkit.eu/)). Components: Emotional Appraisal, Emotional Decision Making, Social Importance Dynamics, Role Play Character, Integrated Authoring Tool, Real Time Emotion Recognition. Usable in any engine importing C# standard libraries, "such as Unity"; a separate Unity demo repo is linked. API docs are PDFs per asset. — [GAIPS/FAtiMA-Toolkit](https://github.com/GAIPS/FAtiMA-Toolkit)
- The Toolkit is described as library-based so it can be integrated with other frameworks, and the Emotional Appraisal asset has been adapted to other algorithms (for example Monte-Carlo card play in a robot game). The paper notes that FAtiMA was reported in GRETA (2025) as the source of an emotional state that modulates intentions and behaviour; that use does not involve an LLM. — [arXiv 2103.03020](https://arxiv.org/pdf/2103.03020v1.pdf), [GRETA arXiv 2503.15504](https://arxiv.org/pdf/2503.15504) (search snippet)
- The Toolkit is the output of the RAGE (EU) and Slice (FCT) projects; the 2021 arXiv paper (v1) is the version I read. A journal version is listed in Crossref as DOI 10.1145/3510822. — [GitHub](https://github.com/GAIPS/FAtiMA-Toolkit), [Crossref](https://api.crossref.org/works/10.1145%2F3510822)
- **EMA:** I found no public source-code repository in my searches. The papers describe the model and an example scenario (the "bird" example). I cannot confirm code availability. — see Gaps.
- **Soar-Emote:** the model needs Soar architectural changes (2004 ICCM paper); I found no confirmation that the code is public. Soar itself is a separate architecture and the 2009 model is described as implemented in Soar. — [ICCM 2004](https://iccm-conference.neocities.org/2004/proceedings/papers/Marinier.pdf) (search summary)
- **ALMA:** described by DFKI as a real-time computational model of affect intended as a modular add-on for virtual humans (Gebhard & Kipp). The DFKI page exists at [alma.dfki.de](https://alma.dfki.de/); I did not check its download, language or license.
- **LLM-based appraisal work (to 2026):**
  - Third-Person Appraisal Agent (Hong, Sun, Chen, EMNLP 2025 Findings): three-phase LLM pipeline on Lazarus's primary appraisal, secondary appraisal and reappraisal; claims to be the first cognition-based architecture for LLM emotional reasoning; code released at github.com/sword-ace/third-person-appraisal-agent. This is for text emotion reasoning, offline. — [ACL Anthology](https://aclanthology.org/2025.findings-emnlp.1288/)
  - CoRE benchmark (NeurIPS 2025): analyses LLM *self*-appraisal across 15 emotions and 16 appraisal dimensions, 7 models. — [NeurIPS 2025 listing](https://neurips.cc/virtual/2025/133712)
  - CAS at LREC 2026 (Tamburini group, Bologna): dual-process LLM agent with an appraisal phase before output; the search summary says it notes EMA and FAtiMA operationalise OCC-style appraisal, that consistency remains a challenge, and that it runs locally via Ollama. I could not read the PDF text, so details are unverified. — [CAS LREC 2026](https://corpora.ficlit.unibo.it/People/Tamburini/Pubs/CAS_LREC2026.pdf)
  - Sentipolis (arXiv 2601.18027, revised 2026): LLM agents with continuous PAD state, dual-speed emotion dynamics and emotion-memory coupling, evaluated over thousands of interactions with multiple base models. The abstract does not name an appraisal theory. Gains depend on model capacity (believability may drop for smaller models). It is for social simulation, not real-time dialogue. — [arXiv 2601.18027](https://arxiv.org/abs/2601.18027)
  - Mishra, Verdonschot, Hagoort, Skantze (Frontiers Robot. AI 2023): GPT-3.5 zero-shot predicts the robot's next-turn emotion (six classes, 2-turn context, 1-token output). In a user study (47 recruited, 43 analysed), congruent facial emotion was rated more human-like than neutral (p = 0.016) and incongruent (p < 0.001). Typical API response was at most 1 s, but 2 to 4 s or longer occurred; a roughly 1 s delay was inserted for the expression. This is not an appraisal-model implementation. — [PMC10722897](https://pmc.ncbi.nlm.nih.gov/articles/PMC10722897/)
  - A 2026 MIPR paper by Vekić et al. combines computational appraisal with PAD, evaluated on sensor replays rather than dialogue (search summary only). — [Vekić MIPR 2026](https://webspace.science.uu.nl/~salah006/vekic26mipr.pdf)
- I found no paper that couples EMA or FAtiMA itself to an LLM in real time (search for this returned none).

### Inferences
- Latency: rule-based appraisal engines (FAtiMA's logic rules, EMA's frame arithmetic) are cheap compared with LLM calls, so the appraisal step does not threaten the 500 ms listening target. The bottleneck is any LLM appraisal call. The only latency figure I have for LLM emotion prediction is the roughly 1 s (up to 4 s) from the 2023 GPT-3.5 study, which is not representative of current models or local inference.
- Practical integration pattern (my suggestion, not from a source): let the existing LLM agent emit structured appraisal variables per turn (event, affected goal, desirability, likelihood, who caused it, controllability), alongside its reply, and feed those into a lightweight EMA or FAtiMA-style intensity/mood update. That adds no extra LLM round trip. Sentipolis and the Third-Person agent suggest LLM-supplied appraisals are workable, but no verified source shows it holds up in real time in XR.
- Of the options, a FAtiMA-Toolkit emotional-appraisal component is the lowest-effort route to a maintained appraisal engine in Unity. Its mood is only a valence scalar, so PAD-based avatar expression would require ALMA-like mapping, which would be custom work.
- EMA's validated expected-utility intensity formula is simple enough to reimplement without the original code.

### Gaps
- Maintenance state of FAtiMA-Toolkit (last commit date, open issues, Unity version compatibility) was not shown on the fetched page. Check the repository directly.
- No confirmation of an open-source EMA release (it was part of USC ICT's research platforms; I did not verify). No confirmation of Soar-Emote code release or license. ALMA's language, license and maintenance not verified.
- The FAtiMA Toolkit paper I read is arXiv v1 (2021); the journal version (ACM TiiS, DOI 10.1145/3510822) may differ.
- The CAS LREC 2026 paper's text could not be read, and I did not read the CoRE or Third-Person Appraisal papers beyond abstracts or summaries.
- No verified measurements of memory or CPU cost for any of the engines on Quest-class hardware.
- Coverage of other appraisal systems (FLAME, Gamygdala, WASABI-like PAD hybrids, Kismet, etc.) is minimal. Only Gamygdala and ALMA are mentioned.
