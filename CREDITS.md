# Credits

- **RinVindor**: design, direction, and artwork, including the mod icon, nature and release icons, clay mask and eye-hole templates.
- Jutsu names, ranks, hand seals and numbers follow **Naruto d20 Redux v1.30** (fan tabletop rules) and, where that has no entry, **Narutopedia**. Each jutsu cites its source in a `/// Source:` comment.
- Optional support for **Japanese Architecture** by LilianaXolkiyr and its fork **Insulated Japanese Architecture** by HeroSpoompls and LilianaXolkiyr. Shinobi Arts only patches them at load time when they are installed; none of their files are included here.
- Built on **Vintage Story** by Anego Studios, and **Harmony** by Andreas Pardeike (referenced, not included).

## Voice casting (third-party software and data)

Shipped inside the mod zip under their own licences (full texts in `licences/` in the zip and in `third_party/` here). Only used by players who turn voice casting on.

| What | Version | Licence | Source |
|---|---|---|---|
| sherpa-onnx (speech recognition library: managed wrapper and native runtime for 64-bit Windows) | 2.0.3 (NuGet `org.k2fsa.sherpa.onnx`, `org.k2fsa.sherpa.onnx.runtime.win-x64`) | Apache License 2.0 | https://github.com/k2-fsa/sherpa-onnx |
| ONNX Runtime (inside the sherpa-onnx native runtime) | as shipped in sherpa-onnx 2.0.3 | MIT License | https://github.com/microsoft/onnxruntime |
| Zipformer small English speech model, int8 (`sherpa-onnx-zipformer-small-en-2023-06-26`) | 2023-06-26 | Apache License 2.0 | https://github.com/k2-fsa/sherpa-onnx/releases/tag/asr-models (trained with icefall, https://github.com/k2-fsa/icefall) |

Microphone capture uses the OpenAL Soft library and OpenTK bindings that come with Vintage Story (referenced, not included).

## Sounds and textures

This repository holds no third-party sounds. The hand-seal sound (`sounds/seal.ogg`) was generated for this mod. Every texture was made for this mod.
