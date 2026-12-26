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
- Use a spell that cannot be cast as the first Battle action; the actions below it should still be used.
- Use an offensive Start action, with another monster selected in the game; it should be used on the
  monster the bot is about to fight.
- Use an End action with several monsters close together, and with none left; it should be used once
  after every fight, and not before the first one or right after a pause.
- Use only a buff in the Pull list; it should be used, and the bot should still walk up and fight.
- Use a spell without a use limit in the Battle list, with several monsters attacking; there should be
  no "A command error occurred" when a monster dies and the next one is chosen.
- Select a character with `/autotarget` on and off, and start the bot; a yellow bar should appear only
  when it is on, and the setting should stay as it was until Turn Off is clicked there. With Turn Off Auto-Target checked in the Settings
  tab, it should be turned off instead.
- Drag actions within a list, to other lists and onto the name of a closed list, also while the bot
  is running.
- Fight undead with a cure set to Enemy in the Battle list; it should damage the monster. On other
  monsters it should be used once on each, and then the next action; in the Pull list the bot should walk up
  and fight.

## Known gaps
- Some instanced wave battlefields do not expose monsters the way other zones do, so no
  targets are found there.

## Planned features
- More farming modes (FoV, GoV, Dynamis)
- Detection avoidance
- Inventory control
- Read the in-game auto-target setting from memory instead of asking with `/autotarget`, once FFXI.Memory
  provides it. The warning would then need no addon and work in every client language.
