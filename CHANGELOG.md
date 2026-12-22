# Changelog

## [2.1.0] - 2026-12-23

- Applying a NaN or infinite progress throws `ArgumentException`.

## Unreleased

- Consolidate documentation in English and remove the duplicate Vietnamese guide and its links.

## [2.0.4] - 2026-12-20

### Added

- Add typed headless `transition.asset.create`, `duplicate`, `retarget`, `check`, and `save` actions backed by the official Transition authoring APIs.
- Add preview-bound revision, graph/dependency, file-footprint and disk-readback protection, explicit node-loss consent, package read-only enforcement, no-op handling, and rollback of files and dirty authoring state.
- Add standalone Editor coverage for Single/Priority List creation, detached duplication, retargeting, validation, stale-plan rejection, package protection, unrelated-dirty preservation, and write-failure recovery.

### Changed

- Pin `com.riseon.core` 8.0.21 for the Unity 6000.7 package.

## [2.0.3] - 2026-12-20

### Changed

- Remove pre-Unity 6000.7 object ID aliases; Editor linker and player graph tracking use EntityId directly.

## [2.0.2] - 2026-12-19

- Release the Unity 6000.7 Odin Inspector 4.1 update under `ODIN_INSPECTOR_4_1`.

## [2.0.0] - 2026-12-17

- **Breaking:** Unity 6000.7.0f1 is now the minimum supported Editor version.

### Fixed

- Keep node foldouts and reference-field labels usable in read-only package assets without enabling edits to their stored data.
- Preserve the current target and fixture types when inspecting or validating transition uses.
- Reuse serialized object-edge snapshots within one scan while fresh scans observe edits; scalar array contents remain pruned from reference traversal.
- Skip parent-property resolution for serialized member names that cannot select a transition source, preserving active custom/asset/target and priority-item selection.

### Tests and tooling

- Restore prior drag references, paths, visual mode and active control in all four synthetic drag fixtures, including abandoned-iterator cleanup; preserve generic drag data by avoiding PrepareStartDrag.
- Restore interrupted capture theme markers through an isolated store contract, including missing and corrupt markers, without tests writing shared Editor preferences.
- Reuse one hosted picker content tree across member-layout mutations and one Inspector host for independent selection trees. Closed picker input fails before waiting.
- Exercise target, asset and type requests and cancellation callbacks through scoped, exclusive test transports; cancelled type changes preserve each owner's stored payload. Test hooks are compiled only with UNITY_INCLUDE_TESTS; default Core picker, native object-field and confirmation routes are preserved.
- Validate sealed host dependency versions, local exports and conflicting requirements before creating test projects.

### Breaking rename

- Replace `com.riseon.transition` with `com.riseon.transition` 2.0.0 and
  `com.riseon.serialization` with `com.riseon.serialization` 5.0.0 in package
  manifests, dependency declarations, scoped-registry scopes where specific, and
  `testables`. Remove the old packages; do not install both identities together.
- Update Git URLs from `riseongamestudio/Transitions` to
  `riseongamestudio/Transition` and from `riseongamestudio/Serializables` to
  `riseongamestudio/Serialization`, including manifest Git URLs and CI scripts.
- Change namespace prefixes `RiseOn.Transition` to `RiseOn.Transition` and
  `RiseOn.Serialization` to `RiseOn.Serialization` in source, reflection strings,
  custom operation code and generated-source consumers. Rename every matching
  assembly reference, including `.Editor`, `.Requirements`, `.Addressables.Editor`,
  `.Tests`, `.PlayMode.Tests`, `.TestFixtures`, `.NoPackFixtures` and
  `.Addressables.Tests` suffixes where referenced. Update `InternalsVisibleTo`,
  `.asmref`, linker XML and tooling paths too. Keep GUID-based references intact.
