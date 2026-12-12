# Contributing to Transitions

Follow the RiseOn revision rules in the pinned UPM tooling. Use Python 3.11+, run `python tools/riseon.py bootstrap`, then run the repository checks from a clean sandbox. Keep public Unity/Odin/Utils APIs only; do not add reflection over Unity, Odin or Utils internals.

Record behavior and migration in the Unreleased changelog. Keep released changelog facts while translating reader-facing text to English. Preserve package GUIDs and file-byte conventions. Unity verification runs from disposable projects under `D:/Temp` and keeps logs and receipts outside the repository.


## Unity metadata for repository tooling

Non-`~` repository folders imported by Unity keep Unity-generated `.meta` files for the folders and their source files. Preserve existing GUIDs; never hand-write metadata. Python bytecode is disposable: run harness scripts with `python -B`, keep `__pycache__` ignored and remove it before Unity imports the checkout. Never commit a `__pycache__.meta` file.
