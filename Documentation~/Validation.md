# Validation

## Current repeatable scope — 0.3.0

Use Unity6000.6.3f1, God0.33.1 and immutable owning Git package revisions in a separately marked disposable fixture, with licensed Odin4.0.2.4 and Quantum Console2.6.7. Keep all live consumer manifests, lockfiles, packages, project documentation and open Unity scenes/settings unchanged. Users install releases manually. Exact current source and acceptance are recorded in [Authoring validation](AuthoringValidation.md).

## Repeatable checks

Install this repository's exact Git source in the disposable Unity6000.6.3f1 fixture and add com.geurts.gameforge.saveload only to that fixture's testables. Run all Geurts.GameForge.SaveLoad.Editor.Tests in a hidden graphics-capable batch Editor. Retain native XML, raw log, exact package readback and captured process exit. Do not substitute copied package source or weaken side-effect assertions.

Expected results:

- Package identity/version match God registration, the only required Geurts dependency is God0.33.1, and the brick/menu/preservation declarations are discoverable.
- Registration waits for God, starts after God is registered, stops when God is removed and starts again. Registration creates no settings files or scene objects.
- The primary menu shows Starter package and explicitly says the planned functionality is not implemented. Opening it preserves scene arrangement, dirty state, scene objects and this brick's saved settings bytes.
- Closed boxed native sections retain Information text/icons, and reopening preserves navigation controls. Starter status remains outside owner scrolling. An independent God-owned hidden reconstruction cannot restore package actions or alter the standalone owner.

For embedding, create separate native standalone/God owners only in the fixture, open the installed brick panel through God's router, change native foldout values and dispatch Back through actual Toolkit navigation. Require truthful starter scope, pinned status/Back, no embedded package actions, identical scene/object/settings state and disposal of only the embedded owner. Allow native UI text jobs to finish after closing the test windows before exiting the fixture.

For applicable player acceptance, include the exact package and preservation declarations in the isolated bootstrap/cooperation project. Require one running informational registration, safe disable/re-enable after native content replacement and no SaveLoad gameplay objects. Build WindowsMonoLow and IL2CPPHigh; require successful builds, raw reports, operation checks and captured zero exits. These lifecycle/preservation checks do not certify an unimplemented gameplay API.

Inspect the real menu at normal and narrow docked sizes, in light/dark host skins and normal/high display scaling where available. Verify scrolling, long labels, keyboard focus, hover/pressed states, both real actions and reopening while disabled. Preserve representative screenshots; report unavailable environments. There are no busy, success, destructive or configuration states in this informational window.

## Evidence

Current exact revisions, results and limitations are recorded in AuthoringValidation.md and its evidence JSON. Full rendered appearance (normal/narrow, floating/docked, skins/scales, long messages, scrolling/focus and affected states) and physical interaction remain unverified unless separately exercised. Interactive desktop testing is not authorized. Planned save/load features remain out of scope. Historical release evidence below is retained as history rather than current certification.

## Release checks - 0.1.0 (2026-09-29)

- Compiled in an isolated Unity 6000.3.24f1 project with God 0.14.2 pinned to 9c25456d31f64c8f04972da2690d7dad8a2754b7, Odin Inspector 4.0.2.4 and Quantum Console 2.6.7.
- All 12 starter Edit Mode tests passed (three per package), with zero failures or skips. The checks cover installed identity/version, dependency waiting/restart, preservation declarations, themed primary menus and unchanged scene/object/settings state.
- God's actual installed-brick menu router successfully opened all four primary windows. Normal-size layout observations were recorded for all four at 1000 by 760 Editor points.
- The Object Pooling window was visually inspected in the native dark-skin Editor at 100% display scaling. Its text and both buttons were readable. Desktop interaction was then stopped by the user; the remaining visual matrix, docked/narrow behavior, light skin and high display scaling were not verified. This is not a claim of full theme conformance.
- Player builds and IL2CPP were not validated. These starter packages provide no gameplay service.
- No packages were installed in the user's existing integration project. Publication and catalogue availability are separate from consumer installation.
