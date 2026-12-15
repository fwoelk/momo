#!/usr/bin/env python3
"""Unit tests for the Momo category-steered TTS evaluation suite (Issue #132)."""
import os
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent.parent))
# Module to test (tools/tts/evaluate.py)
import tools.tts.evaluate as eval_module


class TestTtsEvaluation(unittest.TestCase):
    def setUp(self):
        self.test_dir = tempfile.mkdtemp(prefix="xrclaw_test_tts_eval_")

    def tearDown(self):
        if os.path.exists(self.test_dir):
            shutil.rmtree(self.test_dir)

    def test_prototype_pad_points(self):
        """Verifies prototype PAD coordinates match EmotionTranslationPlutchik exactly."""
        pad = eval_module.PROTOTYPE_PAD
        self.assertEqual(pad["neutral"], (0.0, 0.0, 0.0))
        self.assertAlmostEqual(pad["joy"][0], 0.8025, places=4)
        self.assertAlmostEqual(pad["joy"][1], 0.1375, places=4)
        self.assertAlmostEqual(pad["joy"][2], 0.5000, places=4)

        self.assertAlmostEqual(pad["trust"][0], 0.5600, places=4)
        self.assertAlmostEqual(pad["trust"][1], -0.1750, places=4)
        self.assertAlmostEqual(pad["trust"][2], 0.4875, places=4)

        self.assertAlmostEqual(pad["fear"][0], -0.5175, places=4)
        self.assertAlmostEqual(pad["fear"][1], 0.2850, places=4)
        self.assertAlmostEqual(pad["fear"][2], -0.4200, places=4)

        self.assertAlmostEqual(pad["surprise"][0], 0.6100, places=4)
        self.assertAlmostEqual(pad["surprise"][1], 0.3925, places=4)
        self.assertAlmostEqual(pad["surprise"][2], 0.0425, places=4)

        self.assertAlmostEqual(pad["sadness"][0], -0.6500, places=4)
        self.assertAlmostEqual(pad["sadness"][1], -0.5475, places=4)
        self.assertAlmostEqual(pad["sadness"][2], -0.2900, places=4)

        self.assertAlmostEqual(pad["disgust"][0], -0.4200, places=4)
        self.assertAlmostEqual(pad["disgust"][1], 0.0000, places=4)
        self.assertAlmostEqual(pad["disgust"][2], -0.0400, places=4)

        self.assertAlmostEqual(pad["anger"][0], -0.6250, places=4)
        self.assertAlmostEqual(pad["anger"][1], 0.2325, places=4)
        self.assertAlmostEqual(pad["anger"][2], 0.0350, places=4)

        self.assertAlmostEqual(pad["anticipation"][0], 0.0650, places=4)
        self.assertAlmostEqual(pad["anticipation"][1], 0.0975, places=4)
        self.assertAlmostEqual(pad["anticipation"][2], 0.1325, places=4)

    def test_calculate_l2_distance(self):
        """Tests Euclidean distance calculation between detected and intended PAD points."""
        # Identical points -> distance 0
        p1 = (0.5, -0.2, 0.1)
        self.assertAlmostEqual(eval_module.calculate_l2_distance(p1, p1), 0.0)

        # 3-4-5 triangle along axis
        p_origin = (0.0, 0.0, 0.0)
        p_point = (1.0, 2.0, 2.0)
        # sqrt(1 + 4 + 4) = sqrt(9) = 3.0
        self.assertAlmostEqual(eval_module.calculate_l2_distance(p_point, p_origin), 3.0)

        # Distance with dict or tuple inputs
        p_dict = {"pleasure": 1.0, "arousal": 2.0, "dominance": 2.0}
        self.assertAlmostEqual(eval_module.calculate_l2_distance(p_dict, p_origin), 3.0)

    def test_calculate_summary_stats(self):
        """Verifies mean, median, min, max summary statistics computation."""
        distances = [0.1, 0.2, 0.5, 0.8, 1.4]
        stats = eval_module.calculate_summary_stats(distances)
        self.assertAlmostEqual(stats["mean"], 0.6, places=4)
        self.assertAlmostEqual(stats["median"], 0.5, places=4)
        self.assertAlmostEqual(stats["min"], 0.1, places=4)
        self.assertAlmostEqual(stats["max"], 1.4, places=4)

        # Empty list handling
        empty_stats = eval_module.calculate_summary_stats([])
        self.assertEqual(empty_stats["mean"], 0.0)
        self.assertEqual(empty_stats["median"], 0.0)
        self.assertEqual(empty_stats["min"], 0.0)
        self.assertEqual(empty_stats["max"], 0.0)

    def test_pacing_and_rtf_calculations(self):
        """Checks WPM and RTF calculations."""
        text = "This is a quick sentence of eight words."
        duration = 2.4
        gen_time = 0.6

        wpm = eval_module.calculate_wpm(text, duration)
        # 8 words in 2.4 sec -> 8 / (2.4/60) = 200 WPM
        self.assertAlmostEqual(wpm, 200.0, places=1)

        rtf = eval_module.calculate_rtf(gen_time, duration)
        # 0.6 / 2.4 = 0.25
        self.assertAlmostEqual(rtf, 0.25, places=2)

    def test_build_emotion_instruction(self):
        """Tests instruction prompt synthesis for category steering and Momo persona."""
        instruction = eval_module.build_emotion_instruction("joy", model_family="qwen")
        self.assertIn("joy", instruction.lower())

        cosy_instr = eval_module.build_emotion_instruction("sadness", model_family="cosyvoice")
        self.assertIn("sad", cosy_instr.lower())

    def test_every_plutchik_category_and_neutral_has_a_wording(self):
        """The wordings of QwenInstructions.json cover the typical points of EmotionModels.json."""
        worded = {c["name"] for c in eval_module.load_json("QwenInstructions")["categories"]}
        self.assertEqual(worded, set(eval_module.PROTOTYPE_PAD))

    def test_qwen_instruction_thresholds(self):
        """Slightly below 0.5, plain up to 0.85, very from 0.85."""
        self.assertEqual(eval_module.qwen_instruction("joy", 0.49), "Slightly joyful, happy and cheerful.")
        self.assertEqual(eval_module.qwen_instruction("joy", 0.5), "Joyful, happy and cheerful.")
        self.assertEqual(eval_module.qwen_instruction("joy", 0.84), "Joyful, happy and cheerful.")
        self.assertEqual(eval_module.qwen_instruction("joy", 0.85), "Very joyful, happy and cheerful.")

    def test_qwen_instruction_of_neutral_and_of_an_unknown_category_is_the_even_tone(self):
        for category in ("neutral", "tense", ""):
            self.assertEqual(eval_module.qwen_instruction(category, 1.0), "Neutral, even tone.")

    def test_qwen_instruction_ignores_upper_and_lower_case(self):
        self.assertEqual(eval_module.qwen_instruction("Trust", 0.83), "Calm and relaxed.")

    def test_tts_defaults_json_defines_canonical_defaults_and_wordings(self):
        """TtsDefaults.json is the single source of truth for defaults and emotion wordings (ADR 0018)."""
        defaults = eval_module.load_tts_defaults()
        self.assertEqual(defaults["model"], "Qwen3-TTS 1.7B CustomVoice")
        self.assertEqual(defaults["speaker"], "aiden")
        self.assertEqual(defaults["language"], "Auto")
        self.assertEqual(defaults["speed"], 1.0)
        self.assertEqual(defaults["temperature"], 0.3)
        self.assertIn("warm, youthful", defaults["personaPrompt"])
        self.assertAlmostEqual(defaults["slightlyBelow"], 0.5)
        self.assertAlmostEqual(defaults["veryFrom"], 0.85)

        categories = {c["name"] for c in defaults["categories"]}
        self.assertEqual(categories, set(eval_module.PROTOTYPE_PAD))
        self.assertIn("warm, youthful", eval_module.MOMO_PERSONA)

    def test_mock_synthesizer_and_eval(self):
        """Tests mock synthesis generates valid audio and expected result structure."""
        synthesizer = eval_module.MockSynthesizer()
        result = synthesizer.synthesize(
            text="Hello world test",
            category="joy",
            model_id="qwen3_0.6b_t0.3"
        )
        self.assertTrue(len(result["audio_bytes"]) > 0)
        self.assertTrue(result["ttfa"] > 0)
        self.assertTrue(result["generation_time"] > 0)
        self.assertTrue(result["duration"] > 0)

    def test_html_report_generation(self):
        """Verifies HTML report contains required elements, table headers, audio players, and links."""
        sample_results = {
            "qwen3_0.6b_t0.3": {
                "model_name": "Qwen3-TTS 0.6B CustomVoice (temp=0.3)",
                "params": "0.6B",
                "disk_size": "1.2 GB",
                "warmup_time": 0.42,
                "peak_ram_mb": 1450,
                "peak_gpu_mb": 1100,
                "stats": {"mean": 0.35, "median": 0.32, "min": 0.12, "max": 0.65},
                "items": [
                    {
                        "category": "joy",
                        "sentence_type": "set_a",
                        "text": "I love hearing about that!",
                        "audio_rel_path": "qwen3_0.6b_t0.3/joy_set_a.wav",
                        "ttfa": 0.18,
                        "generation_time": 0.85,
                        "duration": 3.2,
                        "rtf": 0.27,
                        "wpm": 150.0,
                        "intended_pad": (0.8025, 0.1375, 0.5),
                        "detected_pad": (0.75, 0.20, 0.48),
                        "l2_distance": 0.086
                    }
                ]
            }
        }

        html = eval_module.generate_html_report(sample_results)
        self.assertIn("<!DOCTYPE html>", html)
        self.assertIn("<audio controls", html)
        self.assertIn("joy_set_a.wav", html)
        self.assertIn("ADR 0005", html)
        self.assertIn("#132", html)
        self.assertIn("Qwen3-TTS 0.6B", html)
        self.assertIn("L2 Distance", html)

    def test_run_dry_run_pipeline(self):
        """Runs complete evaluation pipeline in mock/dry-run mode and verifies deliverables."""
        output_dir = Path(self.test_dir) / "tts_eval"
        models_to_test = ["qwen3_0.6b_t0.3", "cosyvoice2_0.5b"]

        summary = eval_module.run_evaluation(
            output_dir=output_dir,
            models=models_to_test,
            mock=True,
            seed=42,
            categories=["neutral", "joy", "sadness"]
        )

        self.assertIn("qwen3_0.6b_t0.3", summary)
        self.assertIn("cosyvoice2_0.5b", summary)

        # Check files were written
        index_file = output_dir / "index.html"
        self.assertTrue(index_file.exists())
        self.assertGreater(index_file.stat().st_size, 500)

        wav_file = output_dir / "qwen3_0.6b_t0.3" / "joy_set_a.wav"
        self.assertTrue(wav_file.exists())
        self.assertGreater(wav_file.stat().st_size, 100)

        zip_file = output_dir / "qwen3_0.6b_t0.3_audio.zip"
        self.assertTrue(zip_file.exists())
        self.assertGreater(zip_file.stat().st_size, 100)


if __name__ == "__main__":
    unittest.main()
