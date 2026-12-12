# Player linker verification

Use a disposable sandbox with Odin, Utils registry 6.1.3, Addressables and this package in `testables`. Run:

```text
python Tests/Player~/Editor/S3SandboxSetup.py --transitions-root <transitions-root> --serializables-root <serializables-root> --sandbox <sandbox> --seal <seal-json> --plugins <Odin-plugins-root>
```

The setup checks the exact bytes at both requested roots against the seal, exports them beside the disposable project, and writes absolute `file:` dependencies to those Local package exports. Player scenarios cover closed scenes, prefab overrides and variants, assets, Resources, Addressables, SerializeReference payloads, generic and nested types, private members, Unicode and damaged journals. The S1, B12, S4, corpus and journal counters are recorded by each driver and must have `fail=0`.

Run Player builds in batchmode on a hidden desktop. GUI picker tests require graphics and must never use the user's desktop. S6 content scenarios use the production `LinkerSceneCache.DependencyKey` helper; damaged XML, JSON, deleted, mismatch and scene records must be rejected and rebuilt.
