# ML / LLM-based emotion approaches for conversational agents, and comparison surveys (state as of Nov 2026)

## What do surveys say about WASABI and about open challenges?

### Takeaway
WASABI is consistently classed in the surveys I could verify as an appraisal (Scherer) plus PAD core-affect model with a PAD-to-expression mapping; no survey I could read gives it a detailed critique. The shared open challenges are weak validation, ad hoc appraisal-to-intensity mappings, and a lack of standardization.

### Cited Findings
- Marsella, Gratch & Petta (2010, chapter in "Blueprint for Affective Computing") say WASABI "incorporates appraisal processes inspired by Scherer's sequential-checking theory into a PAD-based model of core affect". Appraisal is the mechanism that starts changes to core affect. — [MarGraPet draft PDF](https://people.ict.usc.edu/gratch/public_html/papers/MarGraPet_Review.pdf) (draft, marked not for verbatim citation; read via text extraction)
- The same chapter: WASABI "maps appraisals into a dimensional (e.g. PAD) representation of emotion"; it "breaks the link" to the discrete emotion instances beneath the dimensional state (EM keeps that link, EMA keeps discrete appraisal frames); WASABI maps core-affect regions to one of seven facial expressions; it has detailed representational and process commitments for affect derivation but less detail for appraisal derivation. — [MarGraPet draft](https://people.ict.usc.edu/gratch/public_html/papers/MarGraPet_Review.pdf)
- Same chapter, on evaluation: how a model is evaluated depends on its role. Psychological research stresses fidelity to human processes, AI/robotics stresses effects on reasoning and performance, HCI asks whether the model makes interaction more effective, efficient or pleasant. For virtual characters that engage or influence humans, fidelity "may be less important". Empirical results on which affect-derivation model best fits humans are "far from definitive". The authors propose a component-model view so that single design decisions can be compared empirically. — [MarGraPet draft](https://people.ict.usc.edu/gratch/public_html/papers/MarGraPet_Review.pdf)
- Reisenzein, Hudlicka, Dastani, Gratch, Hindriks, Lorini, Meyer (2013, IEEE Trans. Affective Computing) make three proposals: (1) systematize the assumptions of psychological emotion theories; (2) formalize theories in implementation-independent formal languages (set theory, agent logics); (3) build on general cognitive or agent architectures (Soar, ACT-R, BDI). Themes: modularization and standardization. WASABI appears only in the reference list of the text I extracted. — [Reisenzein et al. 2013 PDF](https://psychologie.uni-greifswald.de/fileadmin/uni-greifswald/fakultaet/mnf/psychologie/Allgemeine_II/Publikationen/Reisenzein_et_al_2013_Computational_Modeling_of_Emotion.pdf)
- Rodríguez & Ramos (2014), "Development of Computational Models of Emotions for Autonomous Agents: A Review", Cognitive Computation 6(3):351-375, discusses key issues and challenges in developing such models and suggests research for more robust, flexible designs. Only the bibliographic record and abstract were verified; I did not read the full text or its WASABI coverage. — [dblp](https://dblp.dagstuhl.de/rec/journals/cogcom/RodriguezR14.html)
- Ojha, Vitale & Williams (2021), "Computational Emotion Models: A Thematic Review", Int. J. Social Robotics 13(6):1253-1279: models often rely on specific scenarios, it is hard to integrate human characteristics that give varied behaviour, and there is "no generalizable method for mapping appraisal variables to emotion intensities", so implementations are ad hoc. "None of the existing computational models of emotion using appraisal theory implement all the characteristics we identify." — [UNE repository](https://rune.une.edu.au/web/handle/1959.11/58564)
- Lim & Yalçın (2026, arXiv 2603.20200, "Your Robot Will Feel You Now") point readers to Ojha (2021) for appraisal models "such as OCC, CogAff and WASABI", and state that systems covering both affective and cognitive empathy remain a "significant challenge". — [arXiv](https://arxiv.org/abs/2603.20200) (text read by PDF extraction)
- Newer broad survey: Zall, Kheyrkhah, Cambria, Naseri, Kangavari, "Intelligent Agents with Emotional Intelligence: Current Trends, Challenges, and Future Prospects" (arXiv 2511.20657; v1 Oct 2025, v2 May 2026). It covers emotion understanding from multimodal data, affective cognition (including appraisal) and emotional expression generation, and points to generative AI as a future direction. I read only the abstract. — [arXiv](https://arxiv.org/abs/2511.20657)
- Other LLM-era affect surveys (listed by search, abstracts only, not read in depth): "Affective Computing in the Era of LLMs" (arXiv 2408.04638, v2 Sept 2025, adds an RL section); "When LLMs Team Up" (arXiv 2506.01698, LLM collaboration in affective computing); "Emotions in the Loop" (arXiv 2505.01542, emotional support). — [2408.04638](https://arxiv.org/abs/2408.04638), [2505.01542](https://arxiv.org/abs/2505.01542)
- Lim, Spraragen & Zyda (2012) call EMA and WASABI landmark models. — [ACS EmoCog survey](https://mikezyda.com/resources/pubs/ACS_EmoCog_Survey.pdf) (search snippet only)

### Inferences
- The surveys give WASABI no specific criticism. Its weakness, per Marsella et al., is that its dimensional state cannot be traced back to individual emotion instances, and its appraisal derivation is less detailed. Ojha's appraisal-to-intensity gap likely applies to it too (inference, not stated for WASABI).
- None of the surveys I read predate LLMs in a way that covers them. LLM-based appraisal is handled by the 2025-26 papers below, not by the classic surveys.

### Gaps
- I could not verify a Hudlicka 2014 survey (search found no matching title) nor a Yalçın 2020 survey of computational emotion models. Yalçın's 2020 work that surfaced is an empathy framework for embodied agents (Yalçın & DiPaola), not a CME comparison. Please verify these citations before using them. The WASABI sections of Rodríguez & Ramos 2014 were not read.
- No survey with a dedicated WASABI critique was found. Becker-Asano's own dissertation (2008) was not consulted.

## What is the state of the art in 2025-2026 for LLM + affect-model hybrids, and what are latency/cost implications?

### Takeaway
The dominant 2023-2026 pattern is a symbolic affect state (often PAD) kept outside the LLM, updated by rules or extra LLM calls, and rendered as text in the prompt. Evidence of benefit comes mostly from LLM-judge scoring in simulations, not from XR user studies. Latency and cost are reported rarely.

### Cited Findings
- EmotionPrompt (Li, Wang et al., arXiv 2307.11760): appending emotional stimuli such as "This is very important to my career" to prompts improved results across 45 tasks and several LLMs (reported 8.00% relative gain on Instruction Induction, 115% on BIG-Bench; human study with 106 participants). Preprint. This concerns emotion in the prompt as a performance lever, not agent emotion simulation. — [arXiv](https://arxiv.org/abs/2307.11760)
- Generative Agents (Park et al., arXiv 2304.03442, UIST 2023): 25 agents, observation / planning / reflection architecture, each shown to matter for believability. No explicit emotion model in the abstract; it is the base that later emotion work extends. — [arXiv](https://arxiv.org/abs/2304.03442)
- Chain-of-Emotion (Croissant, Frister, Schofield, McCall; arXiv 2309.05076, PLoS ONE 2024): appraisal-based architecture for LLM game agents; three experiments; authors report it outperforms standard LLM architectures on user-experience and content-analysis metrics, in a conversational video game. Details not read. — [arXiv](https://arxiv.org/abs/2309.05076), [PLoS ONE](https://doi.org/10.1371/journal.pone.0301033)
- Sentipolis (arXiv 2601.18027, Jan 2026): built on Generative Agents (25 agents). Each agent holds a PAD vector in [-1,1] with 120-minute half-life decay to neutral. Fast update per conversation turn, slow update at reflection. PAD is mapped by kNN (k=3) over ~265k human PAD points (MSP-Podcast) to a Plutchik-style label, and an LLM writes an emotion paragraph injected into the prompt. Emotion tags are stored in memory. Results (3 LLM judges, Sotopia-Eval-style, mean inter-judge Spearman 0.895): Communication +4-70%, Continuity largest gains, Believability up for GPT-5.2 and Grok-4 but down for GPT-4o-mini. Emotion-awareness slightly lowers social-norm adherence. No latency or cost reported. — [arXiv HTML](https://arxiv.org/html/2601.18027v1)
- Emotional Cognitive Modeling Framework (Ma et al., arXiv 2510.13195, Oct 2025): PAD state, state transitions update a desire vector (income, health, social rank), which is turned into dynamic prompts for a frozen LLM; evaluated by Dynamic Time Warping between income and happiness trajectories. — [arXiv](https://arxiv.org/abs/2510.13195v1)
- Explainable Emotion Alignment framework for LLM agents in a metaverse service ecosystem (arXiv 2507.22326): PAD values assigned and updated from agent state (rule-based). Seen via search snippet only. — [arXiv](https://arxiv.org/pdf/2507.22326)
- Third-Person Appraisal Agent (Hong, Sun, Chen; Findings of EMNLP 2025, pp. 23684-23701): three phases (primary appraisal, secondary appraisal, reappraisal), reappraisal trained with reinforced fine-tuning; reported better emotional reasoning, generalization and interpretability than baseline LLMs. Abstract-level only. — [ACL Anthology](https://aclanthology.org/2025.findings-emnlp.1288/)
- CoRE (arXiv 2508.05880, NeurIPS 2025): 308 scenarios, 15 emotions, 16 appraisal questions over 8 dimensions (4,928 prompts), 7 LLMs self-appraising. LLMs reproduce human-like latent structure (valence first), but lean positive; appraisal distributions differ between models, no universal representation; emotion-label accuracy 81-96% while text vs numeric appraisal agreement was only 52-69%. — [arXiv](https://arxiv.org/html/2508.05880v1)
- Emotional contagion among LLM crowd agents with LLM "minds" doing cognitive appraisal (arXiv 2607.25140, Durupinar, dated July 2026). Seen only in a search snippet; date and content unverified. — [alphaXiv](https://www.alphaxiv.org/abs/2607.25140.md)
- Latency context from VR/LLM-agent studies: Korkiakoski et al. (arXiv 2507.10469, 18 participants, GPT-4 Turbo NPCs in a VR interrogation simulator) measured about 7 s average cycle latency (growing with context); believability 6.67/10, emotion and personality only "moderate", SUS 79.44. — [arXiv](https://arxiv.org/abs/2507.10469). TUMSphere (Frontiers in Computer Science 2026, 24 students, Convai + GPT-3.5 Turbo): time-to-audio 1.42 s (short) to 2.90 s (retrieval queries), SUS 76.4; no appraisal or PAD in the visible text. — [Frontiers](https://www.frontiersin.org/articles/10.3389/fcomp.2026.1799323)
- Per the search summary of Maslych et al. (CUI '25), latency above 4 s degraded quality of experience for LLM virtual agents in VR (tested 1.5, 4.0, 6.5 s) and conversational fillers helped. I could not read the PDF text; verify before citing. — [PDF](https://cs.ucf.edu/icerc/isuelab/publications/pubs/maslychmCUI25.pdf)

### Inferences
- A PAD-style state kept outside the LLM costs nothing at inference if updated by rules and rendered as a short text template; Sentipolis-style designs add LLM calls (paragraph generation, slow reflection updates) and therefore latency/cost, which are unreported. For real-time XR, run such extra calls asynchronously off the response path (design suggestion, not from a source).
- Benefit depends on model capacity (Sentipolis: negative believability effect for the smallest model), which matters if a small local model is used.

### Gaps
- No paper found that combines WASABI itself with an LLM, nor any hybrid reporting token cost or per-turn latency of the emotion module.
- Cost figures for emotion modules were not found anywhere.

## Evaluation methodology and evidence for PAD-style state modulating LLM behaviour in XR / VR agents

### Takeaway
Validation is role-dependent (fidelity, performance, or HCI value) and today usually done with LLM judges or small user studies. I found no controlled XR study isolating the effect of PAD-style state on LLM agent behaviour.

### Cited Findings
- Role-dependent evaluation (fidelity vs performance vs HCI), see Marsella et al. above. — [MarGraPet draft](https://people.ict.usc.edu/gratch/public_html/papers/MarGraPet_Review.pdf)
- Benchmarks for LLM emotion ability: EmoBench (Sabour et al., ACL 2024): 400 hand-crafted questions (English and Chinese) on emotional understanding and application; best model (GPT-4) below average human. — [arXiv](https://arxiv.org/html/2402.12071v3). CoRE tests appraisal structure (above). Both test the LLM as perceiver or self-appraiser, not an agent's persistent state.
- Agent-level evaluation in Sentipolis: LLM judges (Claude Sonnet 4.5, GPT-5.1, DeepSeek-V3.2) on Empathy, Appropriateness, Continuity, Believability, Communication, Social Rules, inspired by Sotopia-Eval; network diagnostics. — [arXiv](https://arxiv.org/html/2601.18027v1)
- VR user studies of LLM NPCs use SUS, UEQ, IPQ, GEQ and believability ratings (see Korkiakoski, TUMSphere above); emotion scored only "moderate" in the former.
- PAD as the carrier of agent mood in LLM agents is used by Sentipolis, 2510.13195 and 2507.22326 (above), all in social-simulation/metaverse settings, not headset-based XR.

### Inferences
- Evidence for PAD modulation of LLM behaviour is indirect: simulation studies with LLM-judge metrics (Sentipolis) plus VR studies that show emotional expressiveness is a weak point of LLM NPCs. A PAD-to-prompt design is plausible but unproven in real-time XR.
- LLM-judge validation is cheap but a weaker standard than human ratings; Marsella et al. imply fidelity to humans matters less for engagement-oriented characters.

### Gaps
- No XR/VR experiment found that compares LLM agents with and without PAD state. No IVA/ACII/AAMAS 2025-26 proceedings were systematically searched (only web search, ~17 calls), so relevant papers there may be missed.
