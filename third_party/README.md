# Third-party files

Third-party files used by voice casting (`src/Voice/`), kept apart from the mod's own code (standards Q12). Each folder holds the upstream licence.

- `sherpa-onnx-2.0.3/`: licence of the sherpa-onnx speech library. The library itself comes from NuGet (`org.k2fsa.sherpa.onnx` 2.0.3 and `org.k2fsa.sherpa.onnx.runtime.win-x64` 2.0.3) at build time.
- `onnxruntime/`: licence of ONNX Runtime, which ships inside the sherpa-onnx native runtime package.
- `zipformer-small-en-2023-06-26/`: the speech model, unchanged except for file names (`encoder-epoch-99-avg-1.int8.onnx` -> `encoder.int8.onnx`, same for decoder and joiner). From `sherpa-onnx-zipformer-small-en-2023-06-26.tar.bz2` on the sherpa-onnx `asr-models` release.

## SHA-256

```
3a6ac78a31cc2c60ca8c1e2e2f43c878fbbcaf051ada4900e0a42ef8ba53d375  zipformer-small-en-2023-06-26/encoder.int8.onnx
f462ab9189ba6f9b2658774e6bf3d651913de54a3833655dc5e093e2f5e4c2b6  zipformer-small-en-2023-06-26/decoder.int8.onnx
6b183b6ec656e4d3ca6b86d0aeca992dac14df80aae6b416d7c068d0ff2bd4d7  zipformer-small-en-2023-06-26/joiner.int8.onnx
49e3c2646595fd907228b3c6787069658f67b17377c60aeb8619c4551b2316fb  zipformer-small-en-2023-06-26/tokens.txt
5ae96a3ac313ca0d1243f7477baffef1bc85b186b3d639fe292d477e14d624c4  sherpa-onnx.dll (NuGet lib/net10.0)
7e68a48e07aec932f19193e9a6e11edf3b7de6ee80b5275c61ae2e1a59df99f6  sherpa-onnx-c-api.dll (NuGet runtimes/win-x64/native)
7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25  onnxruntime.dll (NuGet runtimes/win-x64/native)
```