- Replace `TRANSITIONS_SUPPORT_ADDRESSABLES` with `TRANSITION_SUPPORT_ADDRESSABLES`
  and `SERIALIZABLES_SUPPORT_NEWTONSOFT` with `SERIALIZATION_SUPPORT_NEWTONSOFT`.
  Rename any pack-prefixed source-audit symbols in custom harnesses. Dependency
  symbols such as `ODIN_INSPECTOR_4_1` are unchanged.

### Saved consumer data: required actions

Back up consumer data and close Unity before making the following edits. This
release provides no automatic migration or compatibility types. Do not open and
resave assets with unresolved managed references before updating their identities.

- In text-serialized scenes, prefabs, ScriptableObjects, presets and overrides,
  update managed-reference YAML `type: {class: ..., ns: ..., asm: ...}` values:
  `ns: RiseOn.Transition` -> `ns: RiseOn.Transition` and
  `asm: RiseOn.Transition` -> `asm: RiseOn.Transition`; make the corresponding
  `RiseOn.Serialization` -> `RiseOn.Serialization` edits. Preserve namespace/assembly
  suffixes and `class`, `rid`, `fileID` and GUID values. Update qualified identities
  nested in a generic `class` value too. Change `m_EditorClassIdentifier` values
  containing either old assembly/namespace prefix, retaining Unity's separators.
  Binary-serialized assets must first be exported to editable text using the old
  release, or recreated under the new release. Merely changing `using` statements
  cannot restore managed references.
- Update every `SerType` identity that refers to either pack: `namespaceName`
  prefixes and `assemblyName` values, and embedded qualified type identities in
  `localName`. For constructed types, also update the escaped JSON in `typeShape`:
  each `Nodes[].Definition` namespace prefix and `Nodes[].Assembly` value. Apply
  both rename pairs to nested generic arguments, array/pointer/by-ref elements and
  generic definitions. Preserve all shape indexes, ranks and other fields. A
  partially changed canonical identity remains missing. Unrelated consumer and
  framework types need no rename. Check prefab variants and scene overrides too.
- Update external saves or Newtonsoft `$type`/assembly-qualified strings that name
  either old pack, including nested generic identities. The wrappers do not
  rewrite saved JSON or custom binary save formats. Re-export or recreate binary
  saves using the application's own save pipeline.
  For default .NET DataContract XML identities, change any namespace URI prefix
  `http://schemas.datacontract.org/2004/07/RiseOn.Transition` to
  `http://schemas.datacontract.org/2004/07/RiseOn.Transition` and
  `http://schemas.datacontract.org/2004/07/RiseOn.Serialization` to
  `http://schemas.datacontract.org/2004/07/RiseOn.Serialization`, retaining suffixes.
- Rebuild Addressables using **Addressables Groups > Build > New Build** after
  updating source assets, then rebuild the Player with a clean build cache. Replace
  deployed catalogs/bundles as a matching set with the new Player. The linker
  descriptor changes from `<Addressables.BuildPath>/AddressablesLink/transitions.xml`
  to `.../transition.xml`; its companion JSON path changes with it. Old
  `Library/RiseOn.Transition/Scenes`, `ContentScenes` journals and `link.xml`,
  `RiseOn.Transition/Scenes/v10/...` build-cache keys, and
  `Temp/RiseOn.Transition/LinkerInputs` are superseded by `RiseOn.Transition` paths
  and keys. Rebuild these artifacts; do not copy old journals into the new paths.
  The pack assigns no fixed public Addressables keys or labels. Consumer keys or
  labels containing an old pack name change only if the consumer chooses to rename
  them; update matching loaders and external catalogs together.
- Unbound preview selections use the new SessionState prefix
  `RiseOn.Transition.UnboundPreview/` instead of
  `RiseOn.Transition.UnboundPreview/`; reselect preview targets. No global
  EditorPrefs or ProjectSettings key/page is introduced or transferred.
