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

## Planned improvements
- Build and test pull requests on GitHub, and record which FFXI.Memory version a release was built with.
- Heal before battle actions instead of after them.
- React to aggro, low health and death while walking; a walk can block everything else for 5 seconds.
- Keep the character profiles next to the program instead of in the folder it was started from, and still
  find existing ones. Save settings when they change, not only on closing.
- Do not report cancelled Save and Load dialogs as failures.
- Do not reverse a straight route's own waypoints when walking back; the Routes tab, saving and recording then
  use the wrong order.

## Planned features
- Follow a player across a zone line; the character stops where the player was last seen, just before the line.
  First try running on in the same direction when the player was running as they disappeared; somebody who
  warps stands still. If that is not reliable, let the addon on the player's client report it.
- Find a way around walls and obstacles when no path is known, for example towards a monster. This needs
  reliable map data of every zone; look for a source first.
- More farming modes (FoV, GoV, Dynamis)
- Detection avoidance
- Inventory control
- Read the in-game auto-target setting from memory instead of asking with `/autotarget`, once FFXI.Memory
  provides it. The warning would then need no addon and work in every client language.
