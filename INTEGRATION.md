# CloverPit UA integration guide

For Panik Arcade and Future Friends Games. CloverPit UA v1.2.7 adds Ukrainian to CloverPit and Unholy Fusion on Steam for Windows. The installer targets Steam build **22785177**. The translation has **1,542 keyed text entries** and **43 Ukrainian texture variants**.

## Files written by the installer

These paths start at the folder that contains `CloverPit.exe`.

| Path | Change on a clean install | Effect |
| --- | --- | --- |
| `CloverPit_Data/ScriptingAssemblies.json` | Appends `CloverPit.Ukrainian.dll` to the assembly list and its parallel type entry (`16`). | Unity discovers the localization assembly. |
| `CloverPit_Data/RuntimeInitializeOnLoads.json` | Adds `CloverPit.Ukrainian.Locale.Initialize` with `BeforeSceneLoad` initialization. | The module registers `uk` in the game's I2 Localization source before the first scene loads. |
| `CloverPit_Data/Managed/CloverPit.Ukrainian.dll` | Adds the module with its embedded `locale.gz` payload. | Supplies Ukrainian strings, runtime texture variants and locale-specific UI adjustments. |
| `CloverPit_Data/CloverPit-UA-fan-art.zip` | Adds the four PNGs if **Додаткове оформлення кімнати** is selected. | Adds the Chaos decal and Khreshchatyk sign and adapts the bottles and newspaper in the room when Ukrainian is active. |
| `CloverPit-UA-backup/` | Saves originals before replacing existing files. | Provides the originals for upgrades from supported earlier releases and for rollback. |

The executable, original game assembly, scenes and stock texture files retain their Steam bytes on a clean v1.2.7 install. The installer validates these additional files against the build before making changes.

| Original file in `CloverPit_Data/` | How the project uses it |
| --- | --- |
| `Managed/Assembly-CSharp.dll` | C# compile-time reference for the game's localization, menu and scene classes. |
| `resources.assets` | Build-time source for checking the I2 term IDs, rich-text tags and placeholders against the Ukrainian dictionary. |
| `sharedassets0.assets`, `sharedassets2.assets` | Build-time texture metadata, source object names, dimensions, formats and mip counts. |
| `sharedassets0.assets.resS`, `sharedassets2.assets.resS` | Original pixel streams. The module checks the source pixels and creates Ukrainian textures in memory. The optional room art also reads the original bottle atlas from `sharedassets2.assets.resS`. |
| `level0`, `level1`, `level2` | Build verification and restoration for supported older patches. The current release uses the stock scenes. |

The installer checks SHA-256 hashes and recognizes specific earlier releases through `legacy-hashes.json` and the previous hashes in `build_locale.py`. Upgrades can restore stock assets modified by those earlier releases. In v1.2.6 the current manifests are the source of truth for registration. Installation adds or updates the Ukrainian entries, and `--restore` removes those entries along with the module and optional artwork. This preserves CloverPit PL and other entries. See [the manual](MANUAL.md) for the player-facing procedure.

## What changes at runtime

The module adds **Українська** after English in the language picker, using the game's reserved Ukrainian language ID. The picker has one additional row. Existing language IDs are preserved.

| Area | While `uk` is selected |
| --- | --- |
| Text and credits | Loads the keyed strings from `uk.json`, including the Ukrainian translation credit for Chaosaka. Runtime values and inline sprite tags follow the original keys. |
| Type and shadow | Applies Bahnschrift SemiCondensed Bold and Ukrainian spacing to compatible TextMeshPro labels, and retains the soft menu shadow. Battery labels keep their original sprite layout. |
| In-game phone | Uses the stock 128 × 116 description rectangle with Bahnschrift. The original-font mode and font fallback use the wider 136 × 116 rectangle. |
| Mobile promo in the menu | Aligns the one-line Ukrainian caption with the phone icon in screen space. The stock hover animation moves both together. |
| ATM rounds | Fits the heading to the label, keeps the round count prominent and uses one skull sprite. |
| Textures | Selects Ukrainian variants for props such as charms, memory cards, magazines and the DLC banner. Original textures and UI properties are restored on switching languages. |
| Optional room art | Uses the separate artwork archive for the two bottle labels, newspaper and two decals in the room scene. The Raccoin texture stays in place. Materials, prop rotations and decals are restored when leaving `uk`. |

