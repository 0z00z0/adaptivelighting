# Mechanisms

How the system works, and the handful of numbers that were chosen rather than derived.

Traps a single edit can trip are noted in the source, beside the code, in one or two lines. What cannot be
re-derived by reading the code is here.

---

## Shared namespaces

The heating project copies code from here, so that code lives in one of three neutral namespaces and keeps the same
names in both repositories:

- `Adaptive.Settings`, 28 files: the configuration document and its root `AdaptiveLightingConfig`, the period,
  house-mode and period-select types, validation and normalising, the document's path and store, the engine host
  that saves it, and the web write path.
- `Adaptive.Engine`, 48 files: periods, house mode and house state, the clock, area discovery and naming, the
  override detector, the state-store files, the room-history and last-period stores, the last-seen cache, the mode
  service, and the Home Assistant helper extensions of `AdaptiveLighting.Extensions`.
- `Adaptive.UI`, 43 files: the shared components, the house page model and its helpers, the commissioning board,
  the Home Assistant catalogue, and the Lamplight settings page and tabs.

Lighting-only code keeps `AdaptiveLighting.*`. Assembly and package names are unchanged, so a package still carries
its old name while some of its types sit in a neutral namespace.

- **A verbatim copy diffs empty against its source; an adapted copy carries the heating side's changes.** Which file
  is which is the heating project's list.
- **A type a verbatim file names sits in a neutral namespace**, apart from the five below, so the copy's `using`
  lines resolve in both repositories. That is why the configuration types are in `Adaptive.Settings`.
- **A verbatim file imports only the three neutral namespaces and framework or package namespaces**, never an
  `AdaptiveLighting.*` one. The lighting-only types it still needs (`InvariantNumber`, `RawBrightnessStep`,
  `RoomSettings`, `TypedNumber`, `InfoPopover`) arrive through a project's global usings or `_Imports.razor`, and
  the heating side supplies its own.
- **A shared type beside lighting-only ones gets its own file**: `PresetChoice` is in `PresetChoice.cs`, the preset
  lists stay in `Presets.cs`.

The document's root key is the literal `AdaptiveLighting.Configuration.AdaptiveLightingConfig`, stored in every
document, and does not follow the class. NetDaemon binds the app config by the class's full name, so a house's app
YAML needs the key `Adaptive.Settings.AdaptiveLightingConfig`; without it, the settings used while the document does
not load are empty, silently.

**The in-tree fallback document is the app YAML file itself.** On a host without a usable
`AdaptiveLighting:ConfigPath`, one file needs the document's key to load and NetDaemon's key to seed. Set
`AdaptiveLighting:ConfigPath`, so the document and the app YAML are two files.

Logger categories follow the namespace, so a moved type logs under its new full name.

---

## Configuration

### Two readers bind the config type, and only one of them can be fixed

`AdaptiveLightingConfig` is deserialised by two entirely separate readers:

- the engine's own `LightingConfigDocument.Deserialize`, which has a legacy-key pre-pass, and
- NetDaemon's `ConfigurationBinder`, against each house's app YAML, which cannot have one.

Consequences of having two:

- An unknown **key** is silence in both. `IgnoreUnmatchedProperties` is set, so a misspelled `Levels` reports
  nothing at all: no exception, no warning, no log line. A pre-2.0 file saying `Zones:` against an Areas-only
  model binds to **zero areas**, silently. The legacy-key pre-pass stops exactly that, and it translates only
  within this document's own section, because `Zones:` is a legitimate key for a GPS-zone application.
- An unknown enum **value** is a `FormatException` that kills the app at startup. It is the one thing a
  document can carry that stops the application rather than being ignored.

Enum members are pinned to explicit ordinals and are never renamed or removed. Ordinals are compile-time
constants inlined into consuming assemblies, and `Enum.Parse` accepts the bare numeral, so renumbering changes
what already-built binaries and already-written files mean. `DarknessSource.Either` is retired and must stay
parseable, because there is no way to prove no file still says the word.

Only the two legacy names are matched case-insensitively. Every other key is case-sensitive, which is why a
lower-case `areas:` can never win over `Zones:`.

### Nothing in the document points at a name

- **A period carries an `Id` such as `period_001`**: a prefix and a running number of three digits, widening past
  999 without renaming an earlier one. `ReadableId` issues it once; it is never edited and never shown.
- **A room without a Home Assistant area carries `room_001`** the same way. A room with an area is known by its
  area id and carries no `Id`. `AreaConfig.Key` answers either, and every room-keyed store, the command-log folder,
  the snapshot cache, the dashboard, the activity filter and the commissioning board key by it.
- **One counter per kind**, `Global.IdCounters.Periods` and `.Rooms`, holds the highest number ever issued. A new
  id is one past the higher of the counter and every id in use, so a deleted number never comes back and a dangling
  levels row, kept on purpose, never re-attaches to a new period. A save raises a counter to the highest id in use;
  the validator errors on one below it.
- **The counter keys are `Periods` and `Rooms`, never `Period`.** `Period` is a legacy key and is renamed to
  `PeriodId` on every read, so a counter under that name reads back as 0 and every start rewrites the file.
- **Every reference is an id**: `RoomLevelOverride.PeriodId` (room and single-light rows),
  `HouseModeOptionConfig.ClampPeriodId` and `ResetOnPeriodStartId`, `PeriodSelectOptionConfig.PeriodId`.
- **A house-mode option has no minted id.** `HouseModeOptionConfig.Value` is Home Assistant's option text and is the
  option's id, so `TimePeriodConfig.SetsModeId` names that text. Renaming the option in Home Assistant needs the
  row re-pointed here; `HouseModeConfig.Repoint` moves every period's `SetsModeId` with the row. An option's `Id`
  is read only by the conversion below.
- **Nothing resolves by name.** `TimePeriodConfig.Key` is the id, and empty without one. A period without an id is
  a document error; a room without an area and without an id is that room's error. A sleep option's dim period is
  its `ClampPeriodId`, else the period whose `SetsModeId` names the option, and never a period called night.
- **Names repeat freely**, for periods and for rooms with or without an area. Two rows sharing an id, or two rooms
  naming one area, are refused.
- **The Home Assistant event's `room_id` is the room key**: the area id, else the room's own id. The web side
  files each report under it, so every room keeps its own card. An event without the field is filed under
  `area_id`. A room without an area has no room page.
- **The event's `after_save` is `true` on a room's opening report on settings just saved**, and `false` on
  every other report, including lights taken over at a real start.

### Readable ids are given once, at the first start

`ReadableIdConversion.Apply` is lighting only; the shared files never call it. It runs in
`LightingEngineHost.Reload` beside the label conversion, so one write covers both and the single `.bak` keeps
the file as it was before either.

- Every period whose id is not `period_NNN` is renumbered in document order, and every reference matching its old
  id follows in the same write.
- A `SetsModeId` naming an option's old minted id becomes that option's text, and the option's `Id` is cleared.
- A sleep option whose dim period came only from a period named night gets that period as an explicit
  `ClampPeriodId`, read before anything moves, so the dim level does not change.
- A room without an area and without a readable id gets `room_NNN`; a counter below an id in use is raised.
- A reference is matched by old id only, never by name. One that matches nothing stays as it is, so the
  validator still reports it: a dangling levels row warns and survives, a dangling select mapping errors.
- It reports whether it wrote anything, and a converted document reports nothing, so the rewrite happens once.
  A second rewrite would push the original out of the store's one backup slot.

The old key names — `Period`, `SetsMode`, `ClampPeriod`, `ResetOnPeriodStart` — go through `LegacyKeys`, not a
property rename. Both binders ignore an unknown key, so a plain property rename is silent data loss for
anyone on an older file.

`LastPeriodStore` writes a period id. An id naming no period, after the renumbering or a deletion, reads as
unknown. Read as a crossed boundary, it would set the house mode at the first start.

A level-test row in the activity record names the tested period. The web side receives only
`testing_period_id` from the event, so `AreaSnapshotCache` looks the name up in the document when such a report
arrives.

### Normalisation runs on save, never on load

`ConfigNormalizer` cleans a document on the way out, not on the way in. The load path must not rewrite a
hand-edited file just because the application booted.

This asymmetry is load-bearing: any surface reading a freshly loaded document is reading an **un-normalised**
one, so it must not assume a normaliser rule has already been applied.

#### A list is nullable purely so the serialiser omits it

`TimePeriodConfig.StartsOnMotionAreas` is `List<string>?` for one reason: the serialiser writes nothing for
null and writes an empty sequence for an empty list. Null and empty **mean the same thing** to every reader —
any room's movement starts the period — so the normaliser writes null and one shape only ever reaches a file.

Two readers would otherwise tell them apart, and both would be wrong to:

- the load path's repair walks the list and would report a clean document as damaged;
- the page's change token serialises the **un-normalised** document, so an empty list and an absent key hash
  differently and the page believes an untouched document has been edited.

An existing document carrying the empty key still loads and still means what it meant. The next ordinary save
drops it, which is the normaliser's usual contract and not a migration.

`Either` is the exception. `LightingConfigDocument.LegacyValues` rewrites the YAML scalar `Either` to `Lux` on
the **load** path, not only on save. Every web surface reads through `LightingEngineHost.Store.Load()`, which
is `LightingConfigDocument.Deserialize`, so **no page can ever see `DarknessSource.Either`** however the file
on disk is spelled.

What keeps the member alive is the other binder: `Either` is still a defined enum value, and NetDaemon's
`ConfigurationBinder` against a house's app YAML has no legacy pre-pass, so `Darkness: Either` parses straight
through there. Predicates over `Darkness` name `Either` alongside `Lux` to match `IlluminanceGate`, which
answers them identically in all three arms. That is defensive agreement with the gate, not a path a page can
reach.

### Brightness is stored as a byte and shown as a whole percent

The document holds `Brightness`, the 0-255 value Home Assistant accepts and reports. The fine-adjust handle on a
brightness rail moves in single raw steps, and a percentage cannot hold what it sets: a whole percent covers two
or three raw steps, and a decimal percentage is the byte written again with a lossy conversion at each end.

Everything a person reads at a glance is still a whole percent — the room's level row, the schedule, the
sentences. The satellite handle is the one surface that names the byte, written `( 108 / 255 )`, and it takes
that number from the stored value and never from the rounded readout. Deriving it from the readout is what made
six steps up from 40 % re-arm at 107 instead of 108.

The engine works in percent throughout. A blend between periods, the pre-off dim factor and the daylight curve
are all ratios, and doing that arithmetic in 8-bit steps would change what a house does.

#### The percentage is an input the deserialiser binds and a save never writes

`BrightnessPct` is still a property on `TimePeriodConfig` and `RoomLevelOverride`, so a document written before
brightness became raw binds exactly as it always did and commands the percentage it states, to the digit.
`LightingConfigDocument.Serialize` suppresses it with a YamlDotNet attribute override — the deserialiser is
built without that override, which is the whole asymmetry — so the byte grid is reached at the next ordinary
save and never on load.

Converting on load would have been the smaller change and is wrong. Percent and raw are not a lossless pair:
74 of the 101 whole percents come back as a different number after a trip through a byte and back at one
decimal, so a pre-pass conversion moves most houses the moment the new build starts, unattended, because
`UsedLegacyKeys` sends `Reload` writing the file back.

What the conversion does hold, over every whole percent, is the part that matters: the byte the lamp lands on,
and the whole percent every readout shows. `RawBrightness.FromPercent` rounds away from zero because that is
Home Assistant's own arithmetic on `brightness_pct`, so a document written in percent lands its lamps where it
always landed them. `RawBrightnessStorageTests` asserts both over the full range.

A hand-edited half percent is the one shape that reads differently afterwards: 62.5 % sits between two bytes,
lands on 159, and reads as 62 rather than 63. That is 0.15 of a percentage point of light.

Both keys in one mapping can only come from a hand edit. The pre-pass drops the percentage, warns, and marks
the document for a migrating write, because otherwise the winner would be whichever line came first.

An older build reading a newer document does not know `Brightness`, and an unmatched key is silence, so every
period would fall back to its 80 % default. Restoring a house's configuration archive alongside the older
binaries is the documented rollback and restores the percentage document with them.

The daylight curve endpoints and the pre-off dim factor stay in percent. Neither is a level a lamp is commanded
to directly, and neither is a value the fine handle reaches.

### One step normalises, validates and writes, so every writer gets all three

`LightingEngineHost.NormaliseValidateAndWrite` normalises the document, validates it, and only then writes.
Three writers reach it, and none of them can skip a step:

| Writer | When | What an unrunnable document costs |
| --- | --- | --- |
| `LightingEngineHost.Save` | somebody pressed Save | the save — nothing reaches the disk |
| `LightingEngineHost.RewriteInCurrentSchema` | `Reload`, on a document that loaded through a superseded schema | nothing — it is written and reported |
| `LightingEngineHost.RunAreaDiscoveryCore` | 30 s after `Reload`, in a house with no rooms yet | nothing — it is written and reported |

**The two internal writes proceed and report; only a person's save is refused.** Neither has anybody behind
it. A migration that refuses to write strands the house on a file nothing will read in the current schema,
with no action available that would change that, and discovery that quietly stops adding rooms is worse than
a document with an error somebody can see. So they write, log the errors, and raise their own
persistent-notification card — the same mechanism the host uses to say a document cannot run, under its own
title so it does not replace that one. A person's save is different in the one way that matters: they are
looking at the page, so refusing it tells them.

Only `ValidationResult.Errors` are consulted. Warnings and area errors never block or alter a write, in
either direction — a dangling levels row still warns and survives.

The store underneath the step writes bytes and keeps one backup; it holds no validator and no opinion about
what it is given. Only the host can ask Home Assistant anything, which is why the referential rules live with
the step and not with the store.

A period added by hand without an id is a validation error, never a lookup by name; the load path gives it an
id once, as part of the conversion above.

The rebuild that follows a save is total, so **every settings save re-asserts the house mode and
re-runs every area's startup path.** A mode being forced by an entity is therefore re-applied on
every edit, so an away-kind force sweeps the house again on each save.

What a room knows of its own recent past is handed over, not rebuilt. Before the old engine is
disposed, each room gives its replacement (same room key: its area id, else its own id) its last movement, last
change and who made it, and any hold made at the switch. The hold's deadline counts from when the
hold last started, under the saved hold length, so a save neither lengthens nor restarts it; one
already passed ends at once. A carried hold is dropped when the opening house state leaves the room
anywhere but its resting state, or when the lights no longer match it. Nothing is carried across a start
or a reload: after downtime nobody knows what happened at the switch.

A lit room's no-movement countdown is handed over the same way: the state (lit, or dimmed in the warning
or a lead-in) and when the countdown last started. The replacement takes the lights over in that state and
re-arms from that start under the saved length, so a save neither extends the stay-on time of a lit room
nor lifts a dimming room back to full. The start, not the deadline, is carried so a changed timeout
applies from the original movement, as for the hold; not the last movement, because the countdown also
restarts with no movement edge (a take-over, a hold running out, a sensor still reading on). Lights found
on at a real start start the countdown at the take-over.

Each rebuilt room's opening report after a save carries `after_save: true` on the event, the snapshot and
the stored activity row; the reason stays `AdoptedAtStartup`, and the activity view words that pair
*Configuration updated* in place of *Started — lights already on*. Every later report, and every report
from a real start, carries `false`; a stored row written before the field existed reads `false`.

