# Code standards

Standards · version 2026-12-10.1 · applies to Shinobi Arts and Immersive TPS Camera (and any later Vintage Story mod in this repository)

## Building it is not enough

A change has to build and work in game; these rules decide whether it is **acceptable**. Every change must pass both.

- **refuse** = not accepted, even when it builds and works. Fix it before the change lands.
- **flag** = accepted, but counted as debt (`tools/check_standards.py` prints the current list) until cleared.

These rules are adapted from a decompilation project's rules (Q1 to Q14). That project matches the original game's bytes; these mods are new code, so each rule is translated to its closest C# / Vintage Story meaning. Rules with no equivalent are marked **adapted** or **not applicable**, and keep their number so the two lists line up.

Every agent and every contributor follows this file. If a rule blocks something that is clearly right, say so in the change and ask the owner; do not quietly work around it.

### Checked by

- **local check**: `tools/check_standards.py` (scans `src/`, assets and tools).
- **build**: `dotnet build -c Release` against the oldest and newest supported game.
- **JIT check**: `jitcheck` against every supported game version (must report `failed 0`).
- **tests**: `dotnet test tests/ShinobiArts.Tests` (config files, XP curve, camp spacing, walls, every JSON asset).
- **server check**: `tools/server_check.py` starts a real dedicated server with the built mod, twice, and refuses errors or warnings that name the mod.
- **pull request check**: `.github/workflows/checks.yml` runs the local check, `dotnet format --verify-no-changes`, and the build, tests and server check on both supported game versions.

---

## THE RULES

### Q1 · No codegen or warning steering · REFUSE (adapted)

No `[MethodImpl(MethodImplOptions.NoInlining | AggressiveInlining | ...)]`, no `#pragma warning disable`, no `[SuppressMessage]`, no `<NoWarn>` in the `.csproj`, no `unsafe` blocks, no `GC.Collect` / `GC.KeepAlive`, and no `Thread.Sleep` or busy loops used to get timing right.

- Not this: `#pragma warning disable CS0618` around a call to an obsolete game method.
- This: call the current API, or go through a feature check (see Q13).
- Fix: write the code the way a careful author would. If the game API leaves no clean way, write it plainly and record the problem in a comment on the spot.

Checked by: local check, pull request check.

### Q2 · No IL or assembly · REFUSE (adapted)

No Harmony transpilers (`[HarmonyTranspiler]`, `CodeInstruction`, `OpCodes`), no `System.Reflection.Emit`, `DynamicMethod` or `ILGenerator`, outside the exception list below. Patch with Harmony **prefix, postfix or finalizer** methods.

- Not this: a transpiler that rewrites `EntityBehaviorHealth.OnFallToGround`.
- This: a prefix that adjusts the arguments, or returns `false` with a documented reason.
- Fix: use a prefix/postfix/finalizer, or ask for an exception with the reason it cannot be done without IL.

Exception list: *(empty)*.

Checked by: local check, pull request check.

### Q3 · No decompiler leftovers · REFUSE

No decompiler output shapes in new or edited code:

- generic numbered locals: `num2`, `flag3`, `text2`, `vec3d2`, `item2`, `list3`, `entity2`, `value2`, `array2`, `dictionary2`, and bare `num`, `flag`, `text`, `val`, `obj` as variable names;
- `IL_xxxx:` labels, `goto IL_xxxx`, `//IL_0012: Unknown result type ...` comments;
- compiler-generated names: `<>c`, `_003C...`, `k__BackingField`, hand-written `[CompilerGenerated]` classes;
- decompiler idioms where C# has a plain form: `!(x is T)` (write `x is not T`), `default(int)` (write `0`), `(float)Math.PI * 2f` (write `MathF.PI * 2f` or `GameMath.TWOPI`), redundant casts and fully expanded `new Type[2] { ... }` arrays;
- string or number literals that repeat a named constant the code already has (`"elementalharmony"` where `PerkSystem.ElementalHarmony` exists);
- the `// RECOVERED ... decompiled` header.

Ordinary names that only look similar are fine: `i`, `j`, `count`, `numSeals`, `flagged`, `textInput`, `itemStack`.

**Recovered files.** 28 Shinobi Arts files were rebuilt from the 0.55.0 DLL and the Immersive TPS Camera 1.0.7 source is decompiler output. They are **counted as debt and listed for rework**; they are not refused as they stand. Any change that edits a method in one of them must leave that whole method clean (real names, comments, constants). Whether the remaining debt blocks the first public release is the owner's decision, recorded here once made: **all recovered files are cleaned before the first public release** (owner, 2026-12-10).

- Not this: `float num2 = (float)Math.PI * 2f; Vec3d vec3d2 = new Vec3d(p.X + x, p.Y + y, p.Z + z);`
- This: `float fullTurn = GameMath.TWOPI; Vec3d candidate = new Vec3d(pos.X + dx, pos.Y + dy, pos.Z + dz);`
- Fix: give every parameter and local a real name, restore the comment that explains why, use the constant.

