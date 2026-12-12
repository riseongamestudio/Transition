"""Build a fresh host from the sealed working-tree exports, without project templates."""
import argparse
import json
import shutil
from pathlib import Path
from export_sandbox import export, seal, verify


def sealed_sources(seal_path, transitions_root=None, serializables_root=None):
    """Resolve the exact package bytes that a caller asked this host to export.

    When explicit roots are supplied, recompute the inventory from those roots
    and require it to match the caller's seal.  The export then uses the
    recomputed seal, so a different root can never be silently ignored.
    """
    expected = json.loads(Path(seal_path).read_text(encoding="utf-8-sig"))
    if transitions_root is None and serializables_root is None:
        return expected
    if transitions_root is None or serializables_root is None:
        raise ValueError("Both --transitions-root and --serializables-root are required")
    actual = seal([transitions_root, serializables_root])
    for package, entry in expected.get("packages", {}).items():
        current = actual.get("packages", {}).get(package)
        if current is None:
            raise ValueError(f"Requested roots do not contain sealed package {package}")
        if current["files"] != entry.get("files"):
            changed = sorted(name for name in set(current["files"]) & set(entry.get("files", {}))
                             if current["files"][name] != entry["files"][name])
            raise ValueError(f"Requested root does not match seal for {package}: "
                             f"extra={sorted(set(current['files']) - set(entry.get('files', {})))}, "
                             f"missing={sorted(set(entry.get('files', {})) - set(current['files']))}, "
                             f"changed={changed}")
    return actual


def create(seal_path, sandbox, plugins, fixture, transitions_root=None, serializables_root=None):
    sandbox = Path(sandbox).resolve()
    if sandbox.exists():
        raise ValueError(f"Fresh project required: {sandbox}")
    sealed = sealed_sources(seal_path, transitions_root, serializables_root)
    local = sandbox.parent / (sandbox.name + "-packages")
    roots = {name: Path(path) for name, path in export(sealed, local).items()}
    transitions = roots["com.riseon.transitions"]
    for part in ("Assets/Editor", "ProjectSettings", "Packages", "UserSettings"):
        (sandbox / part).mkdir(parents=True, exist_ok=True)
    (sandbox / "UserSettings/Search.settings").write_text('{"indexOnEditorStartup":false}')
    (sandbox / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
    (sandbox / "ProjectSettings/EditorSettings.asset").write_text("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!159 &1\nEditorSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 13\n  m_RefreshImportMode: 0\n  m_SerializationMode: 2\n")
    defines = "ODIN_INSPECTOR;ODIN_INSPECTOR_3;ODIN_INSPECTOR_3_1;ODIN_INSPECTOR_3_2;ODIN_INSPECTOR_3_3"
    (sandbox / "ProjectSettings/ProjectSettings.asset").write_text("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!129 &1\nPlayerSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 28\n  productName: TransitionsVerification\n  companyName: RiseOn\n  scriptingDefineSymbols:\n" + "".join(f"    {target}: {defines}\n" for target in ("Standalone", "Android", "iPhone")))
    shutil.copytree(plugins, sandbox / "Assets/Plugins")
    fixture_path = sandbox / "Assets/S3Fixtures"
    shutil.copytree(transitions / "Tests/Fixtures~", fixture_path)
    if fixture:
        definition = fixture_path / "RiseOn.Transitions.TestFixtures.asmdef"
        asm = json.loads(definition.read_text(encoding="utf-8-sig"))
        asm.pop("optionalUnityReferences", None)
        asm["defineConstraints"] = ["ODIN_INSPECTOR"]
        asm["autoReferenced"] = True
        definition.write_text(json.dumps(asm, indent=2))
    shutil.copytree(transitions / "Tests/Player~/Capture", sandbox / "Assets/Capture")
    (sandbox / "Assets/Capture/Capture.asmref").write_text('{"reference":"RiseOn.Transitions.Tests"}')
    if fixture:
        player = transitions / "Tests/Player~"
        for path in player.glob("*.cs"):
            shutil.copyfile(path, sandbox / "Assets" / path.name)
        for path in (player / "Editor").glob("*.cs"):
            shutil.copyfile(path, sandbox / "Assets/Editor" / path.name)
        for source, target in (("ReviewerPayload", "S3ReviewerPayload"), ("GenericPayload", "S4GenericPayload"), ("Membership", "AssemblyMembership"), ("OddAssemblies", "S1SourceAssemblies")):
            dest = sandbox / "Assets" / target
            shutil.copytree(player / source, dest)
            for template in dest.rglob("*.template"):
                template.rename(template.with_suffix(""))
    consumer = local / "com.example.transitions.fix6"
    consumer.mkdir()
    (consumer / "package.json").write_text('{"name":"com.example.transitions.fix6","version":"1.0.0"}')
    dependencies = {name: "file:" + path.as_posix() for name, path in roots.items()}
    dependencies.update({"com.example.transitions.fix6": "file:" + consumer.as_posix(), "com.unity.test-framework": "1.6.0", "com.riseon.utils": "6.1.3", "com.unity.addressables": "2.7.6", "com.unity.nuget.newtonsoft-json": "3.2.2"})
    for module in ("imgui", "jsonserialize", "director", "animation", "audio", "assetbundle", "imageconversion", "ui", "uielements", "physics", "physics2d", "unitywebrequest", "unitywebrequestassetbundle"):
        dependencies["com.unity.modules." + module] = "1.0.0"
    manifest = {"dependencies": dependencies, "testables": list(roots), "scopedRegistries": [{"name": "RiseOn", "url": "https://upm.riseongamestudio.com", "scopes": ["com.riseon"]}, {"name": "OpenUPM", "url": "https://package.openupm.com", "scopes": ["com.cysharp", "com.annulusgames"]}]}
    (sandbox / "Packages/manifest.json").write_text(json.dumps(manifest, indent=2))
    (sandbox / "host.json").write_text(json.dumps({"seal": str(Path(seal_path).resolve()),
        "fixture": fixture, "sourceRoots": {"transitions": str(Path(transitions_root).resolve()) if transitions_root else sealed["packages"]["com.riseon.transitions"]["root"],
        "serializables": str(Path(serializables_root).resolve()) if serializables_root else sealed["packages"]["com.riseon.serializables"]["root"]},
        "packages": {k: str(v) for k, v in roots.items()}}, indent=2))
    for name, path in roots.items():
        verify(path, sealed["packages"][name]["files"])
    return sandbox


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--seal", required=True)
    parser.add_argument("--sandbox", required=True)
    parser.add_argument("--plugins", required=True)
    parser.add_argument("--fixture", action="store_true")
    parser.add_argument("--transitions-root", required=True)
    parser.add_argument("--serializables-root", required=True)
    args = parser.parse_args()
    print(create(args.seal, args.sandbox, args.plugins, args.fixture,
                 args.transitions_root, args.serializables_root))