A running level test is handed over too, with its deadline and its return, but only to a room the saved
document keeps enabled; any other test returns its lights as the old room is disposed. The replacement
takes it up where a test could start now and the tested period and lights are still there; a test the
house gates now refuse is dropped with the fixtures left as they are, and one the settings no longer fit
returns at once. Because the test has lit the fixtures itself, the carried test also says whether the
room was lit without it (from the old room's state, or the fixtures as the test found them), and the
replacement's hold and adoption read that instead of the lamps. Without it a dark room under test would
be adopted as lit after a save, and the return would light it to the period's levels instead of dark. A
room in the document that then fails to resolve takes no test, and its fixtures stay on the test levels.

### The validator is one class per section, fed by one context

Validator rules are one class per section under `Configuration/Validation/`: global settings, periods, house
mode, period select and areas. The validator receives everything outside the document in one
`ValidationContext` — known entity, area and label ids, the labels in use, the live options of both selects,
and the retired-key sentences — rather than as separate optional collections. Validation does not write into
the document. Retired-key sentences travel on `DocumentReadResult.RetiredKeys`, not on the model.

### A missing entity warns, and the room runs

- An id Home Assistant does not know in any entity field of a room is an area warning, not an area error: the
  resolver takes the ids as written. Every message names the field by its label on the room page; the settings
  notice links to the room. The two per-room scenes are the exception: their warnings name the stored key
  (`SceneOnMotion`, `SceneWhenEmpty`) and carry no room link.
- A room whose only listed lamp is unknown runs and lights nothing. The pages show the warning and the lamp.
- Unknown lamps and motion sensors listed by hand still replace what discovery would find.
- A room whose listed light-level sensor reports nothing counts as dark under `Lux` and `Either`.
- In *Don't switch on while* and *Don't switch off while*, an absent, `unavailable` or `unknown` entity is
  neither on nor off, so it neither holds nor blocks under either polarity: `IsOff` is not `!IsOn`. Both lists
  are read on every evaluation, so an entity that appears later takes effect without a restart.
- In the house section an unknown person, house-mode scene, `ActivateWhileOn` entity or presence-reset sensor is a
  warning. None can move the house by itself: an unknown `ActivateWhileOn` entity is not on, an unknown reset
  sensor never fires, a scene with no state is no scene (`HouseModeRules.ActiveScene`), so Away still sweeps,
  Guest holds nothing and the rooms keep their own levels, and `PresenceMonitor` leaves an unknown person out
  of who is home, so a list of only unknown people reads as home. An unknown house-mode select stays a document
  error: with no reading since start, the house would run as Normal whatever mode it is in.
- An area error is words only. Whether a room runs is `AreaEntityResolver.TryResolve`'s answer. An area that
  yields no lamps has no area error: the Home Assistant notification and the room page carry the resolver's reason.

### A retired key parses but no longer behaves

Both binders ignore an unknown key, so removing a feature leaves every existing document loading cleanly and
behaving differently, with nothing in the file to point at. `MinBrightnessPct` / `MaxBrightnessPct` are the
worked example: a night row written `{ BrightnessPct: 15, MaxBrightnessPct: 30 }` — the default shape —
clamps to 15 % in sleep mode where the retired key asked for 30 %. Half the light, silently.

`LightingConfigDocument.RetiredKeys` exists only to say so in the log on load, because the log is the one
place left where it can be said. The key stays in the file; only the next save drops it.

The file is read again on every page open, so `LightingConfigStore` passes each distinct message from the
reader to the log once per process.

### A retired key on the page

The reader is the only thing that can see a retired key, because both binders drop an unmatched key and the
document is bound after the translation pass. So the reader carries what it found on the read result, in memory
only, and the validator forwards it.

It is a warning and never an error: the document runs perfectly well with the key, and refusing the save would
block the very page that removes it. One sentence per key however many places carry it, since a setting retired
on four periods is one thing to fix, and the sentence is worded once and serves both the log and the page. It
clears itself: a save writes the document without the key.

### A seed document names no entities

`AdaptiveLightingConfig.CreateDefault` fills in the circadian table and nothing else. A seed full of
`REPLACE_ME` ids looks helpful and is not: every placeholder is an id Home Assistant does not know, so a new
installation starts with a document-level error and refuses to run.

A placeholder also **overrides the discovery that would have filled the same field**. An empty
`Global.Persons` finds every person by itself; `person.REPLACE_ME` finds nothing and blocks the engine.

### One parser, and the cost of it

The app model binds this document with the .NET configuration binder, which reads and never writes. Something
has to serialise once the UI can save, and two parsers reading one file would disagree about it, so
`LightingConfigDocument` is the only loader.

The cost: YamlDotNet emits a fresh document, so **every hand-written comment in the file is lost the first
time the UI saves.** `Header` is re-emitted on every write to say where the worked examples went.

Serialisation uses `OmitNull`, not `OmitDefaults`, because an explicit `Enabled: false` has to survive a
round trip.

### Null means inherit

A null on an area means "take the house default". A serialiser that wrote nulls back as resolved values would
freeze every area at whatever the defaults happened to be that day, and a later change to the house would
stop reaching the rooms. The same applies to an empty `MotionDeviceClasses`, which means "the built-in set":
writing the resolved fallback into the file pins it on first save.

The .NET configuration binder **appends** to a non-empty default rather than replacing it, so any list the
binder can reach has to default empty and resolve its fallback on read.

A bare `Levels:` with nothing under it assigns null straight over a property initialiser, and the room's
controller then fails at build time. YamlDotNet does this for any section left empty.

---

## The engine

### Darkness

`IlluminanceGate` answers `Lux` and `Either` identically, in all three of its arms. A gate with nothing to
read is not a gate: **a room with no usable light-level sensor counts as dark**, so movement lights it. The
rule behind it is *better to light too early than never*:

- A broken sensor and an absent sensor reach the same verdict. Only a warning log line separates them, and
  they are worth separating because one is a supported arrangement and the other is a flat battery.
- The default threshold is **1000 lx**. The sensor a gate reads is usually a shaded outdoor one; on a live
  house it runs 1000–3706 lx through the day and 1–3 lx at night, so against a 40 lx threshold every room
  reads "not dark" from first light to dusk while actually sitting dark.
- Hysteresis is applied about the threshold: it takes `LuxThreshold` to become dark but
  `LuxThreshold + LuxHysteresis` to stop being dark, or a sensor resting on the threshold makes the area
  strobe.

An area with several candidate sensors **averages them geometrically**, because brightness is perceived
logarithmically. It matters at the threshold: 170 lx and 3000 lx mean **714**, not 1585, and those fall on
opposite sides of 1000. Non-positive readings are dropped before the mean (one 0 lx would drag a geometric
mean to zero, and a negative has no logarithm), but a room where *every* reading is non-positive answers 0,
which is genuinely pitch dark. Refusing to decide instead would leave a better-instrumented room strictly
worse off than a bare one.

A room does **not** follow the house's outdoor sensor unless it asks to (`FollowOutdoorLux`). One shaded
outdoor sensor reading several hundred lux while the rooms behind it sit dark otherwise makes a whole house
refuse to light itself. This is darkness only: the daylight curve reads the outdoor sensor by default, in
any room that follows the curve for at least one period, without needing `FollowOutdoorLux` — for the
opposite reason, an indoor sensor is measuring the lamps it would be setting.

Staleness is measured against `LastUpdated`, not `LastChanged`, or a sensor steadily reporting 3 lx is
condemned for being consistent. Home Assistant resets entity timestamps on restart, so immediately after one
a week-dead sensor and a healthy one look identical; the grace period is measured from gate construction for
that reason.

### Periods and the circadian table

One calculator is built **per area**, because the period table is house-wide but the sun entity and the room's
own level overrides are not. `LevelsOf` is the single place a room's effective level is decided.

That is forced by the blend: `GetTarget` interpolates between the two periods either side of a boundary, and
a room replacing one side and not the other has to arrive from *its* level, not the house's. Replacing an
already-blended value afterwards turns a smooth arrival into a step.

Period **ids** are the join between periods and everything referring to them — house modes, room level
overrides, select mappings. `TimePeriodConfig.Name` is display only, two periods may share one, and renaming
one costs nothing. Every lookup goes through `TimePeriodConfig.Key`, case-insensitively, with both sides
trimmed.

Sun-anchored boundaries are laid out for the day before, the day of and the day after, so a period past
midnight still places, and so a DST boundary resolves against its own offset rather than the window's.

### The boundary is its own wake-up, and the tick is the safety net

`CircadianCalculator.NextBoundary` names the instant the table's next boundary falls on, and `BoundaryTimer`
arms a one-shot a second past it. `ModeMonitor` and every `AreaController` carry one, so a period's
`SetsModeId`, the period helper and a lit room's levels all move at the boundary. Left to the tick alone, a
house on a 300 s `CircadianTickSeconds` places a boundary up to five minutes late.

`CircadianTickSeconds` still runs, and every tick re-asks. NetDaemon's scheduler never runs a periodic job again
once it has thrown, so the room's and the house's ticks catch and log an exception and carry on; the boundary
one-shot already did. A table a save rebuilt and a clock a box corrected
after an outage each re-arm within one tick and need no subscription of their own. A timer that never fires
costs lateness, never correctness.

**A sun time that moves is the exception, and it has a subscription.** A sun-anchored boundary is placed by
`sun.sun`'s `next_rising` and `next_setting`, which Home Assistant rewrites the moment either is crossed;
until then the armed one-shot stands on yesterday's instant. `LightingOrchestrator.SunMoved` watches the sun
entity, projects those two anchors off the change's own payload, and emits through `DistinctUntilChanged`, so
the elevation and azimuth the same entity republishes every half minute announce nothing: no boundary is
anchored to either. What is left is two to four events a day. Every area and `ModeMonitor` are handed the
observable for `GlobalConfig.SunEntityId`, matching the calculator each was built with.

**The sun is always `sun.sun`, and nothing configures it.** Home Assistant has exactly one sun, and the only
value that ever worked was its own id; a wrong pick silently broke darkness by Sun and every sun-anchored
boundary. `GlobalConfig.SunEntityId` is a constant. A `SunEntity` key left anywhere in an old document is an
unmatched key: it loads without a word and the next save drops it.

It runs `OnTick()`, not a bare re-arm. A sun time can move *backwards* past now as easily as forwards, and
`NextBoundary` answers with the first `Start` strictly after now, so re-arming alone would step straight over a
boundary that had just been taken into the past and lose it in silence. Evaluating and then arming is what the
tick itself does.

The projection reads the change's payload instead of calling `ReadSunTimes`, because `SubscribeSafe` guards the
handler and not the pipeline: an `OnError` out of the `Select` would take the subscription down for the rest of
the run. `AttrDateTimeOffset` is TryParse-based and total on a null state, so a sun reporting nonsense costs
nothing and a sun that stops resolving only takes its own boundaries out of the table.

A house that names no sun entity gets no subscription and keeps the tick alone. A house that names one Home
Assistant does not have gets the subscription anyway — the id is watched, not the entity — so the sun is adopted
the moment it appears, which is what a Home Assistant restart looks like from here.

The second of lead puts the instant the callback reads on the new period's side of the boundary, and
`NextBoundary` answers with the first `Start` strictly after now, so a wake can never arm for the moment it has
just handled.

One timer per area rather than one per house, because the table is house-wide but the sun entity is an area
setting, so two rooms can hold different instants for the same sun-anchored boundary. A period still waiting
for movement is out of the table here as it is everywhere else, so nothing wakes for a boundary that will not
be crossed.

None of it survives a restart and none of it needs to: start-up resolves the running period from the clock,
`LastPeriodStore` says which period the last run ended in, and `ApplyPeriodModeOnStart` acts on a boundary
crossed while the engine was down.

### A period that waits for movement

`StartsOnMotion` means the period **does not begin at its `Start`**. The previous period keeps running — the
house stays at night levels — until somebody moves in one of `StartsOnMotionAreas`, and then the period begins
whole: brightness, warmth and `SetsModeId` together, for every room.

It is implemented by **leaving the boundary out of the table**, not by a rule anywhere downstream.
`CircadianCalculator.ResolveBoundaries` skips a held period, so the wrap keeps the previous period in force and
the next period's own `Start` overtakes it without anything having to notice. Every question the engine asks —
`ActivePeriodId`, `GetTarget`, the blend — comes out of that one table, and so does the dashboard's schedule
band through `PeriodsAcross`, which is why the name, the levels and the drawing cannot disagree about a period
that has not begun.

Four things bound it, and each of them is a house that would otherwise misbehave:

- **Its own `Start` must have come round.** Otherwise a 02:00 trip to the kitchen is the morning. This is also
  what stops the wrapped case — night, still running at 02:00 — from restarting itself on the far side of
  midnight.
- **The next period overtakes it.** An empty house is never stranded on last night's levels, and the day never
  ends holding a period that never started.
- **Once per local day**, so walking back in at lunch does not re-fire `SetsModeId` over a mode somebody chose.
- **Nothing at all under `PeriodAuthority.HomeAssistant`.** The dropdown is the boundary there.

The latch itself is `MotionPeriodLatch`: one object per engine, written by `ModeMonitor` and read by every
area's calculator through an injected predicate. A predicate and not the object, because the calculator is pure
— the instant is an argument, sun times arrive through a delegate, nothing there reads a clock, Home Assistant
or a motion sensor. It has to be shared because a calculator is built per area and a latch inside one would let
every room hold its own opinion.

It is keyed by the **local day the running instance began on**, not by today. A boundary still ahead of now
belongs to yesterday's instance, which is the one the wrap has in force; asking about today would ask about a
period that has not come round yet.

Two places write it, and no more. `ModeMonitor.Start` seeds it from the note on disk, and movement claims it.
The seed is what stops a restart from re-firing a period's `SetsModeId` and its period-start reset over a mode a
person chose. A held period is seeded only when the note names it: without the note there is no evidence it ever
began, and the house waits for movement as it would have without the restart. Movement writes the note
immediately rather than leaving it to the tick, because a config save rebuilds the whole engine and the latch is
in memory.

#### The blend eases from the arrival, not from the boundary

A period started at 06:45 whose `Start` was 06:30 blends from 06:45. It keeps its configured length and
therefore finishes later than the same period started by the clock, rather than arriving part-way through a
window that ran while nobody was there.

That needs the latch to carry **when** a period began, not merely whether. The instant travels with the hold
as one value, so no surface can read the hold without also reading the arrival — the pair cannot be assembled
wrongly by a caller, because there is no second lookup to get wrong.

Three cases carry no instant and fall back to the boundary:

- no latch at all, which is every pure calculator and the mode cards with no engine running;
- a period nothing started, where there is no arrival to blend from;
- a start seeded from the note on disk. That run is gone and its arrival with it, and a restart inside a
  period must not restart the blend — a deploy would otherwise re-run every held period's fade.

A blend still running when the next start comes round is cut off by it. The next period is in force from its
own boundary, and an unfinished fade out of the previous one has nothing left to ease towards.

`GetPeriodTarget(id)` sits outside all of it. The sleep clamp asks for a period by id and gets the one it
named, held or not.

The mode cards read the same latch, through `LightingOrchestrator.MotionPeriods` and
`LightingEngineHost.MotionPeriods` to `ModeService`. Forwarded and never rebuilt: a fresh latch has recorded
nothing, so it would call every held period not begun and hold the card on last night's levels for the whole of
the next day. `null` while nothing is running puts every period on its clock start, which is the only answer
available with no engine to ask and the right answer for a document that holds nothing back. It is read per
call: a save rebuilds the orchestrator, so a cached reference points at a latch nobody writes to any more.

A document where **every** period sets `StartsOnMotion` places nothing at all from midnight until somebody
moves, so the validator warns. It is a warning and not an error: it is a house that waits, not a document that
cannot run.

### Resolving the next boundary

The motion hold is a question about one named day's instance, so a boundary and the hold governing it must come
from the same day. Two tables answer it, and they answer different questions.

The **instant** table stands behind `GetTarget` and `ActivePeriodId`: a start still ahead can only be in force
through the wrap, and the instance the wrap puts in force began yesterday. The **per-day** table stands behind
`NextBoundary` and `PeriodsAcross`, where a start is held against the day it falls on.

Reading the instant table for a boundary yet to arrive asks about yesterday, and answers wrongly in both
directions: a start whose own day has not begun is still woken for, and one held back the day before drops out
of the schedule. A day with nothing placeable left falls through to the next day's earliest start rather than
reporting no boundary at all.

### Who owns the time of day

`PeriodSelectConfig.Authority` decides, and `PeriodSelectReader` is the one object between the dropdown and
the engine. It holds two delegates and assigns **exactly one**, in its constructor, from the single authority
value. Nothing downstream re-asks.

The failure that construction rules out is the worst one available here: the engine writing the select while
also following it, chasing its own tail through Home Assistant with the household unable to move it.

Under Home Assistant's authority the day/night blend has no boundary time to interpolate from and becomes a
step. That is intended: the period began when somebody moved the dropdown, so there is no boundary to ease
away from.

A forced mode **never moves the select**. Printing the select's value during a force names the one thing that
did not happen, which is why `ForcedMode.Describe()` is the only thing allowed to word it — it is also the
only thing that knows which entity caused the force.

### Modes and presence

A house can read `home` on every `person.*` entity while sitting in forced Away. Presence and a forced mode
are separate causes, and a surface that conflates them sends somebody hunting a presence fault that does not
exist.

Mode entry is **edge-triggered**, so a boundary crossed while the engine was down was never seen. On restart
the schedule's `SetsModeId` is applied over a non-Normal option: a crossed boundary is a real event the
schedule is entitled to act on. What protects a person's choice is the boundary test, not the standing mode.

A missing, deleted or corrupt previous-run note are one answer: do nothing. Guessing the other way costs a
mode overwritten on no evidence, on a path a corrupt file could trigger at every start.

After a Home Assistant restart an `input_select` reads `unavailable` for a while. Anything reading one has to
survive that without acting on it.

### The house mode has one name, and one place that produces it

The mode kind is the only mode type the engine holds. `HouseModeName` is the single mapping between a kind
and the word that leaves the house: `Of` produces it, `Parse` reads it back. The everyday kind is
`ModeKind.Normal` and its word is "Home", because Home Assistant automations match on that text. Nothing else
may produce or read a mode word.

The word is pinned by a test that publishes a snapshot on the everyday kind and asserts both directions. The
four `"mode": "Home"` blocks in the publisher's test file are input fixtures for the read-back path, so they
pin nothing about what goes out.

### One record wires every room

`HouseWiring` carries the twelve house-wide instances every area controller is built on: the Home Assistant
context, the scheduler, the global settings, the periods, the actuator, the publisher, the house-state stream,
the logger factory, the last-seen cache, the origin names, the engine's own Home Assistant user id (`OwnUserId`) and the light
command log (`CommandLog`). The orchestrator composes it once, before the
first room, and hands the same object to every room, so no room can end up on a different actuator, publisher
or house-state stream. No member carries a default, so a wiring that omits one does not compile.

### The mode brain is one front over two rule sets

`ModeMonitor` stays the public front and keeps the gate, the subscriptions, the circadian calculator and the
boundary timer. Behind it, `HouseModeRules` owns the house-mode select: what it reads, what forces a mode over
it, the resets, the presence grace and the auto-away timer, and it holds the one write path to the select.
`PeriodTracker` owns which period is in force: entry, the note that tells the next start whether a boundary
went by while the engine was down, the period select mirror, and the periods that begin on movement.
`ModeStartupReporter` owns the start-up lines.

They share one lock, because reading which period is in force and claiming that transition must be one step.
They share one motion latch, because the rooms and the mode brain must not disagree about whether a held
period has begun. That latch is a required constructor argument: an engine wired without it used to build its
own and answer differently from every room.

### Each kind of house mode uses a fixed set of settings

`HouseModeSettings` is the table: Normal uses only a scene, Sleep uses everything, Away and Guest everything
but the sleep period. The House modes editor shows a setting only where `Uses` says so, and the engine reads
the forcing entities, the resets and the quiet-time switch through `ForcingEntitiesOf`, `ResetPeriodOf`,
`ResetsOnMovement` and `NoMovementMinutesOf`. A value a kind does not use stays in the file, so switching the
kind back restores it, and it does nothing meanwhile, whether the editor or a hand put it there. Choosing
Normal in the editor is the exception: it clears the sleep period, the resets, the forcing entities and the
quiet-time switch.

**Reset on movement** is three choices over the same two fields: never (`ResetOnPresence` false), any motion
sensor (true, empty list) and specific sensors (true, a list). Never and any sensor clear the list. Specific
with nothing picked yet stores as any sensor, which is what the engine does with an empty list.

### The house-mode status line says who set the mode

`HouseModeStatus` reads the mode in force, what put it there and since when. A forcing entity reports itself
through the area snapshot's `Forced`; the quiet-time switch does the same. Otherwise `SelectWrites` holds the
last option the engine wrote to each select, recorded in `SelectMirror.Ensure`, and a select whose value and
`last_changed` match it within a minute was set by the engine; anything else reads as set in Home Assistant.
`SelectWrites` is process memory, so after a restart an engine-set mode reads as set in Home Assistant.

The yellow (i) shows when the engine decides, the mode in force is not Normal, and nothing can move it off: no
reset with a Normal option to return to, no period that sets another mode, and no `ActivateWhileOn` switch
holding the mode now. A forcing switch never writes the select, so it ends only the mode it holds; a mode the
select stands on is not ended by any option's switch. The quiet-time switch is not counted, because it acts only
from Normal.

### The house-mode select is the only thing that decides away

**The rule.** `HouseState.Mode` is Away when, and only when, `ActiveKind` is `ModeKind.Away`. Phone and
device-tracker presence is watched, published as `HouseState.IsAnyoneHome` and shown on the dashboard, so a
household can see it working; it is never composed into the mode. There is one term left in that expression,
and it is the select.

Four things move the select, all unchanged: an away option's own `ActivateAfterNoMotionMinutes` after a quiet
spell, a hand on the dropdown, a period's `SetsModeId`, and the `ActivateWhileOn` overlay, which is read live
and overrides whatever the select says.

**The quiet-house rule acts only while the select stands on Normal**, or on a value no option classifies. A
house a person put on Sleep, Away or Guest is that mode working through a quiet spell, so
`HouseModeRules.EvaluateInactivityActivation` leaves it there.

**Why the trackers step aside rather than being weighed against the select.** Letting them keep a say means
answering "for how long does a sensor that has just seen somebody outrank a phone that says otherwise", and
that is a number the document already carries once, as the quiet time. A house that has said "away after an
hour of no movement, back when a sensor sees somebody" has described both directions; a phone left on a
worktop describes nothing further, and a phone that stopped reporting describes something false.

**A house with no away option never becomes away**, and neither does one whose select Home Assistant owns and
which nobody moves to an away option. That is the rule, not a defect: nothing else is permitted to answer the
question, so a household that wants a departure sweep configures an away option to get one.

**The departure sweep runs when the select goes to away**, which for a house with a quiet time on its away
option is once that time has passed rather than at the moment the last phone leaves. `AreaController` names
every away transition `HouseModeChanged`, or `Startup` for the mode it found when it started.

**An unreadable select holds the mode it last reported.** `unknown` and `unavailable` are the helper failing
to answer, which is not the same as it answering Normal, and falling through to Normal moves in the one
direction that unpauses a house: the away sweep is undone, every room's auto-on gate opens, and no later event
puts it back because the select never moved. `ModeMonitor.CurrentModeValue` answers the last value the select
actually reported; before its first answer there is nothing to hold and the value stays null, which reads as
Normal exactly as it always did. Each blind spell warns once and the recovery gets its own line. There is no
fallback to the trackers, deliberately: the one signal that used to fill that gap is the one this rule
removes. `ActivateWhileOn` still reaches Away, because it never reads the select.

**A house with no away option is warned about three times over** — by the validator on every save, by
`ModeMonitor` once at start-up, and by the commissioning sheet, which turns its two away room settings amber
instead of promising them. `HouseModeConfig.HasAwayOption` is the one question all three ask. The behaviour is
unchanged: such a house runs and simply never leaves home.

**What does not move.** The grace keeps its meaning — walking out past the hall sensor inside
`ResetPresenceGraceMinutes` still cannot cancel the mode just set. No room gate moves: darkness, sleep, a
blocking entity, the master switch and a disabled room refuse exactly as before.

### The presence reset looks once more when the grace runs out

A state-change stream reports an entity only when its state string changes, so a motion sensor that comes on
and stays on is reported exactly once. When that one report lands inside `ResetPresenceGraceMinutes`,
`OnPresenceReset` drops it, and the edge that would have reset the mode has been spent: nothing arrives again
until the sensor clears and trips afresh. An occupant whose own quiet spell triggered the auto-away is then
shut in an away house for the whole of their stay, because the room they are sitting in never reports a second
time. Same shape as the held-motion defect in `AreaController`, one level up.

`ModeMonitor.ArmGraceExpiryCheck` schedules one look at the instant the grace runs out, measured from
`_activatedAt` — the moment the mode was set, not the moment an event was dropped. `OnGraceExpired` resets when
a reset source is still reading on. It is a `SerialDisposable`, armed at start and on every select movement, so
a mode change cancels the check belonging to the mode that has gone.

**Only the on/off sources are read.** `person.*` and `device_tracker.*` answer where somebody is, not whether a
room is occupied, and a phone that never left sits at `home` for ever; counting that as presence held would
cancel every away mode as soon as its grace ran out, and the house could never be away at all. Those two
domains keep the arrival edge they have always had. `IsOn` answers false for `unavailable` and `unknown`, so a
sensor that has stopped answering holds nothing.

**It cannot repeat.** A landed reset puts the select on the Normal option, which carries no presence rule, so
the next arming cancels itself. A reset the master switch refused writes nothing; switching it back on starts
the engine again, and starting arms it.

**The grace itself is unchanged**, and so is everything that enters an away mode. What changes is only what
happens at the far end of a grace that swallowed the one report there was.

### A reset counts as done the moment it is written; every other write waits

`ModeMonitor.WriteMode` is the one place the house-mode select is written, and it takes `actAtOnce`. Only
`Reset` passes it.

A reset is the arrival direction: somebody has walked in, or the waking period has come round. Waiting for
Home Assistant to report the select back meant the movement that caused the reset was itself refused, and only
the next one lit the room. With the flag the engine records `_assumedMode`, republishes the house state at
once, and the room lights on the first movement.

**The select stays the source of truth.** Any movement of the select clears the assumption, so the echo
settles it and a person choosing a third option beats it outright; and the first tick that finds the select
still not showing the value drops it, which is how a write that never landed is undone. The echo republishes
an identical `HouseState`, which the equality guard in `PublishHouseState` drops, so there is no second
transition and no second line.

**Nothing else assumes.** A departure the select never took is better not happening than happening and then
coming undone, so the quiet-time rule, a period's `SetsModeId` and the across-restart catch-up all wait for
the echo as they always have.

### The master switch is a setting, not an entity

`Global.Enabled` is the switch, stored in the document and on by default. The page writes it at once through
`DocumentWrite.SetLightingOn` and `LightingEngineHost.Save`, on a freshly read document, so unsaved edits on
the page stay unsaved and somebody else's write to the file is still a conflict for the next save.

- Pausing and resuming are saves, so each rebuilds the engine. Resuming therefore does what any save does: the
  rooms adopt what is lit, a running presence grace is armed, and a house-mode scene that stands is applied.
- No Home Assistant entity is read or written for it. NetDaemon's own switch for the app can still stop the
  app itself; nothing here reads it.
- A save is refused for a document-level error, the switch's included. An engine never runs on such a document,
  so there is nothing to pause.

### The master switch stops the select as well as the lights

`WriteMode` refuses while `KillSwitchActive`, and `LightingOrchestrator.PublishHouseState` does not fire an
away or guest scene either. The mode is the one input every room's behaviour is derived from — the leaving
sweep, the away scene, the sleep ceiling and the auto-on gates all follow from it — so an engine that keeps
moving the select while muzzled is still driving the house, one step removed.

**Nothing is queued.** Every rule that writes the select is asked again on its own schedule: the quiet-time
rule on the next tick, a reset on its next trigger, a period's mode switch at its next boundary. The gate
therefore costs a delay and never a lost instruction, which is what the inactivity latch had to be corrected
for — it now latches only on a write that actually went out.

**The period select is deliberately not gated.** It is a read-out of the time of day rather than an
instruction, and freezing it would leave a dashboard stating the wrong period for as long as the house is
paused.

### One boundary is one instruction to the select

A period can both carry a `SetsModeId` and be the `ResetOnPeriodStartId` of the option standing when it
arrives. Both used to write the same select in one call; the later write won silently while both log lines
claimed to have set the mode. The period's own mode switch is what that boundary means, so the reset is
skipped and says so.

### A settings save is not a boundary that went by

`ApplyPeriodModeOnStart` reads a note on disk to detect a boundary crossed while the engine was down. A save
rebuilds the engine, and an edit to the schedule can put a different period in force than the note names,
which is indistinguishable from that crossing. `LightingEngineHost` already knows which kind of rebuild it is
running and passes it through as `afterSave`; only a start from nothing may spend the note.

**Two clocks follow the same rule.** `ModeMonitor.Start` used to stamp the presence grace and the quiet-time
window with the start instant, so every save restarted both. Both are now seeded from Home Assistant's own
`last_changed` — on the select for when the mode was set, and the newest across the watched motion sensors for
when anything last moved — falling back to the start instant where there is nothing to read.

### House state is composed, compared and published as one step

`PublishHouseState` holds `_publishGate` across all three. Presence and the mode brain arrive on different
threads, and interleaved they can leave the subject holding the older answer — after which the equality guard
suppresses the recompute that would put it right, so the divergence lasts until the next unrelated event
rather than a moment. Nothing an area does reaches back here, so this is the only lock in the chain.

`PresenceMonitor` carries the matching hazard at the other end: its departure debounce can still be running on
a scheduler thread when a save disposes the engine it belongs to, and an unobserved throw out there ends the
host. It checks a disposed flag under its own gate and catches `ObjectDisposedException` around the publish,
which covers the window between the two.

### A room still lit when the house comes back is taken charge of

`ComeHome` and the scene-hold exit both call `AdoptIfLit`, as the master switch releasing already did. A room
that opted out of the leaving sweep, or one a `KeepLitWhenOn` hold kept lit, comes back to `AutoVacant`, which
arms no vacancy timeout — so without this it burns with nothing to end it. Adoption observes and commands
nothing; it seeds the target from the period so the first tick does not correct levels nobody asked it to.

### A house that starts empty announces its first arrival

The opening publication counts as the departure having been announced. Left otherwise, the first arrival is
swallowed as a return inside a debounce that never ran, and an engine started in an empty house never reports
anybody arriving. The arrival no longer moves the house mode; it republishes the house state, which is what
carries `IsAnyoneHome` to the dashboard.

### The daylight curve is a per-room, per-period opt-in

A period itself carries no curve choice: it has one `BrightnessPct`, house-wide, exactly as it did before the
curve existed. A room opts a *period* into the curve through its own `Levels` row for that period —
`RoomLevelOverride.FollowDaylightCurve` — never through anything on the period. Two rooms can therefore run
the same evening period two different ways: one on the curve, one stating its own percentage.

`CircadianCalculator.LevelsOf` resolves this per room per period, the same place `FromRoom` is resolved, and
carries the answer as `PeriodLevels.UsesDaylightCurve`. `ToTarget` copies it onto `LightTarget.UsesDaylightCurve`
from **this room's own row for the active period**, never from the period. `LuxBrightnessCurve.Apply` needed
no change at all for this: it already read `LightTarget.UsesDaylightCurve` and `BlendEndpoints.LeavingUsesDaylightCurve`
without caring where they came from, so re-pointing the source at the room instead of the period was the whole
fix. A room with no row for a period is never on the curve for it, whatever another room's row says.

The curve **replaces** the level rather than adding to it. That is what frees both of its ends: it runs from
`LuxBrightnessMinPct` at `LuxBrightnessStartLux` and below to `LuxBrightnessMaxPct` at `LuxBrightnessFullLux`
and above, each draggable across the whole 0–100 %, and the schedule's brightest period bounds neither. The
span is **signed**, so a bright end under the dark end is a curve that falls, not a curve that is ignored.
Interpolation is on `log10(lux)`, so each decade gets an equal share, and `LuxBrightnessGamma` shapes it.

A room's row for a period it follows the curve for keeps its `BrightnessPct` in the document, hidden on
screen. Switching back restores what was typed, and nothing has to be re-entered to try the curve for an
evening.

#### The dark end is seeded by the period this room first claims the curve for

The curve's dark end is what a room gives when it is dark outside, so no single number suits every period a
room might claim: a room asking for 15 % at night and 90 % by day is served badly by one figure sitting
between them. `DaylightCurveMode.Set` therefore writes the room's own `AreaConfig.LuxBrightnessMinPct` to
**half whatever brightness that room's cell already showed for the claiming period**, clamped to 0–100 % and
rounded to one decimal. Night at 15 % seeds 7.5; day at 90 % seeds 45.

It fires only as the curve goes from **unused to used in this room**, and only while the room states no dark
end of its own yet. A second period in the same room joining seeds nothing, because by then the value may
have been dragged into place by hand and overwriting it would undo that; nor does it fire again once the room
has any dark end at all, seeded or hand-set — that value now behaves like any other setting the room states
for itself, and stands until changed by hand. The house's own `Defaults.LuxBrightnessMinPct` is never touched
by this: seeding always writes the *room's* value, and a room that says nothing simply inherits the house
default as it always did.

**This is an editing action, not engine logic.** The engine reads whatever the document holds, so a
hand-written file runs with nothing seeded, and `AreaSettings.LuxBrightnessMinPct`'s schema default is the
fallback for a document where no room ever claimed the curve through the editor. The seeding is the normal
path to that number; the schema default is the reserve.

**The reading is the house's outdoor sensor**, `Global.OutdoorLuxSensor`, unless the room names its own
`AreaConfig.DaylightSensor`. Never the darkness sensor: an indoor sensor measures the lamps the curve is
setting, so a closed loop oscillates. That makes it a different question from `FollowOutdoorLux`, which is
about darkness only, and `LuxReader` is the one implementation both questions read through. With no sensor
named at all the curve holds its dark end, which is a level nobody chose — `ConfigValidator` warns for exactly
that, naming the rooms that follow the curve for some period and have nothing to read.

Two adjacent periods a room follows the curve for both have no boundary to draw at all for that room, because
the curve is continuous across them.

#### The blend's endpoints are each side's own answer

The brightness interpolation resolves **after** the curve, inside the period stage, so the order in
*Order of composition* is untouched: period, then daylight curve, then sleep clamp.

Each side of a boundary contributes the level it actually resolves to — the curve's answer on a curve side,
the stored `BrightnessPct` on a stated side — and the blend interpolates between those two. Where both sides
are the same kind the arithmetic reproduces the number the old order gave, exactly: two stated periods
interpolate two stored levels as before, and two curve periods interpolate two readings of one continuous
curve. **Only a mixed boundary moves**, and it moves from a step to an ease that starts where the light
actually was.

Colour temperature still blends in the calculator. The curve never touches kelvin, so there is nothing for
the two stages to disagree about.

The accepted consequence: during a blend out of a curve period the leaving endpoint is a live reading, so a
passing cloud retargets the room mid-blend. That already happened for the whole of a curve period; the blend
window now begins it thirty minutes earlier.

`LuxBrightnessEnabled` is gone, and so is the period-level `UseDaylightCurve` that briefly replaced it: no
translation exists for either onto the room's own `FollowDaylightCurve`, so both keys parse as silence and
`LightingConfigDocument.RetiredKeys` logs each once on load.

### Order of composition: period, then daylight curve, then sleep clamp

`AreaController.ResolveTarget` composes in that fixed order.

The curve lives in `ResolveTarget` and not in `ApplyTarget` because `OnTick` compares `ResolveTarget()`
against the standing target and retargets on a difference — **that is the only thing that ever notices the sun
coming out.** In `ApplyTarget` alone it would set the level on the next motion event and never before,
which in a hallway is effectively never.

The clamp goes last so a bright reading during an afternoon nap cannot lift a sleep-respecting room past the
night rules. **That order is unchanged, and worth restating as unchanged**, because the clamp now asks a
question of the curve and the two can be read as having swapped places.

#### The sleep clamp asks the curve for its clamp period's level

The clamp names a period and takes that period's brightness, for this room, as the night's ceiling. Where this
room follows the daylight curve for the named period, the answer comes from the curve rather than from the
stored figure the room's row keeps and does not use — so a room that follows the light outside at night is
capped by the light outside, and a room that does not is capped by its own stated percentage as before.

The lux sensor is therefore read twice in a sleeping room: once for the target and once for the ceiling. A
reading that moves between the two shifts the cap by a hair, which is invisible, and the result stays monotone
under the minimum because both readings run through the same curve.

#### The clamp resolves from the mode in force, not from the select's value

`ClampToSleepCaps` reads `HouseState.Forced?.OptionValue` where there is one, and `HouseState.ModeValue`
otherwise. An `ActivateWhileOn` overlay sets sleep without the select moving at all, so reading the select's
own value there resolved a different option's clamp chain — and resolved nothing when the select was
unavailable, which left a bedroom on the evening's level all night. The forced report already carries the
option's own value, so both paths ask the same chain.

### Where a command is decided and where it is sent

An area's command passes through two classes before it reaches Home Assistant. `TargetResolver` turns the
instant and the house state into levels: the schedule's own answer, then the daylight curve, then the sleep
clamp where the room respects it, and finally `TargetCommand`, the single place a level becomes a command for
a room and for a light alike. `CommandFanOut` then puts that command on the fixtures, declaring each one to
`OverrideDetector` before it applies it, because a command reaching Home Assistant before the expectation that
explains it is read back as a hand at the switch. Neither class holds state of the area's own, and both are
called only from inside `AreaController`'s lock.

A room that states no per-light levels is commanded entry by entry and membership is never consulted. That
branch is the safety property: a light can only be singled out where the document says something about it.

### A lamp that is off comes straight on

CommandFanOut.Put is the one place a light is commanded, and it sends a turn-on to a lamp observed off with
transition 0, stated rather than omitted so no device default fade applies. Dimming, switching off and a lamp
already on keep the room's day or night fade. The reason: a dimmer fading up from zero stays below the level
where its lamp ignites for most of a 15 s night fade, so the light seems not to come on, and a shorter fade only
moves that point. A group counts as off only while every lamp beneath it is; unknown and unavailable count as
off. The detector and the command log see the transition actually sent, so a lamp switched on from off has the
plain echo window. A scene run on a room whose lamps are all off is sent transition 0; otherwise nothing is sent,
as before.

### A lamp's minimum is a floor, and a soft start from off

AdaptiveLightingConfig.Lamps maps a leaf entity id to that lamp's own settings; MinimumPct, 1 to 100, is the
lowest level it is sent while on. Every on-command with a positive level is raised to it, Test and the figure
beside Test included; an off or a 0 is never raised, and a person's own change below it is left alone. A lamp
with a minimum beneath a group entry is commanded on its own. From off, the minimum goes out at once with no fade
and the target follows CommandFanOut.SoftStartGap later with the room's fade; a target at or below the minimum
is one command. The second step is dropped by any newer command to that lamp, a scene, or a hand at the switch in
the room, and is not gated on the lamp's state, because the first step's echo can arrive after the gap. Scenes
are not floored: their levels are the scene's own.

### A light group is a room inside the room

`AreaConfig.Groups` names lamps lit by sensors of their own, such as a reading lamp that movement at the door must
not light. Each group runs as its own `AreaController`, built inside the room's controller on the room's settings,
periods, per-lamp levels, minimums and blockers, with the group's lamps and sensors. The room keeps the lamps and
sensors no group claims. One state machine, one detector and one fan-out per set of lamps, so a hand at a group
lamp holds that group only, and each set counts down, dims and goes off on its own.

- **The room and its groups share one lock.** The room's calculator is not thread-safe, and every group reads it.
- **A group takes no lead-in, no room scene and no welcome home.** Those light the room's own lamps only. The away
  sweep, house scenes, the master switch, sleep and every auto-on gate reach a group as they reach the room.
- **Light now, Light off, Test and End test on the room reach every group.** Test on one lamp goes to whichever
  controller commands it.
- **A bulb has one owner.** Validation refuses a bulb in two groups, following Home Assistant light groups through
  `ValidationContext.LeavesOf`. The resolver also refuses a room where a group lamp is reached only through a light
  group left with the room, or where such a light group reaches a grouped bulb: either way the room's movement would
  light a group lamp. A group lamp no longer in the room is an orphan: kept in the document, commanded by nobody.
- **"Set up rooms again" keeps a room's groups**, as it keeps its levels: discovery cannot re-supply either. A group
  lamp the rebuilt room no longer holds becomes an orphan.
- **A room scene is not declared to a group.** A scene naming a group lamp reads to that group as a change by
  somebody else, so the group holds the lamp and lets it go off when the hold ends.
- **The room publishes one report.** A group's report updates the room's `Groups` and is published under the room's
  guard, so it goes out when a group's state, lit flag, deadline or lamp level moves. The room's last movement, last
  change, lamp count, lamps not answering and low batteries include every group's. The event carries `lit_groups`,
  the ids of the lit groups, and `groups`, with id, name, state, lit flag and `lamps`, each at its own level or the
  group's.
- **A report that differs only in group lamp levels or `darkness_measured` reaches the page, not the log.** A row
  for it would read as the room being retuned.
- **`darkness_measured` is true only for a lux reading or a sun height.** No sensor, none reporting, no sun
  elevation and `Always` are defaults, and the room page then drops its darkness row.
- **A save hands each group's hold, countdown and test to the group with the same id.** A renamed group keeps its
  hold; a deleted one hands on nothing.
- **Ids are `group_001` onwards**, one counter for the house (`IdCounters.Groups`), issued at save and at load.
- **The room page edits one group at a time in a draft** (`LightGroupDraft`), outside the document, so the page's
  save timer never writes a half-made group. *Save group* is offered only with a name, a lamp and a sensor, and only
  when the room's own resolver, run through `HaCatalog.PreviewArea` with the draft in place, accepts the room. The
  validator cannot see a Home Assistant light group left with the room, and a save past the resolver leaves the
  room not running. A new group goes in without an id; the save issues it on the page's own object, so a rename
  afterwards keeps it.
- **Lamps offered are the room's entries**, never a bulb behind one. A lamp whose bulbs another group holds is
  greyed with that group's name. Orphans come from the same preview.
- **The room's own state speaks for its ungrouped lamps only.** `RoomLamp.Of` and `BoardView.DrawnState` count a
  room as lit when any group is, so dashboard tiles, lanes and the room header light; the levels shown stay the
  room's own, since the event carries none per group.

### A level belongs to one light, never to a group

`AreaConfig.LightLevels` keys a light's own period rows on the leaf entity id. A group is only a way of
reaching lights, so nothing is ever stored against one: a bulb reached through two groups has one value and
shows it under both, and a group of groups is the lights at the bottom of it. The alternative — a level on the
group — reintroduces the conflict of two groups disagreeing about one bulb, which is what this shape removes
rather than rules on.

The cost is that a bulb newly added to a Home Assistant group takes the room's level and not its siblings'.
The group's line on the page says *4 of 5 set differently*, which is the signal.

#### The merge is a pure function and the calculator is untouched

`LightLevelMerge.MergeOnto` folds one light's rows onto its room's into a plain `RoomLevelOverride` list, and
`LightingOrchestrator` builds one ordinary `CircadianCalculator` per light on that list. `CircadianCalculator`
knows nothing about a light: its blend already interpolates through whatever rows it is handed, so a light
blends between its own two levels for free.

Brightness and the daylight-curve flag travel together as a pair; warmth travels alone. A light row that
speaks to brightness at all — a number, the curve flag, or both — owns the curve flag for that period, so a
lamp pinned to 30 % under a room following the curve is not silently overruled by the curve. A row that
speaks to neither takes both from the room. Either half counts as speaking, because `DaylightCurveMode.Set`
writes the flag without seeding a brightness beside it, and reading such a row as saying nothing would make
ticking the curve box on a light do nothing at all.

#### The fan-out declares an expectation on the entry it does not command

`AreaController.SendUnrecorded` follows one rule per entry in the resolved `Lights` list:

- No light beneath it has a target of its own: declare the expectation on the entry and command the entry.
  One service call, exactly as before.
- Some light beneath it does: **declare the room's expectation on the entry anyway, command nothing to it**,
  then command each light under it individually — its own command where it has one and the room's where it
  has not — declaring each light's expectation before its command.

The expectation on the entry is load-bearing and is the trap this codebase has been bitten by before. The room
subscribes to its entries and not to the leaves, and a group entity re-publishes a member's change under the
group's own id. Without an expectation there the echo falls through to the context heuristic, and
until the engine has learned its own user it classifies as a person at a switch — the room drops into `OverriddenOn` the moment it
lights itself. `OverrideDetector` matches polarity only, so the room's command is the right thing to declare
on the entry: the group is on when its lights are.

A light is commanded at most once per send, so an explicit `Lights` list holding a group beside one of its own
members does not command that member twice.

**The safety property, and how it is held.** With no light stating anything, the fan-out takes a branch that
does not consult membership at all and produces the identical call sequence, entry for entry.
`PerLightLevelsTests.A_Room_With_No_Light_Rows_Commands_Exactly_What_It_Commanded_Before` pins a sequence
recorded off the build before the feature existed, through motion, a boundary, the warning dim and the off.
Removing that branch is not what turns it red — the two paths agree when nothing states a level, which is
itself the point; forcing every entry to explode into its leaves is.

#### Nothing goes out as a turn-on at nothing

A level that works out to nothing is sent as an off command with an off expectation, wherever the nothing comes
from: a room's own row, one light's row, a period, the warning dim, the daylight curve's dark end — which is
also what a missing light reading resolves to — or a sleep ceiling. Home Assistant carries out a turn-on at 0 %
as a turn-off, so an on-expectation goes unmatched, the room reads its own work as a hand at the switch and
drops into its manual-off state. Movement there only restarts the reset clock, so the next period's level does
not land until the room has been quiet for `VacancyResetMinutes`.

`AreaController.TargetCommand` is the one place a target becomes a command, room and light alike, and it runs
after the curve, the dim factor and the sleep clamp have all had their say, so it judges the number actually
sent.

**Only 0 % is an off, and a positive level is never sent below one raw step.** A document stores brightness as
the 0-255 byte and Home Assistant converts a percentage back to that byte, so anything below half a step — under
0.196 % — would reach a lamp as raw 0, which Home Assistant carries out as a turn-off. `TargetResolver.TargetCommand`
sends an off only for 0 % or less. A positive level that `RawBrightness.FromPercent` puts at raw 0 goes out as
raw 1, about 0.39 %: a warning-dim factor of 0.01 on a 15 % night resolves to 0.15 % and is sent as a turn-on
at 0.39 %. The case behind the rule is a slow fade-in from off. Its first minutes resolve to a fraction of a
percent, and sent as an off, which the dark light already matched and so was never sent, they left the room dark
until the curve climbed past one step on its own. The readouts show such a level as 1 %, never 0 %, while the
room is lit.

**A group is expected to be what its lamps are told.** An entry whose lamps are commanded one by one is not
commanded itself, and the expectation declared on it follows the polarity of those commands: on while any lamp
under it is being switched on, off when every one of them is going out. Declaring the room's own polarity there
leaves a group whose every lamp resolves to nothing expecting an on, and the group's echo reads as a person.

#### A group's control writes each light, never the group

The control inside an opened group is derived from the lights under it, through the same rows each light's own
table shows, and a change is written to each of those lights' own rows. `LightLevels.GroupRows` reads *mixed*
where the lights resolve to different numbers; a light on the daylight curve has no number and is left out of the
brightness comparison. The leftmost stop clears the field on every light, so a group sent back to the room leaves
no key behind. Two groups reaching one bulb show that bulb's one value under both, because neither reads anything
keyed on itself.

The traffic cost lands at run time, not at the write. Once every bulb under a group carries a row, the fan-out
above commands that group bulb by bulb: one service call per bulb in place of one for the group, on every send
that changes a level, even where all the bulbs agree. The actuator's match check keeps an unchanged bulb silent.

#### A light tested alone is returned alone, and its groups are still covered

`AreaController.TestLight` commands one light and schedules the same return as the room's test, under
the same ownership rule: the engine re-resolves its own levels, and a person's are read off the fixture before the
test. The return covers only the lights tested. `SendToLight` declares an expectation on the light and on every
entry whose leaves hold it, on polarity alone: the group is expected on while any light under it will be.

Without the group's expectation, the group re-publishing its member's change classifies as a person at the
switch, which in a room held by hand abandons the pending return and leaves the bulb on the test level.
`PerLightLevelsTests.A_Light_Test_In_A_Room_Set_By_Hand_Returns_Each_Light_To_What_It_Showed` goes red when that
expectation is removed.

Overlapping presses: a light test during a room test keeps the room-wide return; a second light test adds its
light to the return; a room test during a light test settles the light's return first and then starts afresh, so
the tested bulb is commanded twice in that instant.

#### Per-light readouts ride the snapshot

`AreaSnapshot.LightLevels` carries what each light holding its own levels was last commanded, `TestingLightId` the
light a running test shows, and `LightsMoved` the lights that moved on a tick where the room's own target did
not. The first two count in `HasSameMeaningAs`, so a tick that retunes one lamp is published rather than
suppressed as a repeat; `LightsMoved` describes the publish, like `Reason`, and does not. Pages name only lights
whose level differs from the room's in whole percentages. The activity log names a light by entity id, as it
names a blocking entity. For a room with no light rows all three are null and every comparison is the one it was.

### A restart across a boundary is not a period entry

`ModeMonitor` keeps two paths. `OnPeriodEntered` is edge-triggered on the tick that first sees a new period
name. `ApplyPeriodModeOnStart` handles the boundary the engine was not running for, detecting the crossing by
comparing the period on disk against the period now current.

They are separate because `OnPeriodEntered` also fires the period-start reset: routing a restart through it
would cancel a retained Away or Guest mode as a side effect of a deploy. Not knowing which period the last run
ended in is "do nothing", never "a boundary was crossed".

What is stored is the period **id**, not a timestamp. A sun-anchored `Start` is re-resolved daily, so
yesterday's 20:14 is not today's; a sun-anchored period the sun entity cannot place is dropped from the table
entirely; and a box returning from an outage may carry an uncorrected clock. Comparing two ids touches none
of that.

### An unreadable period select is not a period change

Under Home Assistant authority, while the helper is unavailable `ActivePeriodId` falls through to the clock,
and that answer is indistinguishable from a real one. A household holding "day" at 23:30 would have night's
`SetsModeId` latch the house asleep — and nothing puts it back when the helper returns, because levels revert on
their own but a latched mode does not. `ModeMonitor.OnTick` computes `overrideIsBlind` for exactly this.

The mirror write works by **comparison, never by memory**: it writes only when the select is not already
showing the wanted option. That makes it self-healing for a select moved by hand or one that came back from a
restart on the wrong option. A remembered "already asked" latch would make both permanent.

**A select another writer keeps setting back is left alone for a while.** Each flip is a state change, the
engine answers it with a write, and the other writer answers that: measured at about 350 calls a second
between two programs that each mirrored a different period onto one helper. `SelectMirror` refuses a fourth
write to the same select within 10 s, warns once that something else is writing it, naming what it reads and
what was wanted, and writes nothing for 5 minutes; the first change or tick after that is answered again. A
single hand change is still put right at once, and a select that never echoes, retried once per tick, reaches
the limit only with a tick under 5 s. Both mirrors share the bound, so a loop costs at most three writes and
one warning per 5 minutes. The pause belongs to the select, not the mirror, so the new mirrors a save builds
inside it stay quiet too.

The pause also shows on the house page. `SelectMirror` records when it ends in `SelectWrites`, beside the last
option written, and `HousePageModel.PeriodSelectPausedNote` and `HouseModePausedNote` read it against the clock
when the page draws. While it holds, `SelectAuthorityPanel` puts a yellow (i) beside the select's label in both
designs, and its panel names the select and says lighting waits and tries again later. The page draws no fixed
text, and an open page shows a pause that began after it drew only on its next draw. Like the rest of
`SelectWrites`, the record is process memory: a restart forgets a pause, and the first burst after it sets a
new one.

### Manual-override detection, and why a flat bulb looks like a person

`IHaContext.CallService` is fire-and-forget and returns no context id, so nothing can compare context ids.
`OverrideDetector` combines two imperfect heuristics: an expectation declared *before* every command, and
`EntityState.Context`. Both fail in the safe direction.

- The window is the echo window **plus the command's own transition length**, or the tail of a 15-second fade
  reads as a human at the switch.
- A **parent** context is checked before the user id, because a script a person started carries both, and it
  is the script that set the level.
- `IsHandAtTheSwitch` requires **both ends** of a state change to read on or off. Home Assistant writes
  `unavailable` with a context carrying neither user nor parent, which is exactly `PhysicalDevice`. Without
  that guard a Zigbee hiccup pins the area in `SuppressedOff` and the reconnect pins it in `OverriddenOn`.

### The engine's own user

Every snapshot goes out as an `adaptive_lighting_area` event on the same token as the service calls, so Home
Assistant stamps both with one user. `OwnUser` remembers the timestamps of the last 64 snapshots sent and
takes the user id from the first echo matching one of them; an event of that type from anything else is
ignored. The id is learned again at every engine build, seconds after start. Until then only the recent-command
check recognises the engine's echoes. Under the add-on the user is Supervisor, shared by every add-on, so
another add-on's light change reads as the engine's own. `NetDaemonUserId` is a retired key.

### Whether an automation's change is manual is a room's answer

`GlobalConfig.TreatAutomationsAsManual` is the house's answer and `AreaConfig.TreatAutomationsAsManual` a
room's own. A room stating nothing follows the house, and the fallback is taken in `OverrideDetector.IsManual`
at the moment a change is classified.

- The answer moves `Automation` and nothing else. A wall switch, a device report and a person in the app are
  manual in every room.
- There is no twin in `AreaSettings`. A copy under `Defaults` would be a second house value beside `Global`'s,
  and two house values for one question drift. The cost is that the room's answer is not one of the "N of 23"
  its page counts, and its row names the house's *Fine tuning* setting instead.
- A rebuild destroys it, so `AreaSetupService.PinnedEntityCount` counts it with the other per-room choices that
  have no house default.
- A change reaches the engine as an automation only while it carries a parent. The next section says when a
  device report loses it.

### Who made a change, in the log's words

A light change somebody else made is reported with who made it, as close to Home Assistant's logbook as the
engine can get. `ChangeOriginNames` does the naming and nothing else: whether the change is manual stays
`OverrideDetector`'s answer.

| Origin | Words | Read off |
|---|---|---|
| Automation | "By automation: <name>", unnamed "By an automation" | the `automation_triggered` event whose context id is the change's own, else its parent's |
| A person using Home Assistant | "By <name>", unnamed "By a Home Assistant user" | the `person` entity whose `user_id` attribute is the context's user |
| Home Assistant named no user and no automation | "Unknown source" | a context with neither user nor parent |
| The engine | "By adaptive lighting" | the engine's own last command, on the room page's *Last changed* only |

- A name that cannot be found still names the kind of cause, never a guessed name. An automation run from
  before the engine started, or more than `ChangeOriginNames.RememberedRuns` (256) runs ago, has no name.
- Home Assistant fires `automation_triggered` as a run starts, before its actions, and NetDaemon hands the app
  events and state changes from one ordered stream. The name is therefore known when the change is classified.
  One parent level is looked at, as the logbook does, so a script an automation called is named after the
  automation.
- A person is named from the person entities because any token can read states. Home Assistant's user list
  (`config/auth/list`) needs an administrator, and the add-on's Supervisor token is not one. This rests on Home
  Assistant's documentation and source; it was not measured on a house.
- **A device report arriving more than 5 seconds after a service call carries no parent and names no source.**
  Home Assistant reuses the caller's context only for a state the entity writes within 5 seconds of
  the call. A light that reports later, which Z-Wave JS does, writes a fresh context, so an automation's level
  arrives as "Unknown source" and counts as manual even in a room that ignores automations. ZHA
  writes its state straight after the command and keeps the parent.
- An automation's change the room leaves alone is published as `AutomationIgnored`, once per context id,
  bypassing the meaning guard as a declined movement does, because nothing the snapshot compares has moved. A
  run's burst of attribute updates is one row.
- `ChangedBy` and `ChangedAt` ride every snapshot as `changed_by` and `changed_at`. Neither is compared in
  `HasSameMeaningAs`; they describe the report.

### A held room reports the level its lights were found at

In `OverriddenOn` the engine's last command says nothing about the lights, so the snapshot's brightness and
colour temperature are read off the room's lights as they stand: the mean of the lights that are on, and `null`
for a value none of them reports. Every other state keeps the last command. `LightLevels` is unchanged.

- **A further manual-on in a room already held is published only once the lights have been still for
  `AreaController.ManualSettleSeconds` (5 s).** The first manual-on that enters the hold publishes at once. The
  hold's countdown still restarts on every change.
- Why: every published snapshot is one activity row, `ActivityLog` keeps 500, and the level is now part of the
  compared meaning. One group reporting about once a second wrote 6402 manual-change lines in 33 minutes; a row
  per report would empty the log of everything else within minutes.
- The periodic re-check still publishes while a device keeps reporting, because the level and the deadline have
  moved since the last row. On the test scheduler a report every second for 33 minutes gives 33 rows, one per
  `CircadianTickSeconds` (60 s), and the settled row only once the device goes quiet.
- The settled row skips the identical-news guard. A re-check or movement inside the 5 s already carries the new
  level and deadline, and the guard would drop the person's row as a repeat of it.
- A level test started while a settled row is pending publishes that row first, so the test's level is never
  read as the person's.
- After a level test's return the room is read again `ManualSettleSeconds` later, once the return's echoes are
  in. The report at the return itself still reads the test's level, and the echoes are the engine's own, so
  nothing else would publish the correction before the next re-check.
- A light on with no brightness attribute gives a `null` level, so a room held on such lights alone does not
  read as lit.

### A bulb leaving or rejoining its group is not a hand

A light group reads on or off from the members still answering. When lit bulbs drop off the network and the
rest are off, the group turns off; when they come back, it turns on. Both ends of that change are on or off, and
the context carries neither user nor parent, so `IsHandAtTheSwitch` and the context both read it as a person.

- The controller subscribes to every light beneath a group entry, not only to the entries. A member whose state
  crosses between answering (on or off) and not answering (unavailable, unknown, absent) opens a window on every
  entry it sits under, through `OverrideDetector.ExpectMemberAvailabilityChange`.
- The window matches either polarity for `SelfEchoWindowSeconds`, the same echo window a command gets.
- **Ordering is what makes this work.** Home Assistant writes the group while handling the member's change, and
  NetDaemon hands one app's events to every subscription from a single ordered queue, so the member's change is
  always noted before the group's is classified.
- The cost: a hand at the switch inside that window after a bulb drops out, 8 seconds by default, is missed,
  and the room keeps automating.
- Scene windows and member windows are kept apart from command expectations and are never shortened. A command
  sent inside one would otherwise narrow it to a single polarity.

### The house's own scenes are expected

A house-mode option's scene is run by the orchestrator, once on entry. Away and Guest pause the rooms, but a
Normal or Sleep scene leaves them automating, so the scene's light changes reach a room that is still listening,
with neither user nor parent in the context.

- Before the scene call, `LightingOrchestrator` tells **every** room to expect it (`AreaController.ExpectHouseScene`),
  the same way a room's own scene is declared. The scene's contents are unreadable, so no room can be left out.
- The window matches either polarity for the room's echo window plus its transition.
- A room that commands its own levels inside that window, an override expiring or movement arriving, declares
  an expectation saying on. Because scene windows are stored apart from command expectations, the scene
  switching a lamp off is still the house's own work.
- The cost: a person switching a light inside that window, in any room, is missed.

The same call is what makes the scene stand; see *A house-mode scene stands*.

### A room says when its lights stop answering

A group reads on or off from the members still answering, so four lit bulbs that drop out beside four dark ones
leave the group reading off. The engine then believes the room is dark and sends nothing, which is right for what
it can see, and the four bulbs stay lit. Nothing about that is visible from the group alone.

- The controller counts the lights it commands, groups followed down, that read unavailable, unknown or absent.
  The count is seeded once at start and kept from the same subscriptions that notice a member leaving, so no
  snapshot reads state to produce it.
- `AreaSnapshot` carries `LightsNotResponding` and `LightCount`, published as `lights_not_responding` and
  `light_count`. Both count in `HasSameMeaningAs`, so a change goes out at once, under
  `TransitionReason.LightAvailability`.
- The room page shows a warning while the count is above zero, and the dashboard marks the room's lane. Both read
  the published count through `RoomFacts.NotResponding`, never Home Assistant.
- The activity log files `LightAvailability` under Background: it decided nothing, and a flapping radio would
  otherwise fill the default view.
- A group entity that is itself unavailable is not counted: its members are.

### An unpowered lamp stays in its room

A wall switch that cuts a lamp's power leaves it `unavailable` in Home Assistant. Discovery keeps such a lamp,
and an `unknown` one, as a member of its room (`AreaEntityResolver.HasState`); only a registry row with no state
at all, a disabled or never-loaded entity, is left out. A room built while its only lamp is unpowered therefore
runs, counts the lamp as not responding, and lights it on the first movement after power returns.

Motion and light-level sensors take the same rule. NetDaemon rebuilds every room on reconnect, so after a power
cut or a Home Assistant restart most sensors still read `unavailable` when the rooms are built; dropping them then
left a room deaf until the next save. An unavailable sensor never reads as movement (`WhenTurnsOn` fires on `on`
only) and never as a light value (`LuxReader` skips a state that is not a number), so keeping it costs nothing
while it is silent. The dark-group hold-back below applies to motion and light-level groups too.

While every motion sensor of the house reads `unavailable` or `unknown`, no-motion auto-away counts no quiet
time: `HouseModeRules.EvaluateInactivityActivation` keeps the spell's start at now until one answers. Without
that, a power cut would send the house away once the quiet time ran out.

- Every lamp path takes the same rule: discovery, the include and exclude labels, the members promoted out of
  overlapping groups, the per-device folding and this app's light groups. An explicit lamp list was never
  filtered.
- An unavailable Home Assistant light group writes no `entity_id` attribute, so it reads as a lamp with no
  device. A group is unavailable only while every member is, so where the room also holds an unavailable lamp
  with a device, the deviceless one is held back and the bulbs are used on their own until the next rebuild;
  keeping both would command those bulbs twice. Beside live lamps only, it is kept.
- Commands to an unavailable lamp are sent as to any other; Home Assistant skips an unavailable entity in a
  service call. Its return to on or off is a radio, not a hand (see *A bulb leaving or rejoining its group is
  not a hand*).

### A room's lamps and sensors: Detected, Specific or None

Each kind has one stored shape per choice, and `AreaEntityResolver.TryResolve` is the only reader that turns it
into entities:

- **Detected** — the list is null (`Lights`, `MotionSensors`) or `LuxSensor` is empty: discovery, minus
  `ExcludeEntities`.
- **Specific** — the list or `LuxSensor` names entities. Labels and `ExcludeEntities` are not applied.
- **None** — `NoMotionSensors` or `NoLuxSensor` is true. It wins over a list, because an empty list already means
  Detected. Lamps have no None: a room with no lamp is not a room. `FollowOutdoorLux` still applies under None.

Specific with nothing picked yet stores exactly what Detected stores, so the page holds that choice in memory
until a pick lands (`RoomPageModel.Sensors.cs`); a reload shows Detected. Choosing Specific starts from what the
room uses now.

No second discoverer exists. The engine commands `ResolvedArea.Lights` only; the room page asks the same resolver
through `HaCatalog`; `LightingOrchestrator.EntitiesWithAnArea` reads the registry for the shared-lamp audit and
commands nothing.

**A left-out lamp or sensor inside a Home Assistant group is not reached through it**
(`AreaEntityResolver.WithoutLeftOut`). Left out means named in the room's `ExcludeEntities`, or carrying the
exclude label at any depth of the group, a labelled sub-group included. After the group pass, any lamp, motion or
light-level entry reaching a left-out entity is replaced by the rest of it, walking membership down:

- A sub-group reaching nothing left out stays one entry; any other member becomes an entry of its own. A group
  with nothing left out is untouched.
- What the room reads stays the same for the members left. A motion group reads on while any member does, and
  the room treats its sensors the same way. A light-level group averaging its members is replaced by its clean
  sub-groups and loose sensors, which the room averages with the same weights.
- A promoted member passes the tests an overlap promotion does: the kind's domain (and for light level the
  device class), a state. Unpowered and unavailable members stay.