- Menus move from `RiseOn/Transitions/...` to `RiseOn/Transition/...`; new Inspector
  assets use `Assets/Transition` instead of `Assets/Transitions`. Existing assets
  can remain at their current paths. If moving them, move their `.meta` files too
  and update any consumer path-based loads. Default asset names `Transition Single`
  and `Transition Priority List` do not change. Internal Odin context keys become
  `Transition.Add`/`Transition.Drop`; reopen Inspectors after compilation.
- Recompile custom operation assemblies and discard stale generated registries.
  Replace explicit analyzer DLL paths with
  `RiseOn.Transition.Generators.dll`. `OperationRegistry.g.cs` remains the generated
  hint name; its namespace and assembly marker use `RiseOn.Transition`. Diagnostics
  `RTR001`–`RTR004` keep their IDs; update category-based suppressions from
  `RiseOn.Transition` to `RiseOn.Transition`.

### Dependencies

Requires Core 8.0.0, Core.LitMotion 4.0.0 and Serialization 5.0.0. See `package.json` for the complete dependency versions.

### Utility family and class names

- Replace `com.riseon.core` with `com.riseon.core` 8.0.0; replace namespace/assembly prefix `RiseOn.Core` with `RiseOn.Core`, preserving suffixes. Remove obsolete `RISEON_UTILS_TOOLS` and `RISEON_UTILITY_TOOLS` defines; current Core Editor tools do not require either define. Remove old Utils packages; never install both families together.
- Replace `com.riseon.core.litmotion` with `com.riseon.core.litmotion` 4.0.0.
- The Serialization/Transition wrapper and transition class-local names are unchanged. In source, generic serialized identities and consumer serializer metadata, replace these exact Utility class names and preserve their namespace suffixes:
  - `AssetFindUtils` -> `AssetFindUtility`.
  - `ChoiceFieldUtils` -> `ChoiceFieldUtility`.
  - `CollectionUtils` -> `CollectionUtility`.
  - `ColorUtils` -> `ColorUtility`.
  - `GizmoUtils` -> `GizmoUtility`.
  - `HandleUtils` -> `HandleUtility`.
  - `HelpBoxUtils` -> `HelpBoxUtility`.
  - `HoverUtils` -> `HoverUtility`.
  - `ImageUtils` -> `ImageUtility`.
  - `InspectorPropertyUtils` -> `InspectorPropertyUtility`.
  - `LogUtils` -> `LogUtility`.
  - `MathUtils` -> `MathUtility`.
  - `ObjectUtils` -> `ObjectUtility`.
  - `PixelUtils` -> `PixelUtility`.
  - `PlatformFieldUtils` -> `PlatformFieldUtility`.
  - `PolygonUtils` -> `PolygonUtility`.
  - `PrefabUtils` -> `PrefabUtility`.
  - `RandomUtils` -> `RandomUtility`.
  - `RectFieldUtils` -> `RectFieldUtility`.
  - `RepaintUtils` -> `RepaintUtility`.
  - `ScriptUtils` -> `ScriptUtility`.
  - `SettingsAssetUtils` -> `SettingsAssetUtility`.
  - `SpinnerUtils` -> `SpinnerUtility`.
  - `SpriteRendererUtils` -> `SpriteRendererUtility`.
  - `StringUtils` -> `StringUtility`.
  - `StructUtils` -> `StructUtility`.
  - `TransformUtils` -> `TransformUtility`.
  - `UndoUtils` -> `UndoUtility`.
  - `UnityEventUtils` -> `UnityEventUtility`.
  - `ValueUtils` -> `ValueUtility`.
  - `VectorUtils` -> `VectorUtility`.
- Qualify Unity APIs as `UnityEngine.ColorUtility`, `UnityEditor.HandleUtility` and `UnityEditor.PrefabUtility` where those Unity APIs are intended. The renamed RiseOn helpers retain their own namespaces.

All notable changes to com.riseon.transition are documented here.

