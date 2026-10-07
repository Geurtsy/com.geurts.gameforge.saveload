# Geurts Game Forge Save and Load

See [release capabilities and supported AI usage](Documentation~/AIUsability.md) for operation inputs and [this release validation](Documentation~/AIUsabilityValidation.json) for tested scope. Older fixture counts below are historical evidence and do not certify this release.

This release requires **God 0.35.0**. Optional peer integrations retain their existing boundaries.

**Version:** 0.3.1 · **Package:** com.geurts.gameforge.saveload · **Unity:** 6000.6.3f1

## Starter package

This brick will provide reusable support for saving and loading game data, with clear entry points for games to supply their own data and storage needs. Future work will define explicit save and load operations and useful result reporting, while keeping integrations with other bricks optional.

This release provides an informational Editor menu, a standalone UPM package and God lifecycle registration. **The planned functionality is not implemented yet.** A Running lifecycle status in God means registration is active; it does not indicate that a gameplay service exists. There are no gameplay APIs, authored settings, automatic scene changes, console commands or background tasks in this release.

## Install and update

Install **Geurts Game Forge God 0.35.0 or later** first from its published immutable Git source. Import licensed **Odin Inspector** and **Quantum Console** separately through their supported distributions. This package references their actual installed assemblies and does not redistribute their assets. God is the only required Geurts brick; all peer-brick integrations remain optional.

Open **Tools > Geurts Game Forge > Game Forge God**, refresh the catalogue and install this brick. To update an installed copy, check for updates and use God's explicit Update action. A catalogue refresh alone does not update installed packages. Owning source checkouts stay separate from consuming Unity projects; install validated releases through immutable Git sources. Private repository access requires an authenticated Git client. Users install updates manually.

Open **Tools > Geurts Game Forge > Save and Load** or its entry in God's **Installed Brick Menus**. The menu is available while the installed brick is disabled. **Open Game Forge God** opens existing package management; **Open repository** opens this package's GitHub page. Opening the menu never installs anything or edits scenes, settings or game data.

The pinned starter status stays outside scrolling. **What will be made**, **Available in this release** and **Install and update** are labelled boxed native foldouts; collapsed headers retain their Information text and distinct icon. Expand the update section to use its standalone navigation actions. God's independent embedded owner suppresses package controls even after reconstruction; pinned **Back to God** returns to package management without closing an independent standalone window. There are no authoring fields, hidden validation failures or save/load operations to certify in this informational release.

## Source and extension points

- Runtime/SaveLoadBrick.cs declares the identity, version and empty God lifecycle. Future runtime services belong here, with resources acquired during Start and released during Stop.
- Editor/SaveLoadWindow.cs is the primary UI Toolkit menu, registered with BrickEditorMenu and styled by God's shared ForgeEditorTheme.
- Tests/Editor/SaveLoadStarterTests.cs verifies package metadata, discovery/preservation, dependency waiting, restart safety and read-only menu behavior.
- Runtime/link.xml retains the legacy preservation declaration. Supported build-time roots were introduced in God0.33.1 for automatic player discovery; a package link.xml alone does not establish player preservation.

Read the consuming project's active Geurts documentation entry and manifest before extending this package. Use God's per-brick settings and optional capability contracts when real features are designed; do not add mandatory peer-brick dependencies or treat these planned features as supported APIs.

## Validation

See [current scoped authoring validation](Documentation~/AuthoringValidation.md) and [repeatable checks and historical evidence](Documentation~/Validation.md). Native tests and operation checks remain separate from rendered/physical acceptance. Independently publish each new version with matching package.json, runtime version and changelog, then pin its published immutable commit in the authoritative catalogue.

<!-- GEURTS-RELEASE-CONTEXT:BEGIN -->
```json
{
  "packageId": "com.geurts.gameforge.saveload",
  "packageVersion": "0.3.1",
  "dependencies": {
    "com.geurts.gameforge.god": "0.35.0",
    "com.unity.modules.uielements": "1.0.0"
  }
}
```
<!-- GEURTS-RELEASE-CONTEXT:END -->