- A group whose members are all left out is gone. One of this app's light groups naming a replaced group takes
  its remaining parts, and a left-out lamp's own levels reach nothing.
- An unavailable group lists no members and cannot be split. A left-out entity in the area already holds it back
  through *WithoutDarkGroups*; where a left-out entity of the same kind sits in no area of the room, every
  unavailable entry with no device and no members is held back until the room is next built, unless it is all
  the room has. A labelled entity elsewhere in the house is not known to the room, so the label holds nothing back.
- `DiscoverArea` applies the label split too, so the room page offers what the room uses.
- The shared-lamp audit follows `ResolvedArea.Lights`, so a left-out or labelled lamp is not shared.

Traps:

- A motion group set to *all members* reads on only while every member does. Its state does not say so, and
  split it reads on while any remaining member does.
- A light-level group of type minimum, maximum, median or last is split into the same average. Leave its
  member out by naming the group's other sensors under Specific instead.

### Motion sensor batteries

For each motion sensor a room uses, the resolver finds the battery entities on the sensor's own device through
the registry: a `binary_sensor` with device class `battery` is the device's low flag, a `sensor` with that class
is its level. Where the flag exists it decides, so the device says what low means; otherwise a level of 20 % or
lower is low. Unavailable or unknown reads as fine. A sensor with no device, such as a group or a template, has
no battery and no warning. The room follows those entities on the shared state stream, so the warning costs no
requests, and publishes with reason `SensorBattery` when the set or a low sensor's level changes. The snapshot
carries the low sensors in `LowBatteries`, sent as `motion_sensors_low_battery`; the dashboard timeline, the
house page's room row and the room page show it. The lookup runs when rooms are built. One listener for the
house watches the shared state stream for battery-class entities, so one Home Assistant adds later is picked up
without a save and followed from then on: the listener reads the reporting entity's device from the registry,
and only a room with a motion sensor on that device looks its batteries up again. It asks again on every report
rather than only the first, because Home Assistant can send the new entity's state before its registry entry
names the device. The watch costs a state change the same whatever the number of rooms; no timer and no request
is added. In a room with light groups a later lookup can leave a sensor with the room and with a group, so the
room's list names each sensor once.

