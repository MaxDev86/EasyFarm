# TODO

Planned work. Finished items move to [CHANGELOG.md](CHANGELOG.md).

## Check in the live game
These are covered by automated tests only.
- Close one of two EasyFarm windows that use the same character; the addon should stay loaded.
- Record a route; switch characters, or clear or load a route, while recording.
- Use an offensive Start action, with another monster selected in the game; it should be used on the
  monster the bot is about to fight.
- Use a spell without a use limit in the Battle list, with several monsters attacking; there should be
  no "A command error occurred" when a monster dies and the next one is chosen.
- Fight undead with a cure set to Enemy in the Battle list; it should damage the monster and keep being
  used.

## Known gaps
- Some instanced wave battlefields do not expose monsters the way other zones do, so no
  targets are found there.

## Planned features
- More farming modes (FoV, GoV, Dynamis)
- Detection avoidance
- Inventory control
- Read the in-game auto-target setting from memory instead of asking with `/autotarget`, once FFXI.Memory
  provides it. The warning would then need no addon and work in every client language.
