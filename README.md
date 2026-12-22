# RiseOn.Transition

## Contents

- [Overview](#overview)
- [Requirements](#requirements)
- [Installation](#installation)
- [Quick start](#quick-start)
- [Components](#components)
- [Headless asset actions](#headless-asset-actions)
- [Runtime and linking](#runtime-and-linking)
- [Change log](#change-log)
- [Development](#development)
- [License](#license)

## Overview

`com.riseon.transition` provides composable, inspector-driven transitions and runtime application through `Apply(t)`, where `t` runs from 0 to 1. Effects are mixed around a shared rest value for each member; callers supply progress and runs own their contributions and lifetime.

## Requirements

- Unity 6000.7.0f1.
- Odin Inspector installed in the project.
- `com.riseon.serialization` 5.0.0.
- `com.riseon.core` 8.0.21 and `com.riseon.core.litmotion` 4.0.0.
- LitMotion 2.0.2, UniTask 2.5.11, UGUI 2.7.0 and Mono.Cecil 1.11.6 as declared by `package.json`.

## Installation

<!-- riseon:self-install -->
"com.riseon.transition": "2.0.4"
Install from `https://github.com/riseongamestudio/Transition.git` or copy the package folder into `Packages/com.riseon.transition` with `file:com.riseon.transition`; Unity resolves the declared dependencies.
<!-- /riseon:self-install -->

Install the package through Package Manager or a Git URL. Unity resolves the declared UPM dependencies. Odin is an Asset Store dependency and must already be installed; without it the package Requirements assembly reports the missing dependency.

## Quick start

Add this component, configure its transition targets, members and modifiers in the Inspector, then call `SetProgress` with a value from 0 to 1:

```csharp
using RiseOn.Transition;
using UnityEngine;

public sealed class PanelTransition : MonoBehaviour {
    [SerializeField] private Transition transition = new();

    public void SetProgress(float progress) => transition.Apply(progress);
}
```

Use the Inspector pickers for pack-owned assets, targets, types and members.

## Components

- [Runtime](Runtime/README.md): sources, targets, branches, nodes, modifiers, rest values and run lifetimes.
- [Sources](Runtime/Sources/README.md), [Values](Runtime/Values/README.md), [Operations](Runtime/Operations/README.md) and [Modifiers](Runtime/Modifiers/README.md): value and operation contracts.
- [Editor](Editor/README.md): drawers, validation, repair and pack-owned pickers.
- `TransitionSingle` and `TransitionPriorityList`: one transition or ordered asset and inline rules.

## Headless asset actions

The Editor registers typed, preview-first actions for terminal authoring and repair:

- `transition.asset.create`: `{ "path": "Assets/.../*.asset", "targetType": "UnityEngine.CanvasGroup", "kind": "Single" }` or `"PriorityList"`.
- `transition.asset.duplicate`: `{ "source": "Packages/.../*.asset"|"Assets/.../*.asset", "path": "Assets/.../*.asset" }`.
- `transition.asset.retarget`: `{ "asset": "Assets/.../*.asset", "targetType": "UnityEngine.Transform", "allowNodeLoss": false }`.
- `transition.asset.check` and `transition.asset.save`: `{ "asset": "Assets/.../*.asset" }`.

Type names must exactly match the closed Player-compatible type list used by the Inspector. Every mutation is previewed first and binds the canonical input, graph state, dependency hashes, expected revision, and exact asset/meta footprint. Applying a stale or tampered plan fails before writing. Creates and duplicates write only under `Assets/`; package definitions are readable but cannot be retargeted or saved. Retargeting reports top-level node loss and requires a fresh preview with `allowNodeLoss: true` before dropping nodes. Save is a no-op when the selected asset is clean. Writes are flushed through Unity Undo and `SaveAssetIfDirty`, then checked by on-disk hashes; failed writes restore files and the original dirty state. These actions do not open scenes, select or ping assets, run dialogs, save unrelated dirty assets, or invent validation for inactive scene content. `check` returns the existing Transition diagnostics for the selected definition, including editor-only definitions.


Assigned and supplied fields retain both Asset and Custom sources. Pack-owned type pickers confirm data loss before writing and use one shared confirmation action. Standard Odin menus and Undo behavior remain available. Broken uses are reported by the Inspector, Check transition uses and build validation; Fix target maps exact per-owner counterparts or opens the picker.

## Runtime and linking

Build preservation and Find uses inspect every stored source, including inactive branches that the runtime may select later. User-facing validation remains active-only. Addressables content journals and descriptors are whole-record integrity checked and rejected records are rebuilt through the normal owner path.

Content built after the Player is not kept by that Player, as for Addressables' own `link.xml`. Members needed by later content must be preserved by rebuilding the Player after that content build. No warning is given.

## Change log

See [CHANGELOG.md](CHANGELOG.md).

### Migration

Version 2.0.0 changes the package, namespace and assembly identity. Read the breaking-rename and saved-data instructions in [CHANGELOG.md](CHANGELOG.md) before replacing the old package. Back up consumer assets and saves; no compatibility aliases or automatic serialized-type migration are provided.

## Development

Run the package checks from [CONTRIBUTING.md](https://github.com/riseongamestudio/Transition/blob/v2.0.0/CONTRIBUTING.md). Production uses the declared Core 8.0.0 picker APIs. The hosted test helper reflects private Core content-building members; this test-only ABI is not a supported extension API. See [Tests/README.md](Tests/README.md) for test setup and GUI requirements.

## License

See [LICENSE.md](LICENSE.md).