### Silent sensors on the room page

Lamplight's room page warns when a motion sensor of the room reads `unavailable` or `unknown`, and when a
light-level sensor does, or has held one state for more than 24 hours. The engine keeps a silent sensor and reads
it as no movement and no value, so nothing it publishes says one is silent;
`AreaEntityResolver.DiscoverSilentSensors` names them, and an explicit sensor list in the document is read as it
stands. A switched-off room shows none of these warnings. The light-level rule reads
`LastChanged` where `LuxReader.IsStale` reads `LastUpdated`: a sensor that keeps re-reporting one value is the case
to catch here, and the engine's rule is right to leave a steady night reading alone. The state is read from Home
Assistant on the page's one-second beat, so a warning clears as soon as the sensor answers.

A warning row carries one marker: the coloured (i) when it has help, the yellow `!` only when it has none. Both
together say the same thing twice, and the (i) already carries the severity in its colour.

Lamplight's help bubbles open one at a time. `lamplight-info.js` listens for clicks on the document in the capture
phase and clicks the own (i) button of every open bubble that does not contain the click, so `Info`'s component
state stays the single owner of whether a bubble is open. A click on another (i) therefore closes the first bubble
and then opens the second in the same gesture.

### What ends a manual hold

`AreaSettings.OverrideUntilVacant` picks between two clocks and nothing else changes: the manual level stands,
and `OnOverrideExpired` still asks where the room is when the countdown runs out.

Set, the countdown is `VacancyTimeoutSeconds` and every motion event restarts it, so the level a person chose
outlasts them while they are in the room and is handed back once they leave. `OverrideDurationMinutes` is
ignored, and stays in the document so switching back restores what was typed. Clear, the countdown is that
number of minutes and motion restarts nothing.

The firing of a movement-led countdown is the proof the room is vacant, which is why one branch serves both:
the countdown is exactly the vacancy timeout and motion restarts it, so `IsOccupied` is false when it fires
unless a motion sensor still reads on, and the expiry lands on the empty-room branch without knowing which
clock ran. `SuppressedOff` is the same shape one state over.

It is a boolean beside the number rather than an enum over both. An absent key leaves the initialiser
standing, where an unknown enum name is a `FormatException` at start-up and `LightingEngineHost.Reload` is
documented never to throw. The initialiser is `true`, so a document that has never named the setting follows
movement; turning it off is written out as `false`, because the writer omits nulls and not defaults.

### A movement-led hold in a room with no movement sensor

A movement-led hold is judged on the last movement seen. A room with no motion sensor sees none, so nothing
ever restarts the countdown: it runs once for the full `VacancyTimeoutSeconds` and then settles the room
empty. That is the whole mechanism, and it is why a room without a sensor needs no mode of its own.

The constraint that follows: anything re-arming the hold while the room reads as vacant would hold such a room
lit for ever, there being no second event to end it.

### A motion sensor held on

Motion arrives as a turn-on edge and nothing else, so a sensor reading on for longer than
`VacancyTimeoutSeconds` sends one edge and then silence. Two places read the sensors' present state as well:
`VacancyTimedOut` restarts the countdown instead of dimming while any of the room's motion sensors reads on,
and `IsOccupied` counts a sensor reading on as occupied, so an expiring manual hold hands back to `AutoActive`
instead of switching off. The check comes before the warning dim, so neither the dim nor the off runs.

- It reads `on` and nothing else. `unavailable` and `unknown` are not on, so a sensor that drops off the network
  holds nothing, and the countdown already running ends the room at most one timeout later.
- Nothing listens for a sensor turning off. Once the last sensor clears, the dim comes when the countdown then
  running runs out: anywhere from at once to one full `VacancyTimeoutSeconds` later.
- `PreOffElapsed` does not check. `PreOff` is entered only with no sensor on, and any turn-on during it,
  `unavailable` to `on` included, rescues the room through `OnMotion`.
- Test fixtures model a person leaving as a sensor turning on and then off. A fixture that leaves a sensor on
  describes somebody still in the room.

### Auto-on gates

`AreaController.AutoOnBlockNow` is the single place the auto-on gates are written. A second copy will drift.

The gates themselves are one ordered ladder in `HouseGates`: rebuilt, kill switch, disabled, away, guest
scene, sleep, blocking entity, darkness. A caller asks for the first closed gate between a `from` rung and an
`until` rung, and turns it into its own sentence. The `until` bound is what keeps the entity and darkness
reads off the two paths that never honoured them.

Darkness gates **auto-on**, not adoption: lights already on when the engine starts are adopted whatever the
light level, because the engine did not turn them on and switching them off is not its call.

`AdoptedAtStartup` carries no commanded levels, because there was no command. A row or snapshot must not
invent brightness or kelvin figures for it.

### A lead-in lights a dark room at the dim light

`AreaConfig.LeadInSensors` names sensors outside a room: the front steps, the room next door. One of them
turning on lights the room ahead of anyone coming in, as the engine's own command.

- It is the dim light before switching off, entered from the other end. The room goes from `AutoVacant` to
  `PreOff`, commanded through `ApplyTarget` at `PreOffBrightnessFactor` of its current target, and
  `PreOffSeconds` counts down. Movement in the room takes the ordinary `PreOff` rescue to `AutoActive` and starts
  the vacancy countdown; nobody coming in ends in the ordinary off. The page's *Dim light level* and *Dim light
  lasts* therefore serve both, and there is no lead-in level or length of its own.
- `AutoOnBlockNow` decides whether it may light, as it does for movement: the master switch, away, a guest scene,
  sleep, *Don't switch on while*, darkness. The sleep ceiling applies through `Shape`. A refused lead-in is logged
  at debug and publishes nothing.
- Only the resting state with every light off takes it. A room lit, held by hand or switched off by hand ignores
  it, and so does a room already dimming before switching off, because that room is lit.
- A further lead-in during its own dim light re-arms the wait. `_leadIn` tells the two `PreOff`s apart, and
  `Enter` clears it on leaving the state, so it cannot outlive the dim light it describes.
- A lead-in sensor is not a motion sensor. It never counts as occupancy, never restarts the vacancy countdown,
  and is not in the house's motion union for mode resets.
- Reasons: `LeadIn` on lighting and on each restart, `LeadInUnanswered` for the off. The activity log files the
  first under Movement and the second under Light change. The room page's headline and next line word a `PreOff`
  published as `LeadIn` as a lead-in from that publish's own reason; a later publish in the same dim light under
  another reason reads there as the ordinary warning. The badge (`StateGlyph`, `BoardView`) instead reads the
  snapshot's own `IsLeadIn`, which `AreaController` carries for the whole dim light and clears on leaving
  `PreOff`, so it does not drift with the reason.
- The command is declared to the detector like every other, so the lead-in's own echo is never a hand at the
  switch.

### A room's two scenes each replace one transition, and nothing else

`SceneOnMotion` and `SceneWhenEmpty` are per-room and independent. Each replaces one command the engine had
**already decided to make**. Neither is a reason to make one, and neither is a gate.

| Transition | Without a scene | With one |
|---|---|---|
| Movement lights the room (`AutoVacant` → `AutoActive`, and motion rescuing `PreOff`) | `ApplyTarget` | `SceneOnMotion`, then the room is not re-aimed |
| Vacancy timeout | warning dim, then off | `SceneWhenEmpty`, no dim, room stays lit |
| Override expires into an empty room | off | `SceneWhenEmpty` |
| Leaving sweep | off | **off** |

The leaving sweep is the exception: an empty house is not a room going empty, and an atmospheric scene must
not keep a room lit in one. `SkipAwaySweep` keeps its existing meaning for rooms that want that.

The warning dim is skipped only for `SceneWhenEmpty`. It exists to warn that the lights are about to go out,
and for such a room they are not. A room with only `SceneOnMotion` still dims and still goes off.

`AreaController.SettleEmpty` is the single answer to "what is this room's off-transition", so the off a
`KeepLitWhenOn` hold refused settles as a scene for a room that names one. The hold is consulted at the same
point for both: while it applies the room does neither, and stays lit as it was. The empty scene is not a way
around the hold. `SettleHeldBackOff`'s `Away` branch stays a `TurnOff`, because the sweep it refused was a
sweep.

`_standingScene` is what stops the room being re-aimed: it is set by `ApplyScene`, cleared by `Send`, and,
through `SceneStanding`, guards the retarget in both `OnTick` and the house-mode branch of `OnHouseChanged`.
A light command is the engine aiming the room itself, which the scene no longer describes. `_houseScene` is
the same fact for the mode's own scene and is read through the same property; see *A house-mode scene
stands*.

Two consequences that follow:

- The scene's own light changes carry neither a user nor a parent, which is `OverrideDetector`'s definition
  of `PhysicalDevice`. Without an expectation declared for them a scened room overrides itself on the spot.
  `ExpectScene` declares one with **no polarity**, because the scene's contents cannot be read, so a scene
  that leaves a light off is still the engine's own work for the length of the echo window. After that a hand
  at the switch wins again.
- A room lit by its empty scene raises its own illuminance, so the darkness gate may then refuse to auto-on
  for movement. That is already true of any `KeepLitWhenOn` room and is not special-cased.

`AreaSnapshot.SceneApplied` names the scene the room is sitting on, the room's own or the house's.
`BrightnessPct` and `ColorTempKelvin` are null while it stands, because the engine commanded no levels and
must not invent them. It is not the house's Guest scene, which `AreaState.SceneHold` reports, nor the away
scene: both states report themselves and clear the field.

### A house-mode scene stands

`LightingOrchestrator.PublishHouseStateCore` fires the option's scene and hands the new house state to every
room in one synchronous pass, `_house` being a `BehaviorSubject`. Away and Guest give the room a state of its
own; every other kind leaves it automating, so the room has to be told that the scene is the look its lights
now carry. Without that the room read the mode change as a command, re-aimed itself, and switched a room the
scene had just darkened straight back on at the new mode's levels.

- `ExpectHouseScene` takes the scene as `_houseScene` and drops the room's own target and command, exactly as
  `ApplyScene` does for a room scene. It is called only where the scene actually goes out, so the master
  switch stopping the scene records nothing.
- `OnHouseChanged` reconciles first: a `_houseScene` that is not the incoming state's `ActiveScene` belongs to
  a mode that has gone, so it is dropped and the room retargets as it always did. A mode that names no scene
  is therefore unaffected.
- The vacancy timeout settles the room instead of running the warning dim, on the same rule `SceneWhenEmpty`
  follows: the dim is a command of the engine's own, and where the scene switched the room off it would light
  a dark room to warn it about going dark.
- `_houseScene` is kept apart from `_standingScene` because `ReassertLights` re-fires a standing scene, and a
  house scene re-fired from one room's level-test return would reach every other room it names. A test in a
  room sitting on a house scene therefore captures the fixtures and puts those levels back, through
  `LevelsAreSomebodyElses`.
- A scene arriving **during** a test is the one case with no capture to put back: the test began with nothing
  standing, so `LevelsAreSomebodyElses` was false when it read. `ReassertLights` returns without commanding
  anything there. The scene has already reached the fixtures, so the room is where it belongs, and re-firing
  it would carry the same cost as above. Re-resolving the room's own levels instead is what the test at the
  foot of `HouseModeSceneTests` pins.
- The cost: a room the scene does not actually name stops following the daylight curve until the next thing
  that happens in it — movement, a hand at the switch, the vacancy timeout or the next mode change. The
  scene's contents are unreadable, which is the same assumption `ExpectHouseScene` is already declared on.

### Testing a period's levels holds the room for five seconds and changes nothing else

`AreaController.TestPeriod` puts one period's levels on a room's real fixtures and hands the room back after
`LevelTestSeconds`, which is **five seconds** — long enough to judge a level standing in the room, short enough
that nobody waits for it. Testing is a command surface, never a state of the machine: `_levelTesting` is a flag
beside it, and every timer, hold and gate carries on around a test untouched.

The test resolves the **period**, not a pair of numbers. It takes a period key, asks
`CircadianCalculator.GetPeriodTarget` for it and sends the answer through the same `TargetCommand` ordinary
running uses, so the room's own level overrides and the daylight curve reach the fixtures exactly as the engine
would send them. A caller passing brightness and kelvin instead would be a second reading of the settings, free
to drift from the engine's.

The return is scheduled on the engine's own scheduler, so it happens whether or not whoever pressed is still
watching: a closed page cannot strand a room on test levels. `ReassertLights` **re-resolves at the instant it
fires** and never replays an answer captured before the test, because a few seconds is long enough for movement,
a boundary or a hand at a switch to have moved it, and the room has to end where it would have been had nobody
pressed. A save hands a running test to the rebuilt room (see the carry-over under *One step normalises,
validates and writes*); otherwise `Dispose` runs the return immediately rather than leaving it pending, because the
replacement's first tick is `CircadianTickSeconds` away.

Both directions go out through `SendUnrecorded`, which **declares the expectation to `OverrideDetector` for
every light before the command reaches Home Assistant**. Without it the room reads its own work as a hand at
the switch and falls into `OverriddenOn` — and the trap is that this is the very setting the page exists to
configure, so the failure lands precisely where it is least welcome. `ReassertLights` declares `ExpectScene`
for a room sitting on a standing scene, for the same reason and with the same ordering.

`RefuseLevelTest` is the single place a test's gates are written, so the reason a button carries and the
refusal a press would get are one answer; a second copy in the web project would drift, as `AutoOnBlockNow`'s
would. It refuses under the kill switch, a room switched off, a controller mid-rebuild, and an away house.

Away is refused because a test there has nothing to give the room back: an away room's levels are the sweep's
or the away scene's, and neither is captured, so the return would hand it back by sweeping it dark. **A guest
scene is deliberately not refused** — those levels are read off the fixtures and put back.

**A test the house overtakes is dropped.** `GoAway`, `EnterSceneHold` and the muzzled branch of
`OnHouseChanged` all call `AbandonLevelTest`, because each of them is the house becoming the newest word on
those lights: the return would otherwise land seconds later, sweeping the room dark over a standing away
scene or commanding while the app said it was paused. Dropping it leaves the fixtures where they are, which
under the muzzle is the promise being kept.

Those are the only refusals. The rule is to give the levels back to whoever owns them: where the engine
owns them, `ReassertLights` resolves its own answer afresh; where a person owns them, the fixtures are read
before the test and put back after it, with the expectation declared per light on the way back as on the way
in. A scene-held room takes the capture too rather than re-firing the house scene, which would reach every
other room that scene names — and `EnterSceneHold` clears the room's own standing scene, so re-resolving would
take a scene-held room dark. A hand at the switch during a test drops the return, because the person has just
said what those levels are.

