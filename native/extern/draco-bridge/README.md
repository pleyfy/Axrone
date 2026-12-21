# draco-bridge — official google/draco for the NativeAOT importer

`NativeDracoMeshPolicy` (in `Axrone.AssetGltf.Codecs`) decodes
`KHR_draco_mesh_compression` through the `draco_aot` C++ bridge over the
**official google/draco C++ sources** — no third-party managed port. The C#
side uses `LibraryImport` (source-generated, trim/AOT-safe), verifies the
native ABI version at first use, and degrades to `NoDracoCompressionPolicy`
behaviour when the RID library is absent or ABI-incompatible.

## Layout

- `draco_aot.h` / `draco_aot_bridge.cc` — the header-only C++23 bridge
  (`draco_aot_*`): decoder and encoder contexts, a generational geometry
  store with reader leases, single-pass direct extraction (typed output
  formats, SIMD converters with scalar references), metadata queries, and a
  versioned vtable. Layouts are pinned by `static_assert`s; all size
  arithmetic is checked.
- `CMakeLists.txt` — fetches `google/draco` at the pinned tag and builds
  `draco_aot` as a shared library linked against draco statically, so the
  deployed file has no draco dependency of its own.

## Pinned version

`AXR_DRACO_TAG = 1.5.7` (CMake cache variable). This matches the
`draco3dgltf@1.5.7` WASM decoders used by the web glTF pipeline, so native
and web decode the same bitstream line. The archive is verified against a
pinned SHA-256 (`URL_HASH`), so a moved tag cannot silently change sources.

## Local build (needs a C++23 toolchain: MSVC 19.38+ / GCC 13+ / Clang 16+ with libc++, plus CMake)

```sh
cmake -S native/extern/draco-bridge -B build/draco -DCMAKE_BUILD_TYPE=Release
cmake --build build/draco --config Release --target draco_aot
# -> build/draco/draco_aot.dll | libdraco_aot.so | libdraco_aot.dylib
# (build the target explicitly: draco 1.5.7 also builds its CLI tools)
```

Stage next to the app for local runs:

```sh
# win-x64 example
mkdir -p native/packages/Axrone.AssetGltf.Codecs/runtimes/win-x64/native
cp build/draco/Release/draco_aot.dll \
   native/packages/Axrone.AssetGltf.Codecs/runtimes/win-x64/native/
```

(`runtimes/**/native/*` is git-ignored; CI packs it from build artifacts.)

Android cross build (NDK r27):

```sh
cmake -S native/extern/draco-bridge -B build/draco-android \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_TOOLCHAIN_FILE=$ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake \
  -DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-24
cmake --build build/draco-android --config Release --target draco_aot
```

## RIDs shipped by CI

`win-x64`, `linux-x64`, `osx-x64`, `osx-arm64`, `android-arm64` — the same
set `MeshoptCompressionPolicy` supports. On other RIDs `IsSupported` stays
`false` and Draco payloads are rejected with `gltf.extension.unsupported`.

## License

- Bridge code in this directory: Apache-2.0 (Axrone).
- google/draco sources (fetched at build time, never vendored): Apache-2.0,
  including its Section 3 patent grant. See `THIRD-PARTY-NOTICES.md`.