### Fixed
- Transition validation and linker discovery skip scalar array contents while preserving nested transition fields, managed-reference cycles and object-reference arrays. Large font and texture payloads no longer incur one serialized graph visit per byte.

## [1.1.0] - 2026-12-12

### Added
- Inspector pickers for transition assets, targets, types and members, with drag/drop, multi-selection and Undo.
- Runtime source switching with preservation and Find uses over every stored source.

### Changed
- Pack-owned pickers confirm lossy type changes before writing through one shared confirmation action. Standard Odin/Unity and Utils managed-reference actions retain their normal Undo behavior.
- Broken uses outside an owner are reported by the Inspector, Check transition uses, build validation and runtime; Fix target maps exact per-owner counterparts or opens the picker.
- Addressables journals and descriptors validate whole records and rebuild damaged records.

### Dependencies
- Utils 6.1.3, Utils LitMotion 2.0.1, Serializables 3.0.2, LitMotion 2.0.2, UniTask 2.5.11, Mono.Cecil 1.11.6 and UGUI 2.0.0.

## [1.0.0] - 2026-12-04

### Added

- Mix all effects simultaneously in log space around one rest value per member: `Exp(sum Log(g_i))` is applied to rest; addition alone is a sum, multiplication alone is a product, and addition with multiplication gives a symmetric result. Each node has its own clock; frame spacing does not affect the result.

- `TransitionVelocity`, `TransitionMix`, the `IAffine<V>` operation (up to four channels) and `IRotation<V>`; the Rotation modifier mixes quaternion logs along the shortest angle.

- `TransitionRest.Set` changes the shared rest and writes the mix immediately; `TryGet` reads the retained rest.

- Link on both root types: a MonoBehaviour field (an empty field has a button to assign the component containing the transition), or an API accepting CancellationToken, MonoBehaviour or GameObject. Code takes precedence over the field; ending the lifetime removes the root's contributions. A root without Link is held weakly.

- Report writes to a member outside Transitions once per slot; the mix's next write overwrites that change and the message directs users to TransitionRest.Set.

- EditMode tests for mixing, rest, lifetimes, target changes, warnings and identity keys.

### Changed

- Sources use `bool TryEvaluate(float t, T target, out V value)`; custom sources replace `Evaluate` with TryEvaluate, assign value and return true on success, report once and return false for invalid configuration; V is invariant, composite sources propagate false, the modifier contributes identity and the node is still touched.

- Addition, Multiplication, Blend and Rotation contain an implicit starting value, range and ease; sources are still read at the current t and target. Parameters interpolate toward identity using LerpUnclamped. At t >= 1 they always contribute identity. Axis maps velocity to channels and uses its child modifier's time.

- Multiple nodes on one member are valid, including nodes in different roots; the picker does not block existing members and no longer warns about duplicates.

- ITransitionNode and ITransitionTarget receive TransitionContext carrying the root that owns the contribution.

- Upgrade dependencies to `com.riseon.core` 4.0.0, `com.riseon.serialization` 2.0.1 and `com.riseon.core.litmotion` 2.0.0; retain LitMotion 2.0.2, UniTask 2.5.11 and UGUI 2.0.0.

### Fixed

- At t >= 1, `TransitionProperty.Apply` skips every modifier and uses identity, but still captures rest. Built-in modifiers, including Axis, also return identity when `Evaluate` is called directly at t >= 1; Axis does not call its child modifier. Ease validation at t = 1 (including NaN/infinity) occurs only when calling `Evaluate` directly on Addition, Multiplication, Blend or Rotation, not through `Apply`.

- Ending preview deletes only slots created during a preview Apply; slots created by runtime between samples retain their rest, contributions and owner/scope indices when preview touches them.

- Detection of writes outside the mixer selects and caches a comparison once per type: IEquatable first, then IAffine channels, IRotation Log, and finally default equality; it detects changes in low bits of long values above 2^53 and avoids boxing for custom affine/rotation structs without IEquatable.