`TestPeriod` publishes a snapshot carrying the tested period and the deadline, even though a test is "no news
about the room" in every other sense — `_state` never moves. Without it, the countdown a room page draws is
local component state alone, and Blazor drops that the instant the component is destroyed: navigating away and
back inside the test redraws plain Test buttons while the engine's own return is still pending, because
nothing told the fresh component a test was running. The published pair is cleared wherever `_levelTesting`
turns false — `AbandonLevelTest` and `EndLevelTest` both — so a stale report never claims a test that is not
running; and even without that, `RoomFacts.TestingPeriod` treats a deadline once passed as no test; either one
alone is enough for a fresh page load to draw the right thing. The end of a test, at its deadline or stopped,
publishes with reason `LevelTestEnded`.

The room page reads the running test from the engine on its one-second clock and after every press, as it
reads the refusal, and falls back to the report only while the engine does not run the room. A countdown
kept by the page itself went on showing a test the engine had already ended — a hand at the switch, the house
going away — until its own clock ran out.

Editing any level of the period under test, in the room's row or a light's, ends the test at once through
`AreaController.EndTest`: the lights go back and the test is not started again, so the new value is seen by
pressing Test for it. A press with an edit still waiting on the page's save timer saves first; otherwise the
test would show the level before the edit.

### Staleness culling is illuminance only, and generalising it would break the house

`LuxSensorStaleAfterMinutes` exists because a room averages its illuminance sensors, and one dead sensor stuck
on its last value drags that average for ever. An illuminance sensor reports a continuously varying number, so
two hours of silence is a fault.

The obvious generalisation to motion is **wrong**. A battery PIR reports on change only. Measured on a live
house, 30 of 51 motion sensors had not reported in over two hours and every one was healthy. Motion's only
death test is no state, `unavailable`, or `unknown`.

### Snapshot diffing compares meaning, and what that costs

`AreaSnapshot.HasSameMeaningAs` is not record equality. `==` would compare the "as of" fields, which all move
every tick, so nothing would ever be suppressed and periodic evaluation would degenerate into a fixed-rate
heartbeat.

The exclusions have honest costs:

- `LastMotionAt` excluded: motion in a room too bright to light updates the engine's record, and no tick
  republishes for it alone.
- `AutoOnBlockedBy` excluded: otherwise every area a television blocks republishes when it goes on and again
  when it goes off. The one report that must carry it — movement into a blocked room — is published past the
  comparison by `AreaController.ReportDeclinedMotion`, bounded to one row per change of refusing gate.

`LevelsFromRoom`, `IsAnyoneHome` and `Forced` **are** compared: none drifts, and each carries a case `Mode`
cannot show. `TestingPeriodId` and `TestEndsAt` are compared too, and for the same reason a test is published at
all: a level test moves nothing else in the snapshot, so if the pair were excluded here the publish that carries
them would be suppressed as "no news" and the countdown would never reach the cache.

### Discovery waits, and is armed rather than inline

`LightingEngineHost.DiscoverySettle` is 30 seconds. Run inline in `Reload`, immediately after `Attach`,
discovery would scan while NetDaemon has connected but its state cache is still filling. The resolver drops
any entity with no state, so an early scan sees a partial house, proposes a partial set of rooms, and the
one-way `AreasAutoDiscovered` flag locks that in — rooms with obvious lights and motion are missed because
their entities have not arrived.

The timer callback swallows everything, because the registry throws until the first connection completes, and
an unobserved exception on a thread-pool scheduler ends the process. Discovery finding nothing is logged and
retried on the next start, with the flag left clear.

Discovery is armed once per attached connection, not once per process. `AreaDiscoveryScheduler` holds the
settle delay, the once-only flag, the scan and the rollback when the write fails; `Detach` cancels anything
pending and clears the armed flag, so switching the app off in Home Assistant and on again is how a house asks
for another scan. Before that, a first scan run while the state cache was still filling was the only one a
house ever got.

#### Membership is lights alone

A room qualifies on having lights. A movement sensor is not part of the test, so a room with lights and no
sensor is proposed, and says on its own row that it lights at the wall and never by itself — the row carries
the consequence, because a room listed with no qualifier reads as one that will light on movement.

The no-light-level warning is narrowed to rooms that **have** a movement sensor. Nothing else consults the
darkness gate, so raising it against a room that can never reach that gate names a fault the room cannot have.

### The host reports faults rather than throwing

Letting the `[NetDaemonApp]` bootstrap throw on a bad document would make the failure loud, but an app in
`ApplicationState.Error` has been disposed along with its DI scope and its `IHaContext`, leaving the host
holding a dead connection and no way to rebuild. The browser could then save a corrected file and still not
start the engine, which is the one thing the feature exists for.

### The connection to Home Assistant

Measured against NetDaemon 26.36.0, its own code and its runtime driven in `SteadyHomeAssistantRunnerTests`.

- **NetDaemon's runner backs off from 5 s to 80 s** (doubling on every failure, reset only by a connection or a
  not-ready answer) and gives an attempt no timeout of its own: a dropped VPN holds one attempt for the TCP
  timeout. `AddAdaptiveLighting` replaces it with `SteadyHomeAssistantRunner`: one attempt every 5 s, each
  given up after 15 s. It replaces a registration, so it has to follow `UseNetDaemonRuntime`.
- **The runtime reads the house and constructs the apps once per `OnConnect`, and disposes them per
  `OnDisconnect`.** The lighting app's `Attach` and `Reload` are therefore the once-per-connection start. The
  runner emits one `OnConnect` per connection and one `OnDisconnect` per failed attempt, so NetDaemon logs one
  "disconnected" Info line every 5 s during an outage. The repeat is needed: the runtime disposes only apps
  already loaded, so apps that finish loading after the close are taken down by the next attempt's
  `OnDisconnect`; otherwise the next connect skips loading and the state cache stays on the dead connection.
- **"Home Assistant is starting" is a fact the connection hears.** Home Assistant answers the socket, accepts
  the token and reports a state other than `RUNNING`; the client turns that into `DisconnectReason.NotReady`.
  Any other failure is "Waiting for Home Assistant". The house page's banner shows which.
- **An open page re-reads on reconnect.** `Attach` runs only after NetDaemon's state cache has read the house,
  so it raises `LightingEngineHost.HomeAssistantChanged`; the house and room pages re-read their pickers and
  banner on it. `HaCatalog.IsHomeAssistantResponding` resets the catalog's ready mark first, because the
  catalog lives as long as the browser tab and one refused read during a restart otherwise held the banner
  until a reload. The dashboard and the activity page already re-read on every engine report.

### A room that fails costs that room, and says so

`LightingOrchestrator.Failures` lists the switched-on rooms that are not running: resolution failed, or building
or starting the room threw. Building and starting are guarded per room; a room whose start threw is disposed, so
nothing of it keeps listening. `LightingEngineHost.RoomRunOf` is the one question the pages ask: running, failed
with its reason, or neither. Neither is no fault: the engine is down, or the room is switched off, excluded or
unknown.

- The dashboard (both designs) shows one notice per failed room with the reason behind the (i), and Lamplight's
  tile reads failed. The room page shows the same notice in place of "will be skipped".
- After every rebuild `AreaSnapshotCache` drops the card of each room that is not running, and ignores a late
  report for a failed one, so no page shows a failed room's last card.
- A switched-off room is no failure anywhere: the validator checks none of its entity references, so it is never
  called skipped or warned about for missing hardware, the room page shows no sensor, lamp or battery warning for
  it, and it is never in the notification. It may be off because its hardware is gone. Its settings, level rows
  and per-light levels are still checked, because those concern the document.

An engine whose start throws anyway is disposed before the host reports the fault, or its rooms would keep
commanding lights while the house reads as stopped.

### Reporting a room that cannot be set up

Rooms switched off and rooms carrying the exclude label are left out, neither being a fault. The problems
already reported are held in `<stem>.setup-faults.json` beside the configuration document, one entry per room
holding the problem's own sentence. A problem is announced the first time and then stays quiet; a changed
problem reads as a new entry and is announced again.

Only the problems standing at that start are written back, so a room that resolves is forgotten and the file is
removed once every room resolves. Without that clearing, a problem could never be reported twice. The key is
the area id where the document gives one, else the room's own id.

Every failure degrades to announcing rather than to silence: an unreadable or wrong-shaped file, a failed write,
and a path with no writable directory beside it all leave the standing problems announced, so the cost is a
repeated card and never a silence.

The trap: the notification id is derived from the card's title, so changing the title leaves a card raised under
the old one standing until Home Assistant restarts.

### The two notes beside the document share one write

The last-period note and the setup-fault note are written through one helper, `Persistence/JsonNoteFile`, itself
built on `Persistence/AtomicJsonFile`. A write goes to a temporary file with a random name in the same
directory, is flushed to disk, and is moved into place with `File.Replace`, which keeps the previous note as
`.bak` in one call. A fixed temporary name would let two writers truncate each other, and copying to `.bak`
first would leave a moment where the backup is the only copy. A failed write deletes its temporary file and
reports the failure; the store logs its own warning and answers "unknown".

### State store registry

Every engine-owned state file is declared once in `StateStoreRegistry`, with its name, version, write policy
and a restore validator. The configuration document is not in the registry and keeps its own single write
path. Every file is written through one path: a temporary file, flushed to disk, then renamed, with a `.bak`
for the notes and none for the last-seen cache. A reader that cannot find or parse the main file reads the
backup. This is needed because a kill between the two steps of a replace on Windows leaves only the backup,
measured at 6 of 400 kills. A failed write stays dirty and is retried at the next flush; the transient Windows
replace fault is about 0.5–1 % of writes. Each file kind has one writer lock. A note saved more than one minute
ahead of the clock is discarded, and one minute is a chosen value. A file from a newer version is left alone.
The notes live in `state/` beside the document, and are moved there at start from beside the document.

One registry per house. `AddLightingEngine` registers it as a singleton on the configuration document's path and
the host's `IScheduler` where one is registered, real time otherwise. The engine host's three notes (the period
last run in, rooms already reported, each room's history), the last-seen cache and the activity journal all
declare themselves in it, so all five share the one flusher and its retry. The file names and folders are the
ones each store derived before, because every store still derives its path from the same document path.

The start-up report runs once, after the first `Reload` that starts the engine: one line per store, saying what
it restored, restored from its backup, discarded, or has not read yet. The container disposes the registry after
everything that depends on it, which writes whatever is still waiting. A host built without the container, as
the tests do, builds and disposes a registry of its own.

### Room history is coalesced, not written on every event

Each room's `AreaHistory` (last movement, last change, who changed it — the same record the settings-save
carry-over hands between rebuilt rooms in memory) is declared in `StateStoreRegistry` with
`StateWritePolicy.Coalesced`. A publish marks the note dirty; the registry's own flusher writes it to disk at
most once a minute, which is what keeps a burst of motion events at one write. A settings save and a shutdown
both call `Flush()` directly, because neither can wait out the interval: a save is a rebuild a person is
watching, and a shutdown has no next tick coming.

A room with nothing in the note (no file yet, or a room the note has never seen) shows its motion sensor's own
`last_changed` instead, read once at start and never written back — an approximation, not a fact the engine
remembers, and it comes with no "changed by": nobody touched a light, a sensor merely saw movement at some
point before the engine was watching. The flush runs on the registry's scheduler from construction, not on the
scheduler `Attach` hands over later, so it ticks before the house connects.

A room deleted from the document keeps no entry either, once a person saves. `LightingEngineHost.Save`, on its
own settings-save path, prunes the live dictionary against `LightingOrchestrator.DocumentRoomKeys` right after
folding the carry-over in and before the write, so a house that renames and deletes rooms often does not grow
this file for ever. The key compared is the same one the room is stored under - its area id where it has one,
else its own id - so a rename is never mistaken for a deletion, and a disabled-but-still-
declared room keeps its key. `Reload` and `Dispose` do not prune: only a person's own save has a fresh document
to prune against.

### The activity journal

The activity record's rows are written through the state-store registry, coalesced: a burst of appends between
two flushes costs one write, not one per row. The store sits in the core assembly and `AddActivityJournal` hands
it the shared registry; the web layer's activity record sees only `IActivityJournalStore`. `TrySave` prunes
to the newest 500 rows by sequence before writing, so the file never grows without end regardless of what the
caller passes in.

### Labels are matched by id only

Home Assistant keeps a label's `label_id` when the label is renamed, and gives a reused name to a new label
under a fresh id. The three label settings (`ExcludeLabel`, `IncludeLabel`, `MotionLabel`) hold label ids.

- `LabelMatch.Carries` compares ids and nothing else. A value that is not a label id matches nothing.
- The engine, the catalog and the last-seen cache all match through ids; no path falls back to a name.
- A set value that is not a label id the house has raises one validator warning naming the setting. Never an
  error: like an unknown lux sensor, the house keeps running and that one rule matches nothing.
- The pickers offer Home Assistant's labels only and store the id. A stored value no label has keeps an option
  of its own, so a briefly unreadable registry never empties the field.
- Anywhere a label is shown to a person it shows the label's name, resolved from the id.
- The defaults are empty: no exclude label, no include label, no motion label.

### Label names become ids once, at the first start

`LabelIdConversion.Apply` is lighting only. It runs in `LightingEngineHost.Reload` beside the readable-id
conversion and joins its one write, so the `.bak` keeps the file as it was before both.

- A known id is left alone. A name exactly one label has (ignoring case) becomes that label's id.
- The retired defaults `adaptive-exclude` and `adaptive-motion` are cleared when no label has that name. A slug
  never holds a hyphen, so neither can be an id.
- A name no label has, or several share, is left as written; the validator warns about it. Never guessed.
- While the registry cannot be read nothing changes and nothing is written; the next start tries again.
- A converted document reports no change, so it is written once.

### Entity resolution

One selection pass settles lights, motion and illuminance, because a one-level comparison of a group against
the ids it lists is defeated three separate ways: **nesting** (a group of groups), **reach** (a group holding
entities another area owns) and **overlap** (two groups sharing members with neither containing the other).
Throughout, a bulb dropped from a room is treated as a worse fault than a bulb commanded twice.

Where no group covers a device, the winner is ordered: group beats plain entity, then breadth, then the entity
its siblings extend with an underscore (an RGBW fixture's combined entity beside `_r`, `_w`), then shortest id
ordinally. The last two exist so **the answer never depends on registry enumeration order**.

- Group membership is walked **transitively**, under a visited set. Without the visited set a self-containing
  group hangs the resolver.
  - The guard against that is tested by **counting nodes visited, not seconds**. A group that contains itself
    makes the walk unbounded rather than slow, and a clock cannot tell those two apart — a loaded runner
    reads as a hang and a fast one reads as a pass. `FakeHaContext.StateReadBudget` counts every state read,
    which over a walk across groups is the nodes visited, and throws in flight, because an unbounded walk
    never returns to be asserted on. The self-referencing-group tests set it to **200** against a measured 27,
    46 and 28 on healthy code, tighter than the fixture's own default so a regression there trips fast.
  - The budget is **on by default** for every `FakeHaContext`, at **10000** — measured against the suite's
    busiest legitimate use, a virtual-time simulation polling state on every scheduled tick, which tops out at
    2821 reads. A test that needs more sets `StateReadBudget` explicitly; one that wants the guard off sets it
    to `null`.
- Promoted group members are re-filtered by domain. The actuator calls `light.turn_on` unconditionally, so a
  non-light that slipped through the promotion reaches a service call that cannot work.
- Several entities on one Home Assistant **device** are one fixture — typically a combined entity beside its
  own colour channels — so lights are device-deduplicated. Motion is exempt, because a multi-zone sensor is
  one device holding genuinely separate sensors. Illuminance *is* deduplicated, because the area averages.
- A group reaching into another area puts one room in charge of the other's bulbs, so the area uses what it
  owns instead. Two areas commanding one bulb set each other's brightness and switch each other off.
- Overlapping sibling groups: the widest wins, and the narrower is traded for whatever bulbs only it holds.
- A disabled entity is still a registry row with no state, and discovery would otherwise call a router LED
  room lighting.
- `IncludeLabel` null means "manage everything", and the label applies to **lights only**.
- `ExcludeLabel` on the **HA area itself** reads as the area not existing: `TryResolve` refuses before any
  discovery runs, `DiscoverArea` yields nothing, and auto-discovery therefore never proposes it. The refusal
  has to come first, because a whole-house helper area can hold a motion group whose members are four rooms'
  own sensors, and a sharing warning raised before the disabled check would fire on every start. The
  orchestrator treats the label like `Enabled: false`: an owner's act, never a fault.

`IAreaRegistry.DeviceOf` is the only **exact** answer to "are these two entities the same hardware". A
four-channel RGBW fixture presents five light entities on one device: the four channels plus the fixture's own
combined entity. Commanding all five is one lamp told four contradictory things and four times the service
calls. Every duplicate has a device id and every group helper has none, so the device is both the signal and
its own guard. `LightAudit` infers channels from id suffixes instead, which is a convention; a device is a fact
the registry records.

### Colour control reads four answers, not two

`supported_color_modes` on the area's resolved lights is read once, when the area resolves, because the
alternative is a state read per light per tick. `ColorControl.Auto` then settles on what those fixtures said:

| What the fixtures say | What the room commands |
|---|---|
| any light offers `color_temp` | `color_temp_kelvin` |
| a colour channel, but no `color_temp` anywhere | every channel at one value |
| every light that answered offers neither | brightness alone, no colour field at all |
| no light answered | `color_temp_kelvin` |

The last two rows are the same silence to a single tri-state, which is why `ResolvedArea` carries
`LightsSupportAnyColour` beside `LightsSupportColorTemp`: only the pair separates *nothing answered* from
*nothing has colour*. A light with no readable `supported_color_modes` is not counted at all, so a house still
starting up falls in the fourth row and keeps its kelvin until a fixture says otherwise; resolving it to
anything else would strip colour from every room until the next rebuild.

A lamp reading `unavailable` or `unknown` with no `supported_color_modes` turns every "no" in the room into
*not known*: kelvin stays, colour stays, and the room page keeps its dimming and colour controls. The live lamps
beside it cannot prove what it lacks, and the answer is held until the next rebuild, long after its power is
back. A silent lamp that still carries its modes, as Home Assistant restores from its registry, counts like any
other.

Row three is not a member of `ColorControl`. That enum's ordinals are pinned and an unknown member name is a
`FormatException` at start-up in an older engine, so "no colour" is `ResolvedArea.CommandsColour` instead — a
property the controller and the levels table both read. A brightness-only dimmer beside a real lamp changes
nothing: one fixture with colour puts the room in row one or two.

Detection settles `Auto` only. A stated `Kelvin` or `EqualChannels` is an owner overruling the fixtures, which
is needed in both directions because Home Assistant sometimes advertises a capability a fixture lacks.

---

## The web layer

### The engine decides; pages read snapshots

Rules live in the engine. A page that re-derives "would this room light?" is a second opinion nobody
reconciles. Where a page needs the answer it reads the snapshot, or calls the same predicate the engine calls.

There is **no Razor render-test harness** in this repository. The judgement lives in pure functions and the markup holds only their arrangement. Any behaviour question about a
page is answerable in the test project, not in the markup.

### Services have a lifetime; presentation has none

`Web/Services` holds the eleven types that are services in the container sense, each with a lifetime and a
dependency on the engine or on Home Assistant. `Web/Presentation` holds the view helpers: pure decisions about
how something is shown, with no state and nothing injected. The split is what keeps a view helper from quietly
acquiring an injected dependency.

Registration is layered the same way. `AdaptiveLighting.Hosting.AddLightingEngine` registers the configuration
path, the store, the engine host and the last-seen cache; `AddLightingWeb` calls it and then adds its own.
Registration order carries lifetime rules, so the order inside each call is not free to change.

**A naming trap.** The activity row record and the row component share the name `ActivityRow`, and the
component's namespace is in `_Imports.razor`. A file-level using beats the global one, so a razor file naming
the record has to keep the `Presentation.` qualifier; dropping it binds the bare name to the component.

### One component draws the all-settings panel

`AllSettingsPanel` takes a prepared input record — the folds, their settings and what each setting currently
reads — plus a set callback and a revert callback. It never takes the document, the store or the engine, so a
second design mounts it without deriving anything.

A page reads each setting's current value **through the control that draws it and no other**.
`RoomSettings.Shown` throws on a setting whose value is not a number, so a builder that read every value for
every row fails on the sun entity. Both page builders switch on the control kind for that reason.

### One owner per page question

Whether a room is lit is `AreaSnapshot.IsLit`. A room's snapshot is found with `AreaSnapshotCache.Find`, by area
id then name. The document a page only reads comes from `DocumentCache`, which parses once per write for the
whole circuit; an editor still loads its own copy. Whether Home Assistant is responding is
`HaCatalog.IsHomeAssistantResponding`: an area, a light-level sensor or a switch came back and no read threw. It
reads the registry, so pages take it when they load their lists, never per render. Activity rows are drawn by
`ActivityRow` on all three logs.

### The room page is a model plus markup

`RoomPageModel` holds the room page's document, its report subscription, its one-second clock, its write token
and every derivation; `Room.razor` holds layout, styling and the wiring of presses to the model. The model
takes a dispatcher rather than a component, so its timers marshal onto whatever thread the interface renders
on and a test can run the same work inline. It raises `Navigated` with an address instead of navigating, and
answers the save line's state as a meaning — settled, waiting, saved, refused — that the design paints. This
is the shape every page moves to, so one set of rules serves more than one design.

`Document`, `Area`, `Periods` and `Defaults` stay public on the model because `LevelsEditor`,
`SetupAgainPanel` and `AreaSentences.ForArea` still require them. Every mutation goes through a named model
method, so no markup assigns to the document.

### The house page is a view model and a markup tree

`HousePageModel` owns the document the page edits, the dirty comparison against a serialised snapshot, the
whole-document conflict check, the 3.5 s save confirmation and its clock, every sentence, and the section
model: which sections exist, their query aliases, and which one is open. `ConfigEditor.razor` and the four
`House*Section` components hold markup, styling and event wiring.

The model raises `Changed` after anything it owns moves, and the page turns that into a render. Without it an
edit made inside a section component would re-render only that component, and the save bar the page draws
would never appear. The model answers whether a section is active and never which class paints it.

### What redraws, and when

Each page model owns one per-second signal and publishes it; the design decides what listens. A page raises
its own redraw only when a value the parts outside the clock's reach would show differently has moved,
compared against a small record of exactly those values. Everything whose words are only honest while they
move — the countdown ring, the relative times, the timeline — sits inside a tick region that redraws itself on
the beat.

Measured over ten idle seconds on the room page: the page, the levels editor and its eight sliders went from
10, 10 and 80 renders to none, while the ring and the log card kept moving each second.

### A confirmation carries its own expiry

One type holds the words and the moment they stop being said, and it is read where it is drawn. Nothing clears
a confirmation on a timer of its own. The house page has no standing clock, so showing one starts a beat whose
first tick falls on the expiry and which stops when there is nothing transient left. The three durations are
3.5 seconds on the room and house pages and 6 on the dashboard, pinned by `PageConfirmationTests`.

### Which period is in force is one question, asked in one place

Five surfaces answer which period is in force. Three compute it for an instant, one reads it, and one draws a
stretch of them:

- `Room.razor`'s now badge and its levels table's highlighted row;
- `PeriodsEditor.razor`'s "active now" badge and its hover;
- `ModeService`'s mode cards;
- `RoomFacts`, which reads the snapshot's period name. That is the engine's own answer at report time, not a
  computation of its own;
- the dashboard's schedule band, which asks for the whole board window rather than a single instant.

The four that compute go through a calculator from `Schedule.CalculatorFor`, and that is the only place the web
layer builds one; the three answering for an instant go on through `Schedule.InForceNow`. A hand-rolled
`ResolveBoundaries` plus `ActiveIndex` does not know that a period waiting for movement is left out of the
table, and badges the morning from 06:30 in a house still running night levels. A band laying its own
boundaries out carries that fault twice: it draws a held period from its `Start`, and under
`PeriodAuthority.HomeAssistant` it draws the clock's schedule while the engine runs the dropdown's period.

**A shared factory rather than a value the engine publishes**, because `PeriodsEditor` renders `ConfigEditor`'s
unsaved draft. The badge has to follow the periods being edited, and a published answer could only ever
describe the saved ones. Only the movement rule comes from the engine, as a predicate, which means a draft that
renames a period carries a key the latch does not hold and that period is placed by the clock until the save.

**A null predicate is ordinary behaviour exactly**: every period on its own `Start`. That is what keeps each
call site free of an "engine unavailable" branch, and it is what `tools/uihost` runs on, which never attaches
an engine.

Provenance rides back in `PeriodInForce.Rule`, because the editor's hover has to say which rule decided.
`HeldBack` is the difference between `CircadianCalculator.ActivePeriodId`, which respects the hold, and
`ScheduledPeriodId`, which ignores it, so the web layer reads the movement rule off the engine's own two
answers instead of gaining a third.

### The schedule band is that same table, over a stretch

`CircadianCalculator.PeriodsAcross` answers with the periods in force between two instants, clipped to them.
Boundaries are placed per local day, from the day before the stretch through the day after, so a window opening
inside yesterday's last period and one reaching past midnight both come out whole; one day's sun times serve
them all. A period waiting for movement is absent, so the one before it holds the stretch its `Start` would have
taken. Under an override there are no boundaries at all: the named period holds the whole stretch, because that
is what the engine is running.

`BoardView.Band` turns those stretches into percentages of the board's width and decides nothing else.

### A room tile's graph: the recorder behind, the engine ahead

The past line is what the room's bulbs reported, read from Home Assistant's recorder with
`history/history_during_period` over the app's own NetDaemon connection (`IHomeAssistantRunner.CurrentConnection`).
Attributes are needed for brightness, and an attribute-only change is not "significant" to the recorder, so the
command asks for full rows. `RecordedLevels` is one singleton for every open dashboard: it asks at most every
5 minutes, the first time for the whole day in one call for all rooms, afterwards only from its last answer. A
room's level at an instant is the mean over its bulbs that answer, an off bulb counting 0; a stretch where none
answers is a gap.

The line ahead is `LightingEngineHost.PlanOf`, one step per period start for the next 6 hours, resolved by the
room's own `TargetResolver`: the room's and each light's own levels, the daylight curve at today's reading, the
sleep cap, every bulb's minimum, and the house mode each period start would write (`HouseAhead`, the same rule
as `PeriodTracker.OnPeriodEntered`). Blends are not drawn; each step starts at its boundary. Where a dropdown
picks the period nothing is drawn ahead, because no boundary can be known. The page never derives a level.

