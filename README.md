# Shinobi Arts

A Vintage Story code mod (mod id `shinobiarts`): become a shinobi of shōnen inspiration. Found villages and clans, learn jutsu through hand seals, and train Ninjutsu, Taijutsu, Genjutsu and Fūinjutsu.

- Game: Vintage Story 1.22.x and 1.23.x, from one mod zip.
- In game, press **H** for the handbook guide pages.

## Other mods

Shinobi Arts carries optional support for some other mods. Each fix is a JSON patch in `resources/assets/shinobiarts/patches/compat/<modid>/` guarded by `dependsOn`, plus any helper code in `src/Compat/<ModName>/`; nothing applies unless that mod is installed, and no file or asset of the other mod is copied.

- **Japanese Architecture** (`japanesearchitecture`, 0.9.7): room sealing for the tall thin walls, Toro recipe yield, tatami-from-rush-mat recipe, the unfinished offset Shoji double door recipe switched off, lacquer names in containers.
- **Insulated Japanese Architecture** (`insuljapanesearchi`, 1.0.16), a fork of the above with its own mod id: only the tatami-from-rush-mat recipe fix applies. The fork already seals rooms and fixes the Shoji door and lacquer names itself, and its Toro recipe is left as the fork makes it.
- **Realistic Tree Heights** (`realistictreeheights`, 0.9.0 and later): branch leaping lands on its slim branches, using their real shape. Works for any tree mod whose branches carry the game's tree felling attributes.

`/shinobi compat` lists the fixes that are active.

## Voice casting

`src/Voice/` holds optional voice casting (client only, 64-bit Windows): OpenAL microphone capture, offline speech recognition (sherpa-onnx, model in `third_party/`), sound-alike matching against the player's jutsu and seals, the required calibration dialog and the `.voice` command. It casts through `CastingApi` like any add-on would.

## For add-on authors

`src/Api/CastingApi.cs` is the supported way for a client-side add-on to cast jutsu (`CastingApi.Version` is 1): list the player's usable jutsu, start one as its jutsu bar key would, read and form the seals a running weave still needs, extend a weave's timer, and break a genjutsu (Kai). `WeaveStarted` / `WeaveEnded` events report the weave. The server validates every cast as usual.

`src/Api/TeamStatsApi.cs` lets another mod add its own stat to the team display (`TeamStatsApi.Version` is 1). Register it on the server; Shinobi Arts sends it to the player's teammates, draws it and switches it between words and numbers:

```csharp
public override void StartServerSide(ICoreServerAPI api)
{
    TeamStatsApi.Register(new TeamStat
    {
        Code = "mymod:stamina",
        Name = "Stamina",
        // Current and maximum value, or null to leave it out for this player.
        Read = player => (MyMod.Stamina(player), MyMod.MaxStamina(player)),
        // Optional: the lowest share of the maximum for each word.
        Words = new[] { (0.75f, "Fresh"), (0.4f, "Winded"), (0f, "Exhausted") }
    });
}
```

## Building

Requires the .NET 10 SDK and a Vintage Story install.

```
dotnet build -c Release -p:VintageStoryDir=<game folder>
```

A Release build writes `shinobiarts_<version>.zip` to the game's Mods folder (`ModsDir`, defaults to `%APPDATA%\VintagestoryData\Mods`). Always build against the oldest supported game version (1.22.7).

Every pull request is built, tested and started on a real server for both supported game versions (`.github/workflows/checks.yml`). The same checks run locally:

```
dotnet test tests/ShinobiArts.Tests -p:VintageStoryDir=<game folder>
python3 tools/server_check.py <dedicated server folder> <built mod zip>
```

`python3 tools/get_game_files.py 1.22.7 <folder>` downloads a dedicated server that works as the game folder for both.

## Contributing

Read [AGENTS.md](AGENTS.md) and [standards.md](standards.md) first. Every change must pass `python3 tools/check_standards.py`, build with zero warnings against 1.22.7 and 1.23.x, and update the matching handbook page (`tools/handbook_pages.py`) when it changes a player-facing feature.

## Licence

All rights reserved: the code is published for reading only. You may not copy, modify or redistribute it without written permission. See [LICENSE](LICENSE). Third-party sounds and textures keep their own licences ([CREDITS.md](CREDITS.md)).
