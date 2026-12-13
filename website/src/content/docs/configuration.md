---
title: "Settings reference"
description: "Every setting, in the words the UI uses, with its default and its name in the file."
---

Every setting, in the words the UI uses. The **In the file** column is the key in the YAML document,
for the rare occasions you edit it by hand — see the
[example configuration](/example-config/). Almost nothing here has to be typed: set-up fills the
document in, and the Configuration page edits it.

The document has four layers, each narrowing the last:

| Layer | What it holds | Where you edit it |
|---|---|---|
| `Global` | The house: people, the master switch, the modes, the labels | **Configuration → House**, **House modes** |
| `Defaults` | The baseline every room starts with | **House → Every room starts with these** |
| `Periods` | The day's brightness and warmth | **Configuration → Schedule** |
| `Areas` | One entry per room; overrides only what differs from `Defaults` | **Configuration → Areas**, then the room's page |

A room's own setting always wins over the baseline. A room's page says how many of its settings are
its own rather than the house's.

---

## Per room, and for every room

These are the 22 settings a room can state for itself. The same list, with the same labels, appears
under **House → Every room starts with these** as the baseline, and on each room's page as that
room's own.

### Movement & timing

*How long the lights stay on, and what stops or overrules them.*

| Setting | What it does | Default | In the file |
|---|---|---|---|
| **Lights stay on for** | After the last movement, how long the lights stay on before they dim ahead of switching off. Longer for rooms where people sit still. | 10 min | `VacancyTimeoutSeconds` |
| **Dim light level** | The share of the room's usual level the lights use when they dim shortly before switching off, and when a lead-in sensor lights a dark room before anyone comes in. 50 % is half. | 50 % | `PreOffBrightnessFactor` |
| **Dim light lasts** | How long that dim light lasts before the lights go off, unless movement is seen in the room. | 30 s | `PreOffSeconds` |
| **Manual changes hold for** | When someone adjusts a light by hand, their choice is left alone for this long. | 2 h | `OverrideDurationMinutes` |
| **After switching off by hand, wait** | After someone turns the lights off by hand, movement won't turn them back on until the room has been empty this long. | 10 min | `VacancyResetMinutes` |

*Dim light lasts* must be shorter than *Lights stay on for*.

