# Validation

## Baseline

The source was authored against God 0.14.2, Unity 6000.3.24f1, Odin Inspector 4.0.2.4 and Quantum Console 2.6.7 installed in the integration project. Licensed dependencies remain external. No Unity or player validation is implied by this source baseline.

## Repeatable checks

Install this repository as a package in a disposable Unity 6000.3 project with God and the licensed dependencies. Add com.geurts.gameforge.saveload to the consuming manifest's testables array. Run the Geurts.GameForge.SaveLoad.Tests.SaveLoadStarterTests Edit Mode fixture.

Expected results:

- Package identity/version match God registration, the only required Geurts dependency is God 0.14.2, and the brick/menu/preservation declarations are discoverable.
- Registration waits for God, starts after God is registered, stops when God is removed and starts again. Registration creates no settings files or scene objects.
- The primary menu shows Starter package and explicitly says the planned functionality is not implemented. Opening it preserves scene arrangement, dirty state, scene objects and this brick's saved settings bytes.

Inspect the real menu at normal and narrow docked sizes, in light/dark host skins and normal/high display scaling where available. Verify scrolling, long labels, keyboard focus, hover/pressed states, both real actions and reopening while disabled. Preserve representative screenshots; report unavailable environments. There are no busy, success, destructive or configuration states in this informational window.

## Evidence

Source/static review is recorded by the implementation session. Unity compilation, Editor test results, native rendered layout and player/IL2CPP validation must be reported separately by the release validation session. Tests that pass in the Editor do not certify a player backend.

## Release checks - 0.1.0 (2026-09-29)

- Compiled in an isolated Unity 6000.3.24f1 project with God 0.14.2 pinned to 9c25456d31f64c8f04972da2690d7dad8a2754b7, Odin Inspector 4.0.2.4 and Quantum Console 2.6.7.
- All 12 starter Edit Mode tests passed (three per package), with zero failures or skips. The checks cover installed identity/version, dependency waiting/restart, preservation declarations, themed primary menus and unchanged scene/object/settings state.
- God's actual installed-brick menu router successfully opened all four primary windows. Normal-size layout observations were recorded for all four at 1000 by 760 Editor points.
- The Object Pooling window was visually inspected in the native dark-skin Editor at 100% display scaling. Its text and both buttons were readable. Desktop interaction was then stopped by the user; the remaining visual matrix, docked/narrow behavior, light skin and high display scaling were not verified. This is not a claim of full theme conformance.
- Player builds and IL2CPP were not validated. These starter packages provide no gameplay service.
- No packages were installed in the user's existing integration project. Publication and catalogue availability are separate from consumer installation.
