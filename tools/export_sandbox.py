"""Seal and export working-tree package bytes for every disposable Unity host."""
import argparse
import hashlib
import json
import shutil
import subprocess
from pathlib import Path


def git(root, *args, data=None):
    return subprocess.check_output(["git", "-C", str(root), *args], input=data)


def shipping_files(root):
    """Git inventory intersected with export-ignore (including parent attributes)."""
    root = Path(root).resolve()
    names = set(git(root, "ls-files", "--cached", "--others", "--exclude-standard", "-z").decode().split("\0")) - {""}
    names = {n for n in names if (root / n).is_file()}
    ancestors = {p.as_posix() for n in names for p in (Path(n), *Path(n).parents) if p.as_posix() != "."}
    attrs = git(root, "check-attr", "-z", "--stdin", "export-ignore", data=("\0".join(sorted(ancestors)) + "\0").encode()).decode().split("\0")
    ignored = {attrs[i] for i in range(0, len(attrs) - 2, 3) if attrs[i + 2] == "set"}
    return sorted(n for n in names if not any(p.as_posix() in ignored for p in (Path(n), *Path(n).parents)))


def manifest(root, names):
    return {name: hashlib.sha256((Path(root) / name).read_bytes()).hexdigest() for name in names}


def groups(files):
    return {group: hashlib.sha256("".join(f"{name}\0{digest}\n" for name, digest in files.items()
                                         if name.split('/')[0] in parts).encode()).hexdigest()
            for group, parts in (("production", {"Runtime", "Editor"}), ("tests", {"Tests"}))}


def seal(roots):
    result = {"schema": 2, "packages": {}}
    for root in roots:
        root = Path(root).resolve()
        package = json.loads((root / "package.json").read_text(encoding="utf-8-sig"))["name"]
        files = manifest(root, shipping_files(root))
        result["packages"][package] = {"root": str(root), "files": files, **groups(files)}
    return result


def verify(root, expected, source=False):
    names = shipping_files(root) if source else sorted(p.relative_to(root).as_posix() for p in Path(root).rglob("*") if p.is_file())
    actual = manifest(root, names)
    if actual != expected:
        raise ValueError(f"Export/seal mismatch at {root}: extra={sorted(actual.keys() - expected.keys())}, "
                         f"missing={sorted(expected.keys() - actual.keys())}, "
                         f"changed={[p for p in expected.keys() & actual.keys() if expected[p] != actual[p]]}")


def export(sealed, output):
    output = Path(output).resolve()
    output.mkdir(parents=True, exist_ok=True)
    paths = {}
    for package, entry in sealed["packages"].items():
        source = Path(entry["root"])
        verify(source, entry["files"], source=True)
        dest = output / package
        if dest.exists():
            raise ValueError(f"Fresh export required: {dest}")
        for name in entry["files"]:
            path = dest / name
            path.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source / name, path)
        verify(dest, entry["files"])
        paths[package] = str(dest)
    return paths


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    create = sub.add_parser("seal")
    create.add_argument("--root", action="append", required=True)
    create.add_argument("--seal", required=True)
    for mode in ("export", "verify"):
        stage = sub.add_parser(mode)
        stage.add_argument("--seal", required=True)
        stage.add_argument("--output", required=True)
    args = parser.parse_args()
    if args.command == "seal":
        result = seal(args.root)
        Path(args.seal).write_text(json.dumps(result, indent=2), encoding="utf-8")
    else:
        sealed = json.loads(Path(args.seal).read_text(encoding="utf-8-sig"))
        if args.command == "export":
            print(json.dumps(export(sealed, args.output), indent=2))
        else:
            for package, entry in sealed["packages"].items():
                verify(Path(args.output) / package, entry["files"])
            print("EXPORT_SEAL_VERIFIED")


if __name__ == "__main__":
    main()