- Replace Type displays an unselected member/path as None in the lost/removed list and disables the corresponding choice instead of throwing while constructing the window.

- Ending preview clears the session and unsubscribes events before restoring values, so a setter that ends preview again still restores the original value correctly.

- Contributions hold nodes weakly; a node referring back to its root no longer keeps an unlinked root alive. Collected nodes retain their contributions through sweep and preview restoration until the root's next Apply in the corresponding scope, Release or Link cancellation; sweep removes contributions when the root has been collected.

- A Link canceled before the first Apply is treated as an ended lifetime, removing contributions and blocking Apply until a valid replacement Link is assigned.

- Check changes outside the mixer through individual IAffine channels, avoiding boxing during repeated Apply calls with custom structs without IEquatable.

- Built-in interpolation preserves the exact start value at t = 0 and end value at t = 1 without clamping extrapolated t; Tween retains the exact To after Range when ease ends at 1.

- Quaternion Log uses a consistent sign at 180 degrees based on the first nonzero axis component, so q and -q produce the same mixed result.

- Tween documentation clarifies that values held outside Range are interpolation results at the ease endpoints; they are From/To only when ease has endpoints 0/1.

- The target picker adds namespaces or enclosing types for duplicate type names within a list; Change Type and Replace Type share labels, search and tooltips.

- Ending preview skips Unity targets destroyed before restoring contributions and mixer indices.

- A scoped Apply visits only slots belonging to that scope, including old branch targets requiring cleanup; the index uses a hash table and does not keep the scope alive.

- The target picker distinguishes components of the same type on one GameObject using suffixes (2), (3), shared by Change Type, Replace Type, search and tooltips; the first component retains its original name.

- Member qualifiers nested in generic types retain the correct arguments at every level; identity records are retained for reuse but are no longer applied contributions, so Release and sweep do not write the member when only cleaning up such a record.

- The mixer resets at SubsystemRegistration; starting sweep at BeforeSceneLoad retains state created after the reset.

- Bare-name lookup considers only public declarations on the derived class/interface when hiding base names, including all kinds of static or instance members; override handling is retained.

- Color32 Offset adds delta in byte units before half-to-even rounding and clamping to 0..255.

- The target picker distinguishes identically named siblings using indices in paths, search labels and tooltips.

- An ease that does not end at 1 causes the modifier to be skipped and contribute identity at every t until the ease is fixed; EndsAtRest and runtime logs describe this behavior correctly.

- A build fails with BuildFailedException naming the asset path and reason when a scene/prefab/asset cannot be read to generate link.xml; retain File.ReadAllText(asset).

- Ending preview does not restore contributions from roots released or unlinked during preview; the member receives the remaining mix around rest.

- Apply after reporting a configuration error does not rebuild the log string and allocates nothing after warmup.

- The add picker adds an empty slot when None is selected; canceling the picker adds nothing.

- Find presets through Utils' AssetFindUtility cache, refreshed on projectChanged.

- The mixer propagates the outermost call's original exception after draining the queue; errors from reentrant calls are recorded with Debug.LogException and the queue continues.

- Reentrant Apply, Release and rest changes execute sequentially through a queue, retaining later results and removing all contributions when a token is canceled during Apply.

- Preview retains the set of applied slots throughout the session; changing a branch target restores the old target to rest.

- Offset uses the rest of rotation, scale and sizeDelta that currently have contributions to measure child bounds.

- Affine Log/Exp divides before multiplying to avoid intermediate overflow with large double values.

- A missing required reference reports once per node/modifier and contributes identity.

- Changing target type retains custom nodes that remain compatible through variance; incompatible nodes are listed by type name and null slots remain unchanged.

- Duplicate member labels retain distinguishing qualifiers; tooltips and search carry the full name.

- Preview guidance distinguishes an existing rest from the member value saved for restoration.

