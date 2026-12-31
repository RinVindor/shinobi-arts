# AGENTS.md

Instructions for any automated coding assistant (and any human contributor) that reads, reviews or changes this repository. Read this file first, then [standards.md](standards.md).

Shinobi Arts is a Vintage Story code mod (mod id `shinobiarts`, C#, .NET 10). One source tree and one mod zip serve Vintage Story 1.22.x and 1.23.x.

## Read in this order

1. **[standards.md](standards.md)**: the code rules Q1 to Q14. "Refuse" rules block a change even when it builds and works.
2. **[README.md](README.md)**: what the mod is, how to build it, add-on API.
3. **[HANDBOOK.md](HANDBOOK.md)**: the in-game handbook (H key) and which page documents which source files.
4. **[CHANGELOG.md](CHANGELOG.md)**: the per-version source of truth for what changed, newest first.

## Layout

| Path | What it holds |
|---|---|
| `src/` | All C#, namespace `ShinobiArts` (block-scoped). One system per file or one folder per feature (`Villages/`, `Teams/`, `Learning/`, `ClayMasks/`, `JutsuFx/`, `Voice/`, `Npc/`, `World/`, `Compat/` ...). |
| `src/Api/CastingApi.cs` | The supported hook for client-side add-ons that cast jutsu. |
| `src/Api/TeamStatsApi.cs` | The supported hook for mods that add their own stat to the team display (server side). |
| `resources/modinfo.json` | Mod id and **version** (exactly one `"version"` field). |
| `resources/assets/shinobiarts/` | Assets: itemtypes, blocktypes, entities, shapes, textures, sounds, lang, recipes, patches, `config/` (handbook pages, clans, classes, traits). |
| `resources/assets/shinobiarts/patches/compat/<modid>/` | Optional fixes for other mods, guarded by `dependsOn`. |
| `tools/` | Generator scripts (`gen_*.py`, `handbook_pages.py`), `check_standards.py`, `get_game_files.py` (downloads the game DLLs for a build) and `server_check.py` (loads a built zip in a dedicated server). |
| `tests/ShinobiArts.Tests/` | Unit tests (`dotnet test`), run without a game client. |
| `.github/workflows/checks.yml` | Checks run on every pull request (see Building and checking). |
| `third_party/` | Bundled third-party files, unmodified, each with its licence (speech model and runtime for voice casting). |

## How the code fits together

- **The server is authoritative.** The client sends key presses and aim; the server checks unlock, nature, descriptors, chakra, seals and cooldown, then acts.
- **Player state** lives on the player's `WatchedAttributes` under `shinobiarts:<name>` keys.
- **Every jutsu is registered twice:** a `NinjaAbility` in `AbilitySystem.Abilities` (what can be cast) and a `JutsuInfo` in `JutsuCatalog.All` (name, rank, skill, seals). Feature files expose `AbilityEntries()` and `CatalogEntries()`, which are concatenated in `AbilitySystem.cs` and `JutsuCatalog.cs`. A new jutsu must reach both.
- **Upkeep** runs in `AbilitySystem.OnServerTick` every 500 ms. Toggles drain and train only while in use: a new toggle needs a rule in `AbilitySystem.InUse` (server) or `ToggleUseSystem.ClientInUse` (client).
- **Progress:** `SkillSystem`, `ProficiencySystem` (mastery tiers), `PerkSystem` + `FuinjutsuPerks`, `src/Learning/` (offers, teachers, scrolls; rank table in `src/Learning/JutsuRanks.cs`).
- **Config:** `ShinobiConfig.cs` (`ModConfig/shinobiarts.json`, versioned). Changing a default that players already have needs a version bump and a migration.
- **Admin and test commands:** `/shinobi` (alias `/sa`, privilege `shinobiadmin`) in `AdminCommands.cs` and feature command files; client tests are `.<name>`.

## Adding or changing a jutsu

1. Take the name, rank and seals from the **ND20 Redux v1.30** jutsu section, or from **Narutopedia** when ND20 has no entry. If the two disagree on rank, Narutopedia wins.
2. Put a source line on the jutsu: `/// Source: ND20 Redux v1.30 p.<page> "<name>"` or `/// Source: Narutopedia "<page title>"` (Q9). Display name is `Romaji (English)` with a rank (E to S).
3. Add the `NinjaAbility` and the `JutsuInfo`; set subtype and descriptors in `JutsuTags`, and a range band (`JutsuRange.cs`: 5 ft = 1 block; Close, Medium, Long grow with mastery tier).
4. Hand seals: canon seals when Narutopedia or ND20 lists any (only the 12 zodiac seals), otherwise a fixed sequence in `JutsuCatalog`. **Taijutsu never uses hand seals.**
5. The effect and hit shape follow the ND20 entry: Ray = a line, Cone = a cone, Area or Emanation centred on the caster, Cylinder = a column, multiple projectiles each launched at a target. Attacks pick a target, but nothing homes in (`JutsuAim.cs`).
6. Honour test mode (`TestMode.On(e)`) in every cost, drain, seal, cooldown and unlock gate. Start the cooldown with `JutsuCooldowns.Start`.
7. Add the learning row in `src/Learning/JutsuRanks.cs`, a description in `JutsuDescriptions.cs`, an icon in `textures/jutsu/<code>.png`, and an admin or test command if it is hard to test alone.
8. Update the handbook page (below).

## Rules every change follows

- **Handbook:** any change to a player-facing feature updates its in-game handbook page in the same change. The text lives only in `tools/handbook_pages.py`; edit it and run `python3 tools/handbook_pages.py` from the repository root. Never hand-edit the generated `config/handbook/*.json` files or the `handbook-sa-*` block in `lang/en.json`. [HANDBOOK.md](HANDBOOK.md) maps pages to source files.
- **Generated assets** are changed in their generator in `tools/`, never in the output.
- **Version:** every build bumps `resources/modinfo.json`: patch for fixes, minor for features. Add a `CHANGELOG.md` entry in player-facing words. The packaged zip is `shinobiarts_<version>.zip`.
- **One pull request per change, opened against `main`.** No PRs based on another PR's branch. Check open PRs so two changes do not take the same version number.
- **Both game lines:** no `#if` per game version and no second build. Handle differences at runtime with feature checks; mark version-specific code with a `// Q14:` comment (see `KnockbackCompat.cs`, `MeleeUpgrade.cs`).
- **Clean files (Q10):** no names of tools or assistants that wrote the code, no personal paths, e-mail addresses, chat notes or "who decided when" notes in code, comments, assets or docs. Write the rule itself. History goes in `CHANGELOG.md`.
- **Third party (Q12):** libraries are referenced, never copied into `src/`. Other mods' files and assets are never copied; support them with patches under `patches/compat/<modid>/`. Never add audio, art or models ripped from the anime or from Naruto games. New third-party assets are credited in `CREDITS.md` with their licence.
- **Design rules that are settled:** chakra powers almost everything, including Taijutsu (only the Akimichi clan techniques also cost satiety). Chakra natures are chosen and permanent. No interrupting popups: the jutsu bar is the on/off indicator, level-up offers wait in the Overview tab. The hand-seal sound plays once, on the last seal. Summons cost chakra only when cast. Mod clothing never hides hair. Destructive elemental jutsu break terrain scaled to the technique.

## Building and checking

Needs the .NET 10 SDK and a Vintage Story install (or its DLLs: `VintagestoryAPI.dll`, `Mods/VSEssentials.dll`, `Mods/VSSurvivalMod.dll`, `Lib/0Harmony.dll`, `Lib/cairo-sharp.dll`, `Lib/Newtonsoft.Json.dll`, `Lib/OpenTK.Audio.OpenAL.dll`, `Lib/OpenTK.Core.dll`, `Lib/protobuf-net.dll`).

```
python3 tools/check_standards.py          # must report 0 refusals
dotnet build -c Release -p:VintageStoryDir=<1.22.7 folder> -p:ModsDir=<output folder>
dotnet build -c Release -p:VintageStoryDir=<1.23.x folder> -p:ModsDir=<output folder>
dotnet format --verify-no-changes
dotnet test tests/ShinobiArts.Tests
```

Both builds must finish with **zero warnings**. Every pull request runs the same checks: the standards check and a no-diff run of `tools/handbook_pages.py`, then build (warnings as errors), format check and tests against Vintage Story 1.22.7, 1.23.0-pre.5 and 1.23.0-rc.1. `python3 tools/get_game_files.py <version> <folder>` fetches the DLLs for any of those versions. The Release build restores the speech-recognition NuGet packages and writes `shinobiarts_<version>.zip` (about 33 MB) to `ModsDir`, deleting older Shinobi Arts zips there.

## Engine notes that save time

- Knockback always goes through `KnockbackCompat.Strength(x)`; 1.23 reads it in metres.
- 1.23-only JSON behaviours crash 1.22, so they are added at runtime when present (`MeleeUpgrade.cs`).
- Animation keyframes: an element that sets any of `rotationX/Y/Z` must set all three, or the game crashes.
- `EntityPlayer.AnimManager` is the first-person manager for yourself in first person; use `TpAnimManager` for the third-person body.
- Kiln and firepit firing drop stack attributes; carry them over yourself (`ItemClayMask.CarryOverFiring`).
- Water liquid codes are `water`, `saltwater`, `boilingwater`; use `WaterLiquids.IsWater(block)`.
- The offhand slot only takes items whose `storageFlags` include 256.
- Sound paths must name a real file (`walk/water1`, not `walk/water`).
- No always-on per-frame render hooks; register renderers only while an effect runs. Unpatch Harmony, unsubscribe static events and free Cairo surfaces on dispose.
- `Vintagestory.API.Common` has its own `Func`; write `System.Func` when you mean the .NET one.

## When reviewing

Report findings against the rule numbers in `standards.md` (for example "Q3: decompiler-shaped local `num2` in `Foo.cs:120`"), separate refuse-level problems from flags, and point out any player-facing change that lacks its handbook update, `CHANGELOG.md` entry or version bump.
