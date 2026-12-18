# Player linker verification

Use a new disposable Unity 6000.7.0f1 sandbox with Odin, Utility 7.0.0,
Utility.LitMotion 3.0.0, Addressables and both sealed packages in `testables`.
Inspect the historical builder's registry defaults and generated manifest before
launching Unity: align every dependency with the current packages' declarations,
verify the exact source seals, and replace old absolute output paths with paths
inside this disposable project. The builder alone does not prove current-wave
dependency closure. Prepare the fixture with explicit roots:

```text
python Tests/Player~/Editor/S3SandboxSetup.py --transitions-root <transitions-root> --serializables-root <serializables-root> --sandbox <sandbox> --seal <seal-json> --plugins <Odin-plugins-root>
```

The setup checks the exact bytes at both requested roots against the seal, exports them beside the disposable project, and writes absolute `file:` dependencies to those Local package exports. Player scenarios cover closed scenes, prefab overrides and variants, assets, Resources, Addressables, SerializeReference payloads, generic and nested types, private members, Unicode and damaged journals. The S1, B12, S4, corpus and journal counters are recorded by each driver and must have `fail=0`.

Run Player builds in batchmode on a hidden desktop. GUI picker tests require graphics and must never use the user's desktop. S6 content scenarios use the production `LinkerSceneCache.DependencyKey` helper; damaged XML, JSON, deleted, mismatch and scene records must be rejected and rebuilt.
