# Parallel cognitive and affective processes in conversational agents

Research for Issue #139 ("Model Cognitive Processes" — "Research Literature first", "What happens in parallel"), state of the literature as of November 2026.

For the comparison of WASABI against specific affect models (ALMA, EMA, FAtiMA, PSI, Sentipolis), see [`docs/research/wasabi-alternatives/report.md`](wasabi-alternatives/report.md). For the scientific rationale and mathematical specification of the architecture chosen for XR Claw (#12, #139, #24), see [`docs/research/affective-cognitive-architecture-rationale.md`](affective-cognitive-architecture-rationale.md). This report addresses the structural question of Issue #139:

> How do cognitive and affective architectures model parallel cognitive and emotional processes, and what runs in parallel across different timescales in an emotionally aware conversational agent?

---

## The answer in short

Across psychology, neuroscience, classical cognitive architectures, and 2023–2026 LLM-agent designs, cognitive and emotional processes do not run in a single turn-based queue. They run as **concurrent, multi-timescale control loops** that communicate through shared working memory or continuous state vectors:

1. **Continuous bodily and attentional loop (10–60 Hz, milliseconds):** Tracks core affect (PAD point), homeostatic decay toward baseline mood, gaze/pointing dwell, prosodic energy, and motor interpolation (face and posture blendshapes). It runs every frame whether anyone is speaking or not.
2. **Fast reactive ("System 1" / "low road") loop (50–500 ms):** Triggers immediate stimulus-driven responses without deliberative reasoning: orienting toward speech or pointing, emotional contagion from vocal prosody, active-listening backchannels (nods, listening faces), primary PAD impulses, and waiting snippets.
3. **Slow deliberative ("System 2" / "high road") loop (1–10 s):** Performs causal and goal-based cognitive appraisal, Theory of Mind (ToM) inference, tool use, coping/reappraisal, and verbal formulation. Because this loop takes seconds in LLM agents, fast reactive processes must run in parallel to bridge the latency gap and prevent "dead air".
4. **Background consolidation and drift loop (minutes to hours, post-turn / idle):** Updates medium-term mood (10–120 min decay half-life) toward a personality-defined baseline, and runs asynchronous post-turn memory reflection and relationship consolidation off the critical response path.

In XR Claw, [`Pipeline.cs`](../../Assets/Scripts/Pipeline.cs) already runs five stages concurrently on Unity's main thread (`Listening`, `Transcribing`, `Analysing`, `AgentRun`, `Speaking`) plus continuous 60 Hz frame updates (`Update(deltaSeconds)`). Mapping the literature onto `Pipeline.cs` shows which affective and cognitive processes belong inside each parallel stage without adding extra blocking LLM round trips.

---

## 1. Dual- and multi-process theories in psychology, neuroscience, and cognitive architectures

### Neuroscience and psychology: parallel pathways and synchronizing components

#### LeDoux's dual pathways ("low road" vs. "high road")
Joseph LeDoux's neurobiological model of emotional processing establishes that sensory stimuli travel along two parallel neural pathways operating at different speeds ([LeDoux 1996, *The Emotional Brain*](https://www.apa.org/monitor/apr05/ledoux)):
* **Thalamo-amygdala pathway ("low road"):** Sensory signals travel directly from the sensory thalamus to the lateral nucleus of the amygdala in milliseconds (~12 ms in rodent auditory fear conditioning). It provides a fast, coarse, unconscious evaluation that triggers immediate autonomic and motor preparation (orienting, freezing, startle) before conscious identification.
* **Cortico-amygdala pathway ("high road"):** Sensory signals travel from the thalamus to the sensory and association neocortex (and prefrontal cortex) and then to the amygdala, taking roughly twice to several times as long. It constructs a detailed, context-sensitive representation and can modulate, sustain, or inhibit the initial low-road response.

#### Kahneman's System 1 and System 2 in affective interaction
Daniel Kahneman's dual-process framework (*Thinking, Fast and Slow*, 2011) separates fast, automatic, parallel, associative processing (**System 1**) from slow, effortful, serial, rule-governed deliberation (**System 2**). In affective computing and human-agent interaction, emotional appraisal spans both systems: automatic affective priming, vocal contagion, and schematic pattern matching run in System 1, whereas counterfactual reasoning, norm evaluation, and strategic emotion regulation (reappraisal) require System 2 ([Buscaroli & Tamburini 2026](https://aclanthology.org/2026.cas-1.7/)).

#### Scherer's Component Process Model (CPM): sequential checks across parallel tiers
Klaus R. Scherer's Component Process Model defines an emotion episode as the **parallel synchronization** of five organismic subsystems: cognitive appraisal, physiological regulation, motor expression (face, voice, posture), action tendencies (motivation), and subjective feeling ([Scherer 2009, *Phil. Trans. R. Soc. B*, PMC2781886](https://pmc.ncbi.nlm.nih.gov/articles/PMC2781886/); [Grandjean, Sander & Scherer 2008](https://www.unige.ch/fapse/e3lab/application/files/7117/7739/3067/2008-Grandjean_Sander__Scherer-Consciousness_and_Cognition.pdf)).

CPM combines sequential order with parallel execution in two ways:
1. **Sequential Stimulus Evaluation Checks (SECs):** Events are evaluated in a fixed sequence of four domains: *Relevance* (novelty/suddenness, intrinsic pleasantness) $\rightarrow$ *Implications* (goal conduciveness, urgency) $\rightarrow$ *Coping Potential* (control, power) $\rightarrow$ *Normative Significance* (internal/external standards). Each check reaches preliminary closure and continuously broadcasts incremental updates to the face, voice, and body.
2. **Three parallel processing levels (Leventhal & Scherer 1987):** Every SEC is evaluated concurrently across three evolutionary tiers:
   * *Sensorimotor level:* Hardwired, automatic feature detectors (e.g., a sudden loud vocal burst immediately triggers a novelty/arousal shift).
   * *Schematic level:* Fast associative memory traces matching learned social and emotional patterns without conscious deliberation.
   * *Conceptual level:* Slow, propositional, symbolic reasoning over explicit goals, plans, and social expectations.

---

### Classical cognitive-affective architectures: how parallel loops interact

```mermaid
flowchart TD
    subgraph Environment["User & XR Environment"]
        U["User Speech, Prosody, Gaze, Pointing"]
    end

    subgraph FastLoop["Fast Reactive & Continuous Loop (25-60 Hz / <250 ms)"]
        Percept["Sensorimotor & Attention Dwell (Pointing / Gaze / VAD)"]
        Contagion["Low-Road Affective Impulse & Prosody Contagion"]
        PAD["Continuous PAD & Homeostatic Decay Engine"]
        Motor["Virtual Embodiment (Face, Posture, Listening Cues)"]
    end

    subgraph WM["Shared Working Memory / Causal Interpretation"]
        Blackboard["Utterance Queue, Cues, Voice Emotion, Beliefs & Goals"]
    end

    subgraph SlowLoop["Slow Deliberative & Reflective Loop (1-10 s / Async)"]
        Delib["High-Road Cognitive Appraisal & LLM Reasoning"]
        Coping["Coping, Reappraisal & Verbal Formulation"]
        Reflect["Post-Turn Memory Consolidation & Slow Mood Drift"]
    end

    U --> Percept
    Percept --> Contagion
    Contagion --> PAD
    PAD --> Motor
    Percept --> Blackboard
    Blackboard --> Delib
    Delib --> Coping
    Coping -->|"Secondary impulses & Dominance"| PAD
    Coping -->|"Streamed reply & Style instruction"| Motor
    Coping --> Reflect
    Reflect -->|"Mood baseline & User memory"| Blackboard
```

```
User Input (Speech / Prosody / Gaze / Pointing)
  |
  +---> [FAST LOOP: 25-60 Hz / <250 ms]
  |       Sensorimotor & Attention Dwell --> Low-Road Impulse --> Continuous PAD Engine --> Face / Posture / Backchannels
  |                                                                      ^
  +---> [SHARED WORKING MEMORY / CUES]                                   | (Secondary impulses, Dominance, Style instruction)
          Transcript + Voice Emotion + Workspace Cues                    |
            |                                                            |
            v                                                            |
        [SLOW LOOP: 1-10 s]                                              |
          High-Road LLM Appraisal & Tool Use --> Coping & Formulation ---+
            |
            v
        [BACKGROUND LOOP: Post-turn / Minutes]
          Episodic Memory Consolidation & Slow Mood Drift (10-120 min half-life)
```

#### Sloman's H-CogAff: three concurrent layers and resource conflicts
Aaron Sloman's Human-like Cognition and Affect architecture (**H-CogAff**) runs three evolutionary layers in parallel across perception, central processing, and action ([Sloman, Chrisley & Scheutz 2005](https://sussex.figshare.com/articles/chapter/The_architectural_basis_of_affective_states_and_processes/23311934); [Sloman 2008 AAAI Workshop](https://cdn.aaai.org/Workshops/2008/WS-08-07/WS08-07-003.pdf)):
* **Reactive layer:** Runs continuously and in parallel, mapping sensory patterns directly to motor responses and maintaining homeostatic reflexes. A fast global **alarm mechanism** monitors all layers and can interrupt ongoing processing within milliseconds (**primary emotions**: startle, sudden fear, immediate delight).
* **Deliberative layer:** Runs slower, serial "what-if" planning, counterfactual evaluation, and causal reasoning (**secondary emotions**: apprehension, relief, hope, regret).
* **Meta-management (reflective) layer:** Monitors, evaluates, and regulates the deliberative layer's internal reasoning and attention allocation. When strong reactive or deliberative impulses repeatedly interrupt meta-management's focus of attention ("perturbance"), **tertiary emotions** (humiliation, grief, obsessive preoccupation) emerge.

#### Becker-Asano's WASABI: 25 Hz continuous bodily PAD loop in parallel with BDI deliberation
Christian Becker-Asano and Ipke Wachsmuth designed **WASABI** specifically to separate fast, continuous bodily affect dynamics from slower symbolic cognition in the virtual human MAX ([Becker-Asano & Wachsmuth 2010, *AAMAS*](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf); [WASABI architecture overview](https://becker-asano.de/index.php/research/wasabi/61-wasabi-architecture-overview)):
* **Continuous 25 Hz bodily loop:** Runs asynchronously at 25 updates per second. It integrates two mass-spring-damper-style valence variables—*emotion valence* (fast return to zero) and *mood valence* (slow return to zero, plus a boredom accumulator when unstimulated)—and maps them into 3-D PAD space alongside the current *dominance* value. Distance metrics in PAD space continuously compute the activation ("awareness likelihood") of nine **primary emotions** (angry, annoyed, bored, concentrated, depressed, fearful, happy, sad, surprised) to drive real-time facial expressions and breathing/posture.
* **Parallel BDI cognitive layer (JAM / Soar):** Runs symbolic Belief-Desire-Intention reasoning in parallel. It performs two affective roles that the continuous PAD loop cannot do on its own:
  1. It evaluates situational control to set the **Dominance** axis ($D \in [-1, 1]$), which separates high-dominance anger from low-dominance fear.
  2. It evaluates prospect-based expectations over plans to propose **secondary emotions** (*hope*, *fears-confirmed*, *relief*). A proposed secondary emotion is not directly forced onto the face; it enters PAD space through an "awareness filter" so that it becomes consciously felt and expressed in a mood-congruent way.

#### Marsella and Gratch's EMA: fast parallel appraisal over a shared blackboard vs. slow inference and coping
Stacy Marsella and Jonathan Gratch's **EMA** (*Emotion and Adaptation*) resolves the tension between fast and slow emotional reactions without duplicating appraisal into separate modules ([Marsella & Gratch 2009, *Cognitive Systems Research* 10(1):70–90](https://www.cs.uky.edu/~sgware/reading/papers/marsella2009ema.pdf)):
* **Causal interpretation (shared working memory):** A blackboard-style representation holding the agent's current beliefs, desires, intentions, plans, and probabilities.
* **Fast, automatic, parallel appraisal:** Appraisal operates like a bank of parallel feature detectors wired directly to working memory. Whenever any belief or goal changes on the blackboard, appraisal instantaneously computes appraisal frames (relevance, desirability, likelihood, causal attribution, controllability).
* **Fast vs. slow cognitive processes writing to the blackboard:** Why do some emotions happen immediately and others seconds later? In EMA, appraisal is always fast; the speed difference comes from the **cognitive processes updating working memory**. Perceptual classification writes to working memory in milliseconds (producing an immediate fear or surprise frame), whereas deliberative planning, natural-language comprehension, and **coping strategies** (problem-focused action or emotion-focused reappraisal, wishful thinking, blame shifting) take seconds to rewrite beliefs and goals on the blackboard, which fast appraisal immediately re-evaluates (**reappraisal**).

#### Dörner and Bach's PSI / MicroPsi: continuous cognitive modulators running alongside action regulation
In Dietrich Dörner's **PSI theory** and Joscha Bach's **MicroPsi** architecture, emotion is not a separate module that runs *next to* cognition; it is a set of continuous **modulator parameters** that reshape how perception, memory retrieval, and planning operate in real time ([Bach 2009, *Principles of Synthetic Intelligence*](https://www.cognitive-ai.com/page10/page10.html); [Psi-theory overview](https://en.wikipedia.org/wiki/Psi-theory)):
* **Arousal (activation):** Mobilizes action readiness and response speed.
* **Resolution level:** Controls the breadth and depth of associative memory search and planning (high arousal drives low resolution: fast, stereotypic, focused responses; calm states allow high resolution: broad, detailed deliberation).
* **Selection threshold:** Prevents goal oscillation by raising the barrier for competing intentions to interrupt the current active plan.
* **Securing rate (background check rate):** Controls how frequently the agent pauses task execution to scan the environment for unexpected changes or threats (high uncertainty/fear $\rightarrow$ high securing rate; high confidence/joy $\rightarrow$ low securing rate).

---

## 2. Multi-timescale affect dynamics running in parallel

Every human-like affective agent integrates processes across five distinct temporal orders of magnitude. These timescales run concurrently; faster layers feed upward through integration, and slower layers bias downward through thresholds and baselines.

| Timescale | Duration / Rate | Layer | What runs in parallel | Primary literature |
|---|---|---|---|---|
| **T1: Micro-reactions & motor tick** | 16–40 ms (25–60 Hz) to 250 ms | Sensorimotor, attentional, & physiological | Frame-by-frame PAD decay, face/posture blendshape interpolation, voice activity detection (20 ms frames), gaze/pointing dwell (250 ms), startle/orienting reflexes, active-listening backchannels (nods, smiles). | [WASABI 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf) (25 Hz); [SimSensei / MultiSense 2014](https://ifaamas.org/Proceedings/aamas2014/aamas/p1061.pdf); XR Claw `Pipeline.AttentionDwellSeconds` (0.25 s). |
| **T2: Acute emotions & turn overlap** | 0.5 s to 20 s | Reactive & deliberative emotion episodes | Primary and secondary emotion impulses triggered by user utterances or events; acoustic prosody recognition; waiting snippets (<1 s) and holding remarks (<2 s) masking LLM latency; linear or exponential decay back toward current mood (e.g., 20 s in ALMA). | [Gebhard 2005 (ALMA)](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf); [Marsella & Gratch 2009 (EMA)](https://www.cs.uky.edu/~sgware/reading/papers/marsella2009ema.pdf); [Maslych et al. CUI '25](https://doi.org/10.1145/3719160.3736636). |
| **T3: Mood drift** | 10 min to 2 hours | Medium-term background affect | Slow integration of repeated acute emotions (push/pull toward virtual emotion center in ALMA; slow mood valence scalar in WASABI; 120-min half-life exponential decay in Sentipolis). Biases cognitive appraisal (mood-congruent interpretation). | [Gebhard 2005 (ALMA)](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf) (10–20 min); [Fu et al. 2026 (Sentipolis)](https://arxiv.org/html/2601.18027v1) (120 min half-life). |
| **T4: Episodic reflection & relationship memory** | Post-turn to hours / days | Meta-management & autobiographical memory | Asynchronous synthesis of conversation turns into emotion-tagged episodic memories, user facts, and relationship trust/rapport shifts when cumulative salience crosses a threshold. | [Park et al. 2023 (Generative Agents)](https://arxiv.org/abs/2304.03442); [Fu et al. 2026 (Sentipolis)](https://arxiv.org/html/2601.18027v1). |
| **T5: Persona / temperament** | Permanent (cross-session) | Trait baseline | Stable Big Five personality or persona traits (`SOUL.md`) defining the default resting PAD point to which mood decays when unstimulated, plus individual sensitivity gains on appraisal. | [Mehrabian 1996](https://informahealthcare.com/doi/full/10.1080/00049539608259510); [Gebhard 2005 (ALMA)](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf). |

### Upward and downward coupling across timescales
* **Upward aggregation (T1 $\rightarrow$ T2 $\rightarrow$ T3 $\rightarrow$ T4):** Fast acoustic/prosodic cues (T1) combine with semantic appraisal to create an acute emotion impulse (T2). Repeated acute emotions in the same PAD octant pull and push the slower mood vector (T3; [Gebhard 2005](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf)). High-arousal or high-poignancy emotion episodes trigger background episodic reflection and get stored with PAD tags in long-term memory (T4; [Fu et al. 2026](https://arxiv.org/html/2601.18027v1)).
* **Downward modulation (T5 $\rightarrow$ T3 $\rightarrow$ T2 $\rightarrow$ T1):** Following Richard Davidson's principle (*"emotions bias action, whereas moods bias cognition"*, cited in [Gebhard 2005](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf)), persona traits (T5) anchor the resting mood baseline (T3). The current mood (T3) acts as an additive or multiplicative prior on acute appraisal (T2)—in EMA, $\text{Intensity}_{\text{effective}} = \text{Intensity}_{\text{frame}} + \text{Mood}(\text{category})$ ([Marsella & Gratch 2009](https://www.cs.uky.edu/~sgware/reading/papers/marsella2009ema.pdf)); in Nadine, current mood and personality rescale incoming emotion intensities ([Kang et al. 2024](https://arxiv.org/pdf/2405.20189)). Acute emotion and mood together drive continuous motor interpolation and vocal style instructions (T1).

---

## 3. Modern (2023–2026) dual-process and parallel cognitive-affective LLM architectures

Standard LLM agents collapse perception, appraisal, reasoning, and speech formulation into a single autoregressive call. In embodied and real-time settings, this monolith fails in two ways:
1. **Latency vs. responsiveness ("think-first, act-later" bottleneck):** Real-time VR/LLM studies show cycle latencies of 1.4–7.0 seconds ([Korkiakoski et al. 2025, arXiv:2507.10469](https://arxiv.org/abs/2507.10469); [TUMSphere, Frontiers 2026](https://www.frontiersin.org/articles/10.3389/fcomp.2026.1799323)), and delays above **4 seconds** significantly degrade quality of experience in free-form VR conversation unless masked by immediate multimodal feedback ([Maslych et al., CUI '25, arXiv:2507.22352](https://arxiv.org/abs/2507.22352)).
2. **Emotional amnesia and rational bias:** Stateless LLMs treat emotion as transient per-turn text styling rather than a persistent internal state ([Fu et al. 2026, arXiv:2601.18027](https://arxiv.org/html/2601.18027v1)) and exhibit a strong "rational bias" where strategic response generation overrides authentic emotional reaction unless appraisal is structurally separated from verbal formulation ([Buscaroli & Tamburini, CAS @ LREC 2026](https://aclanthology.org/2026.cas-1.7/)).

Between 2023 and 2026, five architectural patterns emerged to decouple fast reactive processes from slow LLM deliberation:

### A. DPT-Agent (ACL 2025): Concurrent System 1 FSM + System 2 asynchronous Theory of Mind and reflection
In *Leveraging Dual Process Theory in Language Agent Framework for Real-time Simultaneous Human-AI Collaboration* ([Zhang et al., ACL 2025, arXiv:2502.11882](https://arxiv.org/abs/2502.11882)), the agent runs two concurrent loops that do not block each other:
* **System 1 (Synchronous, sub-second):** A Finite-State Machine (FSM) and lightweight code-as-policy controller that executes immediate low-level actions and reactions in real time without waiting for LLM inference.
* **System 2 (Asynchronous background LLM):** Runs Theory of Mind (ToM) inference (inferring the human partner's current mental state and intentions) and periodic asynchronous reflection in the background. When System 2 completes a cycle, it updates the high-level goal and policy parameters read by System 1.
* **Verified result:** In real-time simultaneous collaboration with humans, decoupling System 1 action execution from asynchronous System 2 ToM reflection outperformed single-process synchronous LLM frameworks that freeze while thinking.

### B. CAS @ LREC 2026 ("Feeling First, Speaking Second"): Dual-process visceral appraisal vs. strategic verbal formulation
Nicolò Buscaroli and Fabio Tamburini ([*Feeling First, Speaking Second: A Dual-Process Cognitive-Affective Architecture for LLM Agents*, CAS @ LREC 2026, pp. 74–92](https://aclanthology.org/2026.cas-1.7/)) ground an LLM agent in Dual-Process Theory by splitting the cognitive-affective cycle into two stages coupled with persistent memory, personality parameters, and explicit goals:
* **Fast Stage 1 — Visceral Appraisal ("Feeling"):** Automatic emotional evaluation of the incoming turn against the agent's active goals, personality, and affective state, updating the internal emotional state and producing an internal emotional reaction before any communicative filtering.
* **Slow Stage 2 — Strategic Formulation ("Speaking"):** Controlled verbal expression generation that regulates how much of the visceral feeling to reveal, mask, or reappraise based on social norms and dialogue strategy.
* **Verified finding:** The authors report that unless *affective primacy* (Stage 1 updating state before Stage 2 plans) is strictly enforced, LLMs default to a "rational bias" in high-pressure scenarios, where strategic problem-solving erases emotional authenticity. (Note: detailed internal equations rest on the ACL Anthology abstract and summary; full PDF text was not parsed directly.)

### C. Sentipolis (January 2026): Dual-speed PAD dynamics and emotion-memory coupling
Chiyuan Fu et al. ([*Sentipolis: Emotion-Aware Agents for Social Simulations*, arXiv:2601.18027](https://arxiv.org/html/2601.18027v1)) extend the Generative Agents architecture ([Park et al., UIST 2023, arXiv:2304.03442](https://arxiv.org/abs/2304.03442)) with an external, continuous PAD engine running on two timescales:
* **Continuous decay:** Each agent's PAD vector $\mathbf{e}_t \in [-1, 1]^3$ decays exponentially toward neutral $(0,0,0)$ with a **120-minute half-life** ($\lambda = \ln 2 / 120 \text{ min}^{-1}$).
* **Fast turn-level appraisal:** At each dialogue turn, a fast update shifts the PAD vector in response to the immediate interaction. The updated PAD point is mapped via $k$-Nearest Neighbors ($k=3$) over ~265,000 human-annotated speech segments (MSP-Podcast) to an emotion category and rendered into the prompt.
* **Slow reflection-level update:** Triggered asynchronously when cumulative event poignancy crosses a threshold. The agent synthesizes recent episodic memories (which are stored with PAD tags for mood- and emotion-congruent retrieval) and computes a slower structural $\Delta\text{PAD}$ shift reflecting deeper realization or reappraisal.

### D. Embodied responsive listening and latency-masking (SimSensei, Greta, Nadine, Maslych CUI '25)
In embodied virtual humans and social robots, perception and nonverbal expression run in parallel with speech and deliberation:
* **Tightly coupled parallel listening (SimSensei / MultiSense & Greta):** In USC ICT's SimSensei Kiosk ([DeVault et al., AAMAS 2014](https://ifaamas.org/Proceedings/aamas2014/aamas/p1061.pdf)) and the SAIBA-compliant Greta platform ([arXiv:2503.15504](https://arxiv.org/pdf/2503.15504)), the *listening loop* runs continuously while the human speaks. MultiSense tracks acoustic prosody, pauses, head pose, and smile intensity in real time, driving immediate empathetic backchannels (head nods, listening smiles, gaze shifts) without waiting for end-of-utterance transcription or dialogue management.
* **Multimodal conversational fillers during LLM inference (Maslych et al., CUI '25):** In a VR user study testing LLM delays of 1.5 s, 4.0 s, and 6.5 s ([arXiv:2507.22352](https://arxiv.org/abs/2507.22352)), immediate vocal and gestural fillers (waiting snippets, thinking gaze/posture shifts, and holding remarks) triggered at the end of user speech successfully preserved perceived responsiveness during multi-second LLM thinking delays.
* **Parallel facial emotion prediction (Mishra et al. 2023) & Nadine (Kang et al. 2024):** Mishra et al. ([Frontiers in Robotics and AI 2023, PMC10722897](https://pmc.ncbi.nlm.nih.gov/articles/PMC10722897/)) run a fast 1-token zero-shot emotion classifier on the last 2 turns to trigger the robot's facial expression ahead of or synchronized with speech ($p = 0.016$ more human-like than neutral). Nadine ([Kang et al. 2024, arXiv:2405.20189](https://arxiv.org/pdf/2405.20189)) runs an ALMA-based continuous PAD/mood/personality engine outside GPT-4, where GPT-4 supplies the cognitive appraisal and the external loop updates PAD mood and resizes emotional intensity in real time.

---

## 4. Mapping parallel cognitive and affective processes to XR Claw (`Pipeline.cs`)

XR Claw's [`Pipeline.cs`](../../Assets/Scripts/Pipeline.cs) is already architected as five asynchronous stages advancing in parallel via queues on Unity's main thread (`Update(float deltaSeconds)`), plus a 60 Hz frame update loop.

However, today's affective and cognitive state in XR Claw is mostly **turn-bound**:
* `Analysing` extracts the user's `VoiceEmotion` (as a PAD point) and speaker identity from each utterance (`VoiceAnalysisServer.Recognition`), storing `SpeechEmotion` on `Pipeline`.
* `Compose()` builds the `cue:` JSON line (speaker, conversation start, workspace items, `pointing_at`, `looking_at`, `speech_reports`) and sends it with the transcript to the OpenClaw agent session.
* During `AgentRun`, a prerecorded `WaitingSnippet` plays immediately, followed by an optional streamed `HoldingRemark` before external tool calls, and finally the streamed reply spoken sentence-by-sentence in `Speaking`.

Below is how the multi-timescale parallel processes from the scientific literature map directly onto XR Claw's five pipeline stages and 60 Hz frame loop—**without adding blocking LLM calls to the critical response path**.

```mermaid
sequenceDiagram
    participant Loop as 60Hz Frame Loop
    participant Lis as 1. Listening
    participant TA as 2. Transcribing & 3. Analysing
    participant Run as 4. Agent Run
    participant Spk as 5. Speaking
    participant Bg as Post-Turn / Background

    Note over Loop: Continuous PAD decay toward Persona default mood
    Note over Loop: Face and Posture blendshape interpolation (60 Hz)
    Lis->>Loop: HearingSpeech (20 ms VAD frames, 0.25 s Gaze and Pointing dwell)
    Note over Loop: Attentive listening posture and gaze orientation
    Lis->>TA: Utterance finished (queued in sttQueue and analysisQueue)
    Note over TA: Whisper STT and VoiceAnalysisServer run in parallel
    TA->>Loop: VoiceEmotion (user PAD) arrives from Analysing
    Note over Loop: Fast System 1 affective resonance (subtle PAD shift before LLM)
    TA->>Run: Message complete (Transcript + VoiceEmotion + Cues)
    Run->>Spk: Enqueue Answer (plays immediate WaitingSnippet)
    Note over Loop: Thinking posture and gaze shift (PSI resolution modulator)
    Run->>Spk: Stream HoldingRemark (if calling outside tool)
    Run->>Loop: LLM emits Appraisal and Agent PAD impulse + Reply stream
    Note over Loop: Acute emotion impulse updates PAD and pulls Mood
    Run->>Spk: Stream spoken reply with StyleInstruction from current PAD
    Spk->>Bg: Reply spoken (SpeechReport recorded)
    Note over Bg: Async memory consolidation and slow mood drift (no user block)
```

```
[60 Hz Continuous Loop]  PAD decay -> Persona baseline | Face & Posture interpolation | Silence & Boredom tracking
       |
[1. Listening]           20 ms VAD frames | 0.25 s Pointing/Gaze dwelllatch | Attentive listening posture & backchannel nod
       |
[2. Transcribing]        Whisper STT (async) ------------------------+
[3. Analysing]           Voiceprint + User VoiceEmotion PAD (async) -+--> Fast System 1 Contagion Impulse -> Continuous PAD
                                                                     |
[4. Agent Run]           Compose Cue (speaker, voice_emotion, agent_mood, workspace, pointing/looking, speech_reports)
                         |--> Immediate WaitingSnippet + "Thinking" posture/gaze shift
                         |--> Streamed HoldingRemark before outside tool calls
                         |--> System 2 LLM Appraisal (emits cognitive appraisal / agent PAD impulse alongside reply)
                         |--> Overlapping Input steering (ADR 0016) if user speaks during tool execution
       |
[5. Speaking]            Sentence-by-sentence TTS modulated by current PAD StyleInstruction + synchronized Face/Posture
       |
[Background / Idle]      SpeechReport logging | Slow Mood integration (10-120 min half-life) | Async user memory reflection
```

### Stage-by-stage breakdown of parallel cognitive processes

#### (a) Idle & Continuous 60 Hz Loop (`Pipeline.Update(deltaSeconds)` & Virtual Embodiment)
* **What runs today:** `FollowHearing(deltaSeconds)`, queue dispatching, `FollowSpeech()`, `FollowSwitch(deltaSeconds)`, and `Status.Tick(deltaSeconds)`.
* **What cognitive/affective processes belong here (T1, T3, T5):**
  1. **Continuous dual-speed PAD dynamics (WASABI / ALMA / Sentipolis):** A lightweight plain-C# `AffectState` ticked every frame by `deltaSeconds` (trivial CPU cost, <0.01 ms). Acute emotion impulses decay over ~15–30 seconds toward the current `Mood` PAD point, while `Mood` decays over tens of minutes toward a resting default PAD point derived from Momo's persona (`SOUL.md`, ALMA's Big-Five-to-PAD mapping).
  2. **Unstimulated boredom / arousal drift (WASABI / Kismet):** During long silences (`now() - lastActivity`), arousal slowly drifts downward toward calm/relaxed or slightly bored, subtly adjusting Momo's floating posture and breathing rhythm.
  3. **Continuous motor interpolation (Kismet / WASABI):** The virtual embodiment continuously blends reference faces and reference postures from the live PAD point at 60 Hz so transitions are smooth and never snap discretely at turn boundaries.

#### (b) Stage 1: Listening (`FollowHearing`, `SampleAttention`, `UtteranceDetector`)
* **What runs today:** 20 ms RMS frames in `UtteranceDetector`, background noise window tracking, and 0.25 s continuous dwell latching for `pointing_at` and `looking_at` (`AttentionDwell`).
* **What cognitive/affective processes belong here (T1 — Sensorimotor & Reactive Layer):**
  1. **Attentional orienting (H-CogAff reactive layer / CPM novelty check):** As soon as `ListeningState.HearingSpeech` starts, Momo's arousal nudges slightly upward (alertness/attending) and posture/gaze orients toward the user or the latched `pointing_at` / `looking_at` workspace item.
  2. **Responsive listening cues (SimSensei / Greta):** While `listening == true`, low-level acoustic energy and pause contours can drive non-intrusive visual active-listening behaviors (subtle attentive tilt or nod at prosodic pauses) without waiting for STT.
  3. **Barge-in / Overlapping input detection (H-CogAff alarm mechanism):** When the user speaks while Momo is speaking or thinking, the reactive layer registers the overlap immediately.

#### (c) Stages 2 & 3: Transcribing and Analysing (Running in parallel)
* **What runs today:** `Transcribe(utterance)` (Whisper STT) and `Analyse(utterance)` (`VoiceAnalysisServer`: speaker match scores, voiceprint, and user `VoiceEmotion` as pleasure, arousal, dominance) run concurrently and meet at `messageQueue`.
* **What cognitive/affective processes belong here (T1 $\rightarrow$ T2 — "Low Road" Primary Affect & Contagion):**
  1. **Fast affective resonance / emotional contagion (LeDoux low road / CPM schematic level):** The moment `Analyse` returns `VoiceAnalysisServer.Recognition`—often *before* the LLM even starts generating a reply—XR Claw already knows the user's vocal PAD point (`r.pleasure`, `r.arousal`, `r.dominance`). A damped, empathetic low-road impulse (e.g., matching a fraction of the user's arousal and valence, or shifting to concerned low-pleasure/moderate-arousal when the user sounds distressed) can immediately nudge Momo's PAD state. Momo's face and posture begin reacting to *how* the user spoke before the slow System 2 LLM finishes deliberating on *what* they said.
  2. **Fast lexical/schematic check (optional System 1 appraisal):** Once `Transcribe` finishes, lightweight local rules or fast schematic checks (greeting, thanks, urgent stop, question vs. statement) can provide an immediate primary impulse prior to the LLM round trip.

#### (d) Stage 4: Agent Run (`StartRun`, `Compose`, `Follow`, `Steer`)
* **What runs today:** `Compose()` packages the `cue:` JSON (`speaker`, `conversation_start`, `workspace`, `pointing_at`, `looking_at`, `speech_reports`), sends the message to the OpenClaw session, enqueues the `Answer` with `withWaitingSnippet: !message.IsOpening`, streams the `HoldingRemark` before external tools, tracks `AgentActivity` (`Thinking`, `LookingUp`, `Remembering`), and steers new complete messages into the run during tool execution (`Steer()`, ADR 0016).
* **What cognitive/affective processes belong here (T2 — "High Road" System 2 Appraisal, Coping, & Modulation):**
  1. **Bidirectional Affective Cueing (`Cue.cs`):** Include the user's recognized `voice_emotion` (PAD or category/intensity from `Analysing`) and Momo's current internal `agent_mood` / `agent_emotion` in the `cue:` line sent to the LLM. This gives the System 2 deliberative layer awareness of both the user's vocal affect and its own ongoing mood (Sentipolis / CAS LREC 2026).
  2. **Latency masking as cognitive expression (Maslych CUI '25 / PSI modulators):** The immediate `WaitingSnippet` ("Hmm.") and `AgentActivity` transitions (`Thinking`, `LookingUp`, `Remembering`) map directly to WASABI's "concentrated" region and PSI theory's *resolution level* and *securing rate* modulators—driving a focused, thoughtful facial expression and posture while waiting for tokens or tools.
  3. **Zero-extra-round-trip System 2 Appraisal (EMA / WASABI secondary emotions / Nadine):** Rather than making a separate blocking LLM call for appraisal, the LLM agent emits a compact structured appraisal signal or target emotion/PAD impulse (e.g., via a lightweight signal or prefix before/alongside the spoken reply, including cognitive **Dominance** and secondary prospect emotions like *hope*, *relief*, or *concern*). When that signal arrives in `Follow()`, it applies the high-road impulse to the continuous PAD engine, overriding or refining the initial low-road contagion impulse.
  4. **Mid-run reappraisal via Steering (`Steer()`, ADR 0016):** Because `Pipeline.cs` steers new user messages into an active tool-calling run, the deliberative loop can reappraise its plan mid-execution when the user clarifies or interrupts ("Actually, check Hamburg instead").

#### (e) Stage 5: Speaking (`FollowSpeech`, `ISpeechSynthesis`, `SpeechReports`)
* **What runs today:** Speaks the streamed reply sentence-by-sentence after the waiting snippet, and records `SpeechOutcome` (`Done`, `Failed`, `Stopped`) into `speechReports` for the next message (#140).
* **What cognitive/affective processes belong here (T1 & T2 — Multimodal Synchrony & Perturbance):**
  1. **CPM Multimodal Synchronization (Face + Posture + Voice Style Instruction):** As each sentence goes to TTS, the current PAD point selects the `StyleInstruction` (e.g., *"Warm and slightly excited"*, *"Calm and reassuring"*) while simultaneously driving the reference face and reference posture blendshapes, satisfying Scherer's requirement that vocal, facial, and postural components synchronize during expression.
  2. **Self-monitoring of speech outcomes (H-CogAff meta-management / EMA reappraisal):** `SpeechReports` (`Done`, `Failed`, `Stopped`) already give XR Claw a self-monitoring loop. If a reply is `Stopped` (cut off by the user) or `Failed`, the continuous affect state can register a small negative-dominance or mild surprise/perturbance shift alongside the `speech_reports` cue on the next turn.

#### (f) Background / Post-Turn Consolidation (Off the critical path)
* **What runs today:** `utteranceLog` writes consented voiceprints and match scores asynchronously; the agent reads/writes `MEMORY.md` and `memory/users/<name>.md` via tools during `AgentRun`.
* **What cognitive/affective processes belong here (T3 & T4 — Mood Integration & Reflection):**
  1. **Mood push/pull integration (ALMA / Sentipolis):** After each turn's acute emotion impulse peaks, it pulls the persistent `Mood` PAD vector slightly toward the active emotion center and then decays away, leaving a lasting mood trace across turns.
  2. **Asynchronous episodic reflection (Generative Agents / Sentipolis / DPT-Agent):** In `AGENTS.md`, reading and writing memory files before speaking adds tool-call latency to `AgentRun`. Following DPT-Agent ([arXiv:2502.11882](https://arxiv.org/abs/2502.11882)) and Sentipolis ([arXiv:2601.18027](https://arxiv.org/html/2601.18027v1)), heavy user-memory synthesis (`memory/users/<name>.md`), relationship rapport updates, and slow reflective $\Delta\text{PAD}$ adjustments can be scheduled as background post-turn tasks during silence (`Drained == true`) so they never delay spoken replies.

---

## 5. Verification status: primary facts vs. inferences and gaps

Following the standard set in [`docs/research/wasabi-alternatives/report.md`](wasabi-alternatives/report.md), every claim in this document is categorized below by its verification level:

### Verified against primary papers or codebase
* **XR Claw `Pipeline.cs` concurrency model:** Five parallel stages (`Listening`, `Transcribing`, `Analysing`, `AgentRun`, `Speaking`) joined by four queues on Unity's main thread, with 0.25 s attention dwell latching (`AttentionDwellSeconds`), mid-tool steering (`Steer()`), waiting snippets, streamed holding remarks, and `SpeechReports` ([`Assets/Scripts/Pipeline.cs`](../../Assets/Scripts/Pipeline.cs), [`Assets/Scripts/Cue.cs`](../../Assets/Scripts/Cue.cs), [`docs/developers/pipeline.md`](../developers/pipeline.md)).
* **WASABI's parallel 25 Hz PAD loop + cognitive BDI layer:** Continuous emotion/mood valence dynamics running at 25 Hz in parallel with a symbolic cognitive layer that supplies Dominance and prospect-based secondary emotions (*hope*, *fears-confirmed*, *relief*) filtered by PAD awareness likelihood ([Becker-Asano & Wachsmuth 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)).
* **EMA's fast single-level parallel appraisal over a shared blackboard:** Appraisal acts as fast parallel feature detectors over the causal interpretation (working memory), while the speed difference between reactive and deliberative emotions comes from fast perceptual updates versus slow planning and coping updates to working memory ([Marsella & Gratch 2009](https://www.cs.uky.edu/~sgware/reading/papers/marsella2009ema.pdf)).
* **ALMA's three-timescale affect hierarchy:** Short-term OCC emotions (seconds, ~20 s linear decay), medium-term PAD mood (minutes, ~10–20 min push/pull and return to baseline, 500 ms update tick), and long-term Big Five personality mapped to a default PAD mood ([Gebhard 2005](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf)).
* **Sentipolis dual-speed PAD dynamics:** Continuous PAD vector with 120-minute half-life decay, fast per-turn dialogue updates, slow reflection updates when cumulative poignancy crosses a threshold, and PAD-tagged episodic memories ([Fu et al. 2026, arXiv:2601.18027](https://arxiv.org/html/2601.18027v1)).
* **DPT-Agent dual-process collaborative framework:** Synchronous System 1 FSM/code-as-policy paired with asynchronous System 2 Theory of Mind and background reflection ([Zhang et al., ACL 2025, arXiv:2502.11882](https://arxiv.org/abs/2502.11882)).
* **VR response delay threshold and fillers:** Response delays above 4 s in free-form VR conversations with LLM virtual agents degrade user experience, and multimodal conversational fillers (verbal + physical thinking gestures) mitigate perceived latency ([Maslych et al., CUI '25, arXiv:2507.22352](https://arxiv.org/abs/2507.22352)).

### Verified via abstracts, ACL Anthology records, or secondary summaries
* **CAS @ LREC 2026 ("Feeling First, Speaking Second"):** Buscaroli & Tamburini ([ACL Anthology `2026.cas-1.7`, pp. 74–92](https://aclanthology.org/2026.cas-1.7/)) separate Stage 1 visceral appraisal from Stage 2 strategic verbal formulation and identify a "rational bias" in LLMs unless affective primacy is enforced. Verified from the ACL Anthology bibliographic record and abstract summary; full PDF equations were not inspected.
* **Scherer's CPM multilevel sequential checks:** Three parallel processing levels (sensorimotor, schematic, conceptual) executing sequential checks (relevance, implications, coping potential, normative significance) and driving subsystem synchronization ([Scherer 2009, PMC2781886](https://pmc.ncbi.nlm.nih.gov/articles/PMC2781886/)).
* **Sloman's H-CogAff:** Three concurrent tiers (reactive, deliberative, meta-management) producing primary, secondary, and tertiary emotions via alarm mechanisms and attentional perturbance ([Sloman, Chrisley & Scheutz 2005](https://sussex.figshare.com/articles/chapter/The_architectural_basis_of_affective_states_and_processes/23311934)).
* **PSI / MicroPsi modulators:** Arousal, resolution level, selection threshold, and securing rate (background check rate) continuously modulating cognitive processing ([Bach 2009](https://www.cognitive-ai.com/page10/page10.html); secondary summaries).
* **SimSensei / MultiSense parallel listening loop:** Tightly coupled real-time multimodal perception driving responsive listening behaviors (nods, smiles) in parallel with dialogue management ([DeVault et al., AAMAS 2014](https://ifaamas.org/Proceedings/aamas2014/aamas/p1061.pdf); abstract and proceedings summary).

### Design inferences for XR Claw (not empirically tested in XR)
* **Two-stage PAD update in `Pipeline.cs` (System 1 vocal contagion in `Analysing` + System 2 cognitive appraisal in `AgentRun`):** Feeding `VoiceAnalysisServer.Recognition` into a damped System 1 PAD shift as soon as `Analyse()` completes, and then refining it when the LLM reply streams in during `AgentRun`, is an architectural synthesis of LeDoux/WASABI/EMA with XR Claw's parallel `Transcribing` + `Analysing` queues. No published user study has tested this specific two-step vocal-plus-LLM PAD update in a Quest headset.
* **Piggybacking System 2 appraisal onto the streamed reply:** Having the LLM emit its appraisal or PAD shift alongside the reply (or in a post-turn reflection step) avoids the 1–4 s latency penalty of a separate pre-reply appraisal LLM call, at the cost that the first words of a reply are spoken before the LLM's new appraisal completes (which the System 1 vocal contagion impulse and persistent mood bridge).