The graph is read after the dashboard's first draw and redrawn once a minute from the cache.

### The activity record renders per event, the engine publishes per area

One house-level change causes **every switched-on room** to publish its own snapshot. `ActivityView.Rows`
collapses that burst into one row belonging to no room; without it the record shows one identical row per
room, each attributed to a room that had not done it, degrading linearly with every room switched on.

The collapse rules:

- only a **consecutive** run collapses, never a scattered set;
- the whole sentence must match, so two different modes stay two rows;
- the run must fall inside `ActivityView.CollapseWindow`;
- a limited read finishes the run it is inside, so the last row's room count is a fact about the house rather
  than about the read budget.

"Speaks for the house" is narrower than the House chip. A scene hold and a room's own enablement switch are
per-room facts even when a house-wide action caused them.

The circadian tick republishes **every room every pass**, so a room dark from dusk to dawn reports hundreds of
times. Those repeats are never adjacent, because all rooms are re-checked in the same pass; a rule keyed on
adjacency would collapse nothing in any house with more than one room.

### Every report lands in exactly one category

`ActivityView.Categorise` returns one member, never a set. One is the floor and one is the ceiling, and each
bound is a visible fault:

- a report in **no** category is a row no combination of chips can bring back, so the page holds a line it can
  never show;
- a report in **two** survives either of them being switched off, which is a button that does not remove what
  it counts — and it makes the chip counts sum past the number of reports the page holds.

So the number beside a chip is exactly how many rows switching it off takes away, and the eight sum to the
page's own total. Categories follow the words the row shows rather than the report behind it, because that is
what a reader is switching off.

The dashboard summary reads the same categorisation and drops a turned-down movement the board's lanes already
mark, rather than spending a row of its budget saying in words what is drawn immediately above it.

### The mode an area found when it started is not a mode change

The house stream is seeded with a fabricated `HouseState.Initial`, so the first genuine publication always
looks like a transition. Read as `HouseModeChanged` it puts a **"Mode changed to Sover"** row in the record per
rebuild, from a select that has not moved since the previous evening — and `LightingEngineHost.Save` rebuilds
every controller, so two saves two minutes apart produce two of them, and a restart one per room whose lights
it adopted.

The opening publication therefore carries `TransitionReason.Startup`. The engine forgets nothing: the room is
still swept for an away-kind mode, an adopted room is still retargeted, and `ModeMonitor.AnnounceForcedMode` is
untouched. Only the label differs, and `IsWorthShowing` then drops the rows that have nothing under them.

**The opening state is composed and published before the first room starts**, and `_openingHouseState` is
armed from construction, so a room's first read off the stream is that state. Started the other way round, a
room read the placeholder — which says nobody is away and nothing is paused — and acted on it: a muzzled room
took charge of lights it found on and armed a countdown that ends in a command, an away house did the same,
and a snapshot saying so reached Home Assistant before the correction. `AdoptIfLit` refuses from any state but
`AutoVacant` for the same reason, since the house may already have put the room somewhere.

One consequence worth naming: `Startup` in `AreaState.Away` is the one start-up state where the engine acted,
and it gets its own headline; "took the room as it was" would deny the sweep.

An away-at-start-up row lands under Background alone rather than under Mode. That is the cost of not claiming a
mode change: the record says the house was already away, not that it just became so.

### A restart and a save are rows of their own

The record's other input is `AreaSnapshotCache.Record`, fed by the per-area `adaptive_lighting_area` event
round-tripping through Home Assistant. On that input alone a save is **invisible** in the timeline and a restart
is a scatter of start-up rows, most of which the sift drops — so the fact that explains a cluster of phantom mode
rows, that the engine restarted, is the one thing the record cannot say.

`LightingEngineHost` raises one `EngineNotice` per rebuild, in process, and `EngineNoticeRecorder` files it.
Raised where the engine actually came up, so a rebuild that ends faulted is in the log and the notification but
not in the record.

`ActivityEntry` carries **either** an `AreaSnapshot` or an `EngineNotice`, never a fabricated snapshot: a state, a
period and a darkness verdict would all have to be invented and the rest of the page reads them as facts about a
room. The consequences, each of which has a test:

- a notice belongs to no room, so it names none in the dropdown, and choosing a room filters it out;
- it is its own row and joins no run, in either direction, so it cannot be swallowed by a house-wide collapse or
  end one prematurely by joining it;
- it is `Background` alone, so the page opens without it;
- the board's lanes skip it, because a lane draws one room's history.

The notice stream is a `ReplaySubject` of one. The engine is started by the NetDaemon bootstrap and the web
host's recorder can subscribe after that; one is enough, because nothing but the engine's own start can precede a
browser being open.

### How refusal reports are thinned, and the one path that escapes it

On the ordinary path the engine publishes one "movement refused" report per **change of the refusing gate**,
not one per movement, so somebody pacing under an unchanged block is one report.

The suppressed-off path is the exception: it republishes on **every** movement, so a bedroom sensor re-firing
under a hand-set off produces dozens of reports minutes apart. That is why the board's mark de-duplication is
a **pixel-gap test** (about 3 px on a phone track) rather than a gate-keyed one.

`Sleep` refusals carry the house-mode option's own name (`AreaSnapshot.ActiveModeName`, from the effective option's
`Value`), so the row and the log read "Night mode" for an option the document calls Night, and "Night mode" for one
already called that. The pages read it from the event's `active_mode_name` field. The name is display only and
stays out of `HasSameMeaningAs`: renaming an option under an unchanged gate adds no row.

### Auto-on gate order, and which refusals are worth hoisting

The engine refuses auto-on in this order: kill switch, disabled, away, sleep, entity.

`Sleep` and `EntityOn` are judged **before** the darkness gate, so a sleeping house reports `Sleep` at noon as
readily as at midnight — hence the `IsDark is true` guard on anything reading it. They are also the only two
refusals that arise where the room would otherwise have lit; the three earlier ones are house-wide and would
otherwise be repeated once per room.

### Home Assistant's registry row count is not a lighting count

One live instance's `stue` reports **517** registry entities where Home Assistant's own
`area_entities('stue')` returns **164**. The gap is disabled rows, and neither number says anything about
lighting. Pickers label areas with the resolver's post-discovery, post-ghost-filter counts instead.

Discovery is cached because it is not cheap: each candidate costs a registry read and a state read, the area
picker needs a discovery for **every** area rather than the chosen one, and Blazor re-renders whole pages. An
uncached eleven-area house runs eleven full discoveries per keystroke in the editor. Only **successful**
discoveries are cached — a throw must never become a standing answer of "nothing here".

### DST

Every boundary is resolved **through the time zone**, never at the offset the instant asking happens to carry:
the day a boundary belongs to is taken through the zone, and its wall clock is placed on that day. The two
ambiguous hours a year resolve as standard time.

A boundary's *instant*, which is what the wake-up is armed at, resolves the same way: `ConvertTimeToUtc` for
the autumn hour that happens twice, and a walk to the first minute that exists for the spring-forward gap,
which swallows the wall clock a period may be written at. Both are asserted against a synthetic zone carrying
the European rule rather than a looked-up one, so they mean the same thing on a box with no tz database.

### Reachability

Every report the engine can publish must land in at least one `ActivityCategory`, or it is a row no
combination of filter chips can ever show. The mapping reads six inputs and is walked exhaustively.
`Background` is the only category that opens switched off.

### Reading a report from an older build

Absent fields deserialise as null and **null means "this report cannot say"**. It is never read as "nothing
was in the way" or "the room was bright". A row may not invent a refusal any more than it may invent a
promise.

### Sequence numbers count reports, not entries

`ActivityLog.Newest` counts every report ever recorded; the buffer forgets, the counter does not. That is what
lets a page compute "4 new reports" by subtraction and stay correct after eviction has started.

`Read()` returns the entries and the newest sequence **under one lock**. As two separately-locked calls, a
report landing in the gap is counted as shown while absent from the list shown, and stays invisible until
some later report arrives, which in a quiet house is hours.

### Provenance is read off null, never inferred by comparison

A room's override is stored as a nullable twin of the house default. `null` means inherit; anything else means
the room decided. Provenance must be read off that nullness and **never** derived by comparing the room's
value against the house's — a room that explicitly sets 10 min while the house also says 10 min has still made
a decision, and comparing values erases exactly the overrides set to pin a room against future house edits.
With no room at all (the House tab rendering its own defaults) the origin is `None`, not `Inherited`.

### A page writes the part of the document it owns, and nothing else

The file is one document, but it has more than one writer, and two of them are the engine's own: area
discovery fires 30 s after start, and `Reload` rewrites a pre-2.0 document in the current schema before the
engine is built. A page that reads the whole document once and later writes the whole document back sends
every other part of it as it stood at page load, so both of those writes are silently undone.

The room page therefore **re-reads the document at save time** and applies only its own area onto it
(`RoomWrite`), which is the shape `CommissioningBoard.Commit` uses. The settings editor keeps its
whole-document save: it edits a whole draft, and there is no smaller part of it to scope to.

A re-read alone is not enough. Between the read and the write somebody may have changed the very thing the
page is about, and applying the page's copy over that reverts it just as thoroughly. Each page therefore
takes a `ConfigStamp` when it loads and compares it against the file before writing.

**The room page's stamp covers one area, not the file.** A per-file stamp would be invalidated by every write
the engine makes to itself, and the first of those lands half a minute after a deploy — which is exactly when
somebody opens a room page to check the deploy went well. Scoped to the area, a conflict means *this room*
changed elsewhere, which is rare and genuinely unresolvable by the page. The settings editor's stamp is
per file, because its write is.

Two consequences:

- The room page does not reload after saving, so `RoomWrite` hands back a fresh token taken **from the file**,
  not from the object it was given. The write path normalises on the way out, so a token stamped off the
  caller's object would be stale the moment it was taken and every edit after the first would be refused.
- Retrying a conflicted save cannot clear it: the page's copy is still the old one. So the refusal names the
  room, and the page offers a reload where it otherwise offers a retry.

### The room switch writes on the press, and takes nothing else with it

A room that is switched on and then left waiting for a Save button resolves nothing and runs nothing, which
is not what the switch looks like it did. So `HousePageModel.ToggleEnabled` is the one edit on that page that
writes: it puts that room through `RoomWrite` on the press, and the engine rebuilds around it. `RoomPageModel`
already wrote on a timer and now commits at once instead, because the quiet window is there for a held
stepper and a switch is one press.

**It is scoped, so the rest of the draft is untouched.** `RoomWrite` sends one area slot, so a house name or a
period edited a moment earlier stays unsaved and still needs Save. The save line says which of the two
happened — a plain *Saved* when the page had nothing else pending, and *Room saved · rest not saved* when it
had. What it does take with it is any pending edit to **that same room**, since the whole `AreaConfig` object
goes; on the house page the only other per-room edit is adopting an area, and that case is excluded below.

**Three things make it safe to do on a press.** The write token is taken **before** the flip, so it still
describes the room as the file holds it and a conflict is still caught. The whole-document stamp is retaken
from the file afterwards, or the page's next full save would report a conflict against a write the page made
itself. And the clean baseline is only re-taken when the page matched the file to begin with: with other
edits pending the page stays dirty, which is the truth.

**Lamplight's room header carries only the way in.** With the switch taking effect on the press, an off room
needs one button and nothing else, so the header has *Activate adaptive lighting* and the On/Off pair lives
under "This room". The light pair there also drops its own name and ON/OFF word (`Pair.ShowStatus`), because
the card's large reading above it is the same fact in bigger type.

**A room with no slot on disk keeps the old behaviour.** No area id, or added or adopted since the last save:
`RoomWrite` appends where it finds no slot, and for an adopted room that writes the room a second time. Those
wait for Save, which is what the page already tells a newly added room to do. Switching a whole floor stays
batched too — it is a bulk edit, not a switch.

The room page's "Set up rooms again" is scoped to that room for the same reason. `AreaSetupService.Plan`
proposes every unconfigured area it finds, whatever scope it is given, so the plan is stripped of `NewAreas`
before the panel sees it — the warning a person reads then matches what confirming does. Adopting rooms
elsewhere in the house belongs to Configuration → Areas and to the first-run board.

**What a rebuild resets and keeps is one list, `SetupAgainEffects`**, shown in the confirmation dialog and in every
(i) beside a set-up-again button. Each line names the `AreaConfig` properties it stands for, and
`SetupAgainEffectsTests` fills every property, applies a rebuild and checks each against its line, so the list fails
a test when `AreaSetupService.Apply` starts or stops keeping something. Kept: the switch, `Levels`, `LightLevels`,
`Groups`; outside the room, lamp minimums, unticked rooms, periods and house settings. Everything else on the room
goes, the name included. Lamplight has no set-up-again action.

### Room level overrides: the read path and the write path ask different questions

`RoomLevels.Stated` skips rows that state nothing, because `CircadianCalculator.LevelsOf` skips them: a
hand-edited file with a cleared `Kveld` row above a real one at 8 % runs at 8 %.

`RoomLevels.Find` takes any row, empty included, so an edit reuses a cleared row instead of adding a second
row for the same period. `Edit` must try `Stated` **before** `Find`, or the edit lands on a row the page is
not showing, and that row then becomes the first non-empty one and silently takes over.

Empty rows are pruned after every edit rather than at save time, because anything reading `AreaConfig.Levels`
counts a leftover row as an override.

### The borrowing stop on a preset slider

The leftmost stop of `PresetSlider` states nothing and lets the surface above supply the number. Four signals
say so at once — a recessed hatched pocket at the left end of the rail, a hollow thumb, a graduation mark where
the real scale starts, and the readout in `--idle` naming the borrowed number in words — because any one of
them alone reads as the dimmest setting rather than as borrowing.

The mark is the zero of the real scale, not a decoration beside the control: it sits exactly where the thumb
docks on the first real stop, and the pocket runs from the rail's left end up to it. Dragging left from a
stated percentage therefore crosses the mark and lands in the pocket.

The pocket's readout is built from `DefaultValue`, the number the surface above supplies, never from `Value`: on a
stated row that is the row's own number, and the live readout named it as the default until the server answered.

Placing it needs the thumb's own width. A native range thumb's centre travels inset by half of it, so a
fraction of the ladder is not a fraction of the track: at sixteen stops, a 22 px thumb and a 243 px rail, a
seam drawn at 6.25 % of the track sits 9.6 px left of where the thumb lands on 0 %. `--psl-fill` and
`--psl-pocket` are therefore shipped as bare fractions and `app.css` applies the inset once, in `--psl-fill-x`
and `--psl-zero-x`.

`--idle` is reused instead of a colour being added. It is already the token for watching without commanding,
which is what borrowing is, and it is defined in every theme block — which is what the
colour-lives-in-several-places trap exists to prevent.

Two things kept the rail off the screen entirely until they were measured, and both are silent:

- **Only the last layer of a `background` may be a colour.** The pocket's recess was written as
  `var(--idle-bg) 0 0 / <size> no-repeat` in a middle layer, which makes the whole shorthand invalid, so the
  track fell back to transparent and neither the pocket nor the fill under it was ever drawn. It is a flat
  two-stop gradient now.
- **In `::-webkit-slider-runnable-track`, a percentage inside a `calc()` resolves against a zero-width box.**
  A bare `62.5%` stop works there; `calc(11px + 0.625 * (100% - 22px))` comes out as `-2.75px`, clamped to
  zero, so the accent fill disappeared. The geometry cannot avoid mixing a percentage with a pixel, so the
  visible rail is painted by `.psl-rail::before`, an ordinary element, and the track pseudo-elements carry only
  the height each engine needs to position its thumb against. One rule replaced four vendor-specific ones.

Neither shows in a computed style: `getComputedStyle(input, '::-webkit-slider-runnable-track')` reports
`background-image: none` whatever the rule says. Sampling pixels off a screenshot is what settles it.

The heading row is shown from **780 px** upward, and each rail's own label is hidden there because the heading
is saying it. Below that width the rows stack, and a heading row above stacked periods names nothing near the
control it heads, so every rail carries its label again.

A value the ladder does not carry is given a stop of its own, in sorted order, never the nearest one. That is
what stops opening a page rewriting a hand-edited document.

### The text ladder in a settings row

Five levels of words appear on a settings surface, and a row paints only two of them: the setting's **name**
and its **provenance** — where the value came from and the road back. The whole explanation lives behind the
ⓘ, so a column of rows reads as a list of settings rather than as prose with controls buried in it. Anything
a control says for itself — a checkbox's own label, an empty state, a placeholder — belongs to the control
and stays where it is. Both the room page and the House tab draw all five from one stylesheet; a page styling
its own rows teaches two models of one thing.

**The trap is that `.srow-control` must be allowed to shrink.** It is `flex: 0 0 auto` so an ordinary widget
keeps its natural width beside the label, and a control that wants a line of its own then breaks out through
the card's edge instead of wrapping. Measured at a 390 px viewport with two blockers listed, the page's
scroll width was **1239** — `.chips` inside an unconstrained parent lays out at `max-content` and never wraps.
An entity list is the case that has to go further and take the card's full width: it is a block, not a widget
beside a label, and squeezed into what is left it wraps to one chip per line.

### Two designs, one process, split by listening port

Lamplight is its own library, served on its own port beside the first design and in the same process. It is
off unless `AdaptiveLighting:LamplightPort` names a port: absent, empty or 0 means no second listener, no
routing rule and no Lamplight endpoints, so a house that has not chosen a port runs as before.
`Without_A_Lamplight_Port_Only_The_First_Design_Listens` holds that, and goes red with two bound addresses when
the setting is present.

- **One process, never two.** Two would run two engines against the same lights, two writers to one document
  with no shared lock, two activity records overwriting one file, and two key rings under one cookie name. In
  one process both sites read the same snapshots, save through the one write path and share the key ring.
- **Two roots, two route tables.** Each design's root component routes pages from its own library only. Both
  claim "/", which in one route table fails every request with `AmbiguousMatchException`.
  `LamplightSite.MapLamplight` tags Lamplight's endpoints with its port and the first design's with every port
  but that one, and a matcher policy drops a candidate whose tag does not fit the connection. Untagged
  endpoints, the static assets, answer on both ports. A page from one design asked on the other's port is not
  found: measured, `/activity` is 200 on the first design's port and 404 on Lamplight's.
- **Routing is by the port the connection arrived on, never the Host header.** The add-on can map an outside
  port onto a different inside one. A split on the address the browser used then answers nothing on that
  site; the listening-port split serves the right design either way.
- **The live connection needs nothing per port.** The browser opens it back to the port that served the page.
  Measured: the negotiate handshake answers on both ports, and neither page raises a console error.
- **The two ports must differ.** The same number for both is refused at start with a message naming both
  settings.
- **Browser storage is per port; cookies are not.** Each site stores its own theme choice in the browser, and
  the two never share it.
- Lamplight constructs the existing page models unchanged. `InvariantNumber` and `AssetToken` are public so it
  uses them instead of carrying copies.

### Embedding the pages in a Home Assistant dashboard

Two response headers refuse a frame, and **neither is set anywhere in this repository**. Both come from the
framework, measured off a running host rather than read out of the source:

| Header | Value | Written by |
|---|---|---|
| `Content-Security-Policy` | `frame-ancestors 'self'` | Blazor's interactive server endpoint, from `ServerComponentsEndpointOptions.ContentSecurityFrameAncestorsPolicy`, whose default is `'self'` |
| `X-Frame-Options` | `SAMEORIGIN` | ASP.NET Core antiforgery, from `AntiforgeryOptions.SuppressXFrameOptionsHeader`, whose default sends it |

They appear on the component responses only. A static asset and a 404 carry neither. Home Assistant answers on
its own port, so it is a different origin and an iframe card renders blank.

`Global.EmbedFrom` is the list of addresses allowed to frame these pages, empty by default.
`FrameEmbedding.UseLightingFrameEmbedding` registers one `OnStarting` callback per request and, **only** when
the list holds at least one readable address, rewrites the policy to `frame-ancestors 'self'` plus each address
and removes `X-Frame-Options`. Empty, it touches nothing: the header set is byte-identical to a build without
the middleware, which is measured by diffing the whole response.

Why each piece is the way it is:

- **`OnStarting`, not plain middleware.** Both headers are written while the endpoint runs, after any
  middleware has passed the request on. The callback fires when the response starts, which is the only point
  at which the framework's values are there to replace.
- **`X-Frame-Options` is removed, not relaxed.** It carries one source and cannot name a cross-origin one, so a
  browser that reads it refuses the frame however permissive the policy beside it is.
- **A start-up option would not do.** Both framework levers are set once at start, and this list is edited in
  a running house. A document saved at 21:00 takes effect on the next request.
- **One call covers both designs.** It is installed in `UseAdaptiveLighting` before the endpoints, and the
  pipeline is per process, not per port.
- **The addresses are read once, by `EmbedOrigin`.** Validation and the header both call it, so the settings
  page cannot warn about something the header accepts, or the reverse. An entry has to be an absolute address
  with an `http`/`https` scheme and a host; anything after the port is dropped, because a frame's parent is
  matched by origin. A default port collapses, so `https://ha.example:443` is stored and sent as
  `https://ha.example`. An entry that does not read as an address is warned about and left out, never refused:
  a typo here would otherwise block the page that fixes it.

Two facts about what this does and does not buy:

- **It works on the home network.** A dashboard reached over `https` from outside will not frame a page served
  over `http`; the browser refuses the mixed content before any of this is consulted.
- **It adds no protection and removes none.** These pages have no login. Framing them exposes nothing that
  reaching them directly did not.

### Serving Lamplight behind Home Assistant's ingress

Ingress is how Home Assistant puts an add-on's own pages in its sidebar. It proxies them under a path that is
minted per installation, `/api/hassio_ingress/<token>`, and **strips that path before the request reaches the
add-on**. So routing is untouched: the app is matched exactly as if it sat at the root of its own address, and
`UsePathBase` is the wrong tool — it would strip a prefix that has already gone.