- Identify contributions by (root, node); generation sweep after Apply uses the correct object scope, retains identity contributions and reconciles deletion/reference replacement/Undo without affecting other roots.

- Integer interpolation uses decimal, preserving equal endpoints, adjacent values outside ±2^53 and values near long limits; round to the nearest even integer and clamp extrapolation before casting.

- Mixing computes delta directly from rest and writes through `IAffine.Offset` instead of `Write`. Integer channels add rounded delta to the original integer rest and then clamp to the type's range, preserving small additions even when long rest lies outside ±2^53; white Color32 remains identity.

- OutOfParent Offset measures child bounds at rest in parent space, including scale and rotation; Retiming uses Odin's MinValue.

- Foldouts support Alt+click; headers share width and use ellipsis and tooltips; narrow the Editor API, use nameof for Link and static local functions, and rebuild the generator with Unity's Roslyn.

- README describes only the current state; the manifest retains 0.2.1 so the release script can set the version.

- Token cancellation on a background thread is cleaned up on the main thread; canceled roots accept no new contributions until a valid Link is assigned. Release and sweep isolate setter errors per slot.

- Preview retains and restores rest and contributions from roots not released, deleting only slots it created; closing the Inspector, changing selection or disposing the Odin tree also ends preview.

- Affine channels and mixing use double to preserve integer precision; long interpolation does not overflow subtraction and preserves both endpoints. Diagonal Offset preserves the angle on nonsquare rectangles.

- Branches do not construct generics while reading and skip boxed struct targets; interface IDs distinguish namespaces. Bound targets report clearly when given ordinary C# objects. A null Curve reports once and returns false so the modifier contributes identity.

- Correct messages for writes outside the mixer, picker titles and preset/Undo documentation.

- Hide the generic Replace Type action on nodes so replacing a node cannot bypass contribution removal.

- Changing a target object or branch target, deleting a node or replacing a preset: old contributions are swept after the root's Apply; without Apply there is no sweep.

- Retain member identity by setter: interface properties share mixing with their implementation class; `new` properties remain separate. Ordinary C# objects are still held weakly and use open delegates.

### Removed

- Override and Chain modifiers; use multiple nodes participating in mixing.

- Custom Rest, IRestHolder and the Capture button; change shared rest through TransitionRest.Set.

- TransitionRestHub is replaced by TransitionMixer.

### Upgrading from 0.2.x

Scene/prefab/asset data must be edited in the **project using the package**. Rename the correct YAML keys according to their containing types, and prefab override `propertyPath` values too (including nested paths); do not globally rename every `source` key. The package does not use `FormerlySerializedAs` and does not automatically migrate data or restore managed references of removed types. Also update project-saved presets before reusing them.

- `AdditionModifier<T, V>` and `MultiplicationModifier<T, V>`: rename `source` to `from`. Add `range` (Vector2, default 0..1) and `ease` (EaseExt, default OutCubic). `from` is the implicit starting offset/factor: Addition takes it to 0 and Multiplication to 1 according to range/ease; the source is still read at the original t. Merely renaming a source that already tweens would attenuate it again, so its timing configuration must also be migrated. For an old Addition source `Tween(from = A, to = 0)` or Multiplication source `Tween(from = A, to = 1)`, use source `A` as modifier.`from`, move `Tween.range` and `Tween.ease` to modifier.`range/ease`, and remove that Tween wrapper when its endpoint is a fixed identity. For example, an Addition Tween from 100 to 0 over 0.2..0.8, Linear becomes `from = 100`, `range = (0.2, 0.8)`, `ease = Linear`. If `Retiming.source` wraps a full-range Linear Tween from constant A to identity, and Retiming runs only once (`repeat = 1`, `mirror = false`, `reverse = false`), move A to `from`, move `Retiming.range/ease` to the modifier, and remove both wrappers. Retiming with repeat/reverse/mirror, multiple nested ease/range settings or a source depending on retimed t cannot map completely to one range/ease: rebuild the effect or write a custom modifier; do not simply extract the child source. Tween/Retiming's own keys remain unchanged.

