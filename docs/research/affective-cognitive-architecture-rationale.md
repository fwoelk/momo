# Scientific rationale for XR Claw's hybrid affective-cognitive architecture

Synthesis and scientific argument for the affective-cognitive architecture chosen for Momo (Issues #12, #139, #24), drawing on the literature reviews in [`docs/research/wasabi-alternatives/`](wasabi-alternatives/README.md) and [`docs/research/parallel-cognitive-processes.md`](parallel-cognitive-processes.md).

---

## 1. Executive summary

Neither a purely rule-based dimensional engine (such as classical WASABI or ALMA on their own) nor a purely stateless prompt-driven LLM satisfies the requirements of a real-time, voice-driven XR companion on a standalone headset. Classical rule-based appraisal engines require hand-authored domain rules over symbolic world models and cannot appraise open-ended natural conversation, whereas stateless LLMs introduce a 1.5–4.0 s response latency gap, lose emotional continuity across turns ("emotional amnesia"), and exhibit a "rational bias" in which task-oriented verbal generation suppresses authentic emotional reactions ([Buscaroli & Tamburini 2026](https://aclanthology.org/2026.cas-1.7/); [Fu et al. 2026](https://arxiv.org/html/2601.18027v1); [Maslych et al. 2025](https://arxiv.org/abs/2507.22352)).

To overcome both sets of limitations without adding extra LLM round trips, XR Claw adopts a **dual-process, three-timescale hybrid architecture**:

1. **Loop 1 — Three-timescale continuous PAD dynamics in Unity (60 Hz):** A plain-C# engine maintains a permanent **Persona Baseline** ($\mathbf{B}$, anchored at `trust`), a medium-term **Mood** vector ($\mathbf{M}$, 10-minute decay half-life toward $\mathbf{B}$, pulled $\alpha = 0.15$ toward each acute emotion impulse), and a short-term **Acute Emotion** vector ($\mathbf{E}$, 20-second decay half-life toward $\mathbf{M}$) that drives Momo's face, posture, and voice style instruction in real time.
2. **Loop 2 — Fast "System 1 / Low-Road" vocal resonance during `Analysing` (~0.3 s):** As soon as the local speech emotion model (`audEERING wav2vec2`) returns the user's vocal PAD point ($\|\mathbf{U}\| \ge 0.25$)—before the LLM finishes deliberating—Unity applies a damped ($0.3\times$) empathetic resonance shift to $\mathbf{E}$ so Momo's face and posture visibly attend to *how* the user spoke during the 1.5–3.5 s LLM thinking window.
3. **Loop 3 — Slow "System 2 / High-Road" LLM appraisal and verbal expression ("Feeling First, Speaking Second"):** The client passes the user's `voice_emotion` and Momo's current `agent_mood` in the per-message `cue:` line. Before streaming her spoken reply, Momo calls the direct-only OpenClaw plugin tool `report_emotion(category, intensity)`. Unity translates `(category, intensity)` into a PAD impulse via `IEmotionTranslation` ([ADR 0006](../adr/0006-translate-between-pad-and-emotion-categories-with-selectable-models.md)), updating $\mathbf{E}$ and pulling $\mathbf{M}$ right before the first spoken sentence locks in the Qwen3-TTS style instruction, while Momo weaves verbal emotional expression (#24) into her spoken reply when intensity is moderate or strong ($\ge 0.5$).

```mermaid
sequenceDiagram
    participant Mic as VoiceAnalysisServer
    participant Aff as Loop 1: Unity AffectEngine (60Hz)
    participant Emb as Embodiment (Face + Posture + TTS)
    participant Pipe as Pipeline.cs
    participant LLM as Momo (OpenClaw LLM)

    Note over Aff: Continuous 60Hz decay: E -> M (T1/2 = 20s), M -> B (T1/2 = 10m)
    Mic-->>Pipe: User VoiceEmotion U (pleasure, arousal, dominance)
    Pipe->>Aff: Loop 2 (System 1) 0.3x low-road vocal resonance (if ||U|| at least 0.25)
    Aff->>Emb: Immediate subtle facial and postural resonance while thinking
    Pipe->>LLM: cue (voice_emotion + agent_mood) + transcript
    Note over LLM: Loop 3 (System 2): Weighs transcript + voice_emotion + agent_mood
    LLM-->>Pipe: 1. Signal tool report_emotion(category, intensity)
    Pipe->>Aff: Translate via IEmotionTranslation, update E and pull M (alpha 0.15)
    Aff->>Emb: TransitionTo(E) updates smiley.Destination
    LLM-->>Pipe: 2. Streamed spoken reply (#24 verbal empathy when intensity at least 0.5)
    Pipe->>Emb: AgentVoice.TakeEmotion() reads smiley.Destination
    Note over Emb: Face, Posture, TTS Voice & Words express the same emotion
```

```
User Speech
  │
  ├──> [Analysing (~0.3 s)] ──> User VoiceEmotion U
  │                                │
  │                                ├──> [Loop 2: System 1 Low-Road Resonance (0.3x U)] ──┐
  │                                │      (Bridges the 1.5-3.5 s LLM thinking gap)       │
  │                                v                                                     v
  └──> [Transcribing] ────────> [Cue: transcript + voice_emotion + agent_mood]    [Loop 1: 60 Hz PAD Engine]
                                   │                                                B (Baseline: trust)
                                   v                                                M (Mood: 10m half-life)
                                [Loop 3: System 2 LLM ("Feeling First,              E (Acute: 20s half-life)
                                         Speaking Second")]                              │
                                   ├─ 1. report_emotion(category, intensity) ────────────┘
                                   └─ 2. Streamed spoken reply (#24 verbal empathy)
                                           │
                                           v
                                [Synchronized Embodiment: Face + Posture + Qwen3-TTS Voice]
```

---

## 2. Why a three-timescale PAD engine in Unity? (Decision Q6 / Loop 1)

### 2.1 Theoretical grounding: Core Affect, ALMA, and WASABI

In psychological emotion theory, an organism is never in an affectively void state; it continuously occupies a position in dimensional **Core Affect** space (pleasure/valence, arousal, and dominance/control; [Russell & Mehrabian 1977](https://doi.org/10.1016/0092-6566(77)90037-X); [Russell 2003](https://doi.org/10.1037/0033-295X.110.1.145); [Barrett 2017](https://pmc.ncbi.nlm.nih.gov/articles/PMC5062100/)). Computational affect models that drive embodied virtual humans converge on separating affect across three temporal scales, motivated by Richard Davidson's principle that *"emotions bias action, whereas moods bias cognition"* ([Davidson 1994](https://psycnet.apa.org/record/1994-98810-003); cited as the foundation of ALMA by [Gebhard 2005](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf)):

1. **Personality / Temperament Baseline ($\mathbf{B}$, permanent):**
   * *Literature:* WASABI ([Becker-Asano & Wachsmuth 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)) decays all valences back to zero $(0, 0, 0)$, which lacks a character-specific temperament. ALMA ([Gebhard 2005](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf)) corrects this by mapping stable character traits ([Mehrabian 1996](https://doi.org/10.1080/00049539608259510)) to a non-zero **default mood point** in PAD space to which the agent returns at rest.
   * *Design choice in XR Claw:* Momo has a fixed, warm, sociable persona core ([ADR 0011](../adr/0011-give-the-agent-a-fixed-persona-core-kept-in-this-repo.md), [`agent/SOUL.md`](../../agent/SOUL.md)) whose resting expression is `trust` (#119). Setting $\mathbf{B} = \text{PAD}(\text{trust}) = (0.56, -0.175, 0.4875)$ from Warriner et al.'s norms ([Warriner, Kuperman & Brysbaert 2013](https://doi.org/10.3758/s13428-012-0314-x); [`EmotionModels.json`](../../Assets/Resources/EmotionModels.json)) gives Momo an ALMA-style temperament baseline without needing a separate Big Five configuration layer.

2. **Medium-term Mood ($\mathbf{M}$, minutes):**
   * *Literature:* Both ALMA ([Gebhard 2005](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf)), WASABI ([Becker-Asano 2008](https://www.becker-asano.de/Becker-Asano_WASABI_Thesis.pdf); [Becker-Asano & Wachsmuth 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)), EMA ([Marsella & Gratch 2009](https://www.cs.uky.edu/~sgware/reading/papers/marsella2009ema.pdf)), and modern LLM-PAD hybrids such as Nadine ([Kang et al. 2024](https://arxiv.org/pdf/2405.20189)) and Sentipolis ([Fu et al. 2026](https://arxiv.org/html/2601.18027v1)) maintain a slow-moving background state that integrates repeated acute emotions and decays over tens of minutes (10–20 minutes in ALMA; 120-minute half-life in Sentipolis). In ALMA, active emotions pull the mood vector toward their virtual emotion center; in WASABI and EMA, mood acts as a background offset that biases subsequent emotional reactions toward **mood congruency**.
   * *Design choice in XR Claw:* When an acute emotion impulse with target PAD $\mathbf{T}$ and intensity $w \in [0, 1]$ arrives, it pulls $\mathbf{M}$ by a coupling factor $\alpha = 0.15$:
     $$\mathbf{M} \leftarrow \text{Clamp}\big(\mathbf{M} + \alpha \, w \, (\mathbf{T} - \mathbf{M}),\, -1,\, 1\big)$$
     Between impulses, $\mathbf{M}$ decays exponentially toward $\mathbf{B}$ with half-life $T_{1/2,\text{mood}} = 600\text{ s}$ (10 minutes, matching ALMA's 10–20 minute mood horizon):
     $$\mathbf{M}(t + \Delta t) = \mathbf{B} + (\mathbf{M}(t) - \mathbf{B}) \cdot 0.5^{\Delta t / 600}$$

3. **Short-term Acute Emotion ($\mathbf{E}$, seconds):**
   * *Literature:* In ALMA, acute emotions last roughly 20 seconds before decaying back to the mood baseline ([Gebhard 2005](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf)). In EMA ([Marsella & Gratch 2009](https://www.cs.uky.edu/~sgware/reading/papers/marsella2009ema.pdf)), the effective displayed emotion combines the current mood baseline with the acute appraisal intensity.
   * *Design choice in XR Claw:* An impulse $(\mathbf{T}, w)$ moves the displayed PAD vector $\mathbf{E}$ from the current mood $\mathbf{M}$ toward $\mathbf{T}$ in proportion to intensity $w$:
     $$\mathbf{E} \leftarrow \text{Clamp}\big(\mathbf{M} + w \, (\mathbf{T} - \mathbf{M}),\, -1,\, 1\big)$$
     Every frame ($\Delta t$), $\mathbf{E}$ decays exponentially back toward $\mathbf{M}$ with half-life $T_{1/2,\text{emotion}} = 20\text{ s}$:
     $$\mathbf{E}(t + \Delta t) = \mathbf{M}(t) + (\mathbf{E}(t) - \mathbf{M}(t)) \cdot 0.5^{\Delta t / 20}$$

### 2.2 Behavioral advantages of the $(\mathbf{B}, \mathbf{M}, \mathbf{E})$ formulation

* **No frozen expressions after a turn ends:** Without continuous decay, if Momo reacts with `surprise` or `sadness` during a turn, her face remains frozen in shock or grief indefinitely during silence. With $T_{1/2,\text{emotion}} = 20\text{ s}$, acute expressions naturally relax back into her ongoing mood over 20–40 seconds.
* **Emotional continuity across turns (preventing "whiplash"):** If a user experiences repeated frustration during a vocabulary quiz ([`Momo-an-emotionaly-aware-XR-compagnion.md`](../../Momo-an-emotionaly-aware-XR-compagnion.md)), three consecutive empathetic `sadness` impulses pull Momo's mood $\mathbf{M}$ into a subdued, supportive state. When the acute emotion decays, Momo does not immediately snap back to a wide `trust` smile; she remains gently serious for several minutes while warming back toward $\mathbf{B}$.
* **Mood-congruent scaling:** Because $\mathbf{E}$ interpolates from $\mathbf{M}$ to $\mathbf{T}$ by weight $w$, a mild impulse ($w = 0.3$) stays close to Momo's current mood $\mathbf{M}$, whereas a strong impulse ($w = 0.9$) overrides the mood and reaches $\mathbf{T}$.

---

## 3. Why a fast "System 1 / Low-Road" vocal resonance during `Analysing`? (Decision Q7 / Loop 2)

### 3.1 Theoretical grounding: Dual pathways and multilevel sequential checks

A defining finding of affective neuroscience and cognitive psychology is that emotional reactions begin **before** slow propositional reasoning completes:

* **LeDoux's Low Road vs. High Road ([LeDoux 1996](https://www.apa.org/monitor/apr05/ledoux)):** Acoustic and sensory features trigger a fast, coarse thalamo-amygdala ("low-road") response that prepares the organism's posture and facial musculature before slow cortico-amygdala ("high-road") semantic evaluation finishes.
* **Scherer's Multilevel Sequential Checks ([Leventhal & Scherer 1987](https://doi.org/10.1080/02699938708408046); [Scherer 2009](https://pmc.ncbi.nlm.nih.gov/articles/PMC2781886/)):** In the Component Process Model (CPM), stimulus evaluation runs in parallel across *sensorimotor*, *schematic* (associative prosodic/facial matching), and *conceptual* (propositional language) tiers. Prosodic arousal and vocal pleasantness reach closure at the sensorimotor/schematic tiers hundreds of milliseconds before conceptual semantic checks complete.
* **Emotional Contagion and Responsive Listening ([Hatfield, Cacioppo & Rapson 1993](https://doi.org/10.1017/CBO9781139174138); [DeVault et al. 2014 (SimSensei)](https://ifaamas.org/Proceedings/aamas2014/aamas/p1061.pdf)):** In human-human and virtual-human interaction (SimSensei/MultiSense, Greta), listeners automatically mirror a fraction of the speaker's vocal arousal and valence through facial and postural resonance while listening and thinking, signaling empathy before uttering a single word.

### 3.2 Solving the VR LLM latency bottleneck

Empirical measurements of LLM-driven virtual agents in VR show total turn latencies of **1.42 s to 7.0 s** ([Korkiakoski et al. 2025](https://arxiv.org/abs/2507.10469); [TUMSphere 2026](https://www.frontiersin.org/articles/10.3389/fcomp.2026.1799323)). Maslych et al. ([CUI '25, arXiv:2507.22352](https://arxiv.org/abs/2507.22352)) demonstrate that response delays in VR conversations significantly degrade user experience unless bridged by immediate multimodal feedback during the thinking phase, and Zhang et al. ([DPT-Agent, ACL 2025, arXiv:2502.11882](https://arxiv.org/abs/2502.11882)) show that decoupling a sub-second **System 1** reactive loop from an asynchronous **System 2** LLM deliberative loop prevents the "frozen agent" problem.

In XR Claw's parallel [`Pipeline.cs`](../../Assets/Scripts/Pipeline.cs), `Analysing` (`VoiceAnalysisServer.RecognizeAsync`, running the local `audEERING wav2vec2-large-robust-12-ft-emotion-msp-dim` model, [ADR 0003](../adr/0003-use-audeering-model-and-openclaw-agent-for-emotion-extraction.md)) completes locally on the XR Claw Server in ~0.2–0.4 s—typically **1.5 to 3.5 seconds before** the LLM behind the OpenClaw Server returns its first token.

* **What happens without Loop 2 (Option C):** If Momo was smiling (`joy` or `trust`) from the previous turn and the user speaks in a distressed, frustrated voice, Momo continues smiling broadly for 2–3 seconds while playing her `"Hmm"` waiting snippet, only shifting her face when speech synthesis starts. That visual incongruence violates affective expectations at the exact moment the user is waiting for a reaction.
* **How Loop 2 (Option A) resolves it:** As soon as `Analyse()` returns a user `VoiceEmotion` $\mathbf{U} = (P_u, A_u, D_u)$ whose magnitude exceeds the noise floor ($\|\mathbf{U}\| \ge 0.25$), Unity applies a damped ($k = 0.30$) low-road resonance nudge relative to Momo's current mood $\mathbf{M}$:
  $$\mathbf{E}_{\text{low-road}} = \text{Clamp}\big((M_P + 0.30 \, P_u,\; M_A + 0.30 \, A_u,\; M_D + 0.15 \, D_u),\, -1,\, 1\big)$$
  Because the gain is damped ($0.30\times$) and dominance is halved ($0.15\times$), Momo does not blindly mimic user anger with full hostility; instead, negative user pleasure softens Momo's smile toward attentive concern during the waiting snippet, which is then seamlessly superseded 1–3 seconds later by the LLM's cognitive appraisal in Loop 3.

---

## 4. Why "Feeling First, Speaking Second" via `agent_mood` Cue and `report_emotion(category, intensity)` Signal? (Decision Q8 / Loop 3)

### 4.1 Theoretical grounding: Affective primacy and avoiding LLM rational bias

Buscaroli and Tamburini ([*Feeling First, Speaking Second: A Dual-Process Cognitive-Affective Architecture for LLM Agents*, CAS @ LREC 2026](https://aclanthology.org/2026.cas-1.7/)) provide the direct architectural justification for how the LLM stage must be structured:

* When an LLM is asked to generate a helpful conversational response directly, its instruction-following training induces a **"rational bias"**: strategic problem-solving dominates generation and flattens emotional authenticity.
* Enforcing **affective primacy**—requiring the agent to first evaluate the turn against its current mood and goals to commit to an internal emotional state (*Stage 1: Feeling*), and only then formulate its spoken words (*Stage 2: Speaking*)—restores emotional coherence and mood continuity.

In XR Claw, requiring Momo to invoke `report_emotion(category, intensity)` **before** emitting her spoken reply text operationalizes *"Feeling First, Speaking Second"* inside a single LLM generation turn, incurring **zero extra network round-trips**.

### 4.2 Why categorical labels + intensity from the LLM instead of raw PAD coordinates?

A critical empirical question is whether the LLM should output raw PAD numbers `(pleasure, arousal, dominance)` or an emotion category plus scalar intensity `(category, intensity)`.

The **CoRE benchmark** ([*Cognitive Reasoning for Emotion*, NeurIPS 2025, arXiv:2508.05880](https://arxiv.org/html/2508.05880v1)), which evaluated 7 frontier LLMs across 4,928 appraisal prompts, provides decisive evidence:
* LLMs achieve **81–96% accuracy** when selecting discrete **emotion categories/labels** from conversational context.
* However, when asked to emit **numeric dimensional ratings**, agreement between the LLM's text appraisal and its numeric outputs drops to **52–69%**, with uncalibrated positive drift and high variance across models.

This finding aligns with both the **Nadine social robot architecture** ([Kang et al. 2024, arXiv:2405.20189](https://arxiv.org/pdf/2405.20189)) and **Sentipolis** ([Fu et al. 2026, arXiv:2601.18027](https://arxiv.org/html/2601.18027v1)):
* The LLM performs high-level semantic appraisal in the space where language models excel—**discrete emotion categories and qualitative intensity** (`category` $\in \{\text{joy, trust, fear, surprise, sadness, disgust, anger, anticipation, neutral}\}$, `intensity` $\in [0, 1]$).
* The deterministic C# client translates that category into calibrated PAD coordinates using Warriner et al.'s empirical word norms via `IEmotionTranslation` ([ADR 0006](../adr/0006-translate-between-pad-and-emotion-categories-with-selectable-models.md), [`EmotionModels.json`](../../Assets/Resources/EmotionModels.json)).
* Furthermore, in WASABI ([Becker-Asano & Wachsmuth 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)), the cognitive layer is specifically responsible for supplying **Dominance** ($D$), which separates high-dominance `anger` ($D = +0.035$) and `trust` ($D = +0.4875$) from low-dominance `fear` ($D = -0.42$) and `sadness` ($D = -0.29$). By selecting the emotion category in context, the LLM supplies the cognitive appraisal that resolves pleasure/arousal ambiguity, while `IEmotionTranslation` maps it to verified PAD coordinates (and automatically projects $D = 0$ whenever Russell's 2D circumplex model is selected in the client).

### 4.3 Bidirectional coupling: passing `agent_mood` in `Cue.cs`

In EMA ([Marsella & Gratch 2009](https://www.cs.uky.edu/~sgware/reading/papers/marsella2009ema.pdf)), ALMA ([Gebhard 2005](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf)), and Sentipolis ([Fu et al. 2026](https://arxiv.org/html/2601.18027v1)), cognitive appraisal is not memoryless: the agent's current background mood biases how it interprets new events and how it speaks. Because Momo's continuous mood $\mathbf{M}$ decays in real time inside Unity over a 10-minute half-life (including across periods of silence that the LLM cannot observe on its own), Unity passes Momo's current mood back to the LLM in every user message's `cue:` line:

```json
cue: {
  "speaker": "Anna",
  "voice_emotion": {"pleasure": -0.52, "arousal": 0.31, "dominance": -0.35},
  "agent_mood": {"category": "trust", "pleasure": 0.56, "arousal": -0.18, "dominance": 0.49}
}
```

This closes the cognitive-affective loop across turns:
1. Unity's 60 Hz engine informs Momo's LLM of both the user's vocal prosody (`voice_emotion`, #45) and Momo's own time-decayed background mood (`agent_mood`).
2. Momo's LLM weighs the user's words, `voice_emotion`, and `agent_mood` to call `report_emotion(category, intensity)` before speaking.
3. Because OpenClaw streams OpenClaw plugin tool events over the WebSocket (`SessionEvents`, [ADR 0014](../adr/0014-pass-cues-in-a-cue-line-and-signals-as-gateway-tool-calls.md), [ADR 0015](../adr/0015-send-the-chat-over-the-gateway-websocket.md)) *before* the subsequent reply text tokens arrive, `EmotionSmiley.TransitionTo(E)` updates `smiley.Destination` before `AgentVoice.TakeEmotion()` ([`AgentVoice.cs:277`](../../Assets/Scripts/AgentVoice.cs#L277)) locks in the TTS style instruction for the first spoken sentence.
4. As a result, **facial expression**, **body posture** ([ADR 0013](../adr/0013-every-reference-face-gets-a-posture.md)), **vocal prosody** (`StyleInstruction` in Qwen3-TTS, [ADR 0005](../adr/0005-use-qwen3-tts-for-low-latency-emotional-speech.md)), and **verbal emotional expression** (#24) all synchronize on the same emotion episode, fulfilling Scherer's Component Process Model definition of an emotion as the synchronized convergence of appraisal, expression, physiology, and feeling ([Scherer 2009](https://pmc.ncbi.nlm.nih.gov/articles/PMC2781886/)).

---

## 5. Experimental validity for the XR teaching study (Decisions Q5 & Q9)

A central scientific requirement of the project ([`Momo-an-emotionaly-aware-XR-compagnion.md`](../../Momo-an-emotionaly-aware-XR-compagnion.md); [`docs/research/wasabi-alternatives/report.md`](wasabi-alternatives/report.md#L69)) is evaluating whether an emotionally aware, empathetic XR teacher increases student engagement and learning outcomes compared to a non-empathic control condition (e.g., after frustration during a vocabulary quiz; see also [Investigation of the influences of emotional support, Emerald JHTT 2025](https://www.emerald.com/jhtt/article-abstract/16/5/1275/1271494/Investigation-of-the-influences-of-emotional)).

Providing an explicit **`Emotional reaction: On / Off`** switch in the Affect tab (`AffectTab.cs`) guarantees internal validity for within- and between-subject user studies:
* **Empathic experimental condition (`On`):** All three parallel loops run (`voice_emotion` and `agent_mood` in the cue, Loop 2 vocal resonance on `Analysing`, Loop 3 `report_emotion` tool updates + verbal empathy, and Loop 1 continuous 60 Hz emotion/mood decay around `trust`).
* **Non-empathic control condition (`Off`):** All automatic emotional inputs and dynamics (`voice_emotion`, `agent_mood`, Loop 2 resonance, Loop 3 `report_emotion` updates, and Loop 1 decay) are bypassed, while Momo remains at her default resting expression (`trust`, #119) or under manual experimenter control via the Diagnostics tab (`DiagnosticsTab.cs`). Both conditions run the exact same Unity binary, STT/TTS pipeline, LLM model, and workspace tools, isolating the causal effect of emotional reactivity on engagement and learning outcome.

---

## 6. Summary mapping of design choices to scientific literature

| Architectural component | Concrete design in XR Claw | Scientific & empirical justification |
|---|---|---|
| **Loop 1: Three-timescale PAD state ($\mathbf{B}, \mathbf{M}, \mathbf{E}$)** | $\mathbf{B} = \text{PAD}(\text{trust})$; $\mathbf{M}$ pulled $\alpha = 0.15$ by impulses and decays to $\mathbf{B}$ ($T_{1/2} = 10\text{ min}$); $\mathbf{E}$ moves to $\mathbf{M} + w(\mathbf{T} - \mathbf{M})$ and decays to $\mathbf{M}$ ($T_{1/2} = 20\text{ s}$) at 60 Hz. | Combines ALMA's personality-anchored default mood and 20 s / 10–20 min timescales ([Gebhard 2005](https://cs.huji.ac.il/course/2005/aisemin/articles2006/docs/pa1a3_29.pdf)) with WASABI's continuous real-time PAD loop ([Becker-Asano & Wachsmuth 2010](https://cs.uwaterloo.ca/~jhoey/teaching/cs886-affect/papers/WASABIAAMAS2010.pdf)) and Sentipolis's exponential decay ([Fu et al. 2026](https://arxiv.org/html/2601.18027v1)). |
| **Loop 2: Fast System 1 vocal resonance on `Analysing`** | When user `VoiceEmotion` $\mathbf{U}$ arrives ($\|\mathbf{U}\| \ge 0.25$), apply a damped $0.3\times$ pleasure/arousal ($0.15\times$ dominance) nudge to $\mathbf{E}$ during the 1.5–3.5 s pre-LLM thinking window. | Implements LeDoux's fast "low road" ([LeDoux 1996](https://www.apa.org/monitor/apr05/ledoux)), Scherer's fast schematic prosody check ([Scherer 2009](https://pmc.ncbi.nlm.nih.gov/articles/PMC2781886/)), and DPT-Agent / SimSensei active listening ([DeVault et al. 2014](https://ifaamas.org/Proceedings/aamas2014/aamas/p1061.pdf); [Zhang et al. 2025](https://arxiv.org/abs/2502.11882)) to mask VR LLM latency ([Maslych et al. 2025](https://arxiv.org/abs/2507.22352)). |
| **Loop 3a: Bidirectional cueing (`voice_emotion` + `agent_mood`)** | `Cue.Message` passes user vocal PAD and Momo's current decayed mood (`category`, `pleasure`, `arousal`, `dominance`) on every spoken turn. | Operationalizes Davidson's *"moods bias cognition"* ([Davidson 1994](https://psycnet.apa.org/record/1994-98810-003)), EMA's mood-biased appraisal ([Marsella & Gratch 2009](https://www.cs.uky.edu/~sgware/reading/papers/marsella2009ema.pdf)), and multimodal fusion of voice + text ([ADR 0003](../adr/0003-use-audeering-model-and-openclaw-agent-for-emotion-extraction.md)). |
| **Loop 3b: "Feeling First, Speaking Second" (`report_emotion`)** | Momo calls `report_emotion(category, intensity)` before writing reply text; Unity maps `category` to PAD via `IEmotionTranslation` (Warriner norms). | Enforces affective primacy to prevent LLM rational bias ([Buscaroli & Tamburini, CAS @ LREC 2026](https://aclanthology.org/2026.cas-1.7/)); avoids uncalibrated numeric PAD emission where LLM accuracy drops from 81–96% (labels) to 52–69% (numbers) ([CoRE, NeurIPS 2025](https://arxiv.org/html/2508.05880v1)); follows Nadine's LLM-to-ALMA pattern ([Kang et al. 2024](https://arxiv.org/pdf/2405.20189)). |
| **Multimodal synchronization + verbal expression (#24)** | WebSocket tool signal updates `smiley.Destination` before the first streamed sentence locks in `AgentVoice.TakeEmotion()`; verbal empathy woven into reply when $w \ge 0.5$. | Satisfies Scherer's CPM requirement that facial, postural, vocal, and subjective-feeling components synchronize during an emotion episode ([Scherer 2009](https://pmc.ncbi.nlm.nih.gov/articles/PMC2781886/)). |

---

## 7. References

1. **Barrett, L. F.** (2017). The theory of constructed emotion: an active inference account of interoception and categorization. *Social Cognitive and Affective Neuroscience*, 12(1), 1–23. <https://pmc.ncbi.nlm.nih.gov/articles/PMC5062100/>
2. **Becker-Asano, C.** (2008). *WASABI: Affect simulation for agents with believable interactivity*. Doctoral dissertation, University of Bielefeld (IOS Press, DISKI 319). <https://www.becker-asano.de/Becker-Asano_WASABI_Thesis.pdf>
3. **Becker-Asano, C., & Wachsmuth, I.** (2010). Affective computing with primary and secondary emotions in a virtual human. *Autonomous Agents and Multi-Agent Systems*, 20(1), 32–49. <https://doi.org/10.1007/s10458-009-9094-9>
4. **Buscaroli, N., & Tamburini, F.** (2026). Feeling First, Speaking Second: A Dual-Process Cognitive-Affective Architecture for LLM Agents. *Proceedings of the LREC 2026 Workshop on Cognitive and Affective Systems (CAS)*, 74–92. <https://aclanthology.org/2026.cas-1.7/>
5. **Davidson, R. J.** (1994). On emotion, mood, and related affective constructs. In P. Ekman & R. J. Davidson (Eds.), *The Nature of Emotion: Fundamental Questions* (pp. 51–55). Oxford University Press.
6. **DeVault, D., Artstein, R., Benn, G., Dey, T., Fast, E., Gainer, A., Georgila, K., Gratch, J., Hartholt, A., Lhommet, M., Lucas, G., Marsella, S., Morbini, F., Nazarian, A., Scherer, S., Stratou, G., Suri, A., Traum, D., Wood, R., Xu, Y., Rizzo, A., & Morency, L.-P.** (2014). SimSensei Kiosk: A virtual human interviewer for healthcare decision support. *Proceedings of AAMAS 2014*, 1061–1068. <https://ifaamas.org/Proceedings/aamas2014/aamas/p1061.pdf>
7. **Fu, C., et al.** (2026). Sentipolis: Emotion-Aware Agents for Social Simulations. *arXiv preprint arXiv:2601.18027*. <https://arxiv.org/html/2601.18027v1>
8. **Gebhard, P.** (2005). ALMA – A Layered Model of Affect. *Proceedings of the Fourth International Joint Conference on Autonomous Agents and Multiagent Systems (AAMAS '05)*, 29–36. <https://doi.org/10.1145/1082473.1082478>
9. **Gratch, J., Marsella, S., Wang, N., & Stankovic, B.** (2009). Assessing the validity of appraisal-based models of emotion. *Proceedings of the 3rd International Conference on Affective Computing and Intelligent Interaction (ACII 2009)*, 1–8. <https://people.ict.usc.edu/~nwang/PDF/ACII09-appraisal.pdf>
10. **Hatfield, E., Cacioppo, J. T., & Rapson, R. L.** (1993). *Emotional Contagion*. Cambridge University Press. <https://doi.org/10.1017/CBO9781139174138>
11. **Kang, N., Ben Moussa, M., & Magnenat-Thalmann, N.** (2024). Nadine: A social robot driven by a large language model and an affective model. *arXiv preprint arXiv:2405.20189*. <https://arxiv.org/pdf/2405.20189>
12. **Korkiakoski, M., et al.** (2025). Evaluating LLM-driven NPCs in a Virtual Reality Interrogation Simulator. *arXiv preprint arXiv:2507.10469*. <https://arxiv.org/abs/2507.10469>
13. **LeDoux, J. E.** (1996). *The Emotional Brain: The Mysterious Underpinnings of Emotional Life*. Simon & Schuster.
14. **Leventhal, H., & Scherer, K. R.** (1987). The relationship of emotion to cognition: A functional approach to a semantic controversy. *Cognition and Emotion*, 1(1), 3–28. <https://doi.org/10.1080/02699938708408046>
15. **Marsella, S. C., & Gratch, J.** (2009). EMA: A process model of appraisal dynamics. *Cognitive Systems Research*, 10(1), 70–90. <https://doi.org/10.1016/j.cogsys.2008.03.005>
16. **Marsella, S., Gratch, J., & Petta, P.** (2010). Computational models of emotion. In K. R. Scherer, T. Bänziger, & E. Roesch (Eds.), *A Blueprint for Affective Computing: A Sourcebook and Manual* (pp. 21–46). Oxford University Press.
17. **Maslych, M., et al.** (2025). Mitigating Response Delays of Free-Form Conversations with LLM-powered Virtual Agents in VR. *Proceedings of ACM CUI '25* (*arXiv:2507.22352*). <https://doi.org/10.1145/3719160.3736636>
18. **Mehrabian, A.** (1996). Pleasure-arousal-dominance: A general framework for describing and measuring individual differences in temperament. *Current Psychology*, 14(4), 261–292. <https://doi.org/10.1007/BF02686918>
19. **Mishra, C., Verdonschot, R., Hagoort, P., & Skantze, G.** (2023). Real-time emotion generation in human-robot dialogue using large language models. *Frontiers in Robotics and AI*, 10, 1271610. <https://pmc.ncbi.nlm.nih.gov/articles/PMC10722897/>
20. **Russell, J. A., & Mehrabian, A.** (1977). Evidence for a three-factor theory of emotions. *Journal of Research in Personality*, 11(3), 273–294. <https://doi.org/10.1016/0092-6566(77)90037-X>
21. **Russell, J. A.** (2003). Core affect and the psychological construction of emotion. *Psychological Review*, 110(1), 145–172. <https://doi.org/10.1037/0033-295X.110.1.145>
22. **Scherer, K. R.** (2009). Emotions are emergent processes: they require a dynamic computational architecture. *Philosophical Transactions of the Royal Society B*, 364(1535), 3459–3474. <https://pmc.ncbi.nlm.nih.gov/articles/PMC2781886/>
23. **Warriner, A. B., Kuperman, V., & Brysbaert, M.** (2013). Norms of valence, arousal, and dominance for 13,915 English lemmas. *Behavior Research Methods*, 45(4), 1191–1207. <https://doi.org/10.3758/s13428-012-0314-x>
24. **Zhang, S., et al.** (2025). Leveraging Dual Process Theory in Language Agent Framework for Real-time Simultaneous Human-AI Collaboration (DPT-Agent). *Proceedings of ACL 2025* (*arXiv:2502.11882*). <https://arxiv.org/abs/2502.11882>
25. **CoRE Benchmark Authors** (2025). CoRE: Benchmarking LLM Self-Appraisal and Emotional Reasoning across Appraisal Dimensions. *Advances in Neural Information Processing Systems (NeurIPS 2025)* (*arXiv:2508.05880*). <https://arxiv.org/html/2508.05880v1>