## Build and export

The fan installer builds on Windows with PowerShell, Python 3.10 or newer and the 64-bit .NET Framework C# compiler. Texture lettering uses Windows GDI through Python's standard library. The runtime module references the game's managed assemblies, including `Assembly-CSharp`, TextMeshPro, Unity UI, TextCore and ImageConversion, plus their .NET dependencies. [Build-Installer.ps1](https://github.com/Chaosaka/cloverpit-ua/blob/main/Build-Installer.ps1) lists the exact references. The installer itself uses WinForms and System.Drawing.

The font loads from Windows at runtime. The optional game-root file `CloverPit-UA-font.txt` with the value `original` selects the stock font style with an Arial fallback for Ukrainian characters. The archive ships no font files.

| Source | Role |
| --- | --- |
| [uk.json](https://github.com/Chaosaka/cloverpit-ua/blob/main/uk.json) | Ukrainian strings keyed to the I2 table. |
| [build_locale.py](https://github.com/Chaosaka/cloverpit-ua/blob/main/build_locale.py), `clover_assets.py`, `clover_glyphs.py` | Validate the game build, export translation assets and build the locale and install payloads. |
| [Locale.cs](https://github.com/Chaosaka/cloverpit-ua/blob/main/Locale.cs), [TextLayout.cs](https://github.com/Chaosaka/cloverpit-ua/blob/main/TextLayout.cs), [MenuShadow.cs](https://github.com/Chaosaka/cloverpit-ua/blob/main/MenuShadow.cs) | Register Ukrainian, apply and restore presentation, and adjust localized text layouts. |
| [FanArt.cs](https://github.com/Chaosaka/cloverpit-ua/blob/main/FanArt.cs), `CloverPit-UA-fan-art.zip` | Optional room art and its placement. |
| [CloverPit-UA.cs](https://github.com/Chaosaka/cloverpit-ua/blob/main/CloverPit-UA.cs), [InstallerWindow.cs](https://github.com/Chaosaka/cloverpit-ua/blob/main/InstallerWindow.cs), [UnityRegistration.cs](https://github.com/Chaosaka/cloverpit-ua/blob/main/UnityRegistration.cs), [Prepare-Manual.py](Prepare-Manual.py) | Installer, interface, shared manifest registration and manual file preparation. |

From the repository root, use a copy of the supported Steam build to generate the import files.

~~~powershell
$game = 'D:\SteamLibrary\steamapps\common\CloverPit'
python .\build_locale.py --game $game --studio --output .\integration
python .\build_locale.py --game $game --artwork --output .\integration\textures
~~~

The first command exports `CloverPit-uk.csv` and `texture-inventory.json`, with 43 source object names, dimensions and mip counts. The second exports the 43 localized PNGs. These exports cover the base translation.

The optional archive contains `vidchai.png` and `vechirnii-borh.png` (128 × 128 each), `chaos.png` (64 × 51) and `khreshchatyk.png` (64 × 32). `FanArt.cs` applies them to the room in scene 2.

## Integrating in the Unity project

1. Review the exported keys against the current I2 table. Import the Ukrainian column as `uk`, keep the existing locale IDs and add **Українська** to all language selectors.
2. Match each Ukrainian PNG to the source object in `texture-inventory.json`. Import it as a locale variant with the source dimensions, alpha, mip and filtering settings. The local installer's manifests and assembly are specific to the Steam patch.
3. Add Ukrainian glyph coverage and the layout adjustments you need for each platform. Refresh text, fonts, layouts and localized textures when the player changes language or loads another scene.
4. Verify first launch with mouse, keyboard and controller, then switch from Ukrainian to another language in an existing run. Check the phone's longest substituted descriptions, the mobile promo, ATM counts, save reloads, charms and the DLC on the target platforms.

Panik Arcade may use and adapt the Ukrainian translation and the localization files Chaosaka created for the game and DLC. A **Chaosaka** credit for the Ukrainian translation would be appreciated.

<details>
<summary>Receipt #777</summary>

Debt outstanding. Gratitude paid in full.

Thanks, Panik Arcade, for making a room with a slot machine feel strangely cozy. The phone version made it even harder to leave.

</details>