Checked by: local check, pull request check.

### Q4 · Members by name · REFUSE

Use the game's public, typed API (`nameof(...)`, real properties and methods). No reaching into game objects by memory layout (`unsafe`, `Marshal`, offsets): refused.

Reflection by string name (`AccessTools.Field(type, "dlg")`, `GetMethod("genFullBodyMesh", BindingFlags.NonPublic ...)`) is **accepted but flagged** where the game has no public member for it. Each such lookup must:

1. be resolved once and cached (not per tick or per frame);
2. be null-checked, with the feature switching off cleanly (and logging once) when the member is missing;
3. carry a comment naming the game type and member and the game versions it was checked on.

- Not this: `AccessTools.Field(t, "skillItems").GetValue(dlg)` inline in a render call with no check.
- This: `selItemsField ??= AccessTools.Field(selType, "skillItems"); // GuiDialogBlockEntityRecipeSelector.skillItems (private), 1.22.7 + 1.23.0-pre3`
- Fix: use the public member; if there is none, follow the three steps; the local check lists the lookup as debt.

Checked by: local check (lists every string-named lookup).

### Q5 · Shared types and helpers only · REFUSE

No private copy of a type the game already defines (`Vec3d`, `BlockPos`, `Cuboidf`, `EnumDamageType`, `ItemStack` ...) and no pasted copy of a vanilla class body. Inside the mod, a helper that more than one system needs lives in **one** place and is called from the others.

While shared helpers are being pulled together, an existing duplicate is accepted but flagged, and moves into the shared helper when it is next touched.

- Not this: three systems each carrying their own copy of the `AttributeAttachableToEntity.CollectTextures` / `genFullBodyMesh` hook.
- This: one `WearableTextureHook` used by headbands, the Kage hat and clay masks.
- Fix: call the game type or the shared helper; propose a new shared helper as its own change.

Checked by: local check (duplicate helper signatures), review.

### Q6 · One name, one definition · REFUSE

Every identifier the game or other mods can see is defined exactly once, and used through that definition:

- item, block and entity codes, and lang keys;
- Harmony ids (always `shinobiarts.<system>`), network channel names (`shinobiarts-<system>`), chat commands and subcommands;
- jutsu, perk, nature and clan codes; config keys; entity and item attribute keys (`saPaint`, `saEyes` ...).

Two definitions of the same name, or one name used for two meanings, is refused. Retyping a defined constant as a literal elsewhere is flagged (see Q3).

- Not this: two systems each registering `/sa mask`, or a perk code typed as `"elementalharmony"` in four files.
- This: one definition (`PerkSystem.ElementalHarmony`) referenced everywhere.
- Fix: use the existing name, or rename one of them.

Checked by: local check (Harmony ids, channels, commands, const re-use), asset lint (codes, lang keys).

### Q7 · Works in the whole build · REFUSE (adapted)

A change counts only once the **whole mod** builds with it and passes the JIT check on every supported game version, and the features it touches still work (each feature has its admin or test command; run it).

- Not this: a change that compiles but breaks a neighbouring system's patch or packet.
- This: full Release build, JIT check `failed 0`, test command run for every feature touched.
- Fix: adjust the shared code or declaration, not the neighbour's behaviour.

Checked by: build, JIT check, in-game test command.

### Q8 · Real files and folders · REFUSE (adapted)

Code is organised by feature, not by when it was written:

- one system per file, or one folder per feature (`ClayMasks/`, `KageHat/`, `Headbands/`, `Villages/`, `Learning/`);
- the file is named after its main type; partial classes split by concern are named `Type.Concern.cs`;
- no unrelated types added to a file because it was open;
- one project-wide compiler setting set; no per-file options.

Files that bundle several unrelated types (several recovered files hold 4 to 6) are flagged and split when reworked.

Checked by: local check (types per file), review.

### Q9 · Real names with a source · FLAG

Names come from an allowed source and say which:

- **Jutsu names, ranks, seals, costs**: ND20 Redux v1.30 with page (`/// Source: ND20 Redux v1.30 p.176 "Kamaitachi"`), or Narutopedia page title (`/// Source: Narutopedia "Eight Trigrams Vacuum Wall Palm"`). Display name is `Romaji (English)` with a rank.
- **Game members**: the exact Vintage Story name, through `nameof` where possible; patched methods cite the game type.
- **Vanilla assets**: the vanilla asset code or path.
- **Reasoned names and values** (not in either source): say so in neutral words, e.g. `// Not in ND20 or Narutopedia; rank B chosen for balance.`

A jutsu with no `/// Source:` tag is accepted but flagged.

- Not this: a new jutsu with no source line, or `// Rank A is my call.`
- This: `/// Source: ND20 Redux v1.30 p199, Suikoudan no Jutsu (Shark Water Blast Technique), Rank 8 (B).`
- Fix: name it and add the source line.

