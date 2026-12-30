# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions are
calendar-based, `YYYY.M.patch` (e.g. `2026.8.0`), unpadded to match the leading-zero stripping NuGet
already applies on publish — see *Numbers that were chosen, not derived* in `docs/mechanisms.md`.
The packages —
`AdaptiveLighting`, `AdaptiveLighting.Web`, `AdaptiveLighting.Extensions`,
`AdaptiveLighting.Lamplight` and `AdaptiveLighting.NetDaemon` — ship as a matched set under one version, because they are compiled
against each other.

## [Unreleased]

## [2026.12.10] - 2026-12-30

- A room with light groups lists a low motion sensor battery once. A battery found after start could make the room list the groups' batteries a second time. (#339)

## [2026.12.9] - 2026-12-30

- One listener for the whole house finds batteries added to a motion sensor's device. Each room listened to every state change in Home Assistant, so the work per change grew with the number of rooms. (#335)

## [2026.12.8] - 2026-12-28

- A retired setting still in the settings document is logged once per start, not every time a page reads the file. The pages keep showing it until the document is saved. (#330)

## [2026.12.7] - 2026-12-28

- **The master switch is one switch, stored in the app.** *Adaptive lighting* under Settings is saved with the other settings the moment it is pressed, starts switched on, and reads and writes no Home Assistant entity. **Home Assistant can no longer pause the lighting through it**: a house that named its own switch loses that link, and a house paused by a switch that is off starts with the lighting on. `KillSwitchEntity` and `KillSwitchActiveWhenOff` are retired; the setting is `Global.Enabled`. (#319)
- `LightingEngineHost.Attach` no longer takes the app's switch, and `NetDaemonAppSwitch` is removed: delete the fourth argument in the house's app class. `ModeService.GetToggles`, `GetMasterSwitch` and `Toggle` are removed; `AdaptiveLightingOn` answers instead. (#319)
- **Entity lists are grouped by room and can be searched.** The room being configured comes first, the search reads name, room and id, and an id no list holds can still be typed. Each list opens on what belongs in the field; *Show all* beside the search brings in the rest. *Don't switch on while* and *Don't switch off while* open on media players, input booleans, and running and power binary sensors. Both designs. (#320)
- **A media player counts as on while it plays**, in *Don't switch on while* and *Don't switch off while*. Paused, idle, standby and off count as not on; until now only a player reading `on` counted. (#320)
- Every other dropdown opens a list in the app's own colours instead of the browser's black one, where the browser lets a page draw it: Chrome, Edge and Chrome on Android 135 and later. Others keep their own list. (#320)
- **External packages are updated.** NetDaemon goes from 26.36.0 to 26.43.1, the newest version for .NET 10, and brings System.Reactive 7: the house raises its own NetDaemon packages to 26.43.1. NetDaemon 26.48 and later need .NET 11 and the separate NetDaemon V7 app. YamlDotNet 18.1.2 closes CVE-2026-142212.
- The Lamplight room page shows the save confirmation once instead of twice.

## [2026.12.6] - 2026-12-13

- A room whose light group names a Home Assistant group split around a left-out lamp runs again while an unavailable member of that group is held back; it was reported as failed, and its room page no longer breaks on an unexpected error from the room check.
- A left-out lamp inside two Home Assistant groups used by two light groups of one room no longer refuses the save as a lamp in two groups.
- A house-mode scene Home Assistant does not have counts as no scene: Away still switches the lights off, Guest holds no room, and Sleep and Normal re-aim the rooms.
- An engine that finished starting just after Home Assistant dropped the connection starts again when it returns, instead of hearing no state change until the add-on restarts; the add-on log gets one "disconnected" line per 5 s attempt during an outage.
- A house-mode option the dropdown offers with no row of its own no longer warns that nothing has classified it.
- The day graph of a room tile no longer stops on a cancelled or failed read of the recorder, and a room back on the dashboard has its gap read.
- The house page's "since" time follows the house's time zone, and the mode line follows the house-mode select as it changes.
- The notice that nothing ends a house mode no longer counts the mode's own switch.
- The daylight sensor list can be widened to the whole house again.
- The help panels on the room card open under their icons.
- A late report from a removed room no longer brings its lane back.
- A select left alone because something else keeps setting it back stays alone for the whole 5 minutes, even when a save rebuilds the engine inside them.
- A *Normal* house-mode option that still lists switches to turn it on gets one warning that they do nothing, instead of one warning per switch as if it could.
- A room's unknown-entity warnings name the lists by their labels on the room page, *Lamps* and *Light-level sensors*, and an unknown daylight sensor now warns too.

## [2026.12.5] - 2026-12-11

- The house page shows when the engine is leaving the time-of-day select or the house-mode select alone because something else keeps setting it back: a yellow (i) beside the select's label, in both designs, whose panel names the select and says lighting waits and tries again later.

## [2026.12.4] - 2026-12-11

- A time-of-day or house-mode select that another program keeps setting back is no longer rewritten without end. After three writes within 10 s the engine leaves it alone for 5 minutes, logs one warning that something else is writing it, naming what it reads and what was wanted, and then tries again. Two programs mirroring different periods onto one select had filled a 4 MB log in under four minutes.

## [2026.12.3] - 2026-12-11

- "Waiting for Home Assistant" on the house page clears by itself once Home Assistant is back; an open house or room page re-reads its pickers on reconnect, in both designs, without a reload.
- The house page says "Home Assistant is starting" while Home Assistant answers but has not finished starting.
- The connection to Home Assistant is tried every 5 s, each attempt given up after 15 s, instead of NetDaemon's wait that grows to 80 s; an outage logs one line, not one per attempt. A house gets this from `AddAdaptiveLighting`, which must come after `UseNetDaemonRuntime`.
- Each room tile on the dashboard shows its day in both designs: the brightness its lamps reported over the last 24 hours, the level planned for the next 6 hours as a dashed line, a band for the colour temperature, the lowest and highest value, and marks at now, midnight and noon. The (i) beside *Rooms* explains the lines. The Web design gains a *Rooms* section of tiles to carry it.
- House modes: a line under *Set by* names the mode in force, what set it (Home Assistant, adaptive lighting, adaptive lighting after no movement, or the entity holding it) and since when, with a yellow (i) when nothing will end that mode by itself.
- House modes: each option shows only the settings its kind uses; a value its kind does not use stays stored, except that choosing *Normal* clears them. *Reset on movement* is never, any motion sensor or specific sensors, the delay reads "Do not reset during the first 15 min after changing to this mode" with presets and a stepper, and *Switch to this mode after no movement* is off or after a time with presets.
- House modes: *What each mode does* is read-only, so each time is edited in one place, and it no longer says a mode lasts "until you switch the house back yourself" when a period or reset ends it. Sleep and Guest name their no-movement switch, and endings read "Ends on movement. Not in the first 15 min." The fold header writes "after 6 h without movement" and does not repeat a name that is its kind.
- The house-mode page no longer says the dropdown has drifted on a correctly set-up house. An option the dropdown offers with no row of its own counts as Normal; only a row the dropdown no longer offers is drift.
- A house a person put on Sleep, Away or Guest stays there through a quiet spell. The no-movement rule switches the house only while it is on Normal.
- The sun entity setting is gone from the house page in both designs; the house always reads `sun.sun`. A `SunEntity` key in an old file loads without a warning and the next save drops it.
- The room page shows lamps, motion sensors and light-level sensors each under their own heading, in both designs, with one choice per heading: *Detected* lists what the room uses, each with its ×, and what was left out greyed beside it with + to bring it back; *Specific* shows the picker alone; *None*, for motion and light-level sensors, uses none. *Not right? Pick by hand* is gone, and the daylight sensor sits below the three headings. None is stored as `NoMotionSensors` or `NoLuxSensor`.
- *Don't switch on while* and *Don't switch off while* offer *While on* and *While off* in place of the *while these are off instead* tick-box; the stored fields are unchanged.
- A brightness or warmth slider dragged to its default stop names the schedule's value, or the room's on a lamp's own row, instead of the value it was showing.
- A lamp left out of a room stays dark also when it sits in a Home Assistant light group the room uses. The group's other lamps are switched one by one instead, and a sub-group without a left-out lamp stays whole; the room page lists them that way.
- A motion or light-level sensor left out of a room is no longer read through a Home Assistant sensor group either; the group's other sensors are read instead. A lamp or sensor carrying the exclude label stays out the same way when it sits inside a group.
- A Normal house mode with *Turn this mode on while* entities written into the file no longer forces Normal while one is on, and the dormant-rules notice and warnings no longer count them.
- Lamplight: a row with nothing to explain draws no (i).

## [2026.12.2] - 2026-12-11

- A lamp, motion sensor, lead-in sensor or light-level sensor that Home Assistant does not know is a warning about the room, not a skipped room. The same goes for a light named under *Brightness and warmth*.
- A lamp whose power is cut at the wall stays in its room when the engine starts or saves, and is lit on the next movement once power is back; a room is no longer reported as having no lamps because its only lamp was unpowered, and it no longer loses its colour temperature or dimming because of it.
- A motion or light-level sensor reading unavailable or unknown when the rooms are built stays in its room and is heard as soon as it answers, so a power cut or a Home Assistant restart no longer leaves a room deaf until the next save. While every motion sensor of the house is unavailable, no-motion auto-away counts no quiet time.
- A switched-on room that could not be set up shows as failed on the dashboard and the room page in both designs, with the reason behind the (i), instead of its last card. A switched-off room is never called skipped or warned about.
- One unexpected error in a room's or the house's periodic check no longer stops that check for good, and an error building or starting one room costs that room, not the house; an engine whose start failed is stopped instead of left running.
- An unknown person, house-mode scene, *activate while on* entity or presence-reset sensor is a warning, not a stopped house. An unknown person is left out of who is home; with no known person the house counts as home. An unknown house-mode select still stops the house.

## [2026.12.1] - 2026-12-11

- An entity Home Assistant does not know in *Don't switch on while* or *Don't switch off while* is a warning, not a skipped room: it neither holds nor blocks, and counts once it appears. Each such message, and each skipped-room message, names the field, with a link to the room.

## [2026.12.0] - 2026-12-11

- A lamp that is off comes straight on with no fade; dimming and switching off keep the room's fade.
- Each lamp on the room page takes a minimum level: never sent lower while on, and from off it starts there at once and fades up.
- A room can hold light groups, set in the settings file: lamps lit, held and switched off by sensors of their own, and the room event names the lit ones in a new `lit_groups` field.
- Light groups are made, renamed and deleted on the room page in both designs, with each group's lamps, sensors, lit state and lamps no longer in the room; a room lit only by a group counts as lit on the dashboard.
- Setting rooms up again keeps their light groups, and asks in a dialog listing what is reset and what is not changed; the same list sits behind the (i) beside each set-up-again button.
- In Lamplight the card at the top of the room page shows the lamps' percentage only, without the word "off" or "lit" beside the room name.
- Lamplight's settings page lists the rooms on a Rooms tab of their own, ahead of House.
- In a room lit only by a light group the room page's light switch shows its on side, reading "Partially on", in both designs; pressing it lights the whole room.
- The room page lists each light group with its lamps, shows "Dark enough?" only when a lux reading or the sun's height decides it, and shows the status lines, under the light switch in Lamplight, only while something is happening; the room event carries `darkness_measured` and each group's `lamps`; in the Web design a "Partially on" room gains a "Light off" button beside the switch.

## [2026.10.8] - 2026-11-09

- A settings save no longer extends the stay-on time of lit rooms or lifts a dimming room back to full; rooms rebuilt by a save read "Configuration updated", and the room event carries a new `after_save` field.
- A copied activity row keeps a space after the time.
- The Test button counts down to the end of the test on the room page.
- A period row that follows the daylight curve shows the level the curve gives now, with a link to the curve; the chart's figure is rounded the same way.
- Each Test button on the room page shows the level Test sets now, with "= now" when the lights already show it.
- On the room page in Lamplight, the five exact curve values sit in a closed "Exact values" fold under the chart; its header counts the ones this room overrides.
- In Lamplight a setting's number follows every press at once, and quick presses count.

## [2026.10.7] - 2026-11-01

- The note of the last period crossed follows the periods to their new ids at the first start after the update, so the house still knows which period it is in; an older build discards the newer note.
- A period added by hand to an older settings file no longer gives a sleep option the period called night as its dim period.
- The label conversion runs once, at the first start, stores a label id in the label's own spelling, and also clears the retired defaults `adaptive_exclude` and `adaptive_motion`.
- A save gives an id to a period, or to a room without a Home Assistant area, that has none.
- Two periods sharing an old id leave the settings file unconverted, so the duplicate is still reported as an error.
- A label setting shows its stored value while Home Assistant's labels cannot be read, instead of "No such label yet".
- The sleep-option error and the documentation no longer advise adding a period named night.
- The Web design uses Cascadia Code, with ligatures.
- Rooms without a Home Assistant area keep their own card and tiles: the published event carries the room's key in a new `room_id` field, and an event without it is filed under `area_id`.

## [2026.10.6] - 2026-10-31

- The studio theme's typeface is Cascadia Code, with ligatures.
- Two rooms may share a name, with or without a Home Assistant area; two rooms on the same area are refused instead.
- Periods have readable ids such as `period_001`, and rooms without a Home Assistant area have ids such as `room_001`, each issued once from a counter in the settings file; a house-mode option is known by its own text, nothing is looked up by name any more, and a sleep option dims to the period it names or the period that switches the house to it, never to one because it is called night, and the event's `testing_period_id` carries the new ids. The first start after the update rewrites each settings file once, and the old file stays as the backup copy. The log line reporting that rewrite now comes from `LightingEngineHost`, not `LightingConfigStore`.
- On both dashboard timelines an hour label the current-time label would overlap is hidden, at every screen width.
- The three label settings hold Home Assistant label ids only: a label's name never matches, the pickers choose from Home Assistant's labels without free text, a value that is not a label id matches nothing and shows a warning, and the exclude and motion labels default to none. The first start after the update rewrites the label fields once, and the old file stays as the backup copy.

## [2026.10.5] - 2026-10-23

- The rest of the code the heating project copies moved to `Adaptive.Settings`, `Adaptive.Engine` and `Adaptive.UI`, among it `AdaptiveLightingConfig`, `LightingEngineHost`, `NetDaemonAppSwitch`, the state stores and the last-seen cache, so code that uses these types needs the matching `using` lines; log lines from `LightingEngineHost`, `ConfigLocation`, `AreaDiscoveryScheduler`, `AreaEntityResolver`, `ChangeOriginNames`, `ModeMonitor`, `ModeService`, `StateStoreRegistry`, `RoomHistoryStore`, `LastSeenService`, `LastSeenStore`, `LastSeenTracker`, `HaCatalog`, `HousePageModel` and `CommissioningBoard` carry the new namespace. Package and assembly names, the settings file and its top-level key are unchanged.
- Each house's NetDaemon app YAML needs its top-level key renamed from `AdaptiveLighting.Configuration.AdaptiveLightingConfig` to `Adaptive.Settings.AdaptiveLightingConfig`, or the settings used while the lighting document does not load are empty.

## [2026.10.4] - 2026-10-12

- A movement refused because the house is in a sleep-kind mode now names that mode by its own name, in the activity row and in the log, instead of "the house is asleep".
- The published room event carries that name in a new `active_mode_name` field, which is where both designs' activity rows read it.
- An option whose name already ends in "mode" is no longer written as "Night mode mode".
- After a level test in a room held by hand, a change by hand within five seconds of the test ending is written as the person's own row, never as "Test ended, lights back" with the person's level.
- A room held by hand whose running test no longer fits a save reads its lights again five seconds after they are put back, instead of showing the test's level.
- A light is named beside its room only when the two readouts print different levels: a lamp at 0.4 % no longer shows as "1 %" beside a room reading 1 %.
- In Lamplight, an open help bubble on a warning stays open when a number in the warning changes, such as a battery level or a count of lights not responding.
- The rooms-managed count on the house page can no longer fail while a save is rebuilding the rooms.
- The log line for a manual change reads 1 % at the lowest brightness step, as the pages do, instead of 0 %.

## [2026.10.3] - 2026-10-10

- In Lamplight, the fine brightness control and the daylight curve readout now work; the two scripts they need were not loaded on its pages.
- A further manual change in a room already held by hand now always gets its row once the lights settle; a re-check or movement in the same five seconds no longer swallows it.
- After a level test in a room held by hand, the room reads its lights again five seconds after they are put back, instead of showing the test's level until the next re-check.
- A level test started within five seconds of a manual change now writes the person's row first, so the test's level is never credited to a person.
- The save message, the start-up log line and the rooms-managed count now agree, and count every room switched on even while the master switch pauses lighting. A paused house no longer reports "0 of 18".
- In Lamplight, opening a help bubble no longer opens or closes the row it sits in, and closing one by clicking that row's control leaves the control open.
- A lit room at the lowest brightness step now reads 1 % instead of 0 %.
- The light command log writes a line with `outcome=failed` and the exception type when a call to Home Assistant throws, for example while the connection is down.
- The log level select is shown as set by the host when a later logging call replaces this package's logger, instead of offering a choice that changes nothing.
- The house-mode scene fired at start-up or after a save is logged with reason `Startup`, as the rooms are, instead of `HouseModeChanged`.
- A hand-written log level in another case, such as `debug`, now shows as chosen in the select; an unrecognised word shows as the host's own level.
- In Lamplight, a warning's open help bubble stays with that warning when another warning appears or goes above it, and a quick second click no longer reopens a bubble just closed.

## [2026.10.2] - 2026-10-08

- In Lamplight, a help bubble now closes when a click lands outside it, and opening one closes any other. Two bubbles open side by side used to overlap and cover the text behind them.
- In Lamplight, a warning row shows one icon instead of two: the coloured (i) when it has help, the yellow `!` only when it has none.
- In Lamplight, the three Fine tuning settings can be changed again: re-check interval, own-change window and whether other automations count as manual changes. Their rows did not open.

- A light change with no named source now reads "Unknown source" in the history instead of "At the device or wall switch".
- The published room event's `changed_by` field carries "Unknown source", "By an automation" or "By a Home Assistant user" where it used to carry the device-switch text or nothing.
- The configuration, engine and web types that other projects copy moved to three new namespaces: `Adaptive.Settings`, `Adaptive.Engine` and `Adaptive.UI`. The `AdaptiveLighting`, `AdaptiveLighting.Extensions` and `AdaptiveLighting.Web` packages are affected, and code that uses these types needs the matching `using` lines. Package and assembly names are unchanged.
- The start-up log line and the message after a save no longer count a switched-off room as running, so they read "18 of 18" instead of "19 of 18".
- A new Logging group in the house settings of both designs can write every command sent to a light, one file per light in a folder per room under `log/commands` beside the settings file. A command the light already matched, and so was never sent, is written too. It is off by default, and the files stay until deleted by hand.
- The same group sets the log level to Debug, Information or Warning on save, with no restart, where the house uses this package's logging. Left unset, the house keeps the level it starts with.

## [2026.10.1] - 2026-10-08

- Lamplight's room page now shows a small yellow icon when one of the room's motion sensors is unavailable, or when a light-level sensor is unavailable or has not changed for a day. Opening the icon names the sensors. Until now a room could run for days on the sensors that still answered, with nothing on screen saying so.
- When a person, an automation or a device sets a room's lights, the activity rows and the room's history now show the brightness and colour temperature the lights were found at, and such a room reads as lit. The row names the cause even when the user or automation cannot be named ("By a Home Assistant user", "By an automation"). A device that reports every second no longer fills the history with a row per report: further changes are written once the lights have been still for 5 seconds.

## [2026.10.0] - 2026-10-01

- A room fading up from off no longer stays dark through the first stretch of a slow fade-in. A target above 0% but below the dimmest brightness a light can report used to be sent as a turn-off, the same as a genuinely configured zero level — and a turn-off a light already satisfies is never sent, so the room stayed off until the fade's own climb happened to clear that rounding step on its own, which could take several minutes on a long fade. The lowest representable step is now sent instead.
- Lamplight can be served behind Home Assistant's ingress, which puts an add-on's pages under a per-installation address rather than on a port of their own. Home Assistant removes that address from the request and names it in the `X-Ingress-Path` header; Lamplight reads the header on each page load and declares it as the page's base address, so every link, stylesheet, font and the live connection back to the server resolve under it instead of landing in Home Assistant's own root. A header naming anything other than a plain path — a scheme, another host, a `..` segment, a doubled slash, no leading slash, or one longer than 256 characters — is treated as no header at all, because this UI has no login and the header arrives from the browser's side of the proxy. Without the header nothing changes. The help text on Lamplight's House modes tab used to link back to the dashboard with a rooted address, which under ingress left the site; it now resolves against the page's base like every other link. The Home Assistant side of this, the add-on that puts the pages in the sidebar, lives outside this repository.

## [2026.9.23] - 2026-09-20

- The lighting pages can be shown inside a Home Assistant dashboard. A new house setting, "Embed in a dashboard" on the house page in both designs (`Global.EmbedFrom`), takes the addresses allowed to frame them — Home Assistant's own, typically. Set, the response allows a frame from this site and from each address given, and stops sending `X-Frame-Options`, which carries one same-origin source and would refuse the frame on its own. Empty, which is the default, every header is exactly what it was. The list is read on each response, so an address added and saved takes effect without a restart, and both designs' ports are covered by the one change. Embedding works on the home network: a dashboard reached over `https` will not frame a page served over `http`. It adds no protection either, since these pages have no login.
- A picked value in a list no longer prints twice when it has no name of its own to show, and the picker no longer offers a disabled "Type an id" button where there is nothing to pick from. In Lamplight, picked values now render as chips rather than as a bulleted, indented list with a coloured square on each — that stylesheet had no rule for the picker's own list, so its state-pill styling was landing on them.

## [2026.9.22] - 2026-09-20

- The room page's "Rarely needed" fold is gone. Its sun entity setting moves to the house page, next to the outdoor light-level sensor, as a house-wide `Global.SunEntity` — it no longer takes a per-room override, since a house has exactly one. Its fade-time settings (fade when light out, fade when dark out) move into the room's darkness fold, renamed "Darkness and fading" to match. A document that still names `SunEntity` under a room or under `Defaults` now loads with a warning saying the key does nothing, in the log and on the page, and the next save drops it; the house reads `Global.SunEntity`, `sun.sun` by default. The house's own `Global.SunEntity` is validated like the outdoor light-level sensor: an id in the wrong domain, or one Home Assistant does not know, is warned about rather than left to fail quietly at dusk.
- Switching a room's adaptive lighting on now takes effect at once, in both designs: the house page writes that one room through the ordinary save path on the press instead of waiting for its Save button, so the room resolves its lights and sensors and starts running there and then. Only that room is written — every other unsaved edit on the page stays unsaved and still needs Save, and the save line says so. A room with no Home Assistant area, or one added or adopted since the last save, still waits for Save, because there is no slot on disk to write it into. The room page's own switch likewise no longer sits out its one-second quiet window.
- Lamplight's room header says the room's state once. The light switch keeps its two buttons and loses the "Lights ON/OFF" label beside them, since the card's own large reading above already says it. The adaptive lighting switch leaves the header for the "This room" section; in its place, a room that is switched off gets one "Activate adaptive lighting" button, which now also makes the room run immediately. The large reading, the "right now" facts and the line beneath them are unchanged.
- A setting card in Lamplight's room and house settings grids now shows what it controls before what it is set to. The name used to sit small under a large, bold current value, answering "what is the value" before "what is being controlled"; the name now reads first, in the stronger weight, with the value a smaller, coloured line underneath it. One shared component (`Row`), so every screen using it — a room's own settings and the house-wide defaults — changed together.
- The house-wide adaptive lighting on/off switch no longer sits at the top of the house page. It moved into the existing "Master switch" fold, beside the setting that names which entity it controls: Configuration → House on the first design, Settings → House on Lamplight. (#186)
- A house-mode scene stands instead of being undone in the same instant it runs. Entering a mode whose option names a scene (a sleep mode switching the house off, say) fired the scene and then, in the same pass, re-aimed every room the engine believed was active — so a room went dark and came straight back on at the new mode's levels. A room now takes up the scene as the look its lights carry: neither the mode change nor the tick behind it re-aims over the top of it, the vacancy countdown settles the room instead of running the warning dim through it, and a level test puts back what the fixtures showed rather than re-firing a house-wide scene. Movement, a hand at the switch or the next mode change hands the room back to the engine as before, and a mode that names no scene still retargets exactly as it did.
- The rooms list on the house page can be reordered by hand, in both designs: two small arrows at the end of each room row move it up or down its floor, and the new order is saved with the next save like any other edit. Rooms stay grouped by the floor Home Assistant puts them on, so a room only moves against the rooms it shares a floor with, and the arrow is disabled at each end of a floor.
- A level test running when a house-mode scene fires no longer ends by aiming the room off that scene. The test's return re-runs the scene the room is carrying, as every other re-aim already does.
- A room's on/off switch on the house page is more reliable in three ways. A write the file refuses now puts the switch back where the file left it, instead of showing the room as switched while nothing was written. Switching a whole floor and then a single room on that floor no longer reports the room as "changed somewhere else": the page's own unsaved edits are no longer mistaken for somebody else's write. And a press that reached the file is reported as saved even if the page cannot re-read the document straight afterwards.
- The room page no longer credits a scene, or the engine, for lights a person set by hand. A house-mode scene firing after a manual override used to add a "Scene" row and hand "Last changed" to the engine, because the scene's timestamp was newer; the person's own change now wins in any state the engine is not aiming.
## [2026.9.21] - 2026-09-20

- Lamplight's top bar gains a "Give feedback" link, next to the theme picker, reusing the first design's `FeedbackUrl.Build` and running version so both designs open the same prefilled GitHub issue.
- A room whose lights cannot dim, or hold no colour of any kind, no longer shows a dimming or a warmth control for it: `ResolvedArea` gains `LightsSupportBrightness`, read off `supported_color_modes` the same way as the existing colour flags, and the room page's shared `LevelsEditor`/`LightLevelsEditor` hide the affected column, row and the warmth-mode selector. Where a room has neither (a plain on/off switch), the whole "Brightness & warmth" card is dropped rather than shown empty, in both designs.
- Lamplight's Activity page: a long description could spill across the timestamp and room columns, because `.act-room`/`.act-what`/`.act-why` had no floor under their grid track's default minimum width. Fixed with `min-width: 0` and `overflow-wrap: break-word` on all three, matching the equivalent rule already in place on the first design's Activity page.
- A room removed from the lighting document no longer keeps its entry in the room-history file for ever: a save now drops any room-history key that is not one of the document's own rooms, right after writing it. A room only renamed, or left disabled, keeps its history as before.

## [2026.9.20] - 2026-09-19

- A "Reload from Home Assistant" button on the house page, in both designs, beside the rooms list: rebuilds every room's lights and sensors from what Home Assistant reports right now, through `LightingEngineHost.Reload`, with no restart. Refused while an edit on the page is unsaved.
- The room page's daylight-sensor picker now offers the house's own outdoor sensor first, then the room's own illuminance sensors, instead of every illuminance sensor in the house. A sensor already saved on the room is kept even if it sits outside that list, and an "everything else" group still reaches the rest of the house. Both designs share the same list, through a new `DaylightSensorScope` in `AdaptiveLighting.Web`.
- Every file the engine keeps about its own state (the period last run in, rooms already reported, each room's history, the last-seen cache and the activity journal) is now written through one shared registry, so a failed write is retried the same way for all of them and one start-up report in the log names what each restored. The files keep their names and places, so a house reads its existing ones after the update.

## [2026.9.19] - 2026-09-19

- `AreaView.EdgeClass` is replaced by `AreaView.FamilyOf`, returning the new `RoomFamily` enum (`Off`, `Machine`, `Human`, `Idle`) rather than a `family-*` class name. Each design now maps the family to its own class, the way `RoomSaveState` is already mapped.
- `AdaptiveLighting.Lamplight` gains its Kit: `Fold`, `Row`, `Pair`, `Info`, `Chip`, `Bang`, `By`, `LampCard`, `NowCard` and `SectionIndex` under `Components/Kit/`, the pieces room, house, dashboard and activity share. `LampPaint` turns a lit room's brightness and colour temperature into the `--lampc`/`--lvl` custom properties the shared `lamp-glow` rule reads, picking the nearest step of the six-step Kelvin ramp.
- Lamplight's dashboard and layout: a top bar on a desktop and a bottom tab bar on a phone, both with Dashboard, Activity and Settings; the dashboard shows any notices, the house card, the timeline above the room tiles, and what is worth knowing. Each tile is painted in the colour and brightness its lamps give off now, and a room that is off is dark.
- The shared controls and charts are drawn by a new `controls.css` in `AdaptiveLighting.Web`, linked by both designs, and read only tokens both designs define; `app.css` keeps the page chrome and gains token aliases on `:root`. The first design looks the same: measured identical in every theme at both widths.
- Lamplight's room page, over the same `RoomPageModel` as the first design: the lamp hero with the Light on/off switch and the adaptive lighting switch, a section index, then Brightness and warmth ahead of Movement and timing, Lights and sensors, Darkness, Daylight curve, Room behaviour and Rarely needed, "This room" and "What happened here", and the save line. No new page model member; a fold with no summarising member shows none rather than inventing one.
- `AdaptiveLighting.Lamplight` gains its Activity page (`/activity`), built over the existing `ActivityPageModel`: the room filter, the category chips with counts, the pending-reports line, the hidden-reports note and the rows grouped by day, each with its time, room, what happened and why.
- Lamplight's house page, at `/settings`: House, Schedule and House modes under one sub-navigation, Brightness and warmth ahead of Movement and timing, the same fold order as the room page over the house's own defaults, the room list folded into the House body, and the save bar.
- Lamplight's six themes and its theme picker: Warm charcoal, Plum dusk, Blackout and 0z0 (dark), Paper and Fern (light), each with its own type scale and typeface stack, plus *Follow the device*. A choice is stored in the browser under its own key, separate from the first design's, and repaints at once with no reload. Painted before first render by a classic script in `<head>`, so there is no flash of the wrong theme and no unstyled page for a stored id this build no longer ships.
- Lamplight's six themes now show their own faces: 19 unmodified, Latin-subset `.woff2` files under `AdaptiveLighting.Lamplight/wwwroot/fonts/`, one folder per family with its SIL Open Font License 1.1 text beside it, served by the app with nothing fetched at run time. A browser without a file falls through the theme's stack to a system font.
- Short text on screen in both designs. Notices, empty states, headlines, next-change lines, fold summaries and activity rows are a few words each; the explanation that used to fill the line sits behind an (i). The (i) in both designs takes a severity, `InfoSeverity`: neutral for plain help, yellow for worth knowing, red for needs attention, coloured from each theme's `--warn` and `--bad`. `ActivityLine` gains `More`, the explanation drawn behind the row's (i); `ActivityView.HiddenWhy`, `ActivityPageModel.FootWhy`, `DashboardPageModel.MasterNoteMore`/`MasterNoteSeverity` and `RoomPageModel.DaylightSourceWhy` carry the rest. Validator messages show setting names as words (`Exclude label`) rather than the settings file's keys (`Global.ExcludeLabel`).
- Lamplight's port, its six themes and its bundled typefaces are documented in the settings reference, the user guide and the overview.

## [2026.9.15] - 2026-09-19

### Added

- `AdaptiveLighting.Lamplight`, a fifth package: the second design, served on its own port beside the first in the same process and over the same engine. Setting `AdaptiveLighting:LamplightPort` turns it on; without it no second port opens and a house runs as before. `AdaptiveLighting.NetDaemon` depends on it, so a house needs no new reference. `InvariantNumber` is now public, and `AssetToken` carries the asset cache token both designs use.
- `AreaSnapshot.IsLit`, `AreaSnapshotCache.Find` and `KeyOf`, `HaCatalog.IsHomeAssistantResponding` and `FriendlyNameOrId`, the `DocumentCache` service with a `ModeService` constructor that takes it, and the `ActivityRow` component. `IsLit` is not part of the room report sent to Home Assistant.
- `AdaptiveLighting.Hosting.EngineServiceCollectionExtensions.AddLightingEngine`, which registers the configuration path, the store, the engine host and the last-seen cache in the order they have always been registered in. A host that wants the engine without the interface no longer copies the web package's wiring. `AddLightingWeb` keeps its name and its behaviour, and calls it.
- `GlobalConfig.DefaultExcludeLabel`, `DefaultMotionLabel` and `DefaultIlluminanceDeviceClass`. The last-seen cache reads these instead of holding its own copies, so it can no longer file a house's sensors under one rule while the engine discovers them under another. The values themselves are unchanged.
- The `AllSettingsPanel` component, with its nested `Input`, `Group`, `Item`, `PickerField` and `Change` records; the `EntityLookup` and `SelectAuthorityCopy` records in `AdaptiveLighting.Web.Components`; and `EntityPicker.DefaultEmptyNote`.
- `AdaptiveLighting.Web.Presentation.RoomPageModel`, with `RoomSaveState` and `RoomGlow` beside it, and the `RoomHeader`, `RoomGearCard` and `RoomLogCard` components. The model holds the room page's document, its report subscription, its one-second clock, its actions and every derivation; the components are today's design's composition of them.
- `AdaptiveLighting.Web.Presentation.HousePageModel` and `HouseSection`, with the `HouseRoomsSection`, `HouseScheduleSection`, `HouseModesSection` and `HouseFoldsSection` components. The model holds the house page's document, its dirty comparison, its conflict check, its confirmation clock, every sentence and the section model.
- `AdaptiveLighting.Web.Presentation.DisplayRounding.Whole`, the rounding a number gets before it is shown. It sits with the interface that shows it.
- `AdaptiveLighting.Web.Presentation.TransientMessage` and `IPageClock`, the `TickRegion` component, `AdaptiveLighting.Web.Presentation.DashboardPageModel`, `RoomPageModel.SaveConfirmation`, `HousePageModel.SaveConfirmation` and `Now`, and `DashboardPageModel.ModeConfirmation`.
- `RegistryLabel` and `LabelMatch` in `AdaptiveLighting.Extensions`, `LabelTranslation` in `AdaptiveLighting.Configuration`, `ActivityRoomOption` in `AdaptiveLighting.Web.Presentation`, `IAreaRegistry.KnownLabels`, and `ActivityView.RoomOptions` and `InRoomByKey`. `ActivityView.Rooms` and `InRoom` are unchanged.
- A warning when a room's motion sensor battery is low: an exclamation mark on the room in the dashboard timeline and on its row on the house page, and a notice on the room page naming the sensor and its level. The device's own low-battery flag decides where it has one; otherwise 20 % or lower counts as low.
- `AreaSnapshot.LowBatteries`, the `SensorBattery` record, the `TransitionReason.SensorBattery` value and the event field `motion_sensors_low_battery`. `IAreaRegistry.EntitiesOnDevice` and `RegistryExtensions.EntityIdsOnDevice`; anyone implementing `IAreaRegistry` outside this repository must add the member.
- `AreaCarryOver`, `AreaHistory` and `AreaHold` records; `AreaController.CarryOver` and `Inherit`; `LightingOrchestrator.CarryOver` and an optional `carried` constructor parameter. The host's attach and detach calls are unchanged.
- `AdaptiveLighting.Engine.IRoomHistoryStore` and `RoomHistoryDocument`. A room's last movement, last change and who changed it now survive a restart, written to a note in the state folder at most once a minute, plus on a settings save and on shutdown.
- `AdaptiveLighting.Engine.IActivityJournalStore`, `ActivityJournalRow`, `ActivityJournalDocument`, and `AdaptiveLighting.Hosting.ActivityJournalServiceCollectionExtensions.AddActivityJournal`. The activity record now survives a restart, reading back its newest 500 rows from a journal in the state folder beside the configuration document.
- The room page's light control switches off as well as on. It is a pill beside the Adaptive lighting switch that reads Light ON or Light OFF. Pressing it off does what the wall switch does: the lights go off and movement is ignored until the room has been quiet for the room's reset time. `AreaController.LightOff` and `LightOffRefusal`, `LightingEngineHost.LightOff` and `LightOffRefusal`, and the `TransitionReason.ManualLightOff` value. (#110)
- `LevelTestNow`, `AreaController.CurrentLevelTest` and `EndTest`, `LightingEngineHost.EndLevelTest` and `TryReadLevelTest`, the `TransitionReason.LevelTestEnded` value, and a `LevelEdited` parameter on `LevelsEditor` and `LightLevelsEditor`. `AreaController` takes an optional battery lookup as its last constructor argument, and `AreaController.CarryOver` and `LightingOrchestrator.CarryOver` an optional argument saying whether a running level test goes with the carry-over.

### Changed

- The warnings from the last-period and setup-fault notes are logged under `AdaptiveLighting.Persistence.LastPeriodStore` and `AdaptiveLighting.Persistence.AreaSetupMemoryStore` instead of `AdaptiveLighting.Engine`. A log filter naming the old category needs the new one. The note files and their backups are unchanged.
- `AdaptiveLighting.Extensions` no longer depends on `NetDaemon.AppModel`.
- `ModeMonitor`'s constructor requires the motion latch as its eighth argument. The house-mode rules and the period tracking are separate classes behind the same front, sharing one lock and one latch. An engine wired without the latch used to build its own and answer differently from every room.
- `LightingConfigPath`, `ConfigLocation` and `ConfigLocationSource` move from `AdaptiveLighting.Web.Services` in the web package to `AdaptiveLighting.Hosting` in the core package.
- 41 view-helper types move from `AdaptiveLighting.Web.Services` to `AdaptiveLighting.Web.Presentation`, in the same assembly: ActivityView, AdditionalRoutes, AppTheme, AppVersion, AreaSentences, AreaView, BoardView, CommissioningDraft, CommissioningVerdicts, CurvePath, DaylightCurveMode, DaylightLabels, FeedbackUrl, FloorGrouping, Glyph, HelperOptions, HouseModeSync, HouseSentences, HouseView, IdentitySentence, InvariantNumber, KelvinColour, LightLevels, LightReadout, LuxCurve, PeriodStartText, Presets, RawBrightnessStep, RoomFacts, RoomLevels, RoomSettings, SaveNotice, Schedule, SentenceBuilder, SentenceModel, SetupWarning, SleepSteps, SolarCalendar, StateGlyph, SwitchOnWarning and TokenFormat, together with the further public types declared in those files, of which ActivityRow, ActivityLine, ActivityCategory and HiddenRoomsNote are the ones other code names. `Web.Services` keeps the eleven types that are services in the container sense.
- The selection-authority panel, entity picker, entity list picker, house-mode options, periods editor and period-select panel take one `EntityLookup` parameter instead of separate `NameResolver` and `KnownResolver` parameters. The selection-authority panel's wording moves into a `SelectAuthorityCopy` parameter, replacing `Label`, `LabelHelp`, `Note`, `NoneLabel`, `Placeholder`, `EmptyNote`, `AuthorityLabel`, `AuthorityHelp`, `AuthorityNote` and `UnavailableNote`. The periods editor takes a `PeriodHold` parameter and no longer injects the engine host.
- The level test a room runs is held as one value rather than a flag beside six fields, and the house-wide gates are decided in one ordered place. Refusal wording and behaviour are unchanged.
- **Area discovery is armed again after the lighting app is switched off in Home Assistant and on again.** A first scan that ran while Home Assistant's state cache was still filling used to be the only one a house ever got.
- The room page's and the house page's rules live in one place each. State, edits, saves and every sentence moved out of the two pages and into `RoomPageModel` and `HousePageModel`, so a second design shows the same rooms and the same house without a second copy of the rules. Neither page looks or behaves differently.
- One step normalises, validates and writes the settings file, and all three writers go through it: the start-up rewrite, the discovery scan and a person's save. The store underneath writes bytes and keeps one backup.
- A command reaching Home Assistant and the expectation that explains it are decided in two named places: `TargetResolver` shapes the target, `CommandFanOut` declares each fixture before it commands it. Both are internal to the engine.
- Areas are wired through one house-scoped record rather than fifteen constructor arguments, so a room built on the wrong actuator, publisher or house-state stream is now a compile error.
- The duplicate house-mode enum is removed and the mode kind is used throughout. The word "Home" is unchanged in the event sent to Home Assistant, in the event read back and in the log.
- **A label renamed in Home Assistant keeps working.** Label rules match by label id, and stored label names are turned into ids on the first start with a readable registry. A label stored under a name nothing answers to is left as written, still matches by name, and raises one validator warning naming it.
- **A new label reusing an old label's name no longer matches a rule stored under that old label.** Reusing a name used to hand one label's rules to another.
- The default labels are `adaptive_exclude` and `adaptive_motion`, previously `adaptive-exclude` and `adaptive-motion`. Only a document that sets neither value gets the new defaults; an existing document is untouched.
- The activity page's room filter keys on the area id, so a renamed room is offered once instead of twice.
- The room page and the dashboard redraw only the parts the clock changes. Editors, sliders and pickers are left alone while a page sits open, and the screen shows the same thing.
- Confirmations on all three pages are one type carrying its text and its expiry, read where it is drawn. They stay up for the same time as before: 3.5 seconds on the room and house pages, 6 on the dashboard.
- `IAreaRegistry.LabelsOf` and `LabelsOfArea` return `RegistryLabel` pairs instead of a flat list, and `ConfigValidator.Validate` takes a trailing optional list of known label ids.
- `HousePageModel.SaveConfirmation` answers with the message rather than a string.
- `ConfigValidator.Validate` takes a `ValidationContext` in place of six optional collections. `GlobalConfig.EffectiveKillSwitchEntity` and `KillSwitchIsDefaulted` become methods that take the built-in kill switch, and `ModeMonitor.KillSwitchPauses` takes it too. `ModeMonitor` and `LightingOrchestrator` gain an optional `defaultKillSwitchEntity` constructor argument. The host's attach and detach calls are unchanged.
- The engine learns its own Home Assistant user from its own snapshot event coming back after start, and treats light changes made as that user as its own. No setting is needed.
- State notes move into a `state/` folder beside the settings file. They are now flushed to disk before being renamed into place, and a note that is missing or damaged is read back from its backup. A note dated ahead of the clock is discarded, with a log line saying why.
- The list for *Light dimly when these see movement* offers only motion, occupancy and presence sensors, the same device classes the room's own motion sensor list uses. A sensor already chosen stays in the room's settings and on the page, whatever its class. (#109)
- The On and Off word in the Adaptive lighting switch is the same size as its label, with more room around both.
- A level test on the room page lasts five seconds instead of ten.

### Removed

- From `AdaptiveLighting.Extensions`: `AddStateRepository` with `IPersistState<T>`, `PersistState<T>`, `IStateRepository` and `StateRepository`; `TurnsOn` and `TurnsOff` on `Entity`, where `WhenTurnsOn` and `WhenTurnsOff` stay; `RunScript`, `SetInputBoolean`, `GetEntitiesInAreaByDomain` and `GetEntityIdsInAreaByDomain` on `IHaContext`.
- `LightingConfigStore.ValidateWith`. The store is handed no validator and holds no opinion about what it is given; `LightingEngineHost.Save` is still the only write path.
- `ConfigNormalizer.Whole`, replaced by `AdaptiveLighting.Web.Presentation.DisplayRounding.Whole`.
- The house-mode enum. `ModeKind` is used everywhere it was, and `HouseState.Mode` gives way to `ActiveKind`.
- `SaveNotice`, with its `Class` member and its four `room-save-` class constants, replaced by `TransientMessage`.
- `AdaptiveLightingConfig.RetiredKeysInDocument` is removed. Use `DocumentReadResult.RetiredKeys`. `GlobalConfig.DefaultKillSwitchEntity` is removed.
- The `NetDaemonUserId` setting is retired. A configuration that still holds it loads as before with one warning until the next save, which drops it. The field is gone from the house page.

### Fixed

- A room switched off because its level for the time of day comes to 0 % reads off on its page and on the dashboard. The page said "Lit at — level unknown." and the badge said "lit · auto"; the badge now says "off · auto".
- The room page no longer says it is waiting for Home Assistant when Home Assistant returns light-level sensors or switches but no areas. The room page and the house page use the same test.
- The last-seen cache files a motion sensor whose label is stored as an id. It matched the name only, so a label stored by id filed nothing.
- The information line for a room left out of the engine names the label as Home Assistant shows it, rather than the id the settings file now holds.
- The label example text in the house settings shows the current defaults, `adaptive_exclude` and `adaptive_motion`, instead of the retired hyphenated forms.
- A settings save no longer resets each room's last movement, last change and who made it, and no longer drops a hold made at the switch. A room switched off by hand stays off after a save, and movement does not light it. A carried hold ends when it would have ended, counted from when it began under the saved hold length. (#112)
- A settings save no longer ends a level test in progress. The test keeps its countdown and gives the lights back at its own deadline, and a room that was dark before the test goes back to dark.
- Changing a level of the period under test on the room page ends the test at once: the lights go back and the countdown stops. Pressing Test again shows the new value.
- The room page's Test button: a press right after a level edit saves the edit first, so the test shows the new level; the countdown follows the engine, so a test ended early by a hand at the switch or the house going away stops counting within a second; and the room's report stops naming a test once it has ended.
- A battery added in Home Assistant to a motion sensor a room already uses is noticed when it next reports, instead of at the next save or restart.

## [2026.9.14] - 2026-09-14

### Added

- **A room can decide for itself whether another automation's change counts as a manual one.** The house setting *Other automations count as manual changes* stays as it was, and every room follows it until its own page says otherwise under *Movement & timing*, where the row shows the house's answer while it follows. A bathroom can keep holding the level its hair-dryer automation sets while a hall ignores the level its own automation sets. In the file the room's answer is `TreatAutomationsAsManual`; a document that never names it behaves exactly as before.
- **A room can light dimly when somebody is on the way in.** Name the sensors outside it, such as the front steps or the room next door, under *Light dimly when these see movement* on the room's page. When one of them sees movement while the room is dark, empty and running by itself, the room lights at its *Dim light level* for *Dim light lasts*. Movement in the room brings the lights up to its usual level, and if nobody comes in they go off again. Everything that stops movement lighting the room stops this too, sleep and *Don't switch on while* included, and a room already lit or set by hand takes no notice. The activity log says "Movement nearby — lit dimly" and, when nobody came, "Nobody came in — lights off". In the file it is `LeadInSensors`.
- **The activity log says who changed a light.** A manual change reads "By automation: *its name*", "By *person*" for somebody using Home Assistant, or "At the device or wall switch", the way Home Assistant's own logbook words it. A change an automation made that the room leaves alone now has a row of its own. The room page's *Last changed* names who made the newest change, "By adaptive lighting" included. Where no name can be found the row reads as before. A light that reports more than five seconds after an automation's command reads as the device, because Home Assistant no longer ties that report to the automation. Room reports carry the two new fields `changed_by` and `changed_at`.

### Changed

- **"Warning dim level" is now "Dim light level", and "Warning dim lasts" is now "Dim light lasts".** The two settings now set both the dim light shortly before a room switches off and the dim light a lead-in shows, and their explanations say so. The keys in the file, `PreOffBrightnessFactor` and `PreOffSeconds`, are unchanged, so no document needs touching.
- **Home Assistant notification ids start with `adaptive_lighting_`.** A notification card already open from before the upgrade is not replaced, so it shows once more.
- **Types only the engine uses are no longer public.** `OverrideDetector`, `LuxReader`, `LastPeriodStore`, `AreaSetupMemoryStore`, `AreaAutoDiscovery`, `HouseModeAutoDetect`, `HaLightActuator`, `HaNotifier`, `InvalidDocument`, `ConfigWriteResult` and `StableKeyMigration` in `AdaptiveLighting`, and `DurableDirectory`, `DurableLogFile`, `DurableLogFormatter`, `LogFailureReport` and `LoggedValue` in `AdaptiveLighting.NetDaemon`, are internal. `LightingConfigStore.Save` is internal too, so `LightingEngineHost.Save` is the only way to write the settings file, and the light match tolerances left `GlobalConfig`.
- The packages declare `en-GB` as their neutral language, and builds in CI normalise the source paths in the embedded symbols.
- The getting-started sample installs the current release.

### Fixed

- Saving settings no longer lets the replaced engine switch a light or write the house mode for a moment afterwards.
- A reset of the house mode on arrival is no longer occasionally lost, so the first movement after coming home lights the room.
- An unavailable master switch shows Running, as the engine treats it, instead of Paused.
- Room names in the setup-failure notification are HTML-encoded.
- A save whose settings file does not read back is reported as failed, never as a blank page.
- The settings file is flushed to disk before it replaces the previous version.
- The outdoor light sensor warning no longer appears for a house that uses the sensor only for the daylight curve.
- The house page's name, re-check interval, own-change window, automations box and light-level device class can be saved again; the save bar now appears after editing them.
- Leaving the house page with unsaved changes asks before discarding them.
- Remove buttons are named for screen readers, and the remove and help buttons are easier to hit.
- Clicking a field's label on the house page focuses the field.
- The room page no longer shows internal state names or announces a save twice.
- A lead-in report for a room that stayed dark names what held it dark, such as the house being asleep, instead of saying the room was lit.

## [2026.9.13] - 2026-09-14

### Added

- **A room says when some of its lights stop responding.** While Home Assistant reports any light in a room unavailable, including a bulb inside a light group, the room's page says how many, such as "4 of 8 lights are not responding", and explains that a bulb that dropped out while lit may still be on. The dashboard marks that room with a warning sign, and the room's tooltip carries the same sentence. The count is published with every room report as `lights_not_responding` and `light_count`.

### Fixed

- **A bulb dropping off the network no longer puts its room on a manual hold.** When some bulbs in a light group stopped answering, or came back, the group's own on or off reading changed and the room took it for somebody at the switch. A change that arrives with a bulb leaving or rejoining is now left alone; the same change a few seconds later is still read as a person.
- **The house's own scene no longer puts rooms on a manual hold.** A scene set on a normal or sleep house mode, such as a bedtime scene, changed the lights in rooms that were still running, and each of those rooms took the change for somebody at the switch. Every room is now told to expect the scene before it runs.

## [2026.9.12] - 2026-09-13

### Added

- **A group of lamps can be set in one go, and one lamp can be tried out on its own.** With *Adjust lights individually* ticked on a room's page, opening a group now shows its periods first: a brightness, a warmth and the daylight-curve box that apply to every lamp in the group at once, reading *mixed* where the lamps disagree. Each lamp below it has its own *Test* button, which shows that period on that one lamp for ten seconds and then puts it back as it was. The room page's *Lights* line and the dashboard's room tooltip name any lamp running a level of its own, and the activity log names the lamp when it is the only thing that changed.

### Changed

- **Built against NetDaemon 26.36.0.** A house that raises only these packages still builds and loads on NetDaemon.Runtime 26.21.0: the app model underneath moves up to 26.36.0 on its own. A house that names NetDaemon.AppModel, NetDaemon.HassModel or NetDaemon.Client directly at an older version, or YamlDotNet below 18.1.0, stops at restore until those references are raised too. NetDaemon's fix for the app on/off switch being written the wrong way round lives in NetDaemon.Runtime, so a house gets it only by raising its own runtime to 26.36.0. The master switch reads and turns that helper itself and never went through the faulty write. The app on/off switch can now be named from the app NetDaemon is creating: take `ICurrentApp` in the app's constructor and pass it to `NetDaemonAppSwitch.EntityIdFor`. The overload that takes the app's type still works.

- **Four wording fixes from the in-app feedback button.** "Newest first" reads "newest at top"
  everywhere it appeared. The explanation shown after the house is set to its away option by a
  quiet-time rule now says so plainly, in the option's own name, rather than arguing against a
  departure nobody claimed happened; an entity actually holding the house on a mode still reads as
  forced. A room's settings note reads "N of 23 are set for this room; the rest follow the house
  default settings" in place of "baseline under House". The room-page switch reads "Adaptive
  lighting" with an "On"/"Off" state word, in place of "Enable room", matching what the
  screen-reader label already said.

### Fixed

- **A house that went away on its own could refuse to come back while somebody stayed put.** An away mode that returns the house to normal when somebody is detected ignores anything detected in its first few minutes, so that walking out of the door cannot cancel the mode it just triggered. A sensor that came on inside those minutes and then stayed on was reported only that once, so the reset was dropped and nothing looked again — the person sitting in the room stayed shut in an away house, with rooms refusing to light and the light button refused too. The sensors are now looked at once more the moment those minutes are up, and a room still reporting somebody in it brings the house home. Phones and other trackers are unchanged: only an arrival counts, so one that was at home all along still cannot cancel an away mode.

- **A Home Assistant area with no qualifying room said nothing about why.** "Set up rooms again" only ever listed rooms already set up and areas that already qualify, so one with no light, one carrying the exclude label, or one whose only lights were unavailable simply never appeared, anywhere. It now names each such area and the reason, folded shut by default so an ordinary run stays uncluttered. The same fix corrects a stale note on a room that drops out of a rebuild: it used to blame a missing motion sensor, a rule that stopped applying in 2026.9.3.

- **A room no longer goes dark while its motion sensor still sees somebody.** The countdown to switching off started when the sensor first reported movement, and ran out on time even if the sensor had reported movement the whole while — so the room dimmed and went off with people in it, and only lit again when the sensor cleared and tripped anew. While any of the room's motion sensors reads movement, the room now neither dims as a warning nor switches off, and a manual change that expires in that time hands back to automatic lighting instead of switching off. The countdown starts again each time it runs out with a sensor still on. A sensor that has dropped off the network holds nothing, so it cannot keep a room lit for ever.

- **A level of 0 % now switches the lights off, and the room carries on as normal.** A room, a period, the warning dim, the daylight curve's dark end or a sleep ceiling working out to nothing was sent as *switch on at nothing*, which Home Assistant carries out by switching the light off — and the room then believed somebody had done it by hand. Movement only restarted the ten-minute clock, and the next period's level did not arrive until the room had been quiet for it. Anything that works out to off is now sent as a real switch-off: the room stays in automatic, the lights come back by themselves at the next period, and Home Assistant's log shows a turn-off instead of a turn-on at zero. A group whose every lamp is set to nothing is no longer misread the same way, and pressing *Test* on a 0 % period switches the room off for the ten seconds and puts it back afterwards. A room already holding a 0 % somewhere will behave differently from now on: where it used to stall, it goes dark and keeps following the schedule.

## [2026.9.11] - 2026-09-09

### Changed

- **Arriving home takes one movement, not two.** Walking in used to set the house mode back to normal and then wait for Home Assistant to report the dropdown back, so the movement that caused it was still refused and only the next one lit the room. The house now leaves away the instant it writes the dropdown. The dropdown is still what decides: moving it by hand beats the assumption outright, and if the write never lands the house goes back to whatever the dropdown itself reads within a minute or so.

- **The master switch now stops everything it says it stops.** An away or guest scene fired while the app said it was paused, so lights changed with the switch off. So did every write of the house-mode dropdown — the quiet-time rule, a time of day set to change the mode, and every reset. All of them wait. Nothing is queued: each is asked again on its own schedule the moment the switch comes back on.

- **Rooms the leaving sweep deliberately left on are taken charge of when the house comes back.** A room set to stay on when the house goes away, or one a hold kept lit, came back to a state that arms no timeout, so it burned until somebody noticed. Leaving a guest scene left the same lights the same way. Both now get the ordinary vacancy countdown.

### Fixed

- **A bedroom could run at full daylight brightness at three in the morning.** Where sleep was held by a helper entity rather than by the dropdown itself, the night ceiling was looked up from the dropdown's own value, which still read normal — so the room was capped by the wrong option's rule, or by nothing at all when the dropdown was unavailable. The ceiling now comes from the mode actually in force.

- **A house-mode dropdown that stopped answering took the house out of away.** Unavailable and unknown both read as normal, with no warning, so an away house resumed lighting itself and nothing put it back. A dropdown that cannot be read now holds the mode it last reported, and says so once.

- **A ten-second period test outlived the house going away or the master switch being thrown**, and handed the room back by sweeping it dark — over a standing away scene, or while the app said it was paused. The test is dropped when the house takes the room, and refused outright while the house is away.

- **Saving settings could put the house to bed.** The note that records which time of day the engine was last running in cannot tell a fresh start from a rebuild, so editing the schedule looked like a boundary the engine had slept through and the new period's mode switch fired. Only a start from nothing acts on that note now.

- **Saving settings also restarted two clocks it had no business touching**: the few minutes in which presence is ignored after a mode is set, and how long the house had been quiet. Both are now read from Home Assistant's own timestamps, which outlive a restart.

- **A quiet house with no motion sensors set itself to away** and had no way back, while the start-up log said the rule could never fire. The behaviour now matches the log.

- **An auto-away that never reached Home Assistant was never tried again**, and movement arriving while it was in flight was discarded along with the quiet spell it ended.

- **A time of day that both sets a mode and ends the mode already standing wrote the dropdown twice**, in one go, and the second silently won while both log lines claimed to have set it. The time of day's own mode switch is what that boundary means; the reset is skipped, with a line saying so.

- **Rooms started up against a placeholder house.** A room under an active master switch took charge of lights it found on and armed a countdown; an away house did the same; and a snapshot saying the house was home and running reached Home Assistant before the correction. The house is now settled before the first room starts.

- **A house-wide state could be left on the older answer permanently**, where presence and the mode brain published at the same instant from different threads.

- **The departure debounce could bring the whole app down** if it landed just after a settings save had rebuilt the engine.

- **A house with no away option now says so** — in the settings check, in the start-up log, and on the commissioning sheet, which went on offering two room settings that can never run. Such a house works; it simply never leaves home, and until now nothing said which.

- **Ten places still explained away as something phones decide.** The room chip, the timeline lane title, the activity page's house filter, the first-run log line, the commissioning person tooltip, the published overview page, the state diagram and the configuration reference's two room-setting labels all now describe the house mode, which is what actually decides.

## [2026.9.10] - 2026-09-09

### Changed

- **The house mode dropdown is now the only thing that decides whether the house is away.** Four things move it, and they work exactly as they always have: an away mode that switches itself on after a set quiet spell, a hand on the dropdown, a time of day set to change the mode, and a helper that pins a mode while it is on. Phones and device trackers are still watched and still shown on the dashboard, so it is plain who is home and plain that the tracking works — they simply no longer switch anything. A phone left on a worktop, or one that stopped reporting, cannot hold a house dark on somebody standing in it, and there is no longer a way for the trackers to say away in the same instant a sensor sees somebody.

  **A house that has not set up an away mode never becomes away.** That is the rule working, not a fault: nothing else is allowed to answer the question. Set an away mode with a quiet time on it to get the departure sweep back.

  **The lights-off sweep now runs when the dropdown goes to away**, which for a house with a quiet time on its away mode is once that time has passed rather than the moment the last phone leaves.

  **If the dropdown cannot be read** — missing, unavailable, or renamed in Home Assistant — the house reads as home and keeps managing its rooms. There is no fallback to the phones. A helper pinning a mode still works, since it is read on its own.

  **Nothing else moves.** Every room gate refuses exactly as before: darkness, sleep, a blocking entity, the master switch and a switched-off room. So does the few minutes in which presence is ignored after a mode is set, which is what stops somebody's own exit cancelling the mode they just chose.

## [2026.9.9] - 2026-09-09

### Changed

- **Movement in a room the engine manages now counts as somebody being home, on equal footing with a tracked phone.** Presence used to be decided by phones and device trackers alone, and that verdict was read ahead of everything else, so a house whose trackers saw nobody stayed locked dark however much somebody moved about inside it: movement refused, the manual light button refused, and no way to light a room from inside the building. Walking past a sensor now brings the house out of away mode and it behaves normally again — one movement, not two. The option that resets the house mode on presence finally reaches anywhere, because the presence verdict no longer says away in the same instant the selector returns to normal.

  **The trade-off is real and is accepted: a cat, a robot vacuum or a curtain moving in a draught can now bring a house back to normal and light a room.** Lighting a room for a cat is the smaller failure of the two.

  **The house can still become away.** Movement counts as somebody being home for the next 30 minutes, and every further movement starts that window again; when it runs out with no phone home, the house leaves the way it does when the last phone goes, through the usual departure debounce. Set `Global.MotionPresenceMinutes` to change the window, or to zero to watch trackers only and keep the old behaviour.

  **A room's own gates are untouched.** Making the house present defeats nothing: darkness, sleep mode, a blocking entity, the master switch and a disabled room all refuse exactly as before, and an away mode somebody chose on the dial still wins over movement. Nothing changes about how a light is commanded, and the away sweep still runs once per departure — coming back neither undoes it nor runs it again.

### Fixed

- **An engine started while the house was empty never came home.** The first arrival was swallowed as a return inside a departure that had never been announced, so the rooms stayed away until somebody left and came back again. It affected tracked phones as much as movement.

## [2026.9.8] - 2026-09-08

### Added

- **Any single light in a room can now hold its own brightness, warmth or daylight-curve rule for a period, and the room keeps commanding everything else as before.** A reading lamp sits at 30 % while the rest of the room runs at 70 %; a ceiling light is off at night while the rest stays on. A level belongs to one light and never to a group, so a bulb reached through two groups holds one value and shows it under both, and a group of groups is the lights at the bottom of it. For one light in one period the answer is its own row where it states the value, then the room's, then the schedule; brightness and the curve flag travel together, so a lamp pinned to a number is not silently overruled by a curve the room follows, and warmth travels alone. The room page grows one line at the foot of its levels table, *Adjust lights individually*, offered only where the room reaches more than one light: it opens the engine's own settled list, a lamp as one line and a group as one line saying how many lights are under it and how many are set differently, each opening the same period table for that light alone. A light the room no longer reaches keeps what it was set to and is listed with a *Remove it* button. Nothing is stored for the checkbox itself — the rows are the fact — and unticking it says how many lights it would forget first. The ten-second period test resolves per light too, so it shows the room as it will really be lit. **A document naming no light levels reaches Home Assistant with the identical service calls, in the identical order, through movement, a boundary, the warning dim and the off**, which is what lets this reach a house with people in the rooms: nothing moves until somebody ticks the box in one. Where lights under a group are commanded individually the group entity still receives the detector's expectation and no command, or its re-publication of a member's change reads as a hand at a switch. A light set to nothing goes out as an off rather than a turn-on at nothing, which Home Assistant carries out as a turn-off against an on-expectation. The new `LightLevels` key on an area is additive and omitted from the file when empty, so an older build reads it as silence and commands every light at the room's level, exactly as it did before.

## [2026.9.7] - 2026-09-06

### Added

- **A room page can switch its own lights on, and its enable toggle no longer reads as the way to do it.** The toggle says **Enable room** and is drawn as a quiet outlined pill with a state lamp rather than a switch, so it cannot be mistaken for a lamp control; beside it sits a filled **Light on** button that lights the room exactly as walking into it would — the current period's levels through the daylight curve, or the room's motion scene where it names one — and leaves it on the room's own vacancy timeout, which the button's own help text states as a number. It goes out through the engine's ordinary lighting path, so the detector's expectation is declared per light and the room never reads its own command as a hand at the switch. A press defeats the conditions the engine judges — not dark enough, sleep mode, a blocking entity — and is refused, with the reason on screen, under the master switch, in a room that is not enabled, in an away house, and while a guest scene holds the room.

### Changed

- **Brightness is stored as the 0-255 value Home Assistant accepts, so the fine-adjust handle can save what it sets.** The document holds `Brightness` where it held `BrightnessPct`; a whole percent covers two or three raw steps, so six steps up from 40 % used to show `( 108 / 255 )` on the handle, write `42` to the file and re-arm from 107. Everything a person reads at a glance is still a whole percent — the room's level row, the schedule, the sentences — and the handle is the one surface that names the byte, now taken from the stored value rather than from the rounded readout. The daylight curve endpoints and the pre-off dim factor are unchanged and stay in percent.

  **A document written in percent keeps commanding exactly what it commanded.** The old key is still bound on load and is simply never written again, so nothing converts underneath a running house; the byte grid is reached at the next ordinary save. Percent and raw are not a lossless pair — 74 of the 101 whole percents come back as a different number after a trip through a byte — so what the save holds is the part that matters, over every whole percent: the byte the lamp lands on, and the whole percent every readout shows. A hand-edited half percent is the one shape that reads differently afterwards: 62.5 % lands on 159 and reads as 62 rather than 63, which is 0.15 of a percentage point of light. A document stating both keys can only come from a hand edit; the raw one wins, the percentage is dropped with a warning, and the file is written back without it.

### Fixed

- **A room's period rows: the zero mark now sits on the rail at zero, the rail is painted at all, and the fine-adjust handle names the value it is moving.** The mark that names the house-default end was a separate element standing to the left of the whole control while the pocket it named was drawn inside the rail; it is now a graduation on the rail itself, at the point the thumb docks on 0 %, with the pocket continuing left past it. Getting it there needed the thumb's own half-width inset, which the old arithmetic ignored — measured at 390px, the pocket seam sat 9.6px left of where the thumb actually lands. Two things had also meant that none of this reached the screen: only the last layer of a `background` may be a colour and the pocket's recess was one in a middle layer, which took the whole shorthand down, and in `::-webkit-slider-runnable-track` a percentage inside a `calc()` resolves against a zero-width box, so the accent fill collapsed to nothing. The rail is drawn on an ordinary element now, and one rule replaces four vendor-specific ones. The period name and the curve question no longer sit against each other, the number has air before it, and the handle that steps single 8-bit values shows the raw one it is on, as `( 108 / 255 )`, live while it is dragged and gone when the gesture ends. No row is taller: at 390px the row in force stays 156px and the row carrying an off-ladder number came down from 179 to 156.

## [2026.9.6] - 2026-09-05

### Added

- **A feedback link in the top bar, on every page.** It opens a new GitHub issue on this repository,
  in a new tab, prefilled with the running version — nothing is submitted from inside the app
  itself. Below 560px it shows as its glyph alone, so the bar still fits a phone in two rows.

### Fixed

- **A room's per-period level row is two lines on a phone instead of eight, and the house-default pocket can be dragged into again.** The period name, its start time and the curve question share one line and each rail carries its number beside it; ticking the curve drops the rail entirely rather than replacing it with a sentence, and the Test button stays. The readout printed the value twice ("the schedule's 100 % 100 %") because a class rule setting `display` beat the `hidden` attribute, and the unlit rail measured 1.32:1 against the card, so only the thumb was visible — it is 4.49:1 in dark, 3.11 in light and 4.43 in 0z0 now. A press-and-hold anywhere on a brightness rail armed the fine-adjust handle after 450 ms and handed it pointer capture, after which the coarse rail could not move for the rest of that gesture and its nudges clamp at 0 % and can never mean *borrow*; the hold now requires the press to land on the thumb, and is withheld entirely while the rail sits in the pocket.

## [2026.9.5] - 2026-09-05

### Fixed

- **A snapshot rebuilt from a live `adaptive_lighting_area` event carried away-mode and forced-mode as
  `null`, even when the engine had just published them.** `HaStatePublisher` put `is_anyone_home` and
  the five `mode_forced_*` fields on the wire, but `AreaSnapshotEvent` had no properties for them, so
  `ToSnapshot()` silently dropped `AreaSnapshot.IsAnyoneHome` and `AreaSnapshot.Forced` on every
  rebuild — the away-mode and forced-mode UI reading live snapshots never saw either.
- **`FakeHaContext`'s entity-state recursion budget is on by default**, at 10000, rather than opt-in per
  test. A future test that builds a self-referencing group without setting `StateReadBudget` itself is
  now caught in flight instead of hanging the suite. The default is measured against the widest
  legitimate use in the current suite — a virtual-time simulation polling state on every scheduled tick,
  2821 reads at its busiest — with over 3x headroom.
- **A hand-set colour on a colour-channel fixture survives a period test.** `LightCommand` now
  carries an optional colour-channel vector alongside brightness and colour temperature, and a
  period test reads a fixture's current `rgb_color`/`rgbw_color`/`rgbww_color` back into it before
  running, the same way it already reads brightness and colour temperature. Previously the vector
  had nowhere to go, so a room with no colour temperature to fall back on came back from a test at
  neutral white.
- **A room's Test countdown survives leaving the page.** It used to be drawn from the page's own
  component state alone, which Blazor drops the instant the component is destroyed — navigating away
  and back within the ten seconds showed plain Test buttons while the engine's own return was still
  pending. The engine now publishes which period is under test and when it ends, so a fresh page load
  or a navigate-back redraws the same countdown a page that stayed open would show.

### Removed

- **`NullableNumber.razor` and `PresetSelect.razor` are gone from the web project.** Neither component
  was reachable from any page; `NullableNumber` was the only remaining consumer of `PresetSelect`, and
  removing the pair takes their six dedicated tests with them.
- **`ModePreview.PreviewBrightness` and `PreviewKelvin` are gone.** No page rendered either field, and
  a house mode no longer has a single brightness/colour-temperature answer to show now that the
  daylight curve is a per-room choice. `ActivePeriodName` and `IsOffPreview` stay: both are still
  house-level, single-valued facts, and the tests exercising them cover the mode preview's actual
  period-resolution logic rather than a display field nobody reads.

### Internal

- **`CircadianCalculator.PeriodsAcross` has direct tests.** It was exercised only through the web
  schedule and board views. Eight tests now cover the schedule-order case, a stretch crossing
  midnight, sun-anchored boundaries resolved against one day's sun times, an empty and a
  single-period table, the override, and the per-day hold rule it shares with `NextBoundary`.

## [2026.9.4] - 2026-09-05

### Added

- **The brightness rail carries a fine-adjust satellite handle.** Press and hold the primary
  thumb, and a small handle appears beside it that moves the value in single 8-bit
  raw-brightness steps (Home Assistant's own 0-255 scale), rather than jumping between the
  sixteen named presets. Releasing it, or pressing elsewhere, dismisses it. Colour temperature
  has no equivalent raw unit and does not get the handle.

### Changed

- **The house-default position on an inheritable preset rail now sits in its own recessed pocket
  before the 0 % mark, instead of on the leftmost stop of the same 0-100 % rail.** It reads as
  genuinely outside the real range rather than as the dimmest setting, while staying one
  draggable control.
- **The number beside a preset rail now tracks the thumb while it is being dragged**, rather than
  sitting stale until the drag is released.

## [2026.9.3] - 2026-09-03

### Changed

- **The daylight curve moves from a house-wide, per-period choice to a per-room, per-period one.** A
  room now follows the curve for one of its own periods through that period's own row on the room's
  page (`RoomLevelOverride.FollowDaylightCurve`), never through anything on the period. A period keeps
  exactly one house-wide `BrightnessPct` again, as it did before the curve existed, and two rooms can
  now run the same period two different ways — one on the curve, one on its own number.
  `TimePeriodConfig.UseDaylightCurve` is retired; a document still carrying it loads unchanged, with
  the key reported and dropped on the next save.
- **A room's own per-period brightness now reaches the lamp when that room has not put the period on
  the curve.** Previously it was discarded whenever the period itself was on the curve, whatever a
  room's own row asked for, because the choice lived on the period rather than the room.
- **The "nothing to read" warning now names the rooms that actually follow the curve**, rather than
  every room in the house whenever any period was on it.

## [2026.9.2] - 2026-09-03

### Added

- **Set-up offers a room that has lights and no movement sensor**, where before it proposed only rooms with
  both. Each such room says on its own row that it never lights itself, and one line under the table explains
  what it does instead: the wall switch lights it, and the hold is what ends it.

### Changed

- **A boundary between a period on the daylight curve and one stating a percentage eases instead of
  stepping**, and it eases from where the curve actually left the light rather than from the stored number the
  curve period keeps but does not use.

- **A sleep-clamp period that follows the daylight curve takes its night ceiling from the curve**, not from
  that stored number. With the boundary above, a curve period's stored percentage no longer reaches a lamp by
  any path, so the interface's promise that it is kept and does nothing is now true without qualification.

- **A period waiting for movement eases from the moment somebody arrived**, rather than from a boundary an
  empty house went by. The blend keeps its full length and so finishes later than a clock-started one would,
  instead of arriving part-way through.

- **A settings row is its name and its control**, with the explanation behind the ⓘ rather than printed under
  every setting. An entity list takes the card's full width instead of running off the edge on a phone, and
  two help lines that showed their HTML escape now read as the punctuation they meant.

- **The durable log rolls daily and keeps a fortnight**, replacing one 10 MiB file plus a single rotated
  generation that held between four and eight days. File names carry their date, so the old undated pair is
  removed at the first start on this version. The cost is disk: a 20 MiB ceiling becomes 60 MiB, about 37 MB
  at the rate a house actually logs.
  - `CircularLogSink` and `CircularLogWriter` are replaced by `DurableLogFormatter`, `DurableLogFile` and
    `LogFailureReport`. It is a change to the package's public surface, and no house names any of them.

### Fixed

- **Every filter button on the Activity page removes what it counts.** A report belongs to one category rather
  than to several, so the number beside a button is how many lines switching it off takes away, and the eight
  add up to what the page holds. The dashboard summary no longer repeats in words a turned-down movement the
  lanes beside it already mark.

- **A period that names no rooms for its movement-led start no longer writes an empty `StartsOnMotionAreas`
  into the document.** An existing document carrying the key still loads and still means what it meant; the
  next save drops it.

- **The three self-referencing-group tests in the entity resolver's suite are bounded by the number of entity
  states the walk reads**, not by a wall clock, so a loaded runner cannot turn them red.

## [2026.9.1] - 2026-09-02

### Added

- **A room that has lights but no movement sensor is set up and runs**, where before it was refused and
  disappeared from the interface. Nothing there ever lights itself; switching its lights on by hand puts the
  room on the ordinary manual hold, and the lights go off when that hold runs out. A room with no lights at
  all is still reported as a room that could not be set up.

- **A Test button on every period row of a room page.** It puts that period's brightness and warmth on the
  room's real lights for ten seconds and then hands the room back to the engine, so a setting can be judged in
  the room rather than read off a slider. Nothing about the room's state changes: no manual hold is started,
  none is cleared, and no countdown is disturbed.

- **A period test runs while somebody's own levels or a house scene are holding the room.** The room's levels
  are read before the test and put back after it, and the manual hold expires exactly when it would have.

### Changed

- **The room's brightness and warmth are stepped sliders, laid out as a table**, with *Period*, *Brightness*
  and *Warmth* said once at the top instead of on every row.
  - The leftmost stop means *follow the schedule*. It is drawn so it cannot be read as the dimmest setting —
    hatched rail, hollow thumb, a lit cap at the end of the rail, and the borrowed number in words rather than
    as a set value. **The separate revert button is gone**, the stop being the way back.
  - The schedule editor takes the same sliders, without that stop: the house's own schedule has nothing above
    it to borrow from.
  - **2500 K and 5000 K are dropped from the warmth stops.** Neither carries a name, and on a rail an unnamed
    step is a position the thumb has to cross to reach one that means something.

## [2026.9.0] - 2026-09-02

### Added

- **A manual change can hold a room until the movement clears, instead of for a fixed time.** *Manual changes
  hold* offers two answers: *until the room empties*, which waits for the same quiet as *Lights stay on for*,
  and *for a set time*, which is the clock it has always been. Offered per room and for the house, on the room
  page, the House tab and in the plain-English sentence.
  - Under *until the room empties* the level a person set stands while anyone is still in the room — every
    movement restarts the wait — and is handed back as soon as they leave. The room then does what it does for
    any empty room.
  - The room page **hides the length while the hold waits for movement** and keeps it in the document, so
    switching back restores what was typed.
  - **This is the new default**, so a house that has never named the setting follows movement after upgrading.
    A house that prefers the clock sets *for a set time*, per room or for the whole house.

- **A setting the schema no longer has is shown on the Configuration page**, not only written to the log. The
  page names the key, says what it stopped doing, and says that saving once drops it. Every retired setting is
  covered, and document-wide warnings now reach the page in general, where before they reached the log alone.

### Fixed

- **The next boundary is resolved against the day it falls on.** A period waiting for movement was matched
  against the previous day's instance, so a start whose own day had not begun was still woken for, and one
  held back the day before dropped out of the schedule.

- **A room that is switched on but cannot be set up — no lights assigned to it in Home Assistant, or no motion
  sensor — is reported once**, rather than at every engine start.
  - The rooms already reported are remembered in a note beside the configuration document. A room whose
    problem changes is reported again, and a room that resolves is forgotten, so a later regression is
    reported afresh.
  - The card is titled **rooms that could not be set up**, because the rooms it names are switched-on rooms
    that failed setup, not rooms the owner switched off.

## [2026.08.0] - 2026-08-27

### Added

- **The Configuration page shows the running package version.** A deployed instance can be identified without
  inspecting the DLL.

## [2.0.0-preview.6] - 2026-08-26

### Changed

- **The daylight curve is now a per-period mode, and replaces the per-room lift.** Every period carries one
  choice: *specify brightness*, which is its own percentage and the default, or *use daylight curve*, where
  the light outside decides the level instead. Several periods may claim the curve, and one curve spans them
  all.
  - The curve **replaces** the level rather than adding to it, so both of its ends are free across the whole
    0–100 %: `LuxBrightnessMinPct` at `LuxBrightnessStartLux` and below, `LuxBrightnessMaxPct` at
    `LuxBrightnessFullLux` and above, shaped by `LuxBrightnessGamma`. There is no ceiling any more, and the
    plan's brightest period no longer bounds it. A bright end set under the dark end makes the curve fall.
  - A period on the curve **hides its own percentage and keeps it in the document**, so switching back
    restores what was typed.
  - **The curve's dark end is seeded from the period that claims it** — half that period's own percentage,
    clamped to 0–100 % and rounded to one decimal, so a 15 % night starts the curve at 7.5 % and a 90 % day
    at 45 %. It fires only as the curve goes from unused to used: a second period joining leaves the value
    alone, since it may have been dragged into place by then, and turning the curve off everywhere and on
    again seeds afresh. Only the house default is written, so a room stating its own dark end keeps it. This
    is an editing action, so a hand-written document runs untouched and the schema default stands as the
    reserve for one where the curve was never claimed through the editor.
  - The curve diagram is shown on a room's page only while at least one period claims the curve.
  - **The reading comes from the house's outdoor sensor.** An indoor sensor measures the room's own lamps, so
    the curve would chase itself. A room may override it with `DaylightSensor`, chosen from any light-level
    sensor in the house. A document where a period claims the curve and no sensor is named is warned about,
    naming the rooms with nothing to read.
  - The captions, setting names and help texts around the curve are rewritten in plainer, shorter wording.

- **A room's night behaviour is one three-step control**, a rising ladder — *Normal*, *Dims*, *Dims and stays
  off* — in place of two checkboxes where the second only meant anything with the first set. The impossible
  combination, refusing to come on without holding the night limits, can no longer be picked.
  - **The document is unchanged and no house behaves differently.** Each step writes the pair the checkboxes
    always wrote: `RespectSleepMode` and `SleepBlocksAutoOn`, false/false, true/false, true/true. A file
    already holding the block without the clamp loads and runs exactly as before, and the control shows it as
    the top step.
  - The wording in the settings row, the room sentence, the roll-call verdict, the sleep-mode help and the
    docs site is plainer.

### Removed

- **`LuxBrightnessEnabled` is gone.** The period decides alone; one mechanism replaces two. A document still
  carrying the key loads unharmed — it is an unmatched key, which is silence — and the next save drops it,
  with one warning logged on load saying what to set instead.
  - **No migration is attempted, deliberately.** The old switch was per room and the new mode is per period,
    which is house-wide, so there is no faithful translation. A house that had the lift on in some rooms has
    it nowhere until a period is put on the curve. The curve's anchors, exponent and per-room overrides all
    survive the upgrade untouched.

### Fixed

- **The dashboard's schedule ribbon draws the periods the engine is running.** The band laid the day out of
  its own copy of the boundary rules, so a period still waiting for movement was drawn from its configured
  *Starts*, and under Home Assistant's period authority the dropdown's period never reached the band at all —
  the ribbon named one period while the engine ran another. `CircadianCalculator` now answers with the periods
  in force across a stretch, out of the same table every other answer comes from, and the band only turns
  those into percentages.

- **Six defects in the daylight-curve editor.**
  - The chart's footnote sent the reader to *All settings*, which holds no *Daylight sensor* row. It names the
    fold that does.
  - A period holding 62.5 % read as two different numbers on two surfaces beside each other. Both round
    through one helper, away from zero, so it reads 63 % in each, and the save pass stores the whole number.
  - The shaping phrase described the exponent alone, so a curve dragged to fall was still said to rise. It
    carries the direction between the two anchors, in the caption and in what a handle reports to a screen
    reader.
  - A handle standing at either end of the axis was drawn across its own label, behind a rectangular focus
    ring. It is held inside the plot, and the ring is round.
  - The gesture surface stopped where the plot did, leaving a handle on the boundary with nothing to aim at.
    It reaches a margin past the plot on every side, and a pointer on that margin reads as the plot's edge.
  - The write confirmation floated over the caption it was meant to sit beside. It sits in the card head,
    beside the room page's other save states, and nothing is pinned to the viewport.

### Internal

- **Debug data ships inside the assemblies, so a stack trace from a deployed house resolves to a line
  number.** `DebugType=embedded` replaces the four `.snupkg` symbol packages, which GitHub Packages has no
  symbol server to serve and the release push discarded on every run. Source Link is unchanged and is what
  maps the embedded data back to the repository. The cost is a larger assembly in every deploy: the four
  packaged DLLs go from 1 099 264 to 1 462 272 bytes in total, the largest single rise being
  `AdaptiveLighting.Web.dll` at 692 224 → 973 824.

## [2.0.0-preview.5] - 2026-08-22

### Added

- **`AdaptiveLighting.NetDaemon`: a fourth package binding the engine into a host in one line.**
  `builder.AddAdaptiveLighting()` registers the engine, the UI, static web assets and a DataProtection key
  ring; `app.UseAdaptiveLighting()` maps the assets, antiforgery and the Blazor endpoint. Removes 59 identical
  lines from a host's `program.cs`.
  - The key ring lands beside the lighting document, under `AdaptiveLighting:ConfigPath`. It tolerates the
    directory not existing yet as long as the parent does, matching `LightingConfigPath.Resolve`.
  - The port is bound by the package from `AdaptiveLighting:Port`, defaulting to 10000; `0` opts out for a host
    that binds Kestrel itself. The unauthenticated-listener warning is logged at every start, naming the port.
  - `UseIsoTimestampLogging()` is a separate call, chained after the host's own logging. It replaces that
    logger rather than adjusting it; placed first it loses every Debug line.

- **File logging survives a restart.** `UseIsoTimestampLogging()` also writes every line to
  `/config/adaptive-lighting/log/<stem>.log`, beside the configuration document and outside the deploy folder.
  A host with no `AdaptiveLighting:ConfigPath` keeps the console alone.
  - Two files and a hard 20 MiB ceiling: one active file capped at 10 MiB and one rolled generation the next
    rotation overwrites. No numbered series, no date in a name, no retention count. At a measured 170 bytes a
    line that is 12 000 lines guaranteed and about 24 000 at best.
  - The sink renders each event from its message template and named properties and never calls
    `RenderMessage`; the writer takes no free text. Every value crosses a filter dropping credential-shaped
    names whole and credential-shaped values in place — a JWT, a `password=` pair, a URL's user info, a long
    opaque mixed-case run. Entity ids, paths and Norwegian area names are unaffected.
  - Every line carries the full ISO date, `2026-08-05 00:03:12.000+02:00`, one physical line per event with
    newlines flattened.

- **The exclude label works on a Home Assistant area, not only on entities.** An area whose own registration
  carries `Global.ExcludeLabel` (default `adaptive-exclude`) is treated as not there: auto-discovery never
  proposes it, resolution refuses it before discovery runs, and the orchestrator counts it like a switched-off
  area rather than a fault. Intended for whole-house helper areas whose groups hold other rooms' sensors.

- **A room that refuses to switch off says what is holding it.** `KeepLitWhenOn` cancels the off and clears
  the countdown, which previously left the room page's next-line silent. It now reads *"Won't switch off while
  the television is holding the lights on."*, and the evidence table gains a **Held on by** row with the
  holder's friendly name.

- **An orphaned level row can be moved to a real period, not only deleted.** A row naming a period the
  schedule no longer has offers *move it to…* beside *Remove it*, listing only periods that room states nothing
  for, and carries brightness and warmth across.

- **A period can wait for movement instead of starting on the clock**, from the schedule editor.
  Previously `StartsOnMotion` could only be set by hand-editing the document.
  - *Wait for movement before starting* sits beside the period's *Starts*, which it overrides.
  - *Movement in* names the rooms whose movement may start it, offered from this document's own rooms and
    stored by area id. Empty means any room the engine watches. An unknown id is marked.
  - The collapsed card reads *06:30 · waits for movement in Kitchen or Hall*.
  - Dormant under Home Assistant's period authority, and the toggle says so.

- **A room can run a scene instead of switching on, and another instead of switching off.** Two optional
  per-room dropdowns under *Movement*: *Run a scene instead, on movement* and *Run a scene instead, when
  empty*. Both off by default.
  - Each replaces one transition and nothing else. A movement scene replaces the commanded brightness and
    warmth, and neither the circadian tick nor a house-mode change re-aims the room while its scene stands. An
    empty scene replaces the switch-off at the vacancy timeout, and the preceding warning dim does not run.
  - They are independent: only an empty scene means normal lighting settling to atmosphere; only a movement
    scene means the scene on entry with the usual dim and off.
  - Every gate that could refuse to light the room still refuses — master switch, room switch, empty house,
    sleep, the darkness gate, `IgnoreWhenOn`.
  - An empty house still switches the room off; `SkipAwaySweep` keeps its meaning.
  - `KeepLitWhenOn` blocks the empty scene exactly as it blocks a switch-off; the deferred transition that
    lands when the hold releases is the room's current off-transition.
  - Switching a scened room off by hand is obeyed. The scene's own light changes are declared to the override
    detector first.
  - The engine publishes `scene_applied` on `adaptive_lighting_area` while a room sits on a scene, reporting no
    brightness or colour temperature.
  - A scene that is not a `scene.*` entity, or that Home Assistant does not know, is a warning; the room still
    lights by its own levels.

- **A record of when each entity was last heard from**, in a new `AdaptiveLighting.LastSeen` module.
  Home Assistant resets `last_updated` and `last_changed` on every restart: measured 2.3 hours after a restart,
  the oldest timestamp among 51 motion sensors was 2.30 hours, so a sensor dead for a week was
  indistinguishable from one that reported five minutes before the restart.
  - Restarts are recognised from the shape of the whole entity population — a running house spreads timestamps
    over hours or days, and a restart collapses that spread. `homeassistant_start` is honoured when it arrives.
  - For five minutes after a restart nothing advances; every entity keeps the record it had.
  - "The value did not change" is never read as "it did not report": a light-level sensor at a constant 3 lx
    all night counts as alive.
  - Persisted as JSON in `last-seen/` beneath the configuration document's directory, split into
    `<document>.last-seen.<bucket>.json` rather than one file past 250 motion entries. Lights, motion sources
    and light-level sensors have buckets by rule; everything else is filed by `device_class`
    (`temperature`, `battery`, `door`, `power`) or, with no class, by domain (`person`, `sun`, `automation`,
    `script`); anything with neither lands in `other`. Written through an atomic move, no backups, batched to
    one flush every five minutes plus one on shutdown, ~45 KB for a 300-entity house.
  - The bucket name reaches the file system, so it is sanitised against an allow-list and fingerprinted when
    anything is dropped or truncated; two device classes cannot collide onto one file. An emptied bucket takes
    its file with it, which is also how a cache from the earlier four-file layout upgrades.
  - A missing or corrupt file costs only the history in it: every answer degrades to "we do not know", and
    `HasBeenSilentFor` returns `false` for anything unknown.
  - Nothing consumes it yet; it is registered by `AddLightingWeb` so history accumulates before the first
    consumer.

- **A theme picker**, at the right-hand end of the top bar, with a third palette beside light and dark.
  - *Follow the system* is the default: no `data-theme` attribute, `prefers-color-scheme` answers.
  - **0z0 tech** is the new palette — blue-black surfaces, a teal accent, monospace type throughout. State
    colours remain the app's own.
  - The choice is kept in the browser, not in the configuration document.
  - No flash on reload: a blocking script in the document head sets `data-theme` on `<html>` before the body is
    parsed, which a Blazor Server app needs.

- **An activity page**, at *Activity* in the top bar: recent engine decisions as a timeline, newest first,
  grouped by day, with room and time down the left. Each row says what happened and, where the engine declined,
  why — *Too bright to switch the lights on · lux 86, dark below 40*.
  - Fed by the same `adaptive_lighting_area` events the dashboard receives. No new subscription, no log file
    read, engine unchanged.
  - Bounded to the most recent 500 reports; the page says when it is holding the cap.
  - A room filter, and an empty state explaining that a newly set-up house has every room switched off.
  - New reports are counted as they arrive but inserted only on a button press.

- **Brightness that follows the daylight.** A room can brighten as it gets lighter outside. Off by default.
  - Five per-room settings, inherited from *Defaults*: `LuxBrightnessEnabled`, `LuxBrightnessStartLux` (at or
    below it, the schedule is used unchanged), `LuxBrightnessFullLux` (at or above it, fully applied),
    `LuxBrightnessMaxPct` (the brightness it is raised toward) and `LuxBrightnessGamma` (the curve's shape).
  - The interpolation is on `log10(lux)`, not lux, because perceived brightness is roughly logarithmic. With
    anchors at 100 and 10 000 lx, 1 000 lx is exactly halfway up the curve.
  - It raises, never lowers. The period's `MinBrightnessPct`/`MaxBrightnessPct` still bind — a night period
    capped at 30 % stays capped at 30 % — and sleep mode's clamp still wins.
  - The reading comes from the room's own lux sensor, otherwise from `Global.OutdoorLuxSensor`.

- **A note when a room is switched on**, on the House tab's room row and the room page, saying how many lights
  the room will command and naming every one.
  - Lights that look like something other than room lighting are marked with a reason: status LEDs and
    indicators, a trailing `_led` on an id, a colour channel of a lamp the room already commands whole, and a
    light inside an appliance. Measured on one house: 13 of the living room's 19 lights — three access-point
    LEDs, four board indicators, five WiZ channels and the fridge.
  - Advisory, never a filter. `entity_category` is not exposed by HassModel, so every rule is a name
    heuristic. The rules are asymmetric: accusing needs a whole word, excusing needs only a substring.
  - It recommends a *Room light* label in Home Assistant, named under *House › Finding lights & sensors › Only
    manage lights with*, and states that the setting reaches every room. A house that already names an include
    label is not told again.
  - Dismissible, and a room already read is not raised again. Switching a whole floor on raises nothing.

### Changed — action required

- **Periods and house-mode options carry an `Id`, so renaming is free.** A period's name used to be the key
  every reference used, so renaming one broke a room's levels, a mode's dim-while-asleep period, a reset
  trigger or a dropdown mapping. Ids are minted once, never shown, and every reference points at them. Names
  are display only and two periods may share one.
  - **The file is migrated on the first start after upgrading, once.** Ids are filled in, references repointed
    at what they already resolved to, and the previous file kept as the usual `.bak`. Later starts change
    nothing. A reference that matched nothing is left as it was and reports what it always did.
  - **The old key names still parse**: `Period` → `PeriodId`, `SetsMode` → `SetsModeId`, `ClampPeriod` →
    `ClampPeriodId`, `ResetOnPeriodStart` → `ResetOnPeriodStartId`. Ids read as `night-3c9f`, not as a GUID,
    so hand-written YAML can use them.
  - **A house-mode option's `Value` is unchanged** and still matches Home Assistant, so renaming the option in
    Home Assistant still needs re-pointing here.

- **A room counts as dark below 1000 lx, not 40.** The gating reading is usually not a reading of that room:
  most houses have one outdoor lux sensor and many rooms with none. One outdoor sensor measured over 30 hours
  sits at 1–3 lx at night and 1000–3706 through the day, and it is shaded — an unobstructed one would read
  10 000–50 000. Against 40 lx every room read *not dark* from first light until dusk while sitting genuinely
  dark. A room whose sensor really does measure the room wants a low number, set on that room.

- **The house-wide outdoor lux sensor is no longer a silent fallback.** `Global.OutdoorLuxSensor` used to be
  handed to every room that resolved no lux sensor of its own. A room now opts in with **`FollowOutdoorLux:
  true`**.
  - A room with no lux sensor is simply dark: the lux half of its gate stops holding it back. Under
    `Darkness: Either` such a room behaves as `Always`; under `Lux` a sensor that exists and will not read
    still falls back to the sun.
  - Existing documents are not rewritten. A document naming an outdoor sensor no room follows gets a
    validation warning saying what changed and how to restore it.
  - The daylight brightness curve reads whatever the darkness gate reads, so a room following the outdoor
    sensor for its level opts in the same way.

- **A room with several light-level sensors averages them instead of using none.** An area with more than one
  candidate previously used neither, which disabled the lux gate in 8 of 17 rooms on one house. The average is
  **geometric**: 170 lx and 3000 lx average to 714 rather than 1585, and those fall on opposite sides of a
  1000 lx threshold. Non-positive readings are dropped before the average; a room whose every reading is zero
  is 0.
  - Dead sensors are dropped first: no state, `unavailable`, `unknown`, or silent for longer than
    `Global.LuxSensorStaleAfterMinutes` (default two hours). Silence is judged on `last_updated`, not
    `last_changed`. Nothing is called dead until the engine has been watching for at least that window.
  - **Illuminance only.** Measured on one house, 30 of 51 motion sensors had not reported in over two hours and
    every one was healthy, because a motion sensor reports on change. Motion's only test for death stays no
    state / `unavailable` / `unknown`.

### Changed

- **The room page carries less standing prose, and its sections are in reading order.** *How this room
  behaves* leads the settings, with *All settings*, *In this room* and *What happened here* together at the
  foot of the page. The lines that reported nothing having happened yet are gone; *"Movement in the dark turns
  the lights on."* is now *"Awaiting movement."*; the levels lede is a count rather than a sentence; a period's
  boundary sits bracketed beside its name, *"Morgen [06:45]"*. A write is confirmed by a brief toast at the
  foot of the screen — the Configuration page's confirmation, floating alone — so the card heads carry only a
  pending or refused save. No engine behaviour, no commands and no configuration schema change.

- **A period arrives at its boundary, not on the next tick.** The engine schedules a wake-up at the next
  boundary and re-arms for the one after; the house mode a period sets, the period helper and every lit room
  all move at the boundary. Previously a period arrived up to a whole `CircadianTickSeconds` late — measured on
  a 300 s tick, six boundaries landed between zero and four minutes late. `CircadianTickSeconds` stays as the
  safety net, picking up a table a save rebuilt and a clock corrected after an outage. Start-up still resolves
  the running period from the clock, and a boundary crossed while the engine was down is still caught there.
  Across DST: a boundary in the spring-forward gap arrives when the gap ends, and one in the ambiguous autumn
  hour resolves as standard time.

- **A sun-anchored boundary moves when the sun does, without waiting for a tick.** The engine watches the sun
  entity's `next_rising` and `next_setting` and re-evaluates the moment either changes. Each area watches its
  own `SunEntity` and the mode brain the house's. Elevation and azimuth are ignored: no boundary is anchored to
  either, and watching them would wake the house 2 880 times a day instead of two to four. It re-evaluates
  rather than merely re-arming, because a sun time can move backwards past now. A house naming no sun entity
  keeps the tick; a sun entity Home Assistant does not have yet is adopted when it appears.

- **The dark theme separates its surfaces and lifts its secondary text.** A card sat 1.08:1 against its page,
  and `--muted` sat at 8.69:1 on a panel. The page goes darker, panels lift, and `--muted` moves with them,
  because lifting panels alone takes muted text down to 7.96:1. Measured over 120 rendered text nodes: median
  8.69 → 10.12, nothing below AA, panel-against-page 1.08 → 1.27. Light and 0z0 are untouched.

- **Picking a house-mode helper no longer rewrites the option list**, and the *Use the helper's options* button
  is gone. It invented mappings and dropped the settings of every option the new helper did not also offer. The
  cards render a row per live option and mark stranded ones. The drift notice stays as a description.

- **Chart labels keep their size on a phone.** Labels in the daylight and lux charts were sized in SVG user
  units: measured at 390 px, the daylight chart's 9-unit type rendered at 3.8 real pixels. They are now derived
  from the chart's own rendered width and keyed to the chart rather than the window. Desktop rendering is
  unchanged, measured at 1280 px. Browsers without container queries keep the old behaviour.

- **A period with `StartsOnMotion` no longer begins at its `Start`.** Previously only the house-mode brain read
  the flag, so the clock still entered the period on time.
  - The previous period keeps running until somebody moves in one of `StartsOnMotionAreas`, and then the
    period begins whole: brightness, warmth and `SetsModeId` together, for every room. An empty
    `StartsOnMotionAreas` still means any room the engine watches.
  - It falls through on its own: the next period's `Start` overtakes a period that never began.
  - Still once per local day, nothing at all under `PeriodAuthority.HomeAssistant`, and never before the
    period's own `Start`.
  - A document where every period sets `StartsOnMotion` now warns.
  - **Restarting inside such a period no longer re-fires it.** The day latch is seeded from the note of which
    period the last run ended in, and movement writes that note at once rather than at the next tick.

- **Groups are preferred for motion and light-level sensors, as they already were for lights.** The same code
  for all three domains: transitive membership, a cycle guard, a clip on any group reaching into another area,
  and widest-coverage selection between overlapping groups. Fixes a case where a `motion` group of two sensors
  plus both members meant one wave of a hand fired the area three times.

- **Several entities on one Home Assistant device are one piece of hardware, and only one is used.** Measured
  on one house: five light entities in the office — an RGBW fixture's combined entity beside its own colour
  channels — are one device, and all five were commanded. A group claims the devices of everything beneath it,
  so loose entities on the same fixture drop. Where no group covers a device, the entity its siblings extend
  with an underscore wins, then the shortest id. Motion is exempt: a device there is a controller, and a
  multi-zone presence sensor exposes genuinely different zones.

- **Movement into a room the engine will not light leaves a row on the activity page**, naming what stopped it:
  the master switch, the room's own switch, an empty house, a guest scene, a sleeping house, a named entity
  that is on, or the room being bright enough. Bounded on the reason, not the reading: one report per area per
  change of the refusing gate, so forty walks under one unchanged block produce one row and a lux value
  drifting from 900 to 980 produces none. The bound resets once the room lights.

- **Rooms are called what Home Assistant calls them.** An auto-discovered room writes only its area id, so the
  room page heading, the board's lanes and the activity log's room column read the slug. The name is now
  resolved in one place: a `Name` in the document wins, then the registry's name, then the area id. Resolved on
  read and never written to the document, so renaming an area in Home Assistant renames the room here.

- **Picking lights and sensors by hand offers the room's own entities**, with a tick-box widening to the whole
  house. On one house that is 3 candidates instead of 164. Anything already picked stays listed and removable
  even outside the scope. *Blocked while on* stays house-wide.

- **The all-rooms defaults and *Finding lights & sensors* moved from Areas to House**, which now holds the
  settings there is exactly one of. `?section=defaults` follows them, the Areas lede says where they went, and
  the room page's settings reveal links to the baseline.

- **The text is larger, and the quiet text is easier to read.** Every size in the type scale moves up a step —
  the uppercase section label 11 → 12.5 px, help lines and timestamps 12.5 → 14, dense settings rows
  13.5 → 15 — and the muted colour lifts in all three themes. Muted text on the page background measures
  9.41:1 on Dark (was 6.51:1), 6.05:1 on Light and 8.70:1 on 0z0. The commissioning column heads take the
  tokens instead of hardcoding a size.

- **Dropdowns that offered *Type as text* no longer do.** Brightness gained **0% (off)** in its place. A value
  already in a document that the list does not offer still shows and is still kept.

- **A period's *Starts* no longer repeats itself.** The line under the picker is shown for starts that need
  explaining and suppressed for a plain clock time.

- **The last-seen cache moved into `<config>/last-seen/` and stopped keeping backups.** One configuration
  folder held about 160 files, half of them `.bak` copies. The cache writes one file per bucket into its own
  subfolder through an atomic move, with no `.bak` beside it.
  - Files an earlier build wrote beside the document are moved in on the next start, with their history, and
    that build's backups are dropped.
  - An emptied bucket takes its file away, and an older build's leftover `.bak` with it.

### Removed

- **A period's *Starts* no longer offers *as text, for anything else*.** The third mode swapped the structured
  controls for a plain text box writing straight to `Start`. The grammar `PeriodStart.TryParse` accepts is a
  clock time or a sun event with an offset, which is exactly what *at a clock time* and *relative to the sun*
  compose; the box could only additionally store a string the engine then refused.
  - `Start` is stored exactly as before, one string, and the parser is untouched. No document needs migrating
    and none is rewritten on load.
  - A `Start` neither mode describes is kept, not corrected: the fold header shows the string as it stands, the
    picker rests on *at a clock time* without adopting it, and a note quotes it back.

- **`RoomFacts.KelvinCss` is gone from `AdaptiveLighting.Web`.** It duplicated `KelvinColour.Css`, which is
  public in the same package. Callers use `KelvinColour.Css(kelvin)`, same argument, same string back.

### Fixed

- **A room whose lights have no colour is no longer told a colour temperature.** *Detect from lights* read a
  fixture that offers only brightness as silence, and silence resolved to kelvin, so the room was commanded
  `color_temp_kelvin` no lamp in it could take and the levels table offered a warmth column to match.
  Detection now separates *nothing answered* from *everything answered, and none of it has colour*: the first
  keeps kelvin, because a house still starting up must not lock a room out of colour, and the second commands
  neither kelvin nor equal channels. `ColorControl` is unchanged — its ordinals are pinned — and a stated
  *Colour temperature* or *No colour temperature* still overrules the fixtures either way.

- **A room page open across another writer's save no longer reverts it.** A debounced autosave wrote the whole
  document back from the picture the page read on open. Two of the other writers are the engine itself, both
  landing during that visit: area discovery 30 s after start, and the schema-migrating rewrite inside `Reload`.
  The room page now re-reads the document at save time and applies only the room it is editing.
  - **A version stamp scoped to the room, not the file.** A whole-file token would refuse a save on exactly the
    post-deploy visit that caused this. The stamp is taken from the file after each save, so a page that stays
    open can go on saving.
  - **A refused save names the room and says what to press**, offering *Reload this room* rather than a *Try
    again* that could only refuse again.
  - **The settings page keeps its whole-document save and gains the same guard**, per file rather than per
    room. A stale overwrite is refused instead of quietly winning.
  - **"Set up rooms again" on a room page is now about that room.** Adopting rooms stays with
    Configuration → Areas and the first-run board.

- **A mode card no longer claims a period the house has not started.** The mode cards built their preview from
  a calculator with no hold predicate, so from a held period's boundary onward they showed the morning's levels
  while every room ran the night's. The preview now resolves through the running engine's own
  `MotionPeriodLatch`, forwarded from the orchestrator through the host. It uses the engine's latch, never a
  fresh one, since a new latch has recorded nothing and would pin the card to last night's levels; with no
  engine running there is no latch and the clock stands.

- **The room page's now badge and the schedule editor's no longer claim one either.** Both resolved the period
  from their own copy of the boundary maths, so from a held period's `Start` onward the room page badged the
  wrong levels row, drew the daylight curve from the wrong base level, and the editor marked the wrong card
  "active now". The three surfaces now ask `Schedule.InForceNow` over one calculator from
  `Schedule.CalculatorFor`. `Schedule.InForceAt` is gone. `RoomFacts` is untouched.
  - The answer carries the rule that decided it, so the editor's hover still says whether Home Assistant's
    dropdown named this period, the clock placed it, or the next is waiting for movement.
  - The badge still follows an unsaved draft: `PeriodsEditor` renders the document `ConfigEditor` is editing.
    Only the movement rule comes from the engine.
  - Web layer only — the engine binary is unchanged. With no engine attached the predicate is `null` and every
    period is placed by its `Start`.

- **The daylight chart's bottom-right corner no longer holds two label families, and close boundaries no longer
  land on one baseline.** The month row moves into a gutter below the plot. The label spread gained the missing
  pass: pushing down alone met the floor and clamped there, so a house with three boundaries inside half an
  hour drew all three on one line, at every width including desktop. Measured against that document: four
  collisions before, none after; the label cap rises from 13 user units to 15 (clean at 16, colliding at 17).
  A phone renders chart labels at 6.3 px where it rendered 5.5; the desktop is unchanged at 10.1.
  - The cap and everything paired with it live in `DaylightLabels`, out of the component, so the spreading is
    testable. `MinGap`, the month gutter and the drawing's height are arithmetic on the cap and two measured
    type metrics, so the stylesheet and the C# cannot drift.

- **A room sitting on its own scene says which one.** `AreaSnapshot.SceneApplied` reached the browser and no
  page read it. The evidence table gains a **Scene** row with the friendly name. Two related misreadings go
  with it: a scene nulls both levels, so the *Lights* row read **off** beside the scene naming it, and the
  headline read *"Lit at — level unknown."* A hand at the switch still wins the headline.

- **A house mode no longer promises a reset that Home Assistant's authority has stood down.** Under
  `HouseModeAuthority.HomeAssistant` the engine stops firing reset triggers, but the mode card went on
  describing them. It now says the rules are paused.

- **The mode preview follows the time-of-day dropdown again**, on any house through the stable-key migration.
  The preview handed its calculator the period's display name where the calculator matches on its key, so under
  Home Assistant's period authority the cards fell back to the clock. Every test fixture named its periods
  without ids, where the two spellings coincide, so nothing caught it.

- **The time-of-day helper is written when the engine starts, not one tick later.** `SchedulePeriodic`'s first
  callback is a whole `CircadianTickSeconds` away, so a restart inside a period left the `input_select` naming
  the previous period — measured at a 300 s tick, five minutes of every dashboard and automation reading the
  wrong time of day. It is written again when the master switch releases. Both are no-ops under Home
  Assistant's authority and when the select already reads the right option.

- **The schedule runs on the household's clock, not UTC.** `IScheduler.Now` is a `DateTimeOffset` at `+00:00`,
  and the engine compared its `TimeOfDay` directly against each period's wall-clock `Start`. One house ran two
  hours behind all summer: `Natt` at 22:30 began at 00:32, so walking through at midnight got the evening
  period's 70 % instead of the night's 5 %. The engine's idea of *today* rolled over at 02:00 local with it,
  reaching the motion latch and the once-a-day period rules.
  - The offset follows daylight saving, so it could not be dialled out of the document.
  - `CircadianCalculator` and `ModeMonitor` now take the household's `TimeZoneInfo`, defaulting to the
    machine's, and must be given the same one.
  - The pages were never affected: the activity list and the board already converted.
  - Sixteen tests were asserting UTC behaviour without saying so. They now name `TimeZoneInfo.Utc`, and the
    conversion is asserted against a fixed `+02:00` zone.

- **A restart no longer reads as somebody changing the house mode.** Every rebuild seeded the house stream with
  a fabricated state before publishing the observed one, so a settings save put one *Mode changed to X* row in
  the record and a restart put one per adopted room. The opening publication now carries `Startup`, which the
  existing empty-start-up rule drops.

- **A restart and a settings save are rows of their own**, in Background. `LightingEngineHost` raises one
  `EngineNotice` per rebuild; an entry carries either an area report or a notice, so no state, period or
  darkness verdict is invented for a row no room reported.

- **A click inside an (i) panel no longer ticks the checkbox behind it.** The panel sat inside the `<label>`,
  and a click on any descendant of a label is forwarded to the first labelable element in it. The label now
  wraps the box and its own words, and the (i) is its sibling.

- **A lamp holding a colour temperature is moved to equal channels.** Home Assistant publishes `rgbw_color` /
  `rgbww_color` only while the fixture is in that colour mode, so an equal-channels room whose lamp sat in
  colour-temp mode was read as already-correct and never commanded. A fixture that offers a colour channel and
  reports none is not using it; one that offers no colour at all is still left alone.

- **The warmth buttons on the House tab write something.** Every choice on that tab was parsed as a darkness
  rule, so picking *How warmth reaches these lights* silently did nothing. Each choice is now parsed against
  its own setting's type. Per-room warmth was never affected.

### Internal

- **`Test1.cs` is gone.** The `dotnet new mstest` template's empty `TestMethod1` never asserted anything. The
  suite is one test smaller and no less covered.

- **The two `Norwegian()` test helpers have names that say which fixture they are.** One returned four option
  rows and the other three, under one name in two suites. `ModeMonitorTests` gets `PeriodsInNorwegian()`,
  exactly the three periods its `Periods()` defines; `PeriodSelectReaderTests` gets `NorwegianDropdown()`, a
  whole day's options answering to no schedule.

- **One `SameName` matcher, in `AdaptiveLighting.Extensions`.** Helper options, mode values and period keys all
  arrive as hand-entered text, and every comparison spelled out `Trim()` and `OrdinalIgnoreCase` again — three
  of them as identical private `Eq` helpers on three screens. `left.SameName(right)` is now the single answer
  and a public method of the package. Behaviour is unchanged.

- **`periods.ByKey(id)` and `periods.ByName(name)` replace a dozen inline period lookups.** Three classes
  carried a private `PeriodWithKey` and the pages repeated the same `FirstOrDefault`; `ConfigValidator`,
  `CircadianCalculator` and `ModeMonitor` now share one, as do the schedule editor, the levels editor, the mode
  sentences and the period-select panel. They live in `AdaptiveLighting.Configuration`, not beside `SameName`,
  because `AdaptiveLighting.Extensions` is host-agnostic. `ByName` is kept separate and rare: only the
  sleep-clamp chain's last link and the note left by a pre-stable-key build ask a period by display name.

## [2.0.0]

**Zone became area.** Home Assistant calls a room an *area*; a *zone* is a GPS region like "Home" or "Work".
Types, YAML keys and every label now say *area*, and the word in prose is *room*.

Read the first item before upgrading. It is the only change that can break something outside this repository,
and it needs a manual step.

### Changed — action required

- **The published Home Assistant event is renamed, with no dual publishing.** `laget_lighting_zone` is now
  **`adaptive_lighting_area`**, and its `zone` field is now **`area`**. Nothing publishes the old name: it is a
  clean break, not a deprecation. **Any HA automation, script, template or dashboard card listening for
  `laget_lighting_zone` or reading its `zone` field stops working until it is updated by hand.** The engine and
  the bundled web UI ship together, so the dashboard itself never sees a mismatch.

  ```yaml
  # before
  trigger:
    - platform: event
      event_type: laget_lighting_zone
  condition: "{{ trigger.event.data.zone == 'Stue' }}"

  # after
  trigger:
    - platform: event
      event_type: adaptive_lighting_area
  condition: "{{ trigger.event.data.area == 'Stue' }}"
  ```

  The event gained an additive **`area_id`** field, which is the better thing to match on: display names are
  editable mid-session, registry ids are not.

### Changed — no action required

- **Configuration files migrate themselves, silently.** A document written before 2.0 says `Zones:` and
  `ZonesAutoDiscovered:`. It still loads: the deserialiser renames those keys before binding, and the engine
  writes the file back in the new schema on the first start after the upgrade, keeping the previous file at the
  store's backup path. There is no prompt and no migration command. A file hand-edited back to the old names
  keeps working and is re-migrated on the next start. The serialiser always emits `Areas:`.

  If a document carries both an old and a new key, the new key wins, the old is dropped, and the load logs a
  warning naming both.

- **The C# API renamed with the schema**, which is what makes this a major version. `ZoneConfig` →
  `AreaConfig`, `ZoneSettings` → `AreaSettings`, `AdaptiveLightingConfig.Zones` → `.Areas`,
  `GlobalConfig.ZonesAutoDiscovered` → `.AreasAutoDiscovered`, `ZoneController` → `AreaController`,
  `ZoneState` → `AreaState`, `ZoneEntityResolver` → `AreaEntityResolver`, `ResolvedZone` → `ResolvedArea`,
  `ZoneAutoDiscovery` → `AreaAutoDiscovery`, `ZoneSnapshot` / `ZoneSnapshotCache` → `AreaSnapshot` /
  `AreaSnapshotCache`, `ZoneError` → `AreaError`. No `[Obsolete]` twins, no aliases, no old names in the public
  API. The namespace root stays `AdaptiveLighting.*`, and the YAML document's top-level key is unchanged.

### Changed — new installations only

- **Discovered rooms start switched off.** On a fresh install, set-up runs about thirty seconds after the
  connection settles: it finds every Home Assistant area holding both a light and a motion sensor, guesses each
  room's role from its name, adopts an obvious house-mode `input_select` if it finds one, and seeds the list of
  people. It switches nothing on. Previously a fresh install began commanding lights in every discovered room.

  Existing installations are unaffected: the flip is on newly proposed rooms, which carry an explicit
  `Enabled: false`. The default in `Defaults` stays `true`.

- **The list of people is seeded from Home Assistant at first set-up only, and only when it is empty.** An
  explicit list freezes membership; an empty field still means everyone Home Assistant knows, including people
  added later. A deliberately emptied list is never re-seeded.

### Changed — the settings pages

- **Five sections became four: Areas · Schedule · House modes · House.** `Defaults` became the **All rooms**
  group inside Areas. `Advanced` is gone as a section; its contents moved to the section whose noun they
  change, behind that section's own fold. `Periods` is now **Schedule** and carries the blend-between-periods
  settings.
- **A room is switched on or off from a switch on its header row**, rather than from row 1 of 17 inside a
  collapsed override fold. The switch writes an explicit value; the override list is now "n of 16".
- **Copy rewritten away from jargon**: "Vacancy timeout" is **Lights stay on for**, "Pre-off warning" is
  **Warning dim lasts**, "Override holds for" is **Hand changes hold for**, "Darkness source" is **How a room
  decides it's dark**, "Lux threshold" is **Dark below**, "Circadian tick" is **Re-check the rooms every**,
  "Discovery conventions" is **Finding lights & sensors**.

### Added

- **Rooms group by floor** on both the dashboard and the Areas list, using Home Assistant's floor registry,
  with a per-floor *Switch on this floor*. A house with no floors set sees no floor headers.
- **An include label.** *Only manage lights with (label)* limits management to lights carrying a chosen Home
  Assistant label. Empty — the default — manages every light discovery finds. It filters lights only: motion
  and lux sensors are inputs. The exclude label wins over it, and an explicit `Lights` list bypasses both. A
  room whose lights are all filtered out is skipped with a message naming the label.
- **Set up rooms again**, from the Areas section header (any set of rooms) or a single room's editor. It
  rebuilds the chosen rooms from what Home Assistant knows now, warning first with a dialog that counts per
  room what will be lost — hand-picked entities, changed settings, a custom name. Exactly two things survive a
  rebuild: which area the room is, and whether it is switched on. Nothing is written until you save.
- **The three label fields are dropdowns** fed by the Home Assistant label registry instead of free text. A
  house with no labels gets an explanation of where to create one; a stored value matching no live label is
  kept and flagged, never dropped.
- **The dashboard shows only the rooms switched on**, with a line under the grid naming how many are hidden and
  where to turn them on, and a designed first-run state for "rooms found, none enabled yet". Disabled rooms are
  still observed and still published.
- `AreaSnapshot` and the published event carry **`AreaId`**, so config and live state join on an id rather than
  on an editable display name.

[Unreleased]: https://github.com/0z00z0/adaptivelighting/compare/v2.0.0...HEAD
[2.0.0]: https://github.com/0z00z0/adaptivelighting/releases/tag/v2.0.0
