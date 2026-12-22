# Package tests

Enable `com.riseon.transition` and `com.riseon.serialization` in the host manifest's
`testables` list and reference both packages by `file:` while developing. Use
Unity 6000.7.0f1 for the fixture setup, `com.riseon.core`,
`com.riseon.core.litmotion` and the other dependencies in `package.json`.
Check compatibility with the supported Editor versions declared by `package.json`.
Run each package's EditMode and PlayMode suite separately with the official
Unity gate in disposable projects. Retain the exact package-tree seal, Unity
version, XML results, process exit and cleanup receipt for each run.
EditMode GUI tests need an Editor with graphics and a real window event loop.
Hosted picker input waits for a row inside both its owned host and public panel hit area, then sends one complete press/release. The test retains the row with KeepOpen; it does not prove native dropdown close timing. Closed pickers fail before waiting. Captured requests prove callbacks and scheduling, not native selectors or modal dialogs.

SinglePickerPanel reflects the Core content-building implementation for hosted tests. Check CreateGUI, reparenting, focus and rendered pixels in a graphics-capable host. Callback tests exercise request routing and scheduling separately from native selector and modal-dialog behavior. Capture slots reject overlapping owners and must be released through EditorResourcesAttribute on failure as well as success. Synthetic drag fixtures restore prior drag state through an idempotent resource scope. Select GUI cases only in a graphics-capable host with a real window event loop.

## Fixture project contract

Most tests create their own objects and assets. Tests marked
`RequiresFixtureProject` also exercise the actual Player assembly graph. Their
`RiseOn.Transition.TestFixtures` assembly must ship in a Player. A plain package
test host correctly treats this assembly as a test assembly, so these tests are
Inconclusive with a message naming the missing setup and this document.

Use the shared `tools/sandbox_host.py` builder with explicit source roots and a sealed export.
It installs `Tests/Fixtures~` under the disposable project's Assets directory. In a
fixture host it removes the fixture copy's test constraint so it participates in the
Player graph; in a plain host that copy remains a test assembly. The source package
and its sealed export stay byte-identical. Capture tooling is installed from
`Tests/Player~/Capture` outside the package under test. `SkinMarkerTests` sits beside that tooling because it tests it. No old project template is copied.

`ReleaseRootTests.TargetPickerUsesActualPlayerMembershipInBothDirections` needs
the two templates under `Player~/Membership`: `RuntimeChoice.Editor` is a runtime
assembly, while `System.ReviewTools` has `includePlatforms: ["Editor"]`. The setup
script installs them under `Assets/AssemblyMembership` and renames their
`.asmdef.template` files to `.asmdef`. Their names deliberately contradict the
old assembly-name heuristic.

The guarded tests are:

ReviewRound6Tests.ForeignUseDetectionFollowsThePlayerGraphAndRuntimeContract
requires the runtime fixture only for its build-scanner cases; its Inspector/runtime
cases also run in the plain host. The stored-source Find uses regression also
requires the runtime fixture because it scans a fixture component in a prefab.

- LinkerIntegrationTests: shared-asset assembly warnings and missing-member warnings.
- ReleaseRootTests: independent prefab roots, merged overrides and assembly membership.
- ReviewRound2Tests: render pipeline and global settings roots.
- ReviewRound5Tests.FindUsesIncludesAConsumerPackagePrefabReadByTheScanner: register
  an empty local `com.example.transitions.fix6` package with a package.json
  naming that package. The test creates and removes its consumer prefab there, proving
  that discovery and the scanner accept a vendor-independent package root.
- S4LinkerTests: collection of Player objects, reference routes, and payload graphs.
- TransitionAssetTests: payload linking, active-use build validation, closed-scene
  scanning, missing assets, prefab variants, and target type discovery.

The linker integration build tests and the S4 payload graph test also need
`Tests/Player~/Editor/S1AddressablesSetup.cs` installed under `Assets/Editor`.
Install the Player fixture scripts from `Tests/Player~` as described in that
folder's README, invoke its setup, and build the fixture Addressables content
before the integration suite. Set `S1_WORK_DIRECTORY` to a writable directory
inside the disposable project for build output. Without this override, tests
create `Temp/TransitionsFixtureTests` in the current host project. `LinkerIntegrationTests.Prepare`
uses the same shared guard before creating any assets. Missing concrete payload
assemblies and `S4Fixtures.cs` also use that guard at their lookup sites.

The deliberately expensive cost measurement runs only with `S1_RUN_COST=1`.
When enabled, it uses the same Player-fixture guard before creating its corpus.
Its timing is informational. It asserts that every scanned root reuses the same
Player assembly graph, so rebuilding that graph per root fails independently of load.
The native Inspector dialog probe is driven by the GUI harness outside
`-runTests`, because Unity's test runner suppresses native modal dialogs.

Create fresh fixture and plain projects with the shared builder; never reuse an old
release project. The plain host retains the test-only fixture assembly constraint,
while the fixture host installs the Player fixture scripts. Run the entire Transition EditMode suite in each.
The plain host must have zero failures; every setup-related skip identifies its
missing setup. The fixture project must execute the guarded tests.

All native `*_RESULT` lines use `total = equal + intendedExtra + fail + missing`
(`missing` defaults to zero). Framework identities count as corpus cases as well
as the named-type enumeration. The harness checks this equation for every line.

## Current scan and Inspector regressions

`SerializedScanCacheTests.PersistentEdgeCacheReusesSnapshotsWithoutChangingTraversalAndNewScansSeeEdits`
requires the Player fixture. It checks within-scan edge-snapshot reuse, traversal
equivalence and fresh-scan edit visibility; it does not measure elapsed time.
Run the cost corpus separately when profiling and keep its timings distinct from
functional pass/fail results.

`TransitionAssetEditorTests.PackageAssetInspectorLocksDataButItsNodeFoldoutStillOpens`
needs a graphics-capable isolated GUI harness. Inspect actual folded/expanded
pixels and hit targets as well as test results; package asset data must stay
read-only. Serialization `SerRef<T>` visibility needs the same Odin/Inspector
acceptance in the current source tree.

## Host dependencies and output paths

The builder reads RiseOn dependencies from both sealed manifests. Local exports
take precedence only when their versions match the declared requirements.
Conflicting requirements stop host creation. Check the resolved versions in
the Unity lock file before interpreting results. Use a fresh output directory
for every run and point capture output paths inside the disposable project.
