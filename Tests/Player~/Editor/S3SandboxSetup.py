import argparse
import subprocess
import sys
from pathlib import Path

parser = argparse.ArgumentParser(description="Build a sealed Local-package fixture host")
parser.add_argument("--transitions-root", required=True)
parser.add_argument("--serializables-root", required=True)
parser.add_argument("--sandbox", required=True)
parser.add_argument("--seal", required=True)
parser.add_argument("--plugins", required=True)
args = parser.parse_args()
repo = Path(args.transitions_root).resolve()
# Both roots are explicit and are forwarded to the shared builder.  The
# builder recomputes and checks the seal from these exact roots before export.
if not Path(args.serializables_root).resolve().is_dir():
    raise SystemExit("Serializables root does not exist")
subprocess.run([sys.executable, str(repo / "tools/sandbox_host.py"), "--seal", args.seal,
                "--sandbox", args.sandbox, "--plugins", args.plugins, "--fixture",
                "--transitions-root", args.transitions_root,
                "--serializables-root", args.serializables_root], check=True)
