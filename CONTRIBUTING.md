# Contributing to Transition

Follow the RiseOn revision rules in the pinned UPM tooling. Use Python 3.11+, run `python tools/riseon.py bootstrap`, then run the repository checks from a clean sandbox. Keep production code on public Unity/Odin/Core APIs. The SinglePickerPanel test helper reflects Core internals solely for hosted content tests. Keep this private ABI confined to tests and check compatibility when changing Core versions. GUI cases require graphics and a real window event loop in an isolated test environment.

Record behavior and migration in the Unreleased changelog. Keep released changelog facts while translating reader-facing text to English. Preserve package GUIDs and file-byte conventions. Run Unity verification in disposable projects and keep generated build output and test results outside the repository.


## Unity metadata for repository tooling

Non-`~` repository folders imported by Unity keep Unity-generated `.meta` files for the folders and their source files. Preserve existing GUIDs; never hand-write metadata. Python bytecode is disposable: run harness scripts with `python -B`, keep `__pycache__` ignored and remove it before Unity imports the checkout. Never commit a `__pycache__.meta` file.
