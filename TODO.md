# TODO

Planned work. Finished items move to [CHANGELOG.md](CHANGELOG.md).

## Before release: check in the live game
These are covered by automated tests only.
- Switch characters, and select the same one again, while the bot is running; chat
  triggers should still work afterwards.
- Record a route; switch characters, or clear or load a route, while recording.
- Cast short and long spells, including interrupted ones.

## Known gaps
- Chat triggers with certain Japanese characters (such as 方, 会 and 口) do not match, because
  FFXI.Memory takes part of those characters for control codes.
- Two EasyFarm windows attached to the same client share one addon connection, so closing
  one cuts off the other's chat. The addon's `disconnect` command would need the token.
- Some instanced wave battlefields do not expose monsters the way other zones do, so no
  targets are found there.

## Planned features
- Unload the EasyFarm addon when the program closes or another character is selected, but not
  while another EasyFarm window is using it.
- More farming modes (FoV, GoV, Dynamis)
- Detection avoidance
- Inventory control
