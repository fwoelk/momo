# Momo an emotionaly aware XR companion

## why
* https://www.emerald.com/jhtt/article-abstract/16/5/1275/1271494/Investigation-of-the-influences-of-emotional?redirectedFrom=fulltext

## Potential Research Questions
* Does empathy from teacher increase engagement in learning?
* Does empathy from teacher increase learning outcome?

### Experimental Design
* Let user learn vocabulary in a language they select
* after learning session, quizz; intentionally induce frustration by asking unlearned vocabulary)
* second learning session, once with empathic teacher, once without empathic teacher
* measure engagement (duration interactions in learning session)
* second quizz, measure learning outcome

## system design
* tbd

### emotion detection 
#### from speech
* https://www.audeering.com/research/open-source/
* https://huggingface.co/audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim
* https://arxiv.org/abs/2203.07378


### speaker recognition
* https://huggingface.co/speechbrain/spkrec-ecapa-voxceleb
* https://arxiv.org/abs/2106.04624 (SpeechBrain - Toolkit)
* https://arxiv.org/abs/2005.07143 (ECAPA-TDNN - Model)


### speech to text
* 

### text to speech
* Evaluated multiple models
* Qwen TTS 1.7 Custom Voice
* 

## emotion space
* categorial emotion space (Plutchick, Russel))
* Plutchick (8 basic emotions)
    * https://journals.sagepub.com/doi/abs/10.1177/053901882021004003
    * https://en.wikipedia.org/wiki/Robert_Plutchik
* Russel circumplex model
    * https://psycnet.apa.org/record/1981-25062-001
* PAD Space (Russel, Mehrabian, 1977) 
    * https://www.sciencedirect.com/science/article/pii/009265667790037X
* Warriner maps words to PAD space
    * https://doi.org/10.3758/s13428-012-0314-x maps Plutchick



## emotional response
* Possible solution/starting point Christian Werner Becker-Asano: https://www.becker-asano.de/index.php/research/wasabi and https://link.springer.com/article/10.1007/s10458-009-9094-9
* google scholar, cited by of wasabi
* TODO: Finish literature research
* https://link.springer.com/article/10.1007/s12559-022-10007-5
* https://arxiv.org/abs/2511.20657
* https://books.google.de/books?hl=de&lr=&id=vOFcf99wU-YC&oi=fnd&pg=PA21&ots=iEBl3ItgPt&sig=EaDbXcRWLCcrCzj2laefOuPg78E#v=onepage&q&f=false
* report: [[research_notes/Alternatives to WASABI emotion model/README.md]]

### WASABI
WASABI is an affect simulation architecture by Christian Becker-Asano. He developed it as a doctoral student at the University of Bielefeld from 2003 to 2008. It serves as the emotion component of the virtual human MAX, to make it more believable.

#### Core model
  - Two valences: emotional valence and mood influence each other. Mood is a "diffuse background state". Becker-Asano uses the term more narrowly than ALMA does, since he reads ALMA's usage
    as closer to personality.
  - Three dynamics mechanisms:
    a. Positive and negative events add up over time, so opposite events cancel and same-sign events accumulate.
    b. All valences decay steadily toward neutral.
    c. Emotional valence pushes mood in its own direction over time.
  - PAD space: full emotions are derived from these values by mapping them into Mehrabian's Pleasure-Arousal-Dominance space. The page cites Russell & Mehrabian (1977), and it also discusses
    Wundt (1863) and Osgood et al. (1957).

#### Software
  - WASABIEngine: the core library (v1.0, LGPL, on GitHub under CBA2011).
  - WASABIQtGui: a GUI for the engine, also LGPL.
  - Manual: linked from the index page.

