# Cognitive architectures with emotion and theory-driven alternatives to WASABI (as of 2026-11)

Research limits: ~15 tool calls. Several primary PDFs were blocked or unparseable (Reisenzein 2013 behind bot protection on HAL; Marsella/Gratch/Petta PDF fetched but no PDF text tool available; Becker-Asano 2011 fetch failed). Many findings below therefore rest on search-result summaries or abstracts and are flagged. Anything I could not source is under Gaps, not stated as fact.

## What are the main theoretical families and where does WASABI sit among them?

### Takeaway
WASABI is a hybrid of dimensional "core affect" (PAD space, primary emotions) and appraisal/cognition-derived secondary emotions, so it sits between the dimensional and appraisal families. The alternatives split into (a) architecture-embedded approaches (CogAff, PSI/MicroPsi, CLARION, ACT-R extensions, MAMID), where emotion is a by-product or modulator of control architecture, (b) a belief-desire (rational/BDI-style) formalisation (Reisenzein), and (c) constructivist/predictive-processing/homeostatic approaches (Barrett, Seth, Smith/Friston, Damasio-inspired agents) where emotion is inference about bodily state.

### Cited Findings
- WASABI models primary emotions as a continuous bodily-feeling trajectory in 3-D PAD space (following "Core Affect"), categorised into discrete emotions; primary emotions sit at fixed PAD points, secondary emotions occupy areas on high/low dominance levels — [Becker-Asano & Wachsmuth 2010, AAMAS journal](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf) (via search summary)
- Secondary emotions (early WASABI: hope, fears-confirmed, relief) are assumed to arise from higher cognitive processes; a secondary emotion becomes "aware" when PAD state is close to a relevant primary emotion; early version used nine primary and three secondary emotions — same source (search summary)
- A lecture summary characterises WASABI as combining dimensional theory with appraisal theories (primary = core-affect "feelings", secondary = appraised "emotions") — [Hoey lecture slides](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/lecture6.pdf) (secondary source)
- Thesis reference: Becker-Asano 2008, "WASABI: Affect simulation for agents with believable interactivity", Univ. Bielefeld, IOS Press DISKI 319 — as cited in [AAMAS paper](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf). Thesis text itself not read.
- Marsella/Gratch/Petta review introduces a generic appraisal architecture and a component-model view of appraisal models; draft is marked "do not cite verbatim" — [MarGraPet draft](https://people.ict.usc.edu/gratch/public_html/papers/MarGraPet_Review.pdf) (via search summary; PDF body not read)
- Appraisal theory is the dominant approach in computational emotion modelling (2012 survey); a 2020 thematic review finds no appraisal-based computational model implements all the characteristics it identifies — [UNE thematic review](https://rune.une.edu.au/web/handle/1959.11/58564) (via search summary)
- Reisenzein et al. 2013 (IEEE Trans. Affective Computing 4(3), 246-266; Reisenzein, Hudlicka, Dastani, Gratch, Hindriks, Lorini, Meyer) argue that exchange between psychology and computer science needs work and propose three things: systematise assumptions of psychological emotion theories, formalise them in implementation-independent languages, and model emotions with general cognitive/agent architectures — [TU Delft record](https://repository.tudelft.nl/record/uuid:fa9810b1-516e-4a1a-9b84-2e4c913b394e), [HAL record](https://hal.archives-ouvertes.fr/hal-01130827)
- Barrett's theory of constructed emotion is described as a brain-based, computational account (an active-inference account of interoception and categorisation), formerly "conceptual act theory" — [Barrett 2017 listing](https://ersearch2.cvtisr.sk/vufind/SummonRecord/FETCH-LOGICAL-j3434-23a87e0185d2dc7b6764dfa1f6beadb02a0ff661ca5d5f21e3ce1a3c0e9600a13/Details)

### Inferences
- Family map (my synthesis): dimensional (PAD, core affect) <- WASABI partly here; appraisal (EMA etc.) <- WASABI secondary emotions partly here; architecture/modulation (PSI, CogAff, MAMID, CLARION, ACT-R extensions); belief-desire/rational (Reisenzein); constructivist/predictive/homeostatic. WASABI is unusual in not being tied to a full cognitive architecture; the alternatives below mostly are.
- The Reisenzein et al. 2013 recommendation (use general agent architectures) is the main published argument for the architecture families.

### Gaps
- Could not read Reisenzein et al. 2013 or the MarGraPet taxonomy text, so exact family labels used by these reviews are not verified.
- Becker-Asano's own positioning in his thesis (Scherer/BDI/Damasio links) was not verified; only the Damasio-style primary/secondary terminology is attested through the secondary summary above.

## Which are implemented and usable versus purely theoretical?

### Takeaway
Implemented with runnable code: MicroPsi (open-source Python toolkit), ACT-R/Phi, CLARION (software exists), Smith/Parr/Friston active-inference emotion model (toy simulation), Cañamero-style homeostatic agents (robot/agent prototypes). Mostly theoretical or unverified as code: H-CogAff (conjectured architecture, partial implementations), Barrett's TCE (no agent implementation found), Reisenzein's CBDTE (a "sketch"). None was found with documented real-time conversational/XR deployments.

### Cited Findings
- MicroPsi2: Python 3 toolkit with web GUI, editor/runtime for node nets, and simulated-environment editor; repo github.com/joschabach/micropsi2 — [cognitive-ai.com](https://www.cognitive-ai.com/page10/page10.html) (secondary page; repo not inspected, so maintenance status in 2026 unknown)
- Bach, Bauer, Vuine (2007) transferred Psi theory into the MicroPsi cognitive modelling framework — [Psi-theory overview](https://en.wikipedia.org/wiki/Psi-theory) (secondary)
- ACT-R/Phi (Dancy) couples ACT-R with the HumMod physiological simulator via a communicating module, with an affect layer; used for homeostatic drives, stress, sleep deprivation — [Dancy 2015 CMOT](https://unpaywall.org/10.1007%2FS10588-014-9178-1), [PSU record](https://pure.psu.edu/en/publications/act-r%CF%86-a-cognitive-architecture-with-physiology-and-affect/)
- CLARION has four subsystems (action-centred, non-action-centred, motivational, meta-cognitive); goals can be generated by meta-cognitive mechanisms from drive activations (contrast to ACT-R where goals are externally hand-coded) — [RPI CLARION slides](https://homepages.hass.rpi.edu/rsun/folder-files/clarion-msmcs-slides.pdf), [Wikipedia CLARION](https://en.wikipedia.org/wiki/CLARION_(cognitive_architecture))
- Reisenzein's CBDTE is described as a model "sketch" developed in several papers since 1998 — [Reisenzein 2009 Emotional experience in CBDTE](https://psychologie.uni-greifswald.de/storages/uni-greifswald/fakultaet/mnf/psychologie/Allgemeine_II/Publikationen/Reisenzein2009_Emotional_Experience_in_CBDTE.pdf) (via search summary)
- Smith, Parr, Friston 2019 is called "clearly a toy model" by its own authors — [PMC6931387](https://pmc.ncbi.nlm.nih.gov/articles/PMC6931387)
- Search for agent/simulation implementations of Barrett's TCE found only theoretical papers — [Barrett, Quigley & Hamilton 2017 and related](https://pmc.ncbi.nlm.nih.gov/articles/PMC5062100)

### Inferences
- For a Unity XR project, only the architecture-independent ideas (modulators, homeostatic drives, valence-as-confidence) are practically portable; adopting MicroPsi/ACT-R/CLARION wholesale would mean a separate runtime and an integration bridge (my inference, no source on Unity integration found).
- LLM-based agents (as in this repo) have no explicit architecture loop, so the lightest-weight transferable pieces are PSI-style modulators and drive dynamics, not full architectures.

### Gaps
- No evidence found of any of these running in real-time conversational/XR settings.
- MicroPsi2 maintenance status, ACT-R/Phi code availability and CLARION licensing/currency in 2026 not verified.
- Whether H-CogAff has a usable public implementation (SimAgent toolkit) was not verified.

## Per-approach notes (theory basis, dynamics, implementation, validation, XR suitability)

### Takeaway
Each approach offers a distinct mechanism: CogAff (alarm layers), PSI (modulator parameters), CLARION/ACT-R (drive/physiology feeding cognition), MAMID (trait/state parameters shaping modules), CBDTE (belief-desire discrepancy), active inference (valence as evidence/confidence). Validation is generally weak (toy simulations, qualitative); none is validated for user-perceived believability in XR.

### Cited Findings
CogAff / H-CogAff (Sloman)
- Theory: Sloman, Chrisley and Scheutz present H-CogAff as a first-draft, conjectured human-like instance of the broader CogAff schema; emotions are states arising within such architectures — [Sussex chapter record](https://sussex.figshare.com/articles/chapter/The_architectural_basis_of_affective_states_and_processes/23311934)
- Dynamics: a fast reactive alarm mechanism can trigger global reorganisation; different alarm systems (by input/output) give different emotion kinds; primary emotions linked to alarms, tertiary to "perturbance" — [AAAI 2008 paper](https://cdn.aaai.org/Workshops/2008/WS-08-07/WS08-07-003.pdf), [slides](https://api.sambuz.com/doc/architectures-for-emotional-animals-and-machines-ppt-presentation-707723) (secondary summaries)
- Note: CogAff's "primary/secondary" labels differ from WASABI's (WASABI primary = core-affect PAD; CogAff primary = reactive alarm layer) — the naming is under debate per search summary.

PSI theory / MicroPsi (Dörner, Bach)
- Theory: Dörner (Bamberg) theory of action regulation, intention selection and emotion; emotion as modulation of cognition (arousal, pleasure/distress signals, resolution level), not a separate module; physiological, social and cognitive drives — [Psi-theory](https://en.wikipedia.org/wiki/Psi-theory), [Bach book listing](https://mitpressbookstore.mit.edu/book/9780195370676) (secondary; modulator list incomplete here)
- Implementation: MicroPsi (see above).

ACT-R extensions
- ACT-R/Phi: stress etc. represented as homeostatic physiological changes that modulate subsymbolic memory properties; affect layer links physiology and cognition (Dancy 2013, 2015) — [Dancy 2015](https://unpaywall.org/10.1007%2FS10588-014-9178-1)
- Separate core-affect model in ACT-R (Russell-based valence/arousal effects on cognition) exists — same search summary; primary paper not identified.

CLARION
- Motivational subsystem built on drives (physiological, evolutionarily hard-wired: food, water, sleep, danger avoidance, reproduction; plus higher-level drives); explicit goals more stable than implicit motivational states — [RPI slides](https://homepages.hass.rpi.edu/rsun/folder-files/clarion-msmcs-slides.pdf)
- Sun, Wilson and Lynch frame emotion as first and foremost motivationally based — [Cognitive Computation 2016](https://springerlink.bibliotecabuap.elogim.com/content/pdf/10.1007/s12559-015-9374-4.pdf) (via search summary)

MAMID (Hudlicka)
- Generic method for representing how traits and states affect a cognitive architecture, built on affect-augmented recognition-primed decision theory; modules include Attention, Situation Assessment, Goal Manager, Expectation Generator, Affect Appraiser, Action Selection; emotions act as parameters altering module behaviour — [Hudlicka slides](https://de.slideshare.net/hudlicka/depth-of-feelings-modeling-emotions-in-user-models-and-agent-architectures) (secondary copy; module list should be treated cautiously)
- Hudlicka 2014 chapter "From Habits to Standards" addresses systematic design of emotion models — [DBLP](https://dblp.uni-trier.de/rec/series/lncs/Hudlicka14.html)

Reisenzein belief-desire theory (CBDTE)
- Emotion as a separate mental state caused by belief plus desire; core emotions incl. surprise are nonconceptual products of hardwired mechanisms that monitor/update the belief-desire system; origin in process model of surprise (Meyer, Reisenzein, Schutzwohl 1997) — [Reisenzein 2009 metarepresentations](https://psychologie.uni-greifswald.de/storages/uni-greifswald/fakultaet/mnf/psychologie/Allgemeine_II/Publikationen/Reisenzein2009_Emotions_as_Metarepresentations.pdf), [CBDTE overview](https://api.philpapers.org/rec/REIEAM) (search summaries)

Active inference / Smith, Parr, Friston 2019
- MDP with hidden-state factors: emotion concepts (SAD, AFRAID, ANGRY, HAPPY) and covert attention; attended sources: valence, arousal, action tendency, situation, blame beliefs; 6 time points per trial — [PMC6931387](https://pmc.ncbi.nlm.nih.gov/articles/PMC6931387)
- Valence is a pre-emotional construct giving evidence for higher-level emotion inference; authors speculate valence may reflect confidence in action selection ("feeling good ... high confidence in one's model of how to act") — same
- Learning = Dirichlet count updates of A matrix; concept learning failed at low precision; early-experience and attention biases affected later learning — same
- Fits constructivist (Barrett) view; self-described toy model, simplified mappings — same

Seth interoceptive inference / Barrett
- Seth 2013: emotional content generated by top-down inference about causes of interoceptive signals; anterior insula as comparator — [Seth 2013 PDF](https://www.fil.ion.ucl.ac.uk/~karl/Interoceptive%20inference%20emotion%20and%20the%20embodied%20self..pdf) (via search summary; full text not read)
- Barrett, Quigley, Hamilton 2017 combine predictive coding/active inference accounts of interoception with TCE, placing metabolic (allostatic) regulation at the core — [PMC5062100](https://pmc.ncbi.nlm.nih.gov/articles/PMC5062100)
- Hoemann, Gendron, Barrett 2017: emotion instances categorised from past experience, one prediction can draw on multiple categories (mixed emotions) — [Hoemann et al. 2017](https://www.affective-science.org/pubs/2017/hoemann-et-al-coip-2017.pdf)

Damasio-style homeostatic agents
- Man & Damasio (2019, Nature Machine Intelligence) propose machines built on homeostasis so "feelings" motivate keeping optimal states — [Science News coverage](https://www.sciencenews.org/?p=958214) (journalistic; paper not read)
- Canamero-style architectures: motivations, behaviour repertoire and basic emotions; Hickton, Lewis, Canamero 2017 combine artificial hormones with discrete components — [Herts repository](https://uhra.herts.ac.uk/id/eprint/14033/1/Accepted_Manuscript.pdf) (via search summary)
- Coutinho, Miranda, Cangelosi 2005: emotions emerge from homeostatic mechanisms in autonomous agents — same search

### Inferences
- XR suitability (my assessment, not sourced): lowest integration cost and best fit for a conversational LLM agent = PSI-style modulators (arousal/resolution -> speech tempo, gaze, verbosity) and homeostatic/drive variables with simple dynamics; CogAff's alarm idea maps to a fast reactive layer (e.g. interruption, startle) independent of LLM latency. Full ACT-R/CLARION/MicroPsi runtimes are heavy for Quest standalone and add a bridge. Active-inference models are computationally tractable only at toy scale; useful as a conceptual rationale (valence = confidence/prediction-error rate) rather than a runtime.
- Validation across all: toy simulations or qualitative; no evidence of user studies on perceived believability in the sources found, unlike WASABI which was evaluated with a virtual human (Max) per its own papers (not verified here).

### Gaps
- No primary-source verification for PSI modulator list (Dörner's full set including selection threshold, background check, securing rate was not confirmed).
- Hudlicka MAMID primary papers (1997/2002/2003) not retrieved; validation of MAMID not found.
- Reisenzein's computational model: implementation language/validation not found.
- Sun/Wilson/Lynch emotion model details, Dancy 2013 affect mechanism, Seth/Friston 2023 review details not read in full.
- No searches on Marsella EMA/FAtiMA/other appraisal engines as these belong to adjacent scopes.