What does move is what the browser resolves relative links against. Every stylesheet, font, page link and the
Blazor circuit's own `_blazor` address is written relative in Lamplight, so with `<base href="/">` they all
resolve into Home Assistant's own root and nothing loads.

- **The header is `X-Ingress-Path`, and Home Assistant Core sends it, not the Supervisor.**
  `homeassistant/components/hassio/ingress.py` sets it to `/api/hassio_ingress/<token>`, **with no trailing
  slash**. The Supervisor's own proxy adds `X-Remote-User-*` and `X-Forwarded-For` and nothing about the path,
  so looking there alone finds nothing. The developer documentation, "Presenting your add-on", names the same
  header.
- **`IngressBasePath` turns that value into the page's base address**, adding the trailing slash the header
  omits. Without it the last segment of the prefix is dropped from every relative link on the page.
- **A value outside a narrow shape is treated as absent, never as an error.** It reaches the app from the
  browser's side of a proxy and these pages have no login, so it has to start with a single `/`, hold nothing
  but ASCII letters, digits, `-`, `_`, `.`, `~` and `/`, contain no `//` and no `..` segment, and be at most
  256 characters. Anything else renders `/`, which is what the page did before ingress existed. Failing the
  page instead would hand a caller a way to break the UI with one header.
- **The value is read per request**, as a cascading `HttpContext` in `LamplightApp.razor`. The prefix differs
  per installation and changes when the token is reissued; nothing is configured and nothing is cached. A
  Blazor Server circuit takes its base address from the page that opened it, so the circuit follows.
- **A rooted link defeats all of this.** `<a href="/">` leaves the site for Home Assistant's own root whatever
  the base says. Lamplight writes the dashboard link as `href=""`, which resolves to the base.

**This is one half of the work.** The other half — the Home Assistant add-on that declares `ingress: true` and
puts Lamplight in the sidebar — lives outside this repository. Nothing here depends on it: without the header
the served page is byte-identical to what it was, bar `<base href="/">` now rendering as `<base href="/" />`.

**Today's design is not covered.** `AdaptiveLighting.Web` still declares a fixed `<base href="/">` and links
its dashboard with a rooted `href="/"`, so it is not ingress-ready.

### The shared controls' stylesheet

The leaf controls and charts both designs use (steppers, number boxes, preset sliders, the pickers, the levels
and per-light levels tables, the period and house-mode option editors, the start editor, the daylight and lux
charts, sentences and tokens, icons, info popovers, the switch-on note, the period-select panel) are drawn by
`controls.css` in `AdaptiveLighting.Web`. Both roots link it with the same `?v=` token. It holds 262 rules; the
page chrome and the generic element rules (buttons, inputs, selects, chips, badges, notices, panels) stay in each
design's own stylesheet, so a design styles those itself before a control looks finished in it.

- **It reads 42 design tokens, and both designs define every one.** Lamplight's name where Lamplight has one;
  otherwise the first design's name, which Lamplight defines natively in its block B. `app.css` defines 16 of
  the names once, on `:root`, as aliases of its own tokens: `--ink` of `--text`, `--ink-2` of `--muted`,
  `--surface` and `--surface-2` of the panels, `--inset` of `--chip`, `--line-soft` of `--grid`, `--off` and
  `--off-bg` of the idle pair, `--auto` of `--machine`, `--shadow-pop` of `--shadow-float`, `--font-body` of
  `--font-sans`, `--font-num` of `--mono`, `--t-xs`, `--t-sm` and `--t-md` of the text sizes, `--r` of
  `--radius-panel`. `--text-base` and `--radius` read the same values as `--text-md` and `--radius-panel`, and
  map to the same names.
- **An alias resolves on `:root`.** All five of the first design's colour blocks are on `:root`, so every theme
  reaches the controls. A token redefined on an element below `:root` would not reach a control through its
  alias; the control would keep the root value.
- **Link order carries the cascade.** The first design links `app.css` and then `controls.css`: the moved rules
  followed the generic rules they override, and a tie on specificity goes to the later file. Lamplight links
  `controls.css` first, so its own rules win a tie with a control's.
- **A few rules sit on the other side of the line to keep their order.** `.start-editor
  .start-minutes` is dead in the first design (the later `.cell.num` width wins; measured 112 px, not the
  4.5 rem it asks for), and after `app.css` it would win and shrink the box to 72 px. The period and house-mode
  fold shell stays in the unified fold block it shares with the settings group folds. `.tok-text`, the
  commissioning name box, is also a `.tok` and moved with it to keep following it; `.ic-head`
  moved with `.ic` for the same reason.
- **`[hidden] { display: none !important; }` is in both files.** The preset slider's readouts rely on it, and
  Lamplight has no copy of its own.
- **Verified by rendering, not by reading.** The UI host served the new pair and, in a second browser context at
  the same moment, the old `app.css` alone. Every standard computed property of every element and pseudo-element
  was compared, and the full-page screenshots byte for byte: 110 page states across both widths and five theme
  states, all identical. A split that breaks one of the orders above shows here (the icon 17 px against 18 px,
  the minutes box 112 px against 72 px); reading the stylesheet does not show it. The pages reachable in the
  host exercise 150 of the 262 rules: the lux curve, steppers, number boxes and token popovers render only on a
  real room page.
- The eight tokens block B held as Warm charcoal placeholders (`--now`, `--lane`, the two `--kelvin-*` and the
  four `--daylight-*`) moved into block T once the themes step gave each theme its own.

### Six themes, painted before first render

`LamplightThemes` lists seven entries: `System` first, then the four dark themes, then the two light ones.
`lamplight.css` block T carries one rule per theme, `:root[data-theme="<id>"]`, each setting every token the
stylesheet reads — surfaces, text, accent, state colours, the lamp ramp, shape and the whole type scale — so
no rule depends on another's cascade order. Warm charcoal's selector also matches the bare `:root`, so a page
whose script did not run paints Warm charcoal rather than falling through to nothing.

- **Isolation is doubled, not single.** Lamplight stores its choice under `lamplight-theme`, never today's
  design's `adaptive-lighting-theme`, and the two designs run on different ports — a different origin for
  `localStorage` regardless of key names. Measured: setting a theme on Lamplight's port leaves both keys
  absent on the first design's port, and the reverse.
- **`lamplight-theme.js` always writes `data-theme`, never leaves it unset.** An id in the allow-list wins;
  otherwise the device's `prefers-color-scheme: light` match decides between `data-light` and `data-dark`
  (rendered onto the script tag from `LamplightThemes.LightDefault`/`DarkDefault`), so a browser with nothing
  stored, or a stored id this build no longer ships, always gets a real palette instead of the unstyled
  `:root`. Measured with a cleared store: a dark-emulated load resolves `warm-charcoal`, a light-emulated one
  `paper`, and a stored `daylight` (never shipped) resolves `warm-charcoal` on a dark-emulated device.
- **"Follow the device" is an absence, not a value.** `apply("system")` removes the stored key rather than
  writing the literal string, so the fallback rule in `paint()` stays the only place that resolves a device
  default.
- **The media-query listener repaints without a reload.** With nothing stored, switching the emulated
  `prefers-color-scheme` from dark to light while the page stays open moves `data-theme` from `warm-charcoal`
  to `paper` on the same load, because the listener only fires the repaint while `read()` finds nothing
  stored — a chosen theme never moves under a person who did not ask it to.

### Shutdown order: the snapshot cache stops before Kestrel

The host stops hosted services in reverse registration order, and `GenericWebHostService` is registered by
`WebApplication.CreateBuilder` before `AddLightingWeb`. So `AreaSnapshotCache` stops **first**, while Kestrel
is still serving pages.

Live pages subscribe to `AreaSnapshotCache.Changes` in `OnInitialized`, and `Subject<T>.Subscribe` on a
disposed subject throws `ObjectDisposedException`, which `SubscribeSafe` does not catch — it guards the
handler, not the subscription. The subject is therefore never disposed; dropping the subscription is what
actually stops snapshots arriving.

Separately: the cache holds one DI scope for the process lifetime, and NetDaemon's scoped `IHaContext` is
`IAsyncDisposable` only, so a synchronous scope dispose throws, surfacing as "Failed to start host".
Teardown also runs twice in a normal shutdown, once when the host stops the service and once when the
container disposes the singleton.

### Numbers in markup must be invariant

Under `nb-NO` a `double` renders `62,5`, and an HTML attribute given that renders an **empty** field. A half
written as "0,5" parses back as five. Every number reaching an attribute goes through an invariant conversion
first, and without group separators.

### Blazor: an exception in the wrong place kills the circuit

An exception out of `OnAfterRenderAsync` or an event handler is an unhandled circuit exception, and Blazor
tears the circuit down: the page dies, not the operation. Two places make that catastrophic rather than
annoying — `ThemePicker` sits in the layout, so it would be every page, and `CommissioningBoard` is the one
surface a brand-new install lands on.

The three ordinary interop failures worth surviving are `JSDisconnectedException` (circuit gone),
`OperationCanceledException` (browser never answered) and `JSException` (script missing).
`InvalidOperationException` is what every Home Assistant read in this project treats as "not answering".

`Math.Clamp` throws when min exceeds max, which is reachable from a saveable document:
`{ StartLux: 120000, FullLux: 200000 }` passes the validator, and the derived floor then exceeds the axis
ceiling. On that curve the **ceiling yields and the floor never does** — lowering the floor instead would
silently rewrite `FullLux` below the start anchor and make every later save fail.

### Blazor: notify the parent outside the catch

`CommissioningBoard.Commit` sets a `written` flag inside the try and acts on it afterwards. Invoking the
parent callback inside the try reports a throw from the parent's own re-read as "nothing was written" over a
file that has just been written correctly, inviting a second press.

### Blazor: a control cannot nest inside a control

A row containing a switch cannot be a `<button>`. It is a `div` with `role="button"`, a `tabindex` and an
Enter/Space handler. The explicit `aria-label` is required, because a `role=button` otherwise takes its
accessible name from the whole row's content.

Relatedly: a click on any descendant of a `<label>` is forwarded by the browser to the first labelable
element inside it. `InfoPopover`'s scrim needs `@onclick:preventDefault`, or the scrim closes the panel and
the forwarded click reopens it in the same gesture.

The scrim is not the whole of it. Where a `<label>` wraps both a checkbox and an `InfoPopover`, the
forwarding target is the checkbox, so reading the panel toggles the setting behind it. **A label wraps its
own control and its own words; an (i) is the label's sibling.** `.housemode-check` is that inner label, and
inherits size, weight and colour from the `.housemode-field-label` span it sits in.

### Blazor: other traps

- A loop variable captured by a handler must be copied per iteration, or every row binds to the last value.
- Razor reserves `<text>` as a control-flow transition, so an SVG `<text>` element cannot be written inline;
  those charts compose markup strings instead.
- `step="any"` on a numeric input, or the browser marks a legal `62.5` invalid.
- Not `@bind` on a field that saves: every keystroke would schedule a write.
- An uncontrolled `<details>` (no `open` attribute) so Blazor's diff never fights a fold a human toggled.
- `OrderBy` rather than `List.Sort` where ranks tie: a stable sort stops an unrelated edit rebinding an
  in-progress edit to a different row.
- The icon sprite is hosted exactly once; `<use>` resolves to whichever matching id the browser saw first. It
  is inline symbols rather than a sprite file because a cross-document `<use href="sprite.svg#id">` is refused
  by the strict CSP with no console message, and an `<img src>` would isolate the glyph from the cascade so
  `currentColor` and `var(--icon-accent)` both stop working.

### Locale and time zone

A test runs in the time zone and locale of whichever machine runs it, UTC on one and Europe/Oslo on another.
Anything rendering a wall clock goes through `ToLocalTime()`, so a test asserting a literal clock string passes
on one machine and fails on the next. Assert shape, or compare against the same projection.

### A Start is a wall clock; `IScheduler.Now` is not

`IScheduler.Now` is a `DateTimeOffset` at **+00:00**, so `now.TimeOfDay` is UTC and `now.Date` is the UTC day.
Every `Start` in the document is a household wall clock. Compared directly at a +02:00 offset, a `Natt`
period written 22:30 begins at 00:32 local, and a person walking through at midnight gets the evening period's
70 % instead of the night's 5 %. The offset follows DST, so it cannot be dialled out of the document.

`WallClock.TimeIn` / `DayIn` are the only two readings, and `CircadianCalculator` and `ModeMonitor` both take a
`TimeZoneInfo` defaulting to `TimeZoneInfo.Local` — the same shape `BoardView` uses. **The two must carry the
same zone**, or a period's mode switch is filed against a different day from the one the table placed it on.

The web layer converts: `ActivityView` and `BoardView` go through `ToLocalTime()`. That asymmetry is why the
pages can look right while the lights do not.

**Tests must name the zone.** A test whose instants are built at `+00:00` passes on a UTC machine whatever the engine
does unless it passes `TimeZoneInfo.Utc` explicitly. The conversion itself is asserted against a fixed
`+02:00` custom zone, so it means the same thing on a box with no tz database. A regression test here that does
not name a zone proves nothing.

---

## Running the tests

**The build server runs no tests.** After a change, run the tests covering it, or the core set. Run the full
suite on request, or when something is wrong.

| Set | Command |
|---|---|
| Core | `dotnet test AdaptiveLighting.slnx --settings tests/core.runsettings` |
| Full | `dotnet test AdaptiveLighting.slnx` |

### The core set is chosen by hand

About a tenth of the suite: **258 cases of 2115** (2026-09-18). A test earns a place when its
failure would reach a person in a house, or when it guards a stored value that must never change: the auto-on
gates, away and the house mode, vacancy and the warning dim, override detection, the sleep clamp, loading,
validating and round-tripping the document (raw brightness bytes, retired keys, readable ids), and what a
configuration sends to the lights. Tests of wording, layout or appearance stay in the full suite only.

The filter lives in `tests/core.runsettings`, never in attributes on the tests, so changing the set touches no
test file.

### Keeping the list true

A whole class is named with `~` and a trailing dot, so a test added to it or renamed inside it stays in. Every
other entry is an exact name, and **a filter never fails on a name that matches nothing**: a renamed or moved
test silently leaves the core set. An entry names the class the method is declared in, which is not always the
file's name; `AreaControllerTests` is declared across one partial file per section.

After renaming a test, list what the set selects and check each entry still appears. A data-driven test lists
once per case.

`dotnet test AdaptiveLighting.slnx --settings tests/core.runsettings --list-tests`

### Shared test setup

The fakes live in the non-packable project `tests/AdaptiveLighting.TestFakes`, which `tools/uihost` references
instead of the test project. `tests/AdaptiveLighting.Tests/GlobalUsings.cs` brings them into every test file, so
a new test file needs no `using` for them.

The fake light actuator only records a command unless `FakeLightActuator.EchoInto` is called, after which
each command also comes back through the fake context as a state change before `Apply` returns, carrying the
app's user as Home Assistant's echo would. That is what makes a command sent ahead of its expectation visible
to a test; a test that arranges light states by hand leaves it off.

Area tests build a started controller through `tests/AdaptiveLighting.Tests/Common/AreaTestBuilder.cs`. Its
defaults are the ones the state-machine tests rely on: 2026-01-15 20:00 UTC, inside "evening"; motion off, light
off, lux 5; vacancy 600 s, dim warning 30 s, a fixed override hold of 120 min; the house published as home
before the area starts. A test that needs another value sets it on the builder. Changing a default moves every
test that does not set it: changing the lux reading to 5000 turned tests in four files red.

---

## Last-seen tracking

### Detecting a Home Assistant restart from the shape of the population

Home Assistant resets `last_updated` and `last_changed` on **every** restart: each entity is restored and
re-announced, so every timestamp in the house collapses to one instant. Measured on the live house 2.3 hours
after a restart, the oldest timestamp among 51 motion sensors was 2.3 hours.

The restart is therefore detected by the shape of the whole population rather than by asking: when all sample
timestamps fit inside `CollapseWindow` and the population is at least `MinimumPopulation`, the oldest
timestamp is taken as the restart moment. That needs no cooperation from Home Assistant and survives the
socket being down while it happened — which it always is. `homeassistant_start` is a second opinion, not the
mechanism.

The collapse must be read as a **transition, not a state**: a handful of chatty sensors satisfy it
permanently. For `StartupGrace` after a detected restart nothing advances, so every entity keeps the record it
had.

The tracker **samples rather than subscribes**. Home Assistant retains `last_updated` until it restarts, so a
census a minute misses nothing. A subscription would be strictly worse: the restore burst arrives *before*
anything could work out that a restart happened, so an event-driven design advances every record first and
then needs a rollback. The census reaches its verdict from the same sample it applies it to.

An empty house is a connection problem. Never conclude a restart or an eviction from it.

### Cache keys reach the file system, so the token must be injective

A bucket key can be a device class, which is open-ended data from Home Assistant. The file token is built from
an allow-list of `a-z`, `0-9`, `_`. Dropping alone would collide — `a/b` and `a\b` both give `ab` — so any key
altered by dropping, or truncated at 48 characters, gets an 8-hex SHA-256 fingerprint appended after a `-`.

`-` is excluded from the allow-list precisely so the mapping stays injective: a token containing `-` is always
fingerprinted, one without is always the key verbatim. The hash is SHA-256 and not `string.GetHashCode`,
because the runtime's string hash is randomised per process and this lands in a **file name**. Case folding is
load-bearing on a case-insensitive file system.

Curated bucket names are reserved. A `binary_sensor` may legitimately declare `device_class: light` — it
detects light, it is not a lamp — so it files as `binary_sensor_light` and the curated files keep holding only
what they held before.

### Where the cache lives

Cache files sit in the **configuration document's** directory and take their stem from it, so `b1.yaml` gives
`b1.last-seen.motion.json`. That directory is the only path on a Home Assistant box that survives a redeploy;
the deploy folder is wiped and re-copied every time. `AddEntityLastSeen` must therefore be registered after
`LightingConfigStore`.

### `last_reported` is invisible to this build

Since Home Assistant 2024.8, a report of a byte-identical value with byte-identical attributes moves only
`last_reported`. NetDaemon 26.21's `EntityState` does not expose that field, so such a report cannot be seen
at all. When NetDaemon surfaces it, reading it in preference to `last_updated` is the whole fix.

---

## The durable log

The add-on log lives in Supervisor's ring buffer, and a restart overwrites part of it, so a midnight incident
can be gone before anyone reads it. `UseIsoTimestampLogging()` therefore writes a second copy of every line
into `log/` beside the configuration document, which is the only directory on a Home Assistant box that
survives a deploy. A host whose `AdaptiveLighting:ConfigPath` names nothing on this machine gets the console
alone, which is what a development box wants.

### The sink hangs off the ISO logging call, and cannot be its own

`UseSerilog` **replaces** the logger. A second call adds nothing and destroys the first, so the durable sink
attaches inside the one `UseSerilog` that `UseIsoTimestampLogging` already makes. That is the same ordering
constraint the console template has, for the same reason, and it is why neither is a flag on
`AddAdaptiveLighting`.

### Retention is bounded twice, and both bounds are stated

Files roll **daily** and carry their date, `b1-20260903.log`, so a reader asking what happened on a named
night opens that night's file. Two bounds hold the directory down and neither is derived from the other:
`DurableLogFile.RetainedFileTime` is **14 days**, which is what a reader gets in the ordinary case, and
`RetainedFileCount` is **15** files of `MaxFileBytes` **4 MiB**, which is the hard ceiling at **60 MiB**.

A single byte ceiling cannot promise a fortnight and a single time limit cannot promise a ceiling, which is
why both are set. At the measured **111 kB an hour** a fortnight is about **37 MB**, comfortably inside 60 MiB
and comfortably outside the 20 MiB the previous pair of files allowed — a 20 MiB ceiling and time-bounded
retention cannot both hold, and the fortnight is the one worth keeping. A day that logs unusually hard rolls
within itself at 4 MiB and spends more of the file count, which is the ceiling doing its job.

A line is capped at 4096 characters of its own, which keeps one event from approaching a file's cap.

The sink **holds the handle** rather than appending and closing per line. Closing per line was the safer-
looking choice and bought nothing measurable: 50 of 50 lines survive a hard kill with the handle held, so the
tail immediately before a crash — the part this exists to read — is there either way.

File names carry a date, and the previous build's did not. `b1.log` and `b1.1.log` therefore match no
retention rule and would sit in `/config` for ever, so they are removed at the first start on a build that
names files this way.

### A secret is kept out by construction, not by redaction at call sites

Three properties, together:

**The rendered message is never taken.** `LogEvent.RenderMessage` hands back the interpolated string with the
secret already in it, and redacting after that is a text search for a thing that is already present.
`DurableLogFormatter` walks `MessageTemplate.Tokens` instead, so the literal halves of the template and the
runtime values stay separate and every value can be filtered before it is joined to anything.

**There is no free-text way in.** The formatter is an `ITextFormatter` and takes a `LogEvent`, and the file
`DurableLogFile` opens is written through nothing else. No call site has an `Append(string)` to reach for, so
there is no call site that could forget.

Serilog's own failures go through `LogFailureReport`, which holds back a repeat of the same message rather
than writing one line per lost event: a sink that cannot write is a fault worth seeing once, and a fault
that reports itself per event is how a full disk becomes an unreadable console.

**One filter, two tests.** `LoggedValue` drops a property whose *name* reads as a credential — `token`,
`password`, `passwd`, `pwd`, `secret`, `credential`, `api_key`, `connectionstring` — whole, including anything
nested underneath it. It then replaces a *value* that reads as one in place: a JWT (a Home Assistant
long-lived token always starts `eyJ`), a `password=` or `password:` pair, a URL's user info
(`smb://user:pass@nas`), or a long opaque run. The template's own literal text goes through the same filter,
because `ILogger.Log(someString)` compiles and then the template is runtime data too, as does an exception's
`ToString()`.

The opaque-run test wants 32 characters, mixed case and a digit, over an alphabet that omits `/`, `\`, `:` and
`.`. That is what lets a path through: an absolute Windows path is long, mixed case and full of digits, and
redacting one would gut the log to guard against nothing. Home Assistant entity ids are lower case, so they
fail the mixed-case test and survive whole. The known cost is a classic-base64 secret containing a slash,
which splits into pieces that may each fall under the length; base64url, which is what tokens actually use,
does not.

Non-string scalars skip the filter and are written through `IFormattable` against the invariant culture, so a
decimal comma or a local date order never reaches the file either.

### Timestamps carry the date, and so do the tests

`2026-08-05 00:03:12.000+02:00`, invariant, the event's own offset, one physical line per event with control
characters flattened to spaces. A value carrying a newline therefore cannot forge a second entry. The machine
running a test can be in any time zone, so the tests assert the *shape* of the timestamp, or compare against the
same projection of a fixed `DateTimeOffset` — never a wall clock.

### The log level moves at run time

`UseIsoTimestampLogging` builds the logger on a Serilog `LoggingLevelSwitch`, created once for the process at
the `minimumLevel` it is given; the `Microsoft` override stays at Warning. `Global.LogLevel` moves that switch:
`Debug`, `Information` or `Warning`, ignoring case. Unset puts back the level the host started with. Any other
word is a validation warning and changes nothing, because an unrecognised word must never stop a house starting.

The engine never sees Serilog. `LightingEngineHost` talks to `ILogLevelControl`, applied after the first load and
after every save. `AddAdaptiveLighting()` registers the Serilog one, which is supported only once
`UseIsoTimestampLogging` has adopted its switch; every other host gets `NoLogLevelControl`, keeps its own
logging untouched, and both pages show the row as *set by the host*.

### The light command log

With `Global.CommandLog` on, every command the engine puts on a light is written to
`log/commands/<area>/<light>.log` beside the document. `<area>` is the Home Assistant area id; a room configured
without one uses its own id, so renaming it keeps its folder. `<light>` is the entity id. Both are
lower-cased, with anything outside `a-z 0-9 . _ -` written as `_`. A new file starts with one `# ` line naming
the room. A room's scenes go to `_scene.log` in its folder; a house-mode scene, which no room owns, to
`_house/_scene.log`.

