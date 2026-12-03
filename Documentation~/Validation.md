# Historical starter validation

Current Save and Load development uses the nonvisual [owning usage guide](AIUsability.md), the [source-bound validation record](AIUsabilityValidation.json), and the release validator under `Tools~/`.

## Recorded scope for the 0.3.0 informational starter

The 0.3.0 checks selected Unity 6000.6.3f1, God 0.33.1, immutable owning Git revisions and a marked disposable fixture with licensed Odin 4.0.2.4 and Quantum Console 2.6.7. [Starter authoring results](AuthoringValidation.md) records the revisions and outcomes for that release.

## Recorded starter checks

The starter workflow selected the exact Git package and enabled its test assembly in the disposable fixture. It retained the Editor test XML, log, resolved package identity and exit code.

Expected results:

- Package identity/version match God registration, the only required Geurts dependency is God0.33.1, and the brick/menu/preservation declarations are discoverable.
- Registration waits for God, starts after God is registered, stops when God is removed and starts again. Registration creates no settings files or scene objects.
- The primary menu shows Starter package and explicitly says the planned functionality is not implemented. Opening it preserves scene arrangement, dirty state, scene objects and this brick's saved settings bytes.
- Closed boxed native sections retain Information text/icons, and reopening preserves navigation controls. Starter status remains outside owner scrolling. An independent God-owned hidden reconstruction cannot restore package actions or alter the standalone owner.

The starter procedures covered independent menu owners, navigation and preservation. Their player checks covered informational registration and lifecycle. The retained starter results have their original coverage in [the authoring evidence](AuthoringValidation.md).

## Release checks - 0.1.0 (2026-09-29)

- Compiled in an isolated Unity 6000.3.24f1 project with God 0.14.2 pinned to 9c25456d31f64c8f04972da2690d7dad8a2754b7, Odin Inspector 4.0.2.4 and Quantum Console 2.6.7.
- All 12 starter Edit Mode tests passed (three per package), with zero failures or skips. The checks cover installed identity/version, dependency waiting/restart, preservation declarations, themed primary menus and unchanged scene/object/settings state.
- God's actual installed-brick menu router successfully opened all four primary windows. Normal-size layout observations were recorded for all four at 1000 by 760 Editor points.
- The Object Pooling window was visually inspected in the native dark-skin Editor at 100% display scaling. Its text and both buttons were readable. Desktop interaction was then stopped by the user; the remaining visual matrix, docked/narrow behavior, light skin and high display scaling were not verified. This is not a claim of full theme conformance.
- Player builds and IL2CPP were not validated. These starter packages provide no gameplay service.
- No packages were installed in the user's existing integration project. Publication and catalogue availability are separate from consumer installation.
