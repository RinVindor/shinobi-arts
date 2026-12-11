# Shinobi Arts

A Vintage Story code mod (mod id `shinobiarts`): become a shinobi of shōnen inspiration. Found villages and clans, learn jutsu through hand seals, and train Ninjutsu, Taijutsu, Genjutsu and Fūinjutsu.

- Game: Vintage Story 1.22.x and 1.23.x, from one mod zip.
- In game, press **H** for the handbook guide pages.

## Building

Requires the .NET 10 SDK and a Vintage Story install.

```
dotnet build -c Release -p:VintageStoryDir=<game folder>
```

A Release build writes `shinobiarts_<version>.zip` to the game's Mods folder (`ModsDir`, defaults to `%APPDATA%\VintagestoryData\Mods`). Always build against the oldest supported game version (1.22.7).

## Contributing

Read [standards.md](standards.md) first. Every change must pass `python3 tools/check_standards.py`, build with zero warnings against 1.22.7 and 1.23.x, and update the matching handbook page (`tools/handbook_pages.py`) when it changes a player-facing feature.

## Licence

All rights reserved: the code is published for reading only. You may not copy, modify or redistribute it without written permission. See [LICENSE](LICENSE). Third-party sounds and textures keep their own licences ([CREDITS.md](CREDITS.md)).
