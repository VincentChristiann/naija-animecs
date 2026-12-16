"""Render every sound effect and the two music loops to WAV files for the Godot client.

    python tools/export_godot_audio.py
Output: godot/NaijaAnimecs/Assets/Audio/{sfx_<name>.wav, music_<name>.wav}
Replace any file with a real recording of the same name to override the generated one.
"""
import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
from naija_animecs import synth

OUT = os.path.join(os.path.dirname(__file__), "..", "godot", "NaijaAnimecs", "Assets", "Audio")


def main():
    os.makedirs(OUT, exist_ok=True)
    for name, pcm in synth.build_sfx().items():
        open(os.path.join(OUT, f"sfx_{name}.wav"), "wb").write(synth.wav_bytes(pcm))
    for name, pcm in synth.build_music().items():
        open(os.path.join(OUT, f"music_{name}.wav"), "wb").write(synth.wav_bytes(pcm))
    print("wrote", len(os.listdir(OUT)), "files")


if __name__ == "__main__":
    main()
