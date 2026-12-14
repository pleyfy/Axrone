# runtimes/

RID-specific `draco_aot` native libraries live here after a build:

```text
runtimes/
  win-x64/native/draco_aot.dll
  linux-x64/native/libdraco_aot.so
  osx-x64/native/libdraco_aot.dylib
  osx-arm64/native/libdraco_aot.dylib
  android-arm64/native/libdraco_aot.so
```

Built from `native/extern/draco-bridge` (official google/draco sources).
Binaries are produced by the `draco-native` CI job and packed from CI
artifacts — they are git-ignored here and never committed. `IsSupported`
only covers RIDs with a shipped binary; everywhere else Draco payloads are
rejected with `gltf.extension.unsupported`.