- `BlendModifier<T, V>`: rename `source` to `to`; `weight` is an implicit starting **float**, no longer `ITransitionSource<T, float>`. Add `range/ease` as above so weight decreases to 0. An old weight source cannot be retained as a scalar: rebuild the effect with the new weight, range/ease or a custom modifier; remove the old weight managed reference from the data.

- `ChainModifier.modifiers` and `OverrideModifier.source`, together with these two modifier types, are removed. Rebuild using multiple nodes on the same member participating in mixing; sequential Chain is not equivalent to simultaneous mixing, so check the result again. To pull toward a value, use Blend with suitable `to` and weight; to change the resting state, use `TransitionRest.Set` instead of Override.

- `TransitionProperty<T, V>.customRest` and `rest` are removed together with the `CustomRest/Rest` API, `IRestHolder` and the Capture button. Move intentional rest values to a `TransitionRest.Set(target, x => x.Member, value)` call during initialization; remove the two old keys and corresponding overrides. Nodes on the same member share one rest. `TransitionRestHub` is replaced by the mixer; do not keep a separate rest for each node.

- `Transition` and `TransitionUnboundTarget<T>` have a new `link` key, a MonoBehaviour managing lifetime. Assign the Link field or call `Link(token/component/gameObject)` to remove contributions when the owner is destroyed; the Link API takes precedence over the field. An empty field retains contributions until Apply(1) removes them or the root is collected; Link manages lifetime and does not set rest.

- Custom modifiers change `V Apply(V input, float t, T target)` to `TransitionVelocity Evaluate(float t, T target)`: compute only relative changes through `TransitionMix.Affine/Rotation`, without writing the target; at t >= 1 the pack does not call the modifier and uses identity. Custom nodes receive `Apply(T target, float t, TransitionContext context)` and custom targets receive `Apply(float t, TransitionContext context)`. Pass the root's context unchanged to child nodes; do not create a default context or a new root because the context identifies the contribution owner and Apply scope. Both public roots still use Apply as before.

- Custom affine operations use `V Offset(V value, int channel, double delta)` instead of `Write`: add delta to the correct channel and retain the others; integer channels round delta to the nearest even integer, then add with clamping to the type's range, avoiding conversion of long rest to double.

## [0.2.1] - 2026-11-20

### Changed

- Require Unity 6000.7.0f1, the version used for development: `package.json` declares `unity`, so Package Manager does not install the pack into older Unity projects.

- Upgrade RiseOn dependencies to versions released together: `com.riseon.serialization` 1.0.5, `com.riseon.core` 1.0.18 and `com.riseon.core.litmotion` 1.0.1.

## [0.2.0] - 2026-11-20

### Changed

- The Inspector follows RiseOn packs' shared UI standard (Utils 1.0.15). The `Transition` frame and unbound target are collapsible rounded items like a settings page: field name on the header, preview bar in the value column, and + at the header's end. Target and node rows touch the border and alternate stripes; the innermost row under the mouse highlights. Handles, + and X buttons draw Utils icons centered at every display scale; the handle and X are symmetric square cells at the row's ends. Error boxes use `HelpBoxUtility`.

- Require `com.riseon.core` 1.0.15.

### Fixed

- Two transitions writing identically named members on one object no longer share rest values and write paths: `A.Value` and derived class `B`'s `new Value` now each write their own member. Overrides and interface properties still count as the same member as their target.

- Member names follow C# rules: `Value` on a type with two declaring parent interfaces is ambiguous and must be chosen explicitly. **Add Property** lists both as `IA.Value` and `IB.Value`, including at each branch step; code uses casts such as `x => ((IA)x).Value`, including properties hidden by `new`.

