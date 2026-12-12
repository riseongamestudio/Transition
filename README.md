# RiseOn.Transitions

## Contents

- [Overview](#overview)
- [Requirements](#requirements)
- [Installation](#installation)
- [Quick start](#quick-start)
- [Components](#components)
- [Runtime and linking](#runtime-and-linking)
- [Change log](#change-log)
- [Development](#development)
- [License](#license)

## Overview

`com.riseon.transitions` provides composable, inspector-driven transitions and runtime application through `Apply(t)`, where `t` runs from 0 to 1. Effects are mixed around a shared rest value for each member; callers supply progress and runs own their contributions and lifetime.

## Requirements

- Unity 6000.3.
- Odin Inspector installed in the project.
- `com.riseon.serializables` 3.0.2.
- `com.riseon.utils` 6.1.3 and `com.riseon.utils.litmotion` 2.0.1.
- LitMotion 2.0.2, UniTask 2.5.11, UGUI 2.0.0 and Mono.Cecil 1.11.6 as declared by `package.json`.

## Installation

<!-- riseon:self-install -->
"com.riseon.transitions": "1.1.0"
Install from `https://github.com/riseongamestudio/Transitions.git` or copy the package folder into `Packages/com.riseon.transitions` with `file:com.riseon.transitions`; Unity resolves the declared dependencies.
<!-- /riseon:self-install -->

Install the package through Package Manager or a Git URL. Unity resolves the declared UPM dependencies. Odin is an Asset Store dependency and must already be installed; without it the package Requirements assembly reports the missing dependency.

## Quick start

Add this component, configure its transition targets, members and modifiers in the Inspector, then call `SetProgress` with a value from 0 to 1:

```csharp
using RiseOn.Transitions;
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

Assigned and supplied fields retain both Asset and Custom sources. Pack-owned type pickers confirm data loss before writing and use one shared confirmation action. Standard Odin menus and Undo behavior remain available. Broken uses are reported by the Inspector, Check transition uses and build validation; Fix target maps exact per-owner counterparts or opens the picker.

## Runtime and linking

Build preservation and Find uses inspect every stored source, including inactive branches that the runtime may select later. User-facing validation remains active-only. Addressables content journals and descriptors are whole-record integrity checked and rejected records are rebuilt through the normal owner path.

Content built after the Player is not kept by that Player, as for Addressables' own `link.xml`. Members needed by later content must be preserved by rebuilding the Player after that content build. No warning is given.

## Change log

See [CHANGELOG.md](CHANGELOG.md).

## Development

Run the package checks from `CONTRIBUTING.md`. Tests use public Unity, Odin and Utils APIs; no reflection accesses Unity, Odin or Utils internals.

## License

See [LICENSE.md](LICENSE.md).
