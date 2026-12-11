---
title: "Example configuration"
description: "What the configuration file looks like, annotated."
---

The Configuration page owns this file: it reads it and writes it back. Comments do not survive that
round trip, so they live here instead. Hand-editing works, and the next save from the browser
rewrites the file from scratch.

For what each setting does, see the [settings reference](/configuration/).

## You probably do not need this

A fresh installation starts from a document naming **no entities at all** — no people, no rooms, no
master switch, only a day/night curve — and then goes looking. Set-up finds your rooms, and every one
it finds is switched off until you choose. Nothing below has to be typed.

The two things you cannot do from the browser are `FollowOutdoorLux` on a room and
`LuxSensorStaleAfterMinutes` on the house.

## A worked document

```yaml
# The top-level key must stay exactly as written. The filename does not matter.
AdaptiveLighting.Configuration.AdaptiveLightingConfig:

  # A label for logs and notifications, so two houses can be told apart.
  ConfigName: "Adaptive lighting [House]"

  # --------------------------------------------------------------------------
  #  Global — the house. Every entity named here must exist in Home Assistant.
  # --------------------------------------------------------------------------
  Global:

    # Whose phones are watched, so the dashboard can show who is home. Shown,
    # never acted on: the house mode dropdown decides Home and Away. An EMPTY
    # list means everyone Home Assistant knows, including people added later.
    Persons:
      - person.resident

    # The master switch. Omit it entirely and this app's own enable switch is
    # used, so there is always one. Left true, the entity reads as an ENABLED
    # flag: state "off" pauses the engine. Set it false for a true kill switch,
    # where "on" pauses it.
    KillSwitchEntity: input_boolean.adaptive_lighting_enabled
    KillSwitchActiveWhenOff: true

    # How long everyone must be gone before the dashboard calls the house empty.
    AwayDebounceMinutes: 5

    # How often each room re-checks the time of day and the light outside.
    CircadianTickSeconds: 60

    # After a command, how long a change on that light still counts as our own
    # echo rather than as a person at a switch.
    SelfEchoWindowSeconds: 8

    # Whether a change made by another automation counts as a manual change.
    # true means your other automations win.
    TreatAutomationsAsManual: true

    # Lights drift to the next period's level instead of stepping at the
    # boundary. This is the Schedule section's "Blend between periods".
    SmoothTransitions: true
    BlendMinutes: 30

    # The house's outdoor light sensor, and two separate questions.
    # For DARKNESS a room reads it only if it asks to, with FollowOutdoorLux —
    # one shaded outdoor sensor reads hundreds of lux while the rooms behind it
    # are dark. A room with no reading at all counts as dark and lights on
    # movement.
    # For the DAYLIGHT CURVE every room reads it without asking, unless the room
    # names a DaylightSensor of its own. An indoor sensor measures the room's own
    # lamps, so the curve would chase itself.
    # OutdoorLuxSensor: sensor.outdoor_illuminance

    # Where the house reads the sun's height, for darkness by Sun and every
    # sun-anchored schedule boundary. House-wide: a room cannot override it.
    SunEntity: sun.sun

    # How long a LIGHT-LEVEL sensor may go without reporting before it stops
    # counting toward a room's average. Zero or less switches the rule off.
    # Illuminance only: a motion sensor that has said nothing for hours is a room
    # nobody walked through, not a fault.
    # LuxSensorStaleAfterMinutes: 120

    # The house-mode select and what each option means. Set this up from the
    # House modes section rather than by hand — set-up adopts an obvious
    # input_select if it finds one.
    # HouseMode:
    #   Entity: input_select.husmodus
    #   Options:
    #     # Value is Home Assistant's string and must match the helper exactly.
    #     # It is also the option's id: a period's SetsModeId names this text.
    #     - Value: Hjemme
    #       Kind: Normal
    #     - Value: Borte
    #       Kind: Away
    #       Scene: scene.borte_belysning
    #       ResetOnPresence: true
    #       ResetPresenceGraceMinutes: 15
    #       ActivateAfterNoMotionMinutes: 360
    #     - Value: Sover
    #       Kind: Sleep
    #       ClampPeriodId: period_004

    # The highest period and room id numbers ever issued, so a deleted id is
    # never handed out again. Kept by the app; never lower them by hand.
    # IdCounters:
    #   Periods: 4
    #   Rooms: 0
    #   Groups: 1

    # Labels — the "Finding lights & sensors" group. Each holds a Home
    # Assistant label id (label_id), never a label's name, and is empty by
    # default. A value that is not a label id matches nothing and warns.
    #   ExcludeLabel — never let the app touch it. Always wins.
    #   IncludeLabel — manage ONLY lights carrying this label. Empty manages
    #                  every light that is found. Lights only: filtering
    #                  sensors too would make a half-labelled house deaf. An
    #                  explicit Lights list bypasses both labels.
    #   MotionLabel  — treat it as a motion source whatever its device class.
    # ExcludeLabel: leave_alone
    # IncludeLabel: room_light
    # MotionLabel: counts_as_motion

    # Which device classes qualify during discovery. MotionDeviceClasses is
    # empty by default, and empty means [motion, occupancy, presence]. Listing
    # classes here REPLACES that set rather than adding to it, so spell out
    # every class you want.
    # MotionDeviceClasses:
    #   - motion
    #   - occupancy
    #   - presence
    #   - vibration
    IlluminanceDeviceClass: illuminance

  # --------------------------------------------------------------------------
  #  Defaults — what every room starts with. A room overrides only what differs,
  #  and a room's own setting always wins.
  # --------------------------------------------------------------------------
  Defaults:

    # "Lights stay on for": motion-free time before an active room dims to its
    # warning level. Longer for rooms where people sit still.
    VacancyTimeoutSeconds: 600

    # The warning dim: lights drop to this fraction of target for this long, and
    # any movement brings them straight back. PreOffSeconds must be shorter than
    # VacancyTimeoutSeconds.
    PreOffSeconds: 30
    PreOffBrightnessFactor: 0.5

    # "Manual changes hold for": how long somebody's own setting is left alone.
    OverrideDurationMinutes: 120

    # "After switching off by hand, wait": how long a room must be still after
    # somebody switches the lights off before movement can turn them back on.
    VacancyResetMinutes: 10

    # How a room decides it's dark. The UI calls Lux "Sensor".
    #   Lux    — the room's light-level sensor and nothing else, and the
    #            default. A room with no sensor, or whose sensors have all
    #            stopped reporting, counts as dark and lights on movement. The
    #            sun is never consulted here.
    #   Sun    — sun elevation only. No sensor is read, so a room with none is
    #            unaffected by having none.
    #   Always — no daylight gate, for rooms with no windows.
    Darkness: Lux
    LuxThreshold: 1000          # "Dark below". A daylight number: the reading is
                                # usually an outdoor sensor.
    LuxHysteresis: 10           # "Bright again above": extra light needed to
                                # count as bright again.
    SunElevationThreshold: 3.0  # "Dark when the sun is below", in degrees

    # The daylight curve, which sets the brightness for whichever periods a room
    # chooses to follow it for (Areas[].Levels[].FollowDaylightCurve, below — not
    # a house-wide setting). It replaces the period's own level rather than
    # adding to it, so both ends are free across 0-100 and nothing in the
    # schedule bounds them. Setting the bright end under the dark end makes the
    # curve fall.
    LuxBrightnessStartLux: 100      # the dark end, in lux: a dull room
    LuxBrightnessMinPct: 40         # how bright the room is at or under it
    LuxBrightnessFullLux: 10000     # the bright end: a bright overcast day
    LuxBrightnessMaxPct: 100        # how bright the room is at or over it
    LuxBrightnessGamma: 1.0         # 1 rises steadily; above 1 holds back

    # Fades. Long at night because eyes are dark-adapted, snappy by day.
    DayTransitionSeconds: 1
    NightTransitionSeconds: 15

    # Room behaviour — off by default, opted into per room.
    ColorControl: Auto         # "How warmth reaches these lights". Auto reads the
                               # fixtures; Kelvin forces a colour temperature;
                               # EqualChannels drives every channel at one value,
                               # for dimmers and strips that take no kelvin.
    RespectSleepMode: false    # "While the house sleeps". The two fields are one
    SleepBlocksAutoOn: false   # stepped control: false/false is Normal,
                               # true/false is Dims, true/true is Dims and stays
                               # off.
    SkipAwaySweep: false       # "Stays on when the house goes away"
    WelcomeHome: false         # lights on first arrival, when it's dark

    # A switched-off room is still watched and published, never commanded. The
    # UI does not offer this as a default: switching a room on or off is a
    # decision made on that room.
    Enabled: true

  # --------------------------------------------------------------------------
  #  Periods — the day, house-wide. A period runs from its Start until the next
  #  one begins. Start is a clock time ("06:30") or a sun event with an optional
  #  offset ("sunrise", "sunset-01:00", "sunrise+00:45"). Quote clock times:
  #  bare 06:30 is not a string in YAML.
  #
  #  Sun-anchored boundaries move with the seasons. Far north they swing hard,
  #  and around midsummer or midwinter one can be unresolvable — a period that
  #  cannot be placed is skipped, so keep at least one clock boundary.
  # --------------------------------------------------------------------------
  Periods:

    - Id: period_001        # issued once when the period is created; never edit it
      Name: morning          # rename freely — nothing points at the name
      Start: "06:30"
      Brightness: 153        # 0-255, the scale HA uses; shown on screen as 60 %
      ColorTempKelvin: 3000
      # This period waits for somebody to get up rather than starting at 06:30.
      # Until then the night period keeps running. Never before 06:30, once per
      # local day, and leaving StartsOnMotionAreas out means any room the engine
      # watches. The next period's own Start overtakes one that never began.
      StartsOnMotion: true
      StartsOnMotionAreas:
        - kjokken
        - gang

    - Id: period_002
      Name: day
      Start: sunrise+00:45
      Brightness: 230        # 90 %
      ColorTempKelvin: 4500

    - Id: period_003
      Name: evening
      Start: sunset-01:00
      Brightness: 179        # 70 %
      ColorTempKelvin: 2700

    - Id: period_004
      Name: night
      Start: "22:30"
      Brightness: 38         # 15 %
      ColorTempKelvin: 2200
      # SetsModeId switches the house to a mode option when the period starts.
      # It names the option's text, exactly as the dropdown has it.
      # SetsModeId: Sover

  # --------------------------------------------------------------------------
  #  Areas — opt-in. An area that is not listed here is never touched, and a
  #  listed room with Enabled: false is watched but never commanded.
  #
  #  In the common case a room declares an AreaId and nothing else: its lights,
  #  motion sensors and light-level sensors are found from the area registry.
  #  Discovery prefers groups over their members, treats several entities on one
  #  device as one fixture, and drops anything carrying the exclude label. The
  #  explicit lists below are for when Home Assistant's area assignments are
  #  wrong; each replaces discovery for that slot alone and bypasses the labels.
  #
  #  AreaId is the registry area *id* (the slug, "stue"), not the display name.
  #  Leave Name out and the room is called whatever Home Assistant calls the
  #  area, so a rename over there arrives here.
  # --------------------------------------------------------------------------
  Areas:

    # 1. The common case: discovery does everything.
    - AreaId: stue
      Enabled: true
      RespectSleepMode: true

    # 2. No daylight, a long timeout, and something that blocks auto-on while it
    #    is on — a projector, a do-not-disturb flag.
    - AreaId: kjeller_multimedia
      Enabled: true
      Darkness: Always
      VacancyTimeoutSeconds: 1800
      IgnoreWhenOn:
        - binary_sensor.projektor_er_pa
      # IgnoreWhenOnInverted: true would hold while that entity is *off*
      # instead — for a "lighting allowed" switch you turn off.

    # 2b. A living room that never goes dark on its own: while the meeting flag
    #     is on it refuses to switch itself off at all, and when it does empty it
    #     settles onto a scene rather than going out. Each replaces exactly one
    #     transition; every gate that could refuse to light the room still does.
    - AreaId: stue_peis
      Enabled: true
      KeepLitWhenOn:
        - input_boolean.moete
      SceneWhenEmpty: scene.stue_peis_natt
      # SceneOnMotion: scene.stue_peis_kveld   # replaces switching on, too

    # 3. An entrance: short timeout, lights on first arrival when it's dark.
    - AreaId: gang
      Enabled: true
      WelcomeHome: true
      VacancyTimeoutSeconds: 120

    # 4. A bedroom, with an explicit override: the mmWave sensor is not in the
    #    area, so MotionSensors replaces motion discovery here. Lights and
    #    light-level sensors are still discovered — only the listed slot is
    #    replaced.
    - Name: Bedroom          # a name of your own, when you want one
      AreaId: soverom
      Enabled: true
      RespectSleepMode: true
      SleepBlocksAutoOn: true
      MotionSensors:
        - binary_sensor.soverom_mmwave_presence

    # 4b. A reading corner the door sensor must not light: the group's own
    #     sensor lights and holds the reading lamp, and the room's sensors light
    #     the rest. The id is given once by the app; the name is free.
    - AreaId: kontor
      Enabled: true
      Groups:
        - Id: group_001
          Name: Reading corner
          Lights:
            - light.kontor_leselampe
          MotionSensors:
            - binary_sensor.kontor_lesekrok_motion

    # 5. A hallway with no sensor of its own that follows the weather: it gates
    #    on the sun, and shapes the daylight curve for itself rather than taking
    #    the house's. Naming Sun is the point of the entry — left at the default
    #    a room with no sensor is simply always dark. FollowOutdoorLux is
    #    file-only. Whether the curve runs at all is this room's own choice, one
    #    period at a time, through Levels below — never a period's own setting,
    #    and never the whole house's.
    - AreaId: kjellergang
      Enabled: true
      Darkness: Sun
      FollowOutdoorLux: true
      LuxBrightnessMinPct: 25
      DaylightSensor: sensor.nord_illuminance
      # This room runs "day" (id period_002, above) off the curve instead of the
      # schedule's stated 90 %; Brightness is kept here and does nothing while
      # FollowDaylightCurve is true, so turning it off restores 65 %.
      Levels:
        - PeriodId: period_002
          FollowDaylightCurve: true
          Brightness: 166      # 65 %

    # 6. Outdoors: opts out of the leaving sweep, gated on the sun, and fully
    #    explicit — no discovery is used for a slot you fill in. Found by set-up
    #    but not switched on, so nothing out here is commanded. ExcludeEntities
    #    keeps one entity out of discovery without listing every other by hand.
    - AreaId: ute
      Enabled: false
      SkipAwaySweep: true
      Darkness: Sun
      SunElevationThreshold: 1.0
      Lights:
        - light.outdoor_front
      ExcludeEntities:
        - sensor.vaerstasjon_illuminance
```

