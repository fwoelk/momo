# Dimensional / mood-based computational emotion models as alternatives to WASABI (state as of 2026-11)

Research limits: web search plus fetched pages only. Several primary papers (ALMA 2005, Breazeal 2003, FLAME 2000, Cathexis thesis, Mehrabian 1996, Russell 1980/2003, Scherer) could not be read in full text; claims about them rest on abstracts, project pages, secondary summaries, or on the WASABI 2010 paper's own description of related work (fetched and read). Each item is marked accordingly. Nothing is stated without a source; unverified items are in Gaps.

## Model profiles (theory, dynamics, availability, validation, XR suitability)

### Takeaway
ALMA is the closest and best-documented alternative: it keeps a layered emotion/mood/personality design with mood in PAD space and is open-sourced Java with a plausibility study. Kismet, Cathexis and FLAME are older, robot- or agent-specific designs; PAD/Big Five is a mapping convention rather than a full model. Public availability of ready-to-use code exists mainly for ALMA (Java download) and Greta (LGPL platform).

### Cited Findings

#### ALMA (Gebhard 2005)
- Three affect layers by time scale: emotions short-term, mood medium-term, personality long-term. Emotion generation uses OCC appraisal; Big Five personality biases emotion intensity/decay; mood lives in PAD space; default mood is derived from personality traits mapped to PAD. — [search summary of ALMA sources](https://alma.dfki.de/) (project page confirms the three layers); PAD detail from secondary summaries incl. [Vidal library entry](https://jmvidal.cse.sc.edu/lib/gebhard05a.html) and the WASABI paper below
- ALMA project page: 24 emotion types (OCC), 8 mood types, 5 personality types; mood changes continuously, driven by emotions that decay at different rates; appraisal rules and personality profiles written in AffectML (XML) with CharacterBuilder tool; runtime via ALMA Console; Java 1.7+, tested on Windows XP and Mac OS X 10.4/10.5; page states "real time" simulation; page states no license or version number. — [ALMA](https://alma.dfki.de/)
- WASABI authors characterise Gebhard's approach as using PAD space to derive a mood value from emotions that result from OCC-based appraisal. — [Becker-Asano & Wachsmuth 2010, WASABI (AAMAS 20)](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)
- Mood update in the later robot adaptation (Nadine): emotion category and intensity plus personality update mood; updated mood and personality then rescale emotional intensity, so an angry mood amplifies angry emotions; Big Five traits and emotions are converted to Mehrabian PAD. Appraisal in Nadine is done by an LLM (GPT-4). — [Kang, Ben Moussa, Magnenat-Thalmann, Nadine LLM robot](https://arxiv.org/pdf/2405.20189) (text extracted from fetched PDF; cites Gebhard ALMA and Mehrabian 1996 as basis)
- Validation: Gebhard & Kipp, IVA 2006, "Are Computer-Generated Emotions and Moods Plausible to Humans?" (LNCS 4133, pp. 343-356); ALMA rated plausible. Slides describe a questionnaire with 33 participants rating plausibility of 24 emotions and 8 moods (slides only; full statistics not verified). — [Springer Professional abstract](https://www.springerprofessional.de/are-computer-generated-emotions-and-moods-plausible-to-humans/1232988), [DFKI listing](https://dfki.de/web/forschung/projekte-publikationen/publikation/1784), [slides](https://www.sambuz.com/doc/are-computer-generated-emotions-and-moods-plausible-to-ppt-presentation-921836)
- Greta-adjacent use: a social-attitude paper for virtual recruiters computes emotions with OCC and moods with ALMA. — [Expressing social attitudes in virtual agents, arXiv 1402.5045](https://arxiv.org/pdf/1402.5045)

#### Kismet affect space (Breazeal 2003)
- Three-dimensional affect space with axes arousal, valence, stance (stance = how approachable; valence = how desirable). The current affective state is one point in this space; it moves as state changes. Regions of the space map to named emotions and to arousal levels such as excitement and fatigue. Facial expressions are produced by interpolation over this 3D space. — [Breazeal, Emotion and sociable humanoid robots, Int. J. Human-Computer Studies 59:119-155 (2003), PDF copy](https://typeset.io/pdf/emotion-and-sociable-humanoid-robots-2inax9grw9.pdf); [MIT Kismet facial expression page](https://groups.csail.mit.edu/lbr/sociable/facial-expression.html)
- Each active "releaser" is tagged with arousal/valence/stance values in an affective appraisal step (e.g. a threat: high arousal, negative valence, closed stance). Emotion system uses Ekman's six emotions plus three arousal states (boredom, interest, calm). Arkin's AIBO model is similar but uses confidence in place of stance. — same sources as above
- The WASABI paper notes that 3D spaces similar to PAD also drive Kismet and the humanoid WE-4RII. — [WASABI 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)
- No separate slow mood layer or personality layer was found in the retrieved material (the sources describe the affect point and drives, not a mood variable). Kismet is a hardware robot; no reusable code library was found.

#### Cathexis (Velasquez 1996/97)
- MIT master's thesis (advisors Maes, Minsky): distributed computational model of how emotions, moods and temperaments change over time and influence behaviour of autonomous agents; handles basic emotions, blends and mixed emotions; object-oriented framework. — [MIT DSpace](https://dspace.mit.edu/handle/1721.1/10651)
- One secondary source: about six emotion families (Ekman, Izard), motivational drives, "releasors" regulating duration and intensity; partially implemented in agents such as Simon the Toddler and a robot (single secondary source; not confirmed against thesis). — [Elliott/DePaul review](https://condor.depaul.edu/elliott/katia/web/node10.html); related paper [Velasquez, Modeling Emotions and Other Motivations in Synthetic Agents, AAAI 1997](https://mlanthology.org/aaai/1997/velasquez1997aaai-modeling)
- Cathexis is a discrete-emotion-plus-drives network, not a PAD model. No public code found.

#### FLAME (El-Nasr, Yen, Ioerger 2000)
- Autonomous Agents and Multi-Agent Systems 3:219-257. Fuzzy-logic mapping from events/observations to emotional states; adds inductive learning of event patterns, object associations and expectations; builds on Ortony et al. and Roseman et al. appraisal models and Bolles-Fanselow inhibition. Evaluated with a simulated pet; adaptive components were found important for users' believability ratings. — [Penn State record](https://pure.psu.edu/en/publications/flame-fuzzy-logic-adaptive-model-of-emotions/)
- WASABI authors' summary: FLAME formalises dynamics of 14 emotions with fuzzy rules; mood = continuously computed average of all emotion intensities, to resolve conflicting emotions; expectations via learning from rewards and punishments; not integrated into a virtual human. — [WASABI 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)
- Categorical (OCC-style) emotions with fuzzy rules, not dimensional; mood is a derived average.

#### PAD (Mehrabian) and Big Five to PAD
- Mehrabian 1996, "Analysis of the Big-Five personality factors in terms of the PAD temperament model", Australian Journal of Psychology 48(2):86-92: PAD components help explain the substantial overlap among the Big Five factors; relation described with linear regressions. Full text not read; regression coefficients not verified. — [Taylor & Francis abstract](https://informahealthcare.com/doi/full/10.1080/00049539608259510)
- Mehrabian's site lists example PAD equations for emotions/traits (e.g. Anger = -.51P +.59A +.25D; Fear = -.64P +.60A -.43D; Neuroticism = -.26P +.49A -.25D). The page does not contain the Big Five to PAD equations. — [kaaj.com Mehrabian AI page](https://kaaj.com/psych/ai.html)
- WASABI cites Mehrabian as showing each PAD component can relate to personality traits and that PAD is Wundt's 3D emotion space. — [WASABI 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)

#### Russell circumplex and Core Affect
- Russell 1980: 28 emotion words sorted by similarity; best represented as a circle in 2D bipolar space (valence, arousal). Russell 2003, Psychological Review 110(1):145-172: core affect = simplest raw non-reflective feeling; in Russell/Barrett's framework a change in core affect begins an emotion episode, with appraisal, behaviour and physiology following. (Secondary summaries; full texts not read.) — [search results incl. Russell 1980 PDF](https://pdodds.w3.uvm.edu/research/papers/others/1980/russell1980a.pdf), [Frontiers 2024 paper](https://frontiersin.org/journals/psychology/articles/10.3389/fpsyg.2024.1301428/pdf)
- WASABI explicitly equates its primary emotions with "Core Affect" (2D pleasure/arousal, optionally extended with control/dominance) and PAD. — [WASABI 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)

#### Greta / SAIBA and Virtual Human Toolkit
- Greta: SAIBA-compliant; FML encodes communicative intentions and emotions, BML encodes multimodal behaviours; repo isir/greta, LGPL v3 on master (some parts GPL v3 on a gpl branch). I did not confirm that the public repo implements OCC/ALMA mood itself. — [GRETA platform paper, arXiv 2503.15504](https://arxiv.org/pdf/2503.15504), [GitHub isir/greta](https://github.com/isir/greta)
- Virtual Human Toolkit (ICT): modular collection incl. SmartBody animation and Cerebella nonverbal behaviour generation (Hartholt et al., IVA 2013). Emotion model EMA (Marsella & Gratch 2009, Cognitive Systems Research 10(1)) is appraisal-based, not dimensional; I found no confirmation of how EMA is wired into the Toolkit. — [EMA paper](https://people.ict.usc.edu/~gratch/GratchMarsellaCOGSYS04.pdf), [Marsella homepage](https://www.khoury.northeastern.edu/~marsella/Stacy_Marsella_Homepage/Entries/2011/1/18_Emotion_and_Cognitive_Models.html)
- EMA authors' mood treatment per WASABI paper: mood value as an addend in computing otherwise equally activated emotional states (mood-congruent emotions). — [WASABI 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)

#### PAD in other social robots / agents
- Frontiers paper: real-time PAD model of "flow" for a cobot-paired agent, controlled study N=20. — [PMC11811909](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC11811909/)
- Pepper social navigation using PAD to estimate pedestrian emotion, reported 85.33% detection accuracy. — [arXiv 1903.03217](https://arxiv.org/pdf/1903.03217)
- Nadine (above) is the only LLM-driven PAD/ALMA-lineage system found; its paper snippets I read give no affect-specific evaluation numbers.

### Inferences
- ALMA, Nadine and WASABI form one lineage (OCC-or-LLM appraisal feeding PAD-space affect); for XRClaw the practical delta between ALMA and WASABI is how mood is derived (ALMA: from PAD-space pull/push of emotions; WASABI: independent valence-based mood scalar).
- Kismet, Cathexis and FLAME are historically relevant but offer little reusable code or recent maintenance; use as design ideas (stance axis, releasers, fuzzy rules, learned expectations).
- Because the XRClaw agent uses an LLM for appraisal-like judgement, the Nadine pattern (LLM emits emotion category + intensity, a small PAD/mood/personality layer smooths it) is the most directly transferable.
- A PAD/mood update step is trivial in cost (WASABI runs its dynamics at 25 updates/s per the paper's description of its simulation loop; see Q1), so real-time XR suitability is bounded by appraisal latency, not dimensional dynamics.

### Gaps
- Gebhard 2005 full text: exact mood push/pull equations, personality-to-default-mood coefficients, license of the ALMA download, maintenance status in 2026 (project page lists related publications only to 2011).
- Breazeal 2003 full text: whether Kismet has any mood-like slow state; no public code located.
- Cathexis thesis details (equations, parameter values) and FLAME equations/membership functions were not read; FLAME and Cathexis code availability not found.
- Big Five-to-PAD coefficients from Mehrabian 1996 not verified (only abstract found).
- Whether the public Greta repo contains an affect/mood module and how EMA appears in the Virtual Human Toolkit: not verified.
- No dedicated 2024-2026 survey of computational emotion models was retrieved.

## How do these compare with WASABI's two-valence (emotion + mood) dynamics and PAD mapping?

### Takeaway
WASABI computes emotion valence and mood valence as two scalars that drive each other, then maps them (plus context-derived dominance) into PAD; ALMA instead derives mood from emotions inside PAD space and adds an explicit Big Five personality layer. Kismet and Mehrabian-style models treat PAD-like space as the state itself, with no separate mood scalar.

### Cited Findings
- WASABI: emotion dynamics run in a 2D space of valence and mood (plus boredom); internal/external stimulus valence is an "emotional impulse" disturbing homeostasis; values are continuously driven back to balance; "the two valences are mathematically mapped into PAD space" and combined with Dominance derived from cognition; the resulting reference point in PAD space yields awareness likelihoods of primary and secondary emotions; mood is a bipolar well-being scale, not derived from PAD, regulated back to neutral much more slowly than emotional valence; mood biases emotion elicitation toward mood-congruency. — [Becker-Asano & Wachsmuth 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf) (text read directly)
- WASABI primary emotions as PAD points (e.g. Angry (80,80,10), Fearful (-80,80,100), Bored (0,-80,100), Happy (80,80,+-100), Sad (-50,0,-100), Surprised (10,80,+-100)), each with a base intensity; PAD space acts as "awareness filter" ensuring mood-congruent elicitation of secondary emotions (relief, hope, fears-confirmed). Update rate 25 times per second per secondary summary. — same paper; [Becker-Asano site overview](https://becker-asano.de/index.php/research/wasabi/61-wasabi-architecture-overview)
- Explicit WASABI contrast with ALMA: "In contrast to the model of Gebhard mood is not derived from PAD space" but modelled as a valence scalar before PAD mapping. — same WASABI paper
- ALMA: mood in PAD, 8 mood types, emotion-to-mood push/pull, personality (Big Five) gives default mood and biases emotions; adds an explicit personality layer that WASABI lacks (WASABI's paper does not describe a Big Five layer; it only cites Mehrabian linking PAD to traits). — [ALMA](https://alma.dfki.de/), [WASABI 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)
- FLAME mood = average of emotion intensities; EMA mood = additive term; Kismet = single affect point. — [WASABI 2010 related work](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf), [Breazeal 2003 copy](https://typeset.io/pdf/emotion-and-sociable-humanoid-robots-2inax9grw9.pdf)

### Inferences
- WASABI's two scalars are a lighter representation than ALMA's three-layer state; switching to ALMA would mainly add a personality layer and a PAD-based mood, at the price of more parameters (8 mood classes, 24 OCC emotions).
- If XRClaw wants an agent personality that is stable across sessions, ALMA/Mehrabian-style Big Five to PAD default mood is the established way; WASABI would need such a layer added.
- Kismet's stance axis (approachable vs. not) is arguably more social than dominance and could suit social XR, but this is design reasoning, not a sourced finding.

### Gaps
- No head-to-head empirical comparison of WASABI vs ALMA was found.
- WASABI's decay constants and boredom parameters were not extracted from the text.

## What are known criticisms of dimensional models (Barrett, Scherer)?

### Takeaway
Critics from both the constructionist and appraisal camps say a few dimensions (valence, arousal) lose information: Scherer's camp argues componential appraisal models explain differentiation better; Barrett's camp rejects fixed basic-emotion categories while keeping valence/arousal as core affect, not as complete emotion description.

### Cited Findings
- Barrett's theory of constructed emotion: emotion experience and perception is constructed, basic emotions are not hardwired but emerge "in the moment" from more fundamental ingredients; affect is a basic aspect of experience with two dimensions, activation and valence; core affect was introduced by Russell and Barrett in 1999. — [search results incl. Barrett & Lida 2023](https://www.affective-science.org/pubs/2023/barrett-lida-routledge.pdf) (secondary summary; PMC page could not be fetched)
- Disputes about Barrett's theory: Adolphs argues affective neuroscience needs objective criteria for emotions; Sullivan & Minar claim it undervalues affect in early infancy; Barrett et al. 2025 (Perspectives on Psychological Science) dispute a reconciliation attempt by van Heijst et al. — [search summary of PMC5390709 and related](https://pmc.ncbi.nlm.nih.gov/articles/PMC5390709) (fragmentary)
- Grandjean/Scherer-line work names three contenders (basic emotion, dimensional feeling, componential appraisal) and argues componential models may better account for emergence of feelings; dimensional models criticised for reducing emotional state to few descriptors. — [Grandjean, Sander & Scherer 2008, Consciousness and Cognition](https://www.unige.ch/fapse/e3lab/application/files/7117/7739/3067/2008-Grandjean_Sander__Scherer-Consciousness_and_Cognition.pdf) (snippets only)
- A study-guide summary says dimensional theories struggle to differentiate some emotions (fear vs anger) and rely on verbal reports so the 2D structure may reflect language (weak secondary source). — [Brainscape](https://www.brainscape.com/flashcards/models-of-emotion-dimensional-and-apprai-12539738/packs/21167237)
- A 2022 study notes valence/arousal restricted descriptors have been common in computational approaches and generally overlook the full componential view. — [Frontiers in Computer Science 2022](https://www.frontiersin.org/journals/computer-science/articles/10.3389/fcomp.2022.773256/pdf)
- WASABI itself concedes that "bored" is mapped into low arousal and neutral valence, and uses Ekman face mappings alongside PAD, i.e. a hybrid of categories and dimensions. — [WASABI 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)

### Inferences
- For a conversational companion, the practical risk is that PAD alone cannot distinguish anger from fear (both high arousal, negative valence; differ mostly in dominance) so the dominance axis or appraisal labels must carry that difference; this follows from the WASABI and Mehrabian PAD values cited above (Anger D=+10/+25, Fear D=-43/+100 in different sources, so numbers are not directly comparable).
- Barrett's position supports using valence/arousal as an expression/mood substrate while not claiming discrete emotion labels are ground truth, which fits using an LLM to supply labels.

### Gaps
- Original Scherer critique text and Barrett's own statements on valence/arousal limits were not read; only search-engine summaries. Exact quotations and page references are missing.
- No source found that tests dimensional vs appraisal models on conversational-agent outcomes.

## What validation exists?

### Takeaway
Validation is thin and mostly small perception studies: ALMA (plausibility rating, 33 participants per slides), WASABI (n=23 age-perception study, p=0.025; earlier believability studies), FLAME (simulated pet), EMA (comparison with human data, not dimensional). No standardised benchmark or recent large-scale validation for real-time XR was found.

### Cited Findings
- WASABI: authors say the approach "has not been subject to extended evaluation"; in a Skip-Bo study, MAX expressing primary and secondary emotions was judged older (mean 27.5, SD 7.5; 12 participants) than primary-only (mean 19.8, SD 7.7; 11 participants), two-tailed t-test p = 0.025. Earlier work reported increased lifelikeness/believability of MAX in two scenarios. — [WASABI 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)
- ALMA: plausibility study (Gebhard & Kipp 2006) as above. — [Springer Professional](https://www.springerprofessional.de/are-computer-generated-emotions-and-moods-plausible-to-humans/1232988)
- FLAME: simulated-pet study showing adaptive components matter for believability. — [Penn State](https://pure.psu.edu/en/publications/flame-fuzzy-logic-adaptive-model-of-emotions/)
- EMA: evaluated by comparing model behaviour with human behaviour on a clinical instrument for emotion and coping. — [Gratch & Marsella, Evaluating a General Model of Emotional Appraisal and Coping](https://ict.usc.edu/pubs/Evaluating%20a%20General%20Model%20of%20Emotional%20Appraisal%20and%20Coping.pdf)
- PAD in robots: cobot flow model (N=20) and Pepper navigation (85.33% emotion detection accuracy). — [PMC11811909](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC11811909/), [arXiv 1903.03217](https://arxiv.org/pdf/1903.03217)

### Inferences
- Evidence base for any of these models is weaker than the design popularity suggests; choosing among them for XRClaw should rest on engineering fit (latency, LLM integration, controllability) and a user study of its own.
- A 33-participant text-dialogue plausibility rating (ALMA) does not establish suitability for embodied, real-time XR interaction.

### Gaps
- Effect sizes and statistics for ALMA study not verified (slides only).
- No validation of Cathexis or Kismet's affect space beyond demonstrations found in retrieved material.
- No 2024-2026 evaluation of LLM-driven PAD/mood layers (beyond Nadine's description) found.