Checked by: local check (jutsu definitions without a source line).

### Q10 · Clean comments and files · REFUSE

No model, tool or pipeline names (Claude, GPT, Opus, ILSpy, "agent", "thread" or "session" in the sense of who wrote it), internal paths (`C:\Users\...`, `/mnt/...`, `AppData`), e-mail addresses, chat or decision-log notes (`Zack 2026-12-08`, `my call`), or version-history stories (`0.58.1: the red flash was seen ...`) in code, comments, assets, generators or docs that ship in the repository. Ordinary English is fine ("on the main thread", `EntityAgent agent`, "a magnum opus").

History goes in `CHANGELOG.md`; credits go in `modinfo.json`, `README.md` or `CREDITS.md`; design decisions that explain the code are written as the rule itself ("Clan techniques require the Gentle Fist stance"), not who decided it and when.

This rule covers repository files. Commit messages and pull request descriptions are not code comments and may carry the usual attribution lines.

- Not this: `// Magnet and Explosion: planned, held back for now (Zack, 2026-12-07).`
- This: `// Magnet and Explosion releases are not enabled yet.`
- Fix: describe the code, not how or by whom it was produced.

Checked by: local check, pull request check.

### Q11 · Builds clean, one style · REFUSE

- Zero compiler warnings in a Release build, against both the oldest (1.22.7) and newest (1.23.x) supported game.
- The repository's `.editorconfig` style, checked with `dotnet format --verify-no-changes`: 4 spaces, block-scoped `namespace ShinobiArts { }`, braces on new lines, `var` where the type is obvious.
- Asset JSON parses, and follows the known game rules: keyframe offset / rotation / stretch X, Y, Z all present or all absent; `groundStorageTransform` inside `attributes`.

- Not this: `warning CS0168: The variable 'ex' is declared but never used`, or a file indented with tabs.
- This: no warnings, formatter clean.
- Fix: fix the warning with the right types; run `dotnet format`.

Checked by: build, pull request check.

### Q12 · Third-party code and assets kept apart · REFUSE

- Libraries (game DLLs, Harmony, Newtonsoft.Json, protobuf-net, cairo-sharp) are **referenced**, never copied into `src/` and never shipped in the mod zip.
- Library source that must be bundled lives **unmodified** in `third_party/<name>-<version>/` with its licence and a checksum; changes to it are separate, reviewed patches.
- Vanilla game code is not pasted in bulk; change vanilla behaviour with a Harmony patch. A short mirrored snippet cites the game type, member and version.
- Third-party art, sounds and fonts are listed in `CREDITS.md` with their licence; vanilla textures and sounds are referenced by game path, not copied.

- Not this: a vanilla method body copied into a mod class and edited.
- This: a postfix on that method.

Checked by: review, layout check (planned).

### Q13 · Both game lines from one source · FLAG (adapted)

One source and one mod zip serve every supported game line (now 1.22.x and 1.23.x). No `#if` per game version and no second build. Differences are handled at runtime with feature checks (see `MeleeUpgrade`, `KnockbackCompat`). A feature that works on only one game line is accepted but flagged.

- Not this: a call to a 1.23-only method straight from code that also runs on 1.22.
- This: look the member up once, and switch the feature off on the game that lacks it.
- Fix: prefer the plain API both versions share.

Checked by: JIT check on every supported version, in-game test on each.

### Q14 · Compatibility shaping is declared and counted · FLAG

Code shaped only to cope with a game version or engine quirk (a reflection fallback, a try/catch around an optional patch, a duplicate path for 1.22 vs 1.23, a client-side copy of a server calculation) stays allowed, but is declared with a `// Q14:` comment on the spot naming the quirk and the versions, and counted as debt. It is removed when that version stops being supported.

- Not this: an unexplained second code path.
- This: `// Q14: 1.23 reads knockback in metres, 1.22 in raw motion; drop the 1.22 branch with 1.22 support.`

Checked by: local check (counts `// Q14:` markers).

---

## Rules from the original list that do not carry over

- Byte matching, unit maps, address registries, header waves (original Q4 offsets, Q7 in-file byte check, Q8 unit map, Q13 second executable): **not applicable**; their intent is kept as Q4, Q7, Q8 and Q13 above.
- Public quality board, per-account credit and `stats.json`: **not applicable**. Debt is listed by `tools/check_standards.py` instead.

## Other standing rules (from the project)

- Every change to a player-facing feature updates its handbook page (`tools/handbook_pages.py`) in the same build.
- Every feature has an admin or test command; new jutsu honour test mode in every cost, seal, cooldown and unlock gate.
- Generated assets are changed in their generator script (`tools/gen_*.py`), never in the output.
- The version in `resources/modinfo.json` goes up with every build; the packaged zip is `shinobiarts_<version>.zip`.
