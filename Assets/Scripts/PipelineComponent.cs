/// <summary>How the user talks with the agent (see GLOSSARY.md).</summary>
public enum InteractionMode { Voice, Text }

/// <summary>
/// The components of the conversation pipeline (#136, #299), each working at its own pace. They make up its four stages:
/// the VAD (Input stage), speech-to-text (what is said) and voice analysis (how, and by whom) side by side (Analysis stage),
/// the agent run (Agent stage) and the TTS (Output stage).
/// </summary>
public enum PipelineComponent { Vad, SpeechToText, VoiceAnalysis, Agent, Tts }

/// <summary>How a <see cref="PipelineComponent"/> is shown: grey, pulsing while it works, or red after a failure.</summary>
public enum ComponentState { Idle, Busy, Failed }
