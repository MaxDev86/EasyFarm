# Changelog

Meaningful changes, newest first. Planned work is in [TODO.md](TODO.md).

## Unreleased

### Changed
- The character follows a player on the path they took, around corners and obstacles, instead of in a straight
  line. The path is recorded during fights and before the bot is started too, and leads to where the player was
  last seen.
- When the followed player disappears while running, the character runs on a little in the same direction, to get
  across a zone line after them.
- While a player to follow is set, the route is not walked, and only monsters within the Wander Distance
  of that player are attacked, besides those already fighting the character. The Log tab says whom the bot
  follows, or why it does not. A route that is too far away no longer prevents the bot from starting then.

### Fixed
- The name of the player to follow is found regardless of upper and lower case or spaces around it.
- The name in the Follow tab and the text fields of an action are kept when another tab is opened right after
  typing.
- No more trusts are summoned than "Trust Party Size" allows. Before, all trusts in the list were
  summoned once there was room for one.
- A monster name or status effect that is not a valid search pattern, such as `Goblin (`, no longer
  stops the bot. It is used as plain text, and the Log tab mentions it.
- The character no longer walks to where the followed player was last seen after they warped or zoned.
- The character no longer runs off towards the middle of the map when the followed player zones or the
  monster disappears on the way.
- Clearing the route while the bot walks it, or losing the followed player at the wrong moment, no longer
  stops the bot. After any other unexpected error the bot also tries again, and stops only
  after ten failures in a row.

## 2.0.0 (2026-12-26)

EasyFarm runs on .NET 10 and reads the game through FFXI.Memory, because the EliteMMO
DLLs no longer work with the current game client.

### Breaking changes
- Windower 4 is required. Ashita is no longer supported.
- The x86 .NET 10 Desktop Runtime is required, even on 64-bit Windows.
- Actions with a chat trigger, and recovering from "Unable to see" messages, need the
  EasyFarm Windower addon.

Existing `.eup` settings and `.ewl` routes still load.

### Added
- Actions can be dragged to change their order or to move them to another list, with all their
  settings. Alt+Up and Alt+Down change the order too. Only trusts can be moved to
  the Trusts list, and only there.
- When a character is selected and when the bot is started, EasyFarm checks whether the in-game
  auto-target feature is on, which may make the character fight another monster than the bot chose, and
  warns in a bar at the top of the window, which can also turn it off or open the setting for it. This
  needs the addon and the English game client.
- "Turn Off Auto-Target" in the Settings tab turns that feature off instead of only warning. It also
  works without the addon.
- The licences of the libraries in EasyFarm are included in `THIRD-PARTY-NOTICES.txt`.
- The publish profiles are part of the repository.

### Changed
- The repository uses the same layout as Cure Please and VanaScope: `src/` for the
  application, `tests/` for the tests.
- The first-person view is set directly instead of with key presses, which kept flipping
  the camera while running.
- Completed and interrupted casts are detected from the cast bar.
- MvvmLight, Ninject and Extended.Wpf.Toolkit are replaced by CommunityToolkit.Mvvm,
  Microsoft.Extensions.DependencyInjection and MahApps.Metro 2.
- A chat trigger without a duration fires once for a message; before, it never fired. Messages
  from before the bot was started do not count.
- The chat connection is restored when the addon was reloaded or did not answer, and the main
  window shows its state. The addon has to be copied to Windower again.
- The addon unloads itself a few seconds after the last EasyFarm window using it was closed or
  switched to another character.
- Lines in the Log tab can be selected and copied, with Ctrl+C or the right-click menu.
- The Log tab's lines are also saved to the log file.
- Logs are written with Serilog instead of NLog, to one file per day in the `logs` folder next
  to the program. The newest 14 are kept. `NLog.config` and older `log*.txt` files are no
  longer used and can be deleted.
- The target chosen next to an action's name is used; before, only Auto-Fill decided it. Cure
  spells can be set to Enemy, for example to damage undead. With the addon, a cure without effect on a
  monster is not used again in that fight, and does not count as a pull.

### Fixed
- End actions are used once after every fight. Before, they were skipped when the next monster was
  found right away, and otherwise used again and again until there was one. A fight that ended while
  the bot was paused does not count.
- Auto-Fill no longer offers the scroll of a spell, an item with the same name, next to the spell.
- Start actions used on the monster select it and move into range first; before, they were used on
  whatever was selected in the game. They follow the buffs in the list and wait for trusts.
- An action in the Trusts list that is not a trust no longer keeps the bot from fighting, and a trust
  in another list is no longer summoned again and again. They are turned off when they are filled in
  or activated there. In existing settings they are skipped, and the Log tab mentions them.
- A buff in the Pull list, or a Pull action set for other monsters, no longer keeps the bot from
  walking up to the monster. Battle actions no longer wait for a pull that is not meant for the
  monster.
- Adding, deleting or clearing actions while the bot is running can no longer make it fail or pause.
- Actions used on the monster are only sent while it is alive and selected. Before, a spell could be
  tried for 3 seconds without a target ("A command error occurred"), for example when the monster
  died just before.
- "Max Use" no longer allows one use too many, and always starts over with the next monster.
- After changing an action's name without Auto-Fill, the previous action is no longer used. The
  action is skipped, and the Log tab asks to auto-fill it.
- A spell that cannot start, for example because it was not learned, no longer freezes the bot
  when used as a buff or for healing, and no longer blocks the actions below it in battle. It is
  tried again every 5 seconds, and the Log tab mentions it. The same goes for a buff or healing
  spell that was interrupted three times in a row.
- Job abilities used as buffs or for healing no longer take 3 seconds each, and count as used, so
  their recast, maximum uses and chat trigger settings work.
- Chat triggers match text with any Japanese character; before, characters such as 方, 会 and 口
  were cut out. Needs the current FFXI.Memory.
- Several EasyFarm windows can receive the chat of the same client.
- "Unable to see" messages are noticed even while the bot is busy or has only just attacked,
  are handled once, and are ignored when another player writes them.
- A movement key no longer stays held when Windower is too busy to accept its release. The
  release is sent again until it is accepted, before anything else is sent.
- The Log tab shows times on the 24-hour clock.
- Selecting the same client again no longer cuts off the chat feed.
- A position recorded while switching characters no longer ends up in the next
  character's route.
- An unreadable profile is kept as a `.bad` file. If that copy cannot be made, settings are
  not saved automatically for that character, so the original stays intact.
- Pausing, restarting, switching characters and closing the program wait for the bot's
  threads to end. The program shows "paused" only once they have.
- Routes with waypoints more than 15 yalms apart are followed correctly, including the way
  from the last waypoint back to the first on a circular route.
- A character without a profile starts from the default settings instead of taking over the
  previous character's.
- Every tab shows newly loaded settings.
- Recording ends when the route is cleared or replaced.
- Targeted battle actions that fail or are interrupted no longer count as used.
- A character that was resting when the bot was paused stands up again after a restart.
- Commands that cannot be sent to the game are retried instead of being skipped.
- Very short casts are no longer mistaken for interrupted ones.
- The bot keeps running through zoning and temporary read errors.
- Units are read from the selected client after switching characters.
- The Circular route option and the character picker filter work again.

### Removed
- The EliteMMO DLLs, the library updater and the old build scripts.