One line per command:

    2026-01-15T20:00:00.000+01:00 reason=Motion state=AutoActive action=turn_on brightness_pct=70 color_temp_kelvin=2700 transition=2 outcome=sent
    2026-01-15T20:05:00.000+01:00 reason=CircadianTick state=AutoActive action=turn_on brightness_pct=70 color_temp_kelvin=2700 transition=2 outcome=not-sent-already-matches

**The seam is the actuator.** `ILightActuator.Apply` reports whether a call went out and the data it carried, so
a sent line records what Home Assistant was actually asked; a not-sent line records the command the engine
worked out. The not-sent outcome is logged on purpose: a computed command that never reached the light is what
this log exists to show. A call that throws, as NetDaemon's does while the connection to Home Assistant is down,
is written as `outcome=failed exception=<type name>` with the command the engine worked out, and the exception is
thrown on unchanged. The area wraps its actuator where its fan-out is built, and reads the reason and state
through a delegate. Every send path in `AreaController` goes through `SendFor`, which sets the reason for the
duration of the send; a line reading `reason=unknown` is a path that skipped it.

The writer takes one lock, appends and closes per line, UTF-8 without a BOM. An I/O failure is logged once per
engine build through the ordinary logger and swallowed: the log must never reach the lighting path, which runs
inside the area's lock. Nothing is created while the switch is off, and switching it off deletes nothing.

**No rotation.** The measured volume on a live house is well under 100 lines per room per day, so a file grows
by a few kilobytes a day. The durable log's retention matches its own file names only and never touches
`commands/`.

---

## Dark theme contrast

Contrast tokens are not the thing to measure: text on background is 15.05:1 and muted 9.41:1, both far above
AA, while the theme still reads as flat. Two separate faults sit underneath.

**Surfaces must separate.** `--panel` against `--bg` at **1.08:1** makes a card and the page it sits on
effectively the same colour, so nothing on the screen has edges. Light and 0z0 do not have this; it is
specific to Dark.

**`--muted` carries most of the interface.** The nav, the section labels, the info icons and every secondary
sentence are `--muted`, not `--text`. At 8.69:1 on a panel it passes every guideline and still looks washed out
against a near-black page, because low-saturation olive-grey on olive-black is a small *hue* step however large
the luminance step is.

Walking the rendered DOM rather than the tokens is what finds it: 120 live text nodes, their effective colour
after inherited `opacity`, against the real painted background behind each one.

| | before | after |
|---|---|---|
| panel against page | 1.08 | **1.27** |
| `--muted` on a panel | 8.69 | **10.12** |
| `--muted` on the page | 9.41 | **12.82** |
| median of 120 live text nodes | 8.69 | **10.12** |
| nodes below AA | 0 | 0 |

**Lifting the panels costs text contrast, so `--muted` moves with them.** Panel `#1c1e16` → `#22261b`
alone drops muted-on-panel from 8.69 to 7.96 — the wrong direction, and most text sits on panels. The two
changes are one change.

**Two things that look like faults and are not.** The disabled ↑/↓ period-reorder buttons measure 3.76:1 at
`opacity: 0.45`; WCAG exempts disabled controls, and dimming them is what says they are disabled. The active
nav item measures 6.86:1 because it is the amber accent, which is above AA.

**The dark palette is written twice.** The stylesheet is dark-first: the bare `:root` *is* the dark theme and
is what "follow the system" resolves to on a dark device, which is the default for anyone who never opens the
theme picker. `:root[data-theme="dark"]` is only the explicit escape hatch. Changing the second alone ships a
build where picking *Dark* by hand looks new and the default still looks old. **Serving `app.css` off the box
and searching it for the tokens meant to be gone is the check**; the `@media (prefers-color-scheme: light)`
block is the third place a surface colour lives.

---

## Chart labels are sized against the chart, not the window

Both hand-built SVG charts are drawn at a fixed viewBox and stretched to `width: 100%` — the daylight chart
730 units wide, the lux curve 620. Everything inside scales with that, type included, so a `font-size` written
in the stylesheet is a *user unit* and not a pixel. The consequence is that the labels shrink exactly as the
chart does.

At a 390 px viewport:

| | viewBox | chart width | scale | label before | label after |
|---|---|---|---|---|---|
| daylight | 730 | 308 px | 0.42 | **3.8 px** | 5.5 px |
| lux curve | 620 | 303 px | 0.49 | 9.8 px | 9.8 px |

The lux chart carries a `@media (max-width: 560px)` block bumping its labels to fixed user-unit sizes, so a
phone is covered there; the daylight chart has no such block, and 3.8 px is the defect. That bump is also why
the lux figures do not move — the cap lands on the same number the hack did.

The fix cancels the viewBox scale in CSS: `tan(atan2(730px, 100cqw))` evaluates to `730 / rendered width`, so
multiplying a wanted pixel size by it yields the user-unit size that renders at that pixel size, at any width.
It keys on a container query rather than the viewport, so a narrow chart inside a wide window thins too, and
sits inside `@supports` so a browser lacking either feature keeps the old behaviour rather than losing labels.

**The targets are measured, not the numbers in the stylesheet.** At 1280 px the daylight chart is 819 px wide
(scale 1.12) and the lux plot 1013 px (scale 1.63) — so the lux chart's "10 px" labels already render at
16.3 px. Taking the stylesheet figure as the target would shrink that chart by a third.

**The cap is what limits the gain, and `DaylightLabels` owns everything paired with it.** Labels sit at
data-driven y positions that do not grow with the type, so the cap is a layout budget rather than a taste
setting. `MaxLabelUnits` is that budget in C#, and `MinGap`, `MonthBaseline` and `ChartHeight` are all
computed from it; the stylesheet's `min(…, 15px)` is the same number written where CSS can read it. **Raising
it in one place alone brings the collisions straight back**, on a document whose boundaries happen to be close
together — which the common four-period document never is, so it passes a casual look and fails on a real
schedule.

Two constants stand behind the arithmetic and were measured, not chosen: a label's box reaches **0.77 of its
type size above the baseline and 0.42 below**, read off rendered charts across caps 16 to 24 at a 390 px
viewport.

**The month row lives in a gutter below the plot**, not over the foot of the night band. Sharing the plot it
also shares the bottom-right corner with the last period's label, and one or the other has to give way as soon
as either grows — that corner is what holds the cap at 13. The plot is still 240 units tall; the drawing is
`ChartHeight`.

The forcing case is a six-period document with three boundaries inside 25 minutes, all late in the evening,
which forces both the spread and the corner. At the cap of 13 it produces **four collisions**, at 390 px *and*
at 1280 px — "Ettermiddag", "Kveld" and "Natt" on one baseline over "Dec". At 15 and at 16 it is clean; at 17
it collides. The phone renders 6.3 px, the desktop 10.1.

**The 10.1 px the formula asks for is not reachable on a phone, and the corner is not what stops it.** That
needs a 24-unit cap, which needs `MinGap` near 34, which puts five gaps into a plot 101 px tall at 390 px: the
labels would cover the chart they annotate, and the desktop would carry the same spread for type a third of
the size. The remaining limit is the chart's own height, which is a design question and not a defect.

## The lux curve's handles, its target and its whole per cent

Figures are in the chart's own user units, 620 across, unless a pixel is named.

**A handle standing at either end of the axis is drawn `HandleInset` 16 inside the plot**, not on its true
position. Every axis label sits outside the plot, so a mark that never crosses the plot's edge cannot reach
one. Held in only by its own desktop reach of 9, a focused mark at 0 % and 1 lx measures **1.5 px outside the
plot with 0.1 px of ink clear of "0 %"** at a 390 px viewport. At 16 it sits 2.0 px inside with a 4.9 px gap,
and at 1280 px 14.7 px inside with 6.5 px. Widening the gutter instead is not open: "100 %" is 55 of the 62
units there, and 390 px is where the stylesheet caps the axis type at its largest, so the type grows while the
gutter cannot.

**The drag surface reaches `GrabMargin` past the plot on every side**, and a pointer on that margin reads as
the plot's edge. Boundary and target on one coordinate leaves a handle standing on an end with nothing around
it to aim at; with the dark end driven to 1 lx the surface's left edge is **37.6 px left of the handle's
centre**, and a press 10 px further left than the centre moves it. The margin is `PlotTop`, 14, so the surface
can never spill out of the drawing.

**The lux readings are written `LuxLabelDrop` 22 below the plot.** A label hangs from its baseline, so what a
handle on the foot of the plot can cover is the drop less one line of type: 22 − `AxisTextHeight` 10 = 12,
against a `HandleReach` of 9. At 16 the clearance is 6 and the mark covers the label.

**A brightness per cent is rounded away from zero, never to the even neighbour**, by
`DisplayRounding.Whole`. The control, the collapsed summary and the file have to agree, and 62.5 reading 62
on one surface and 63 on the one beside it is the disagreement the single helper exists to close. Away from
zero is also what reads as correct: 62.5 % becomes 63 %. The save pass stores the whole number, so the
document settles on what both surfaces already show.

---

## Numbers that were chosen, not derived

| Value | Where | Why |
|---|---|---|
| 1000 lx | default darkness threshold | a shaded outdoor sensor measures 1000–3706 lx by day; 40 lx leaves rooms reading "not dark" all day |
| geometric mean | multi-sensor lux | brightness is perceived logarithmically |
| echo window + transition | manual-override detection | a 30 s fade otherwise reads as a person at the switch |
| 1 s | `CommandFanOut.SoftStartGap` | not measured: long enough for a Zigbee lamp to take the step at the minimum before the fade arrives, short enough to read as one switch-on |
| 23 | per-room settings count | the re-setup warning counts against it |
| 3 | names before "and N others" | naming three beats spending a clause to avoid printing one word |
| 2 % | `LightTolerance.BrightnessPct` | HA reports brightness as a 0–255 integer against the engine's per cent, so a round trip lands ~1 % off; 2 % is wider than that and narrower than an eye |
| 50 K | `LightTolerance.ColorTempKelvin` | under 2 % at the warm end, invisible anywhere in the range |
| 30 s | `DiscoverySettle` | how long Home Assistant's state cache needs before the registry reads whole |
| 1 s | `BoundaryTimer.Lead` | the wake fires just past the boundary, so the instant the callback reads is on the new period's side of it; short enough that nobody can see it and long enough to cover a timer that fires a hair early |
| ~3× | lux ladder ratio | illuminance spans four orders of magnitude; a fixed step is unusable at one end or the other |
| half the claiming period's level | seeded `LuxBrightnessMinPct` | the dark end is what that period gives when it is dark outside, and it has to land under the period's own level without collapsing to nothing; one fixed figure suits neither a 15 % night nor a 90 % day |
| 40 % / 100 % | `LuxBrightnessMinPct` / `LuxBrightnessMaxPct` schema defaults | the reserve for a document where the curve was never claimed through the editor, and the bright end throughout; 100 lx to 10 000 lx spans a dull room to a bright overcast day |
| 23 | overridable per-room settings | `RoomSettings.Keys` derives it by reflection over the nullable twins; `AreaView.OverridableSettingCount` hard-codes it and a test holds the two together |
| ~3 px | board mark de-duplication gap | a screen bound, not a clock bound, because the suppressed-off path republishes per movement |
| 12.5 / 14 / 15 / 20 / 25 px | the type scale | one step up from 11 / 12.5 / 13.5 / 19 / 24, which read as small and hard to read at a muted colour that already passed AA |
| 12.82 / 6.05 / 8.70 : 1 | muted text on the page background, Dark / Light / 0z0 | contrast floor per theme |
| 1.27 : 1 | dark theme, panel against page | at 1.08 cards do not read as cards; Light and 0z0 are comfortable here |
| 15 user units | `DaylightLabels.MaxLabelUnits`, the chart label cap | clean at 15 and at 16 on the forcing document, colliding at 17. The stylesheet carries the same number and neither may move alone |
| 0.77 / 0.42 | `DaylightLabels.LabelAscent` / `LabelDescent` | how far a label's box reaches either side of its baseline, per unit of type size, measured off rendered charts at caps 16 to 24. `MinGap`, `MonthBaseline` and `ChartHeight` are arithmetic on these two and the cap |
| 10.1 / 7.9 px | daylight chart label targets | what a 1280 px desktop already renders, so the desktop chart does not move |
| 16.3 / 14.7 px | lux curve label targets | same rule, and this plot is 1013 px wide at 1280, so its "10 px" labels are already 16.3 |
| 16 | `LuxCurve.HandleInset` | at the handle's own desktop reach of 9 a focused mark at 0 % and 1 lx measures 1.5 px outside the plot, 0.1 px clear of "0 %", at 390 px; at 16 it is 2.0 px inside with a 4.9 px gap |
| 14 | `LuxCurve.GrabMargin` | `PlotTop`, the largest margin that cannot spill out of the drawing; it puts the drag surface's left edge 37.6 px clear of a handle sitting on 1 lx |
| 22 | `LuxCurve.LuxLabelDrop` | the drop less one line of type is what a handle can cover: 22 − 10 = 12, against a reach of 9. At 16 the clearance is 6 |
| away from zero | `DisplayRounding.Whole` | the control, the summary and the file must show one number, and 62.5 has to land somewhere; 63 is what reads as correct, and to-even would give 62 |
| away from zero | `RawBrightness.FromPercent` | not a preference: it is Home Assistant's own arithmetic on `brightness_pct`, so a document written in percent lands its lamps on the byte it always landed on. To-even breaks that at 1 %, where floor sends 3 to 2 |
| 255 | `RawBrightness.Max` | Home Assistant's own protocol, not something this codebase chooses |
| 4 MiB | `DurableLogFile.MaxFileBytes` | a day's logging at the measured 111 kB/h is about 2.7 MB, so an ordinary day is one file and a hard-logging one rolls within itself rather than spilling the whole budget |
| 15 | `DurableLogFile.RetainedFileCount` | one file per day for a fortnight, plus a file's worth of slack for the days that roll twice |
| 14 days | `DurableLogFile.RetainedFileTime` | how far back a reader can look in the ordinary case, which a byte budget alone cannot promise |
| 60 MiB | durable log hard ceiling | 15 × 4 MiB. A fortnight at the measured rate is 37 MB, so the ceiling and the fortnight cannot both fit under the 20 MiB the previous scheme allowed |
| 200 | `AreaEntityResolverTests.LoopBudget` | states read on a healthy resolve measure 27, 46 and 28, so the budget is wide enough not to fire on ordinary work and narrow enough to stop an unbounded walk in flight |
| 10000 | `FakeHaContext.DefaultStateReadBudget` | the suite's busiest legitimate fixture use, a virtual-time simulation polling state every tick, tops out at 2821 reads; the default is on for every fixture and over 3x that widest measured use |
| unpadded month | version format `YYYY.M.patch` | `2026.08.0` was the first calendar-versioned release, tagged with a zero-padded month for string sort order; the published NuGet packages came back as `2026.8.0` regardless, because NuGet strips a leading zero from each numeric segment on publish. From the next release on, the tag and the packages agree by not padding in the first place |
| 64 | remembered snapshot timestamps, `OwnUser` | enough to cover every room's opening snapshot in one start |
| 5 s | `AreaController.ManualSettleSeconds` | long enough to swallow a dimmer being turned or a device reporting every second, short enough that the settled level reaches the log while the person is still looking |
| 24 h | `RoomFacts.LightSensorStuckAfter` | a sensor with any daylight changes through every dawn and dusk, so a day with no change is one that has stopped measuring; a windowless room that sits at 0 lx also trips it |
| 20 % | low battery level | warns with time to replace the battery before most sensors stop reporting; used only where the device has no low-battery flag of its own |
| 5 s, 15 s | `SteadyHomeAssistantRunner.Interval`, `AttemptCap` | a restart is noticed within 5 s of Home Assistant answering; 15 s outlasts a slow answer from a busy box and ends one stuck behind a dropped VPN |
| 3 in 10 s, then 5 min | `SelectMirror.BurstLimit`, `BurstWindow`, `Pause` | a write loop runs at round-trip speed and spends three writes in well under a second; a retry per tick at the default 60 s never comes near it; 5 min keeps a loop to one warning per pause |
| 3 digits, widening | readable id number, `ReadableId.Format` | sorts and reads at a glance in a hand-edited file; widening past 999 renames nothing already issued |

---

## Things that are true and easy to assume otherwise

- Supervisor's `/info` returns 401 to a long-lived token, while `/logs`, `addon_stop` and `addon_start` all
  work. The asymmetry is Supervisor's.
- The add-on injects the Home Assistant host, token and websocket path as environment variables. Anything the
  deployed `appsettings.json` declares under `HomeAssistant` overrides part of that and inherits the rest,
  producing a connection that resolves nothing. The section is stripped on the way to the box.
- `.local` names resolve by mDNS and do not resolve inside the add-on container.
- An empty option list from Home Assistant is indistinguishable from an unreachable Home Assistant. It is
  never read as a difference to act on, because the alternative is offering to empty somebody's house modes
  because the connection blinked.
- Two themes sharing an id makes one unreachable, silently. `theme.js` runs before any Blazor circuit exists,
  so the allow-list rides on its script tag.
- Home Assistant reports brightness on 0–255 but **accepts** it as a percentage.
- A light told to fade to where it already is visibly restarts the fade.
- Three availability predicates exist and are not one: `IsAvailable` drops a null state and
  `unavailable` but keeps `unknown`; `AsUsableState` drops `unknown` too, so a house-mode select sitting on
  `unknown` classifies as no mode; room discovery keeps both, for lamps and sensors alike, and drops only an
  entity with no state at all.
- `IsOff` is not `!IsOn`. Both are false for an unavailable entity.
- In `LightAudit`, accusing words match whole underscore-separated segments while excusing words match
  substrings — Norwegian buries them in compounds, and bare `oven` means "above".
- Every web asset carries a `?v=` build token, or a cached `app.css` survives a deploy. The token is the
  commit sha, not the version number.

### One select, two authorities, one writer

The house mode and the time of day are two `input_select`s with the same mechanics and different rules.
`SelectMirror` holds the mechanics: whether the select is ours to write, whether it already shows the option,
and the call. The rules stay with their callers, and each passes its own log line as a callback that runs
**only if a write actually happens** — a message describing a write that did not occur is worse than none.

Ownership is structural rather than checked. `PeriodSelectReader` assigns `ReadPeriod` or `OptionForPeriod`,
never both, so "the engine owns the period select" is `OptionForPeriod is not null` and cannot drift from the authority
that decided it. The mode select's is `HouseModeConfig.HomeAssistantDecides`.

`SchedulePeriodic` does not fire immediately: its first callback is one full period away. Anything that must be
true from the first instant has to be done in `Start` as well, which is why the period select is written there.
A start crosses no boundary, and a boundary is all the tick watches.

### One reconciliation for both helpers

A house mode and a time-of-day period are both a Home Assistant dropdown set against rows in the document, and
the answer — which options are still offered, which the helper has stopped offering, which nothing maps yet —
is one answer. `HelperOptions.Reconcile` is it, and it carries the rule:

**An empty option list is a connection that has not answered, not a helper somebody emptied.** Read as an
answer it strikes every stored row through at once, the moment the socket blinks. So `IsLive` is true for
everything while nothing has been reported, and `Orphans` is empty.

Rendering and orphaning are separate questions. A stored row the helper no longer offers is **rendered**
whether or not Home Assistant answered — losing it off the screen would be worse than showing it — but is
**badged** as renamed only when there was an answer to judge it against. `Display` and `Orphans` are the two.

What is not shared is the shape: a mode option opens a whole editor, a period row carries one dropdown. The
picker, the direction switch and the unknown-entity notice belong to `SelectAuthorityPanel`.

### An entity list is one component, and native lists are styled

`EntityChooser` is every entity list: a button that opens a panel with a search box, a *Show all* filter and
the entities by room. `EntityPicker` wraps it for one value and `EntityListPicker` for several. The rules, the
grouping, the search and what counts as a typed id, are `EntityPickList`, which has no markup.

- The caller decides what belongs: `Options` is listed from the start and `Others` waits behind the filter.
  `Others` may repeat `Options`; the component leaves the repeats out.
- Rooms are told apart by area id, never by name. The room comes from the registry's own listing of each area,
  so an entity placed only through its device is under that device's room.
- A value no list holds is still shown, and a search that reads as an id no list holds can be used as one.
- With nothing to list, the field is a plain text box: Home Assistant may not have answered yet.
- *Don't switch on while* and *Don't switch off while* open on media players, input booleans, and `running` and
  `power` binary sensors. A media player counts as on while it reads `playing` or `on`, and as off while it reads
  `paused`, `idle`, `standby` or `off`. Everything else is compared with exactly `on` and `off`, so a numeric
  power sensor is never offered.

Every other dropdown is a native select, drawn with `appearance: base-select` in `controls.css`. A browser
without it keeps its own list and the same behaviour.

### A dropped helper option is described once

A stored row whose dropdown no longer offers its value is described in one place: **a rename is a removal and
an addition**, so nothing on this side can tell them apart, and the shared wording says neither. It reads
`not in the helper`, with the explanation that it was renamed or removed and the two look the same from here.

`HelperOrphan` carries the words and `HelperOrphanBadge` the markup, so the screens cannot drift. What stays
with each caller is the **consequence** — losing a period mapping is not losing a mode's reset triggers, and
the household wants to be told which. `ConfigValidatorTests.A_Dropped_Option_Reads_The_Same_On_Both_Helpers`
holds both halves: the same diagnosis, different tails, and neither guessing at the cause.

### The UI can be run, and how

`AdaptiveLighting.Web` is a Razor Class Library with no host. `tools/uihost` is a host: the real components,
the real stylesheet, a fake Home Assistant, and a gitignored `local.yaml` that can hold a copy of a real
document. It is not in the solution, because CI should not build a developer tool.

Three things it needs that are each invisible until the page looks broken rather than errors:
`builder.WebHost.UseStaticWebAssets()`, because static web assets are automatic only in Development;
`app.MapStaticAssets()`, which serves both `_content/**` and `_framework/blazor.web.js`, without which the page
server-renders once and never opens a circuit; and a `PackageReference` to
**`Microsoft.AspNetCore.App.Internal.Assets`**, which is where `blazor.web.js` actually lives — not the shared
framework, not the SDK. A NetDaemon host gets it transitively.

`UseStaticFiles()` is **not** among them. Measured with it removed, both assets return full bodies and the
circuit opens; a 0-byte body comes from the missing package in a Production environment, not from its absence.

**Nothing starts the engine there**, so the dashboard, the activity record and every room page would sit on
*"hasn't reported yet"* — the whole read side of the UI. The host therefore raises one `adaptive_lighting_area`
event per area in the document once the cache has subscribed, shaped by what that area is configured to do: a
scene, a `KeepLitWhenOn` holder, or plain levels. It goes through `FakeHaContext.RaiseEvent` and not through
`SendEvent`, which is the fake's record of what the engine published and is not wired back round.

### Razor does not check component parameter names at compile time

Passing a parameter a component does not have compiles cleanly and throws **at first render**:
`Object of type 'X' does not have a property matching the name 'Y'`. In Blazor Server that exception is
unhandled, so it **tears the circuit down**: the page stops responding to every click, not just the one that
triggered it, and looks frozen rather than broken. A clean build and a green suite prove nothing about it,
because nothing that does not render a component can catch it.

**So: a component whose parameters change means grepping its call sites, and opening the pages in
`tools/uihost`.**

### The last-seen cache does not get backups, and does not sit on the document

**Its own subfolder.** `/config/adaptive-lighting/` holds exactly one file a person ever edits. Burying it
under some seventy-five machine-written buckets makes it unfindable, so the cache lives in `last-seen/`
beneath it. The stem stays in each file name even there, because two houses can share a `/config`.

**No `.bak`.** The write is a temp file and an atomic move, so a torn file is not reachable; a backup could
only buy back *history*, and losing history is this cache's documented, graceful failure — every answer
degrades to "we do not know", never to "everything is dead". A backup per bucket would be seventy-five files
guarding against the one outcome that is already acceptable.

`LastSeenStore`'s constructor moves anything an earlier build left beside the document into the subfolder and
deletes the backups that build kept. It runs on every start and is a no-op after the first, because there is
then nothing beside the document to find. Every failure in it is swallowed: this is a cache, and the worst
outcome of giving up is a bucket that starts again as unknown, which must never stop the engine from starting.

The constructor also creates the directory eagerly, so `PathFor` names somewhere that exists.