- **Add Property** uses one list ordered by name, without folders for declaring types. Branch rows have folder-like arrows to distinguish them from identically named property rows.

- Writing properties on ordinary C# classes no longer allocates: use a delegate accepting the object on each call instead of reflection, while still holding the object weakly.

## [0.1.0] - 2026-11-03

### Added

- `Transition` → `TransitionTarget<T>` → `ITransitionNode<T>`: a transition is a list of targets, each holding an object of type `T` and nodes: `TransitionProperty<T, V>` writes a public property of `T` with one rest value and one modifier; `TransitionBranch<T, U>` follows one or more properties of `T` to an object of type `U` and then runs its nodes. `Apply(t)` is a pure function of `t`. Construct through code with `Add(object)`, `Add(x => x.member, modifier)` and `Branch(x => x.a.b)`.

- `TransitionUnboundTarget<T>`: a target's nodes without retaining an object, applied to the object passed to `Apply(object, t)`, such as every element covered by a page. Boxed structs are logged and skipped.

- Rest values per object: the member value before any transition's first write, one value per (object, member) pair, retained until the object is destroyed; a UniTask loop on the main thread cleans destroyed objects, one per frame; ordinary C# classes are held weakly and removed when collected by GC. Alternatively, enter values manually (*Custom Rest*).

- `ITransitionModifier<in T, V>` and the `Override`, `Addition`, `Multiplication`, `Blend`, `Chain` and `Axis` modifiers.

- `ITransitionSource<in T, out V>` and the `Constant`, `Tween`, `Curve`, `Offset`, `Parent Size`, `Self Size`, `Sum`, `Product`, `Retiming`, `Axis` and `Vector` sources.

- Operations `IAddition<V>`, `IMultiplication<V>`, `IInterpolation<V>`, obtained through `Operation<T>.Instance`, are available for numbers, vectors, colors, rects, bounds and quaternions. When an assembly references another assembly, its implementation wins.

- A code generator registers every operation implementation class in each assembly, and analyzers RTR001–RTR004. Source is in `Generators~`.

- `RequiresOperationAttribute`: a block declares the operations it needs, and its picker entry is grayed out when they are missing.

- `ValueAxes`: axes for `Vector2/3/4`, `Vector2Int/3Int`, `Color` and `Rect`, with registration for additional structs.

- Inspector: a transition is a frame named after its field; targets and properties are pack-owned lists (reorder by dragging, remove, no redundant header); add targets by dropping an object or pressing + and choosing a GameObject and type; target rows contain name and object fields and a + button to add properties from `T`'s members; modifier and source fields are single rows with short block names; *Change Type*, warnings for missing or duplicate members, hold-to-preview (release or interruption restores every member's original value), and `TransitionPreset` and `TransitionTargetPreset` in Odin's context menu; single-field blocks and custom ease fit into a split row; target *Replace Type* offers only types compatible with every node and retains them, replacing the generic *Replace Type*. The node picker adds properties or multilevel branches; *Capture* fills rest values from the object; the unbound target field has a preview object field remembered for the Editor session; saving a file ends preview first. None targets and properties use Odin reference fields; lists nested within targets have narrow indentation and remove buttons aligned with the target's remove button; the GameObject picker shows GameObject and component icons.

- Built-in presets in `Presets/`: Fade, Graphic Fade, Pop, Zoom In, Slide In from four directions, Rise In, Drop In, and Popup, Popup Rise, Popup Drop, Page and Toast transitions.

- link.xml is generated during builds for members and branch paths constructed in the Inspector, and for `System.Type.GetType`, whose removal by IL2CPP High breaks generic `[SerializeReference]`.

- Easing uses `EaseExt` from `com.riseon.core.litmotion`; directions use `DirectionExt` from `com.riseon.core`.

- Invalid configuration (empty target, missing member, missing operation, etc.) logs an error once and skips that part without throwing an exception.
