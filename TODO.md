# TODO

Planned work. Finished items move to [CHANGELOG.md](CHANGELOG.md).

## Before release: check in the live game
These are covered by automated tests only.
- Switch characters, and select the same one again, while the bot is running; chat
  triggers should still work afterwards.
- Reload the addon with `//lua reload EasyFarm`; chat should be connected again shortly after.
- Close one of two EasyFarm windows that use the same character; the addon should stay loaded.
- Record a route; switch characters, or clear or load a route, while recording.
- Cast short and long spells, including interrupted ones.

## Known gaps
- Chat triggers with certain Japanese characters (such as 方, 会 and 口) do not match, because
  FFXI.Memory takes part of those characters for control codes.
- Some instanced wave battlefields do not expose monsters the way other zones do, so no
  targets are found there.

## Planned features
- More farming modes (FoV, GoV, Dynamis)
- Detection avoidance
- Inventory control