Four more controls close the section, though none is one of the 22: two lists that decide whether
the room switches itself on and off, and two scenes it can run instead. They belong to one room and
have no house-wide baseline, so they are described under [a room's own facts](#a-rooms-own-facts).

### Darkness and fading

*What has to be true outside before movement lights the room, and how fast the lights fade between light and dark.*

| Setting | What it does | Default | In the file |
|---|---|---|---|
| **How the room decides it's dark** | Which signal decides the room is dark enough to light: **Sensor**, **Sun** or **Always dark**. | Sensor | `Darkness` |
| **Dark below** | At or below this many lux the room counts as dark. Readings run from a few lux at night to tens of thousands at midday, so pick the decade before the number. | 1000 lx | `LuxThreshold` |
| **Bright again above** | The extra light needed to count as bright again, so a sensor sitting on the threshold cannot flap. Scale it with the threshold. | 10 lx | `LuxHysteresis` |
| **Dark when the sun is below** | Sun elevation below which the room counts as dark. In degrees above the horizon: 0° is sunset, −6° is dusk. | 3° | `SunElevationThreshold` |
| **Fade when it's light out** | Seconds to dim or switch off while the room is not dark. A lamp that is off comes straight on. | 1 s | `DayTransitionSeconds` |
| **Fade when it's dark out** | The same, in a dark room. A lamp that is off comes straight on. | 15 s | `NightTransitionSeconds` |

*Dark below* and *Bright again above* are shown under **Sensor**; *Dark when the sun is below* under
**Sun**.

- **Sensor**, the default, reads the room's own light-level sensor and nothing else. A room with
  nothing to read — no sensor, or sensors that have all stopped reporting — counts as **dark**, so
  movement lights it. A room whose sensors have gone quiet says so once in the log, which is the
  only place you are told the hardware has failed.
- **Sun** reads sun elevation alone, so a room with no sensor is unaffected by having none.
- **Always dark** is for rooms with no daylight.

`Either` is no longer a choice. A room still set to it reads as **Sensor**, and the next save writes
that.

### Daylight curve

*The brightness this room takes for whichever of its periods follow the light outside.* Whether a
period follows the curve is set on the room's own page, one period at a time — see
[A room's own periods: a number, or the daylight curve](#a-rooms-own-periods-a-number-or-the-daylight-curve).
This section shapes the curve itself, for this room.

| Setting | What it does | Default | In the file |
|---|---|---|---|
| **Dark end** | At or under this reading outside, the room holds the level below. 100 lx is a dull room. | 100 lx | `LuxBrightnessStartLux` |
| **Brightness at the dark end** | How bright the room is while it is dark outside. | half the level of the period that first put a period on the curve | `LuxBrightnessMinPct` |
| **Bright end** | At or over this reading the room is as bright as the curve takes it. 10 000 lx is a bright overcast day. | 10 000 lx | `LuxBrightnessFullLux` |
| **Brightness at the bright end** | How bright the room is on a bright day. | 100 % | `LuxBrightnessMaxPct` |
| **Curve shape** | 1 rises steadily. Above 1 holds back until it is properly bright out; below 1 moves the room as soon as the light outside starts climbing. | 1 | `LuxBrightnessGamma` |

Both ends go anywhere from 0 to 100 %. Nothing in the schedule limits them, and setting the bright
end under the dark end makes the curve fall instead of rise.

**The dark end starts at half the level the room shows for the period that first claims the curve**,
since that is what the period gives when it is dark outside. Putting a room's 15 % night on the curve
starts its dark end at 7.5 %, a 90 % day at 45 %. It is this room's own dark end that is set — never the
house's — and only once: while the room states no dark end of its own yet, and only as the curve goes
from being used by none of this room's periods to being used by one. A second period in the same room
joining leaves the number where it is, and so does every later edit, by hand or by seeding.

**The reading comes from the house's outdoor sensor**, [*Outdoor light sensor*](#the-house). An
indoor sensor measures the room's own lamps, so a room following one would chase itself. To read
something else here, set **Daylight sensor** under a room's own facts; any light-level sensor in the
house can be picked. With no sensor named at all the room holds the brightness at the dark end, and
the Configuration page says so.

### Room behaviour

*What this room does when the house mode goes to sleep or away, and when it comes back.*

| Setting | What it does | Default | In the file |
|---|---|---|---|
| **How warmth reaches these lights** | Most lights take a colour temperature in kelvin. Plain dimmers and colour strips do not, and those are driven with every channel at one value, which is neutral white. Left to **Detect from the lights** it reads the room's own fixtures. | Detect from the lights | `ColorControl` |
| **While the house sleeps** | Three steps. **Normal** treats the small hours like any other. **Dims** holds the room to the night period's limits, so a 03:00 glass of water gets a dim light. **Dims and stays off** also leaves movement unanswered — for the bedroom itself. The wall switch works at every step. | Normal | `RespectSleepMode` and `SleepBlocksAutoOn` |
| **Stays on when the house goes away** | The leaving sweep skips this room. For porch and security lights. | off | `SkipAwaySweep` |
| **Lights up when the house leaves away mode** | Comes on to meet whoever is arriving if the room is dark, instead of waiting for a motion sensor. | off | `WelcomeHome` |

*While the house sleeps* is one control over two fields: **Normal** is `false`/`false`, **Dims** is
`true`/`false`, and **Dims and stays off** is `true`/`true`. A hand-written file may set
`SleepBlocksAutoOn` without `RespectSleepMode`; it loads and runs, and the control shows it as **Dims and
stays off**.

---

## A room's own facts

These belong to one room and have no house-wide baseline. They live on the room's page.

| On the page | What it does | In the file |
|---|---|---|
| The room's name | Left alone, the room is called whatever Home Assistant calls its area, so a rename over there arrives here. | `Name` |
| Home Assistant area | Which area the room is. Everything else is found from it. | `AreaId` |
| *(not on screen)* | A room with no Home Assistant area only: its id, such as `room_001`, given once. A room with an area is known by its area. | `Id` |
| **Lamps / Motion sensors / Light-level sensors** | One choice each. *Detected* uses whatever is found. *Specific* uses only what you pick, whatever its labels. *None*, for the two sensor kinds, uses none. | `Lights`, `MotionSensors`, `LuxSensor`; None is `NoMotionSensors: true` or `NoLuxSensor: true` |
| **Daylight sensor** | Which reading the daylight curve follows here. Left alone it is the house's outdoor sensor; an indoor one measures this room's own lamps, so the curve would chase itself. Any light-level sensor in the house can be picked. | `DaylightSensor` |
| The **×** on a found chip | Leaves one entity out of this room — a fridge's own light sensor, a hallway lamp filed under the wrong room. It stays greyed under its heading, with **+** to put it back. | `ExcludeEntities` |
| **Don't switch on while** | While any of these is on, the lights won't come on by themselves. A projector, a do-not-disturb switch. Movement is still noticed, and lights already on are left alone. Offered from the whole house, since a blocker often belongs to no room. | `IgnoreWhenOn` |
| **Light dimly when these see movement** | Sensors outside the room: the front steps, the room next door. When one sees movement while this room is dark, empty and running by itself, the room lights at *Dim light level* for *Dim light lasts*. Movement in the room then brings the lights up to their usual level; if nobody comes in they go off again. Everything that stops movement lighting the room stops this too, and a room already lit, or set or switched off by hand, takes no notice. | `LeadInSensors` |
| **Don't switch off while** | While any of these is on, the room won't turn its own lights off: the countdown, the dim light before switching off and the leaving sweep all leave it alone. It never turns anything *on*, and switching off by hand still works. | `KeepLitWhenOn` |
| **Other automations count as manual changes** | This room's own answer to the house setting of the same name under *Fine tuning*. *Yes*: a change another Home Assistant automation makes to these lights holds the way a hand at the switch does. *No*: the room leaves the change alone and carries on by itself. Left unset, the room follows the house, and the row says *house setting*. | `TreatAutomationsAsManual` |
| **Run a scene instead, on movement** | Movement runs this scene rather than setting the room's own brightness and warmth, and the room is left alone afterwards. | `SceneOnMotion` |
| **Run a scene instead, when empty** | When the room has been empty long enough to go off it runs this scene and stays there. | `SceneWhenEmpty` |
| **Light groups**, on the room page | Lamps in this room lit by sensors of their own, such as a reading lamp that movement at the door should not light. Each group has its own id (`group_001`, given once), a name, its lamps and its motion sensors. The group's sensors light and hold only its lamps, and the room's own sensors never light them; a hand at a group lamp holds that group only. Everything else — times, sleep, blockers, periods, each lamp's levels and minimum — is the room's. Lead-in, welcome home and the room's scenes light the room's other lamps only. A lamp belongs to one group at most, also through a Home Assistant light group; a group needs at least one lamp and one sensor. | `Groups` (`Id`, `Name`, `Lights`, `MotionSensors`) |
| The room's switch, in its header | Whether the engine commands this room at all. A switched-off room is still watched and still reported. | `Enabled` |

The lead-in list, the two gate lists, the two scenes and the automations row close the *Movement & timing* section under **All settings**,
beside the timings they work with.

**Both lists can be turned round.** Choose *While off* under either one and the rule
holds while the listed entities are **off** — for a "lighting allowed" switch you turn off rather
than a "do not disturb" switch you turn on. In the file that is `IgnoreWhenOnInverted` and
`KeepLitWhenOnInverted`, and the box only appears once the list has something in it.

**A scene replaces one transition and nothing else.**

- Every gate still applies — the master switch, the room's own switch, an away house, sleep, too
  much daylight, *Don't switch on while*. A scene is what happens *instead of* a command the engine
  had already decided to make, never a reason to make one.
- The leaving sweep still switches the room off; a room that should stay lit wants *Stays on when
  the house goes away*.
- While a room sits on one of its scenes the engine leaves it there: neither circadian drift nor a
  house-mode change re-aims it. A hand at the switch still wins.
- *Don't switch off while* blocks the empty scene exactly as it blocks a plain switch-off. When the
  hold releases, what lands is whatever that room's off-transition now is.

**File only:** `FollowOutdoorLux: true` makes a room read the house's outdoor light sensor when it
has none of its own. There is no control for it in the UI. A room's own sensor always wins over the
outdoor one.

---

## The day — Configuration → Schedule

A period runs from its start until the next period begins.

| Setting | What it does | In the file |
|---|---|---|
| **Period name** | `morning`, `day`, `evening`, `night` — free-form, and what the board and the logs call it. Rename it whenever you like; nothing points at the name. | `Name` |
| *(not on screen)* | The period's id, such as `period_001`, given once when it is created and never handed out again. Everything that refers to a period refers to this. | `Id` |
| **Starts** | A clock time (`22:30`) or a sun event with an optional offset (`sunrise`, `sunset-01:00`, `sunrise+00:45`). | `Start` |
| **Brightness** | The level every room holds during this period, unless a room replaces it with the daylight curve for itself — see [A room's own periods](#a-rooms-own-periods-a-number-or-the-daylight-curve). Shown as a percentage, written in the file as the 0-255 value Home Assistant accepts — see [How brightness is written](#how-brightness-is-written). | `Brightness` |
| **Colour temperature** | The target warmth, in kelvin. | `ColorTempKelvin` |
| **Also switches house mode to** | When this period starts, switch the house to this mode option. | `SetsModeId` |
| **Blend between periods** / **Blend over** | Lights drift to the next period's level instead of stepping at the boundary. | `SmoothTransitions`, `BlendMinutes` (default on, 30 min) |
| **Wait for movement before starting** | The period does not begin at its *Starts*. The one before it keeps running until somebody moves. | `StartsOnMotion` |
| **Movement in** | Which rooms' movement may start it. Name none and any room the engine watches will do, and the key is left out of the file. | `StartsOnMotionAreas` |

Quote clock times in the file: bare `06:00` is not a string in YAML. Keep at least one clock-time
boundary — far north a sun-anchored boundary can be unresolvable around midsummer and midwinter, and
a period that cannot be placed is skipped.

### A room's own periods: a number, or the daylight curve

The schedule above gives every period one house-wide brightness. Each room's own page carries the same
table again, period by period, and there each period offers one choice for that room:

- **A number of its own**, or the schedule's, when it says nothing — the default, and what a file
  written before the daylight curve existed means, for every room.
- **Follow the daylight curve**, ticked on the room's own page — the light outside sets the level for
  this room, this period, instead, along [the curve](#daylight-curve) the room shapes for itself.

The choice is the room's, never the period's: two rooms can run the same evening two different ways,
one on the curve and one on its own number. A period a room follows the curve for shows no percentage
on that room's page: the curve makes it irrelevant. The number stays in the file, so switching back
restores what was typed. The curve diagram appears on a room's page only while that room follows it
for some period.

### How brightness is written

On screen a brightness is always a whole percentage. In the file it is `Brightness`, a number from 0
to 255 — the scale Home Assistant itself uses, and the one the fine-adjust handle steps along. Press
and hold a brightness thumb and a small handle appears beside it that moves one step at a time and
names the value it is on, written `( 108 / 255 )`. A whole percentage covers two or three of those
steps, which is why the file holds the finer number.

Both keys are read. A file written before this that says `BrightnessPct: 42` keeps meaning exactly
42 %, and the next save from the browser writes it as `Brightness: 107` — the same light, on the
scale the lamp actually receives. Write either by hand; writing both in one place is ambiguous, so
`Brightness` wins and the percentage is dropped on the next save.

The daylight curve's own ends, *Brightness at the dark end* and *at the bright end*, stay
percentages: they shape a curve rather than name a level.

### A period that waits for movement

Set on a morning period, the house brightens when somebody gets up rather than at 06:30 whether or
not anybody is. The night period keeps running until then, and the morning arrives whole:
brightness, warmth and *Also switches house mode to* together, for every room.

- **Never before its own *Starts*.** A 02:00 trip to the kitchen is not the morning.
- **Once a day**, and the day is your local day.
- **It falls through on its own.** The next period's own start overtakes one that never began, so an
  empty house is never stranded on last night's levels.
- **It does nothing when Home Assistant owns the periods.** The toggle says so where it is dormant.
- A schedule where *every* period waits gives you a warning: nothing would be in force from midnight
  until somebody moved.
- The collapsed card says which it is — *06:30 · waits for movement in Kitchen or Hall*.

**Limitation:** the blend arrives already part-run. A period whose *Starts* is 06:30 and which
begins at 06:45 is 15 minutes into its 30-minute blend rather than easing from the moment somebody
walked in.

---

## House modes — Configuration → House modes

The house mode is one Home Assistant dropdown helper (`input_select`). You create the helper; each
option is then tagged here.

| Setting | What it does | In the file |
|---|---|---|
| **House mode** | The `input_select` whose value is the house mode. | `Global.HouseMode.Entity` |
| **Kind** | What the option means: **Normal**, **Sleep**, **Away** or **Guest**. Mark exactly one option Normal — it is what every reset returns to. | `Kind` |
| **Activate this scene when entering mode** | A `scene.*` applied on entry, and no room is re-aimed over it. Away with no scene sweeps the lights off instead. Under Normal and Sleep a room takes itself back when somebody moves in it, or when it empties. | `Scene` |
| **Dim level while asleep** | Sleep only: the period whose dimness sleep-respecting rooms are held to. Left empty, it is the period that switches the house to this mode. | `ClampPeriodId` |
| **Turn this mode on while …** | While any listed entity is on, this option is the active mode whatever the dropdown says — a bedside "sleep" switch. | `ActivateWhileOn` |
| **Switch to this mode after no movement** | Off, or after a time: switch to this option once the whole house has had no movement for this long, only while the house is on Normal. Not on Normal. | `ActivateAfterNoMotionMinutes` |
| **Reset when a period starts** | Back to Normal when the named period begins. | `ResetOnPeriodStartId` |
| **Reset on movement** | Never, any motion sensor, or specific sensors. Any motion sensor means every room's motion sensors. | `ResetOnPresence`, `ResetPresenceSensors` |
| **Do not reset during the first …** | Movement is ignored for this long after the mode is set, so walking out of the door does not cancel it. 0 to 120 min. | `ResetPresenceGraceMinutes` (default 15 min) |

Each option shows only the settings its kind uses: Normal takes only a scene, and only Sleep holds rooms
to a period. A value its kind does not use stays in the file and does nothing; choosing Normal clears the
sleep period, the resets and what turns the mode on. Reset triggers combine: the first to happen wins. With none the mode stays until the house mode is changed.

Pairing *Switch to this mode after no movement* with *Reset on movement* gives the usual loop: empty for six
hours → Away, someone moves → Normal.

**This dropdown is the only thing that decides whether the house is away.** The people and device
trackers under *Who lives here* are watched and shown, never acted on, so a phone left on a worktop
cannot hold the house dark on somebody standing in it. The consequence is worth stating plainly: a
house with no Away option never becomes away, and never runs the lights-off sweep. Set one up — with
*Switch to this mode after no movement* on it — to get that sweep.

If the dropdown is unavailable, the house holds the mode it last read. If Home Assistant does not
know it at all, the settings show an error and nothing runs until it is fixed. There is no fallback to
the trackers. An unknown scene, *Activate while on* entity or reset sensor only warns. A mode whose
scene Home Assistant does not have still changes the house, and the rooms behave as if the mode
named no scene: Away still switches the lights off.

---

## The house — Configuration → House

### Finding lights & sensors

| Setting | What it does | Default | In the file |
|---|---|---|---|
| **Only manage lights with (label)** | When set, only lights carrying this Home Assistant label are managed. Leave empty to manage every light that's found. Lights only — filtering sensors would make a half-labelled house deaf. | none | `IncludeLabel` |
| **Never touch (label)** | Anything carrying this label is invisible to the app. Always wins over the include label. | none | `ExcludeLabel` |
| **Counts as motion (label)** | A sensor with this label is treated as a motion sensor whatever its type. | none | `MotionLabel` |
| **Outdoor light sensor** | The house's outdoor sensor. The daylight curve reads it in any room that follows it, unless that room names its own Daylight sensor; for darkness a room reads it only if it asks to. | none | `OutdoorLuxSensor` |
| **What counts as a motion sensor** | Device classes that qualify a `binary_sensor`. Listing any **replaces** the built-in set rather than adding to it. | motion, occupancy, presence | `MotionDeviceClasses` |
| **What counts as a light-level sensor** | The device class that qualifies a `sensor`. | `illuminance` | `IlluminanceDeviceClass` |

The three labels are picked from Home Assistant's labels, and the file stores each label's id (`label_id`), never its name. A label id that Home Assistant does not have matches nothing and shows a warning.

An explicit list of lights or sensors on a room bypasses both labels.

**File only:** `LuxSensorStaleAfterMinutes` is how long a light-level sensor may go without reporting
before it stops counting toward a room's average. Default 120; zero or less switches the rule off.
Illuminance only — a motion sensor that has said nothing for hours is a room nobody walked through.

### People, the master switch and the name

| Setting | What it does | Default | In the file |
|---|---|---|---|
| **Who lives here** | Whose phones are watched, so the dashboard can show who is home. Shown, never acted on — the house mode dropdown decides Home and Away. Empty means everyone Home Assistant knows, including people added later. A person Home Assistant does not know is left out; with nobody known, the house counts as home. | empty | `Persons` |
| **Show the house as empty after** | How long everyone must be gone before the dashboard calls the house empty. Nothing is switched on the strength of it. | 5 min | `AwayDebounceMinutes` |
| **Adaptive lighting** | The live on/off control, in the same "Master switch" section: pauses or resumes the entity named below. | on | *(live, not stored)* |
| **Which switch** | The entity that pauses everything. Left at the default, the app's own enable switch in Home Assistant is used — turning that one off pauses the app, this page included. | the app's own switch | `KillSwitchEntity` |
| Which way round it reads | Offered only once you pick your own entity: *read as an enabled flag — off kills the engine*, or *read as a kill switch — on kills the engine*. | enabled flag | `KillSwitchActiveWhenOff` |
| **House name** | A label for logs and notifications, so two houses can be told apart. | "Adaptive lighting" | `ConfigName` |

### Fine tuning

| Setting | What it does | Default | In the file |
|---|---|---|---|
| **Re-check the rooms every** | How often each room re-checks the time of day and the light outside. | 60 s | `CircadianTickSeconds` |
| **Recognise own changes for** | How long the app's own commands are recognised as its own rather than as a person at a switch. | 8 s | `SelfEchoWindowSeconds` |
| **Other automations count as manual changes** | Whether a change made by another automation counts as a manual change. On means your other automations win. A room can answer this for itself on its own page; every room that does not follows this. | on | `TreatAutomationsAsManual` |

### Logging

| Setting | What it does | Default | In the file |
|---|---|---|---|
| **Log level** | *Debug*, *Information* or *Warning*, applied on save without a restart. Works only where the house uses this package's logging; elsewhere the row reads *set by the host*. Any other word is a warning and is ignored. | as the host sets it | `LogLevel` |
| **Log every light command** | One line for every command the app works out for a light, sent or not, in a file per light under `log/commands/<room>/` beside the settings file. The files grow until this is switched off, and nothing deletes them. | off | `CommandLog` |

---

## Lamplight

*A second design of the same interface, on its own port.*

| Setting | What it does | Default | Where it's set |
|---|---|---|---|
| **Lamplight's port** | Turns Lamplight on and opens it on this port. Off when the value is absent, empty or `0`. Must differ from the first design's own port. | off | `AdaptiveLighting:LamplightPort` in `appsettings.json` |

This is a host setting, not a key in the configuration document above, and neither design carries a
control for it. The NetDaemon add-on publishes ports 10000–10004; a port only answers from the
network once it is mapped by hand in the add-on's **Network** panel. The first design keeps
answering on its own port (`AdaptiveLighting:Port`) whether or not Lamplight is switched on.

See [How to use it](/user-guide/#9-lamplight) for the theme picker, and
[How it works](/overview/#lamplight) for what Lamplight is.

---

## Upgrading a file written before 2.0

A document that says `Zones:` still loads. The old keys are translated as it is read, and the file is
written back in the new schema on the first start after the upgrade, with the previous version kept
beside it. Nothing needs doing by hand.

A file whose periods carry ids of an older shape, or none, gets readable ones such as `period_001` on the
first start. Every levels row, dropdown mapping, dim period and reset trigger follows its period in the same
write, and the file as it was stays beside it as the backup. The old key names still load: `SetsMode`
becomes `SetsModeId`, `ClampPeriod` becomes `ClampPeriodId`, `ResetOnPeriodStart` becomes
`ResetOnPeriodStartId`. A reference is matched by id and never by name, so one naming a period by its
name, or naming nothing, is left exactly as written and shows up as a warning or an error.

Two things are not given ids. `Value` on a house-mode option is the text your `input_select` reports,
and it is the option's id: a period's `SetsModeId` names that text. And `Global.HouseMode.Entity` is
still an entity id.

Your own Home Assistant automations do not migrate: the published event is `adaptive_lighting_area`
with an `area` field, and nothing publishes the old `laget_lighting_zone` any more.

**Neither `LuxBrightnessEnabled` nor `UseDaylightCurve` migrates, and nothing is lost by hand.**
*Brighten with daylight* was switched on per room; a later shape put the whole house's periods on the
curve together; today's is per room, per period again, through that room's own row on its own
schedule. No faithful translation exists between any of these, so a file still carrying either key
loads fine, the log says once what to set instead, and the next save drops it. Until a room ticks
**Follow the daylight curve** for one of its own periods, that room never follows the light outside.
Everything that shapes the curve itself — the two ends, the two readings, the curve shape, and any
per-room override of them — survives untouched.