## Shapes worth knowing

**A whole-house catch-all is not a room.** An area holding one "all lights" group and one "indoor
motion" sensor covers the kitchen and the living room at once, so a room there would light half the
house on any movement and fight the real rooms. Leave it out. Set-up will not propose it unless it
has a motion sensor of its own; if it does, switch it off and leave it off.

**A room needs both halves.** An area with motion but no lights has nothing to offer, and one with
lights but no way to sense people cannot do motion-driven lighting. Set-up skips both.

**Explicit lists are for when the registry is wrong.** Everything else is better left to discovery,
which stays true across a rename. Fixing the area assignment in Home Assistant is usually better
than either.

## What refuses to save

Some problems stop the engine commanding anything and are listed on the Configuration page: no
periods, a `Start` that cannot be parsed, two periods with the same id or the same start,
a period without an id, two rooms on one area, negative timeouts, a warning dim longer than the time the lights stay on, a
value out of range. Two periods or two rooms may share a name.

Others only cost you one room: an `AreaId` that is not in the registry, an entity id Home Assistant
does not know, a room that resolves no lights or no motion sensors. That room is skipped, the rest
keep running, and the message names the field and the real ids.

An unknown id in `IgnoreWhenOn` or `KeepLitWhenOn` only warns: the room keeps running, the missing
entity neither blocks nor holds, and it counts as soon as it appears.
