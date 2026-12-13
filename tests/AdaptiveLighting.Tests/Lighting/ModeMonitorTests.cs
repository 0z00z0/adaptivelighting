using System.Reactive;
using System.Reactive.Subjects;

using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Reactive.Testing;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>Reading the mode select, deriving kind and scene, and the set, retain and reset lifecycle.</summary>
[TestClass]
public sealed class ModeMonitorTests
{
	private const string Select = "input_select.husmodus";
	private const string Gang = "binary_sensor.gang_bevegelse";
	private const string Kjokken = "binary_sensor.kjokken_bevegelse";
	private const string Person = "person.alex";
	private const string Tracker = "device_tracker.alex_phone";
	private const string SleepToggle = "input_boolean.sover";
	private const string GuestToggle = "input_boolean.gjest";
	private static readonly DateTimeOffset Evening = new(2026, 1, 15, 20, 0, 0, TimeSpan.Zero);

	private static HouseModeConfig Mode() => new()
	{
		Entity = Select,
		Options =
		[
			new() { Value = "Hjemme", Kind = ModeKind.Normal },
			new() { Value = "Sover", Kind = ModeKind.Sleep },
			new() { Value = "Borte", Kind = ModeKind.Away, Scene = "scene.borte" },
			new() { Value = "Gjester", Kind = ModeKind.Guest, Scene = "scene.gjest" }
		]
	};

	private static List<TimePeriodConfig> Periods() =>
	[
		new() { Id = "morning", Name = "morning", Start = "06:30", BrightnessPct = 60, ColorTempKelvin = 3000 },
		new() { Id = "evening", Name = "evening", Start = "18:00", BrightnessPct = 60, ColorTempKelvin = 2700 },
		new() { Id = "night", Name = "night", Start = "23:00", BrightnessPct = 10, ColorTempKelvin = 2200, SetsModeId = "Sover" }
	];

	/// <summary>The latch the orchestrator would build for this schedule, which the monitor now requires.</summary>
	private static MotionPeriodLatch Latch(List<TimePeriodConfig>? periods = null, GlobalConfig? global = null) =>
		MotionPeriodLatch.For(periods ?? Periods(), global);

	private sealed record Rig(FakeHaContext Ha, TestScheduler Scheduler, ModeMonitor Monitor, FakeLastPeriodStore LastPeriod);

	/// <summary>A note that throws on both operations.</summary>
	private sealed class ThrowingLastPeriodStore : ILastPeriodStore
	{
		public string? Load() => throw new InvalidOperationException("the note is unreadable");

		public bool TrySave(string periodName) => throw new InvalidOperationException("the note cannot be written");
	}

	/// <summary>A sun the test moves by hand, and the announcement the orchestrator would make when it does.</summary>
	private sealed class MovableSun
	{
		private readonly Subject<Unit> _moved = new();

		public SunTimes Times { get; private set; } = SunTimes.Unknown;

		public IObservable<Unit> Moved => _moved;

		/// <summary>Moves the sun without announcing it, as an unread sun entity leaves it.</summary>
		public void SetQuietly(TimeOnly? sunrise, TimeOnly? sunset) => Times = new SunTimes(sunrise, sunset);

		public void MoveTo(TimeOnly? sunrise, TimeOnly? sunset)
		{
			SetQuietly(sunrise, sunset);
			_moved.OnNext(Unit.Default);
		}
	}

	private static Rig Build(
		GlobalConfig? global = null,
		List<TimePeriodConfig>? periods = null,
		IReadOnlyCollection<string>? motion = null,
		DateTimeOffset? startAt = null,
		Action<FakeHaContext>? seed = null,
		ILastPeriodStore? lastPeriod = null,
		MovableSun? sun = null,
		bool watchSun = true,
		bool afterSave = false,
		string? defaultKillSwitch = null,
		ILogger? logger = null)
	{
		TestScheduler scheduler = new TestScheduler();
		scheduler.AdvanceTo((startAt ?? Evening).Ticks);

		FakeHaContext ha = new FakeHaContext();
		global ??= new GlobalConfig { CircadianTickSeconds = 60, HouseMode = Mode() };

		// A scene Home Assistant does not have reads as none.
		foreach (HouseModeOptionConfig option in global.HouseMode?.Options ?? [])
			if (option.Scene is { Length: > 0 } scene)
				ha.SetState(scene, "unknown");

		seed?.Invoke(ha);

		FakeLastPeriodStore note = lastPeriod as FakeLastPeriodStore ?? new FakeLastPeriodStore();

		List<TimePeriodConfig> schedule = periods ?? Periods();

		// The rig's instants are at +00:00, so the household is UTC here too; otherwise every boundary assertion
		// would mean a different hour on each box and on CI.
		ModeMonitor monitor = new ModeMonitor(
			ha, global, logger ?? NullLogger.Instance, scheduler,
			schedule, () => sun?.Times ?? SunTimes.Unknown, motion ?? [], Latch(schedule, global), lastPeriod ?? note,
			PeriodSelectReader.For(ha, global, NullLogger.Instance), zone: TimeZoneInfo.Utc,
			sunMoved: watchSun ? sun?.Moved : null, afterSave: afterSave, defaultKillSwitchEntity: defaultKillSwitch);

		return new Rig(ha, scheduler, monitor, note);
	}

	private static Rig Started(
		GlobalConfig? global = null,
		List<TimePeriodConfig>? periods = null,
		IReadOnlyCollection<string>? motion = null,
		DateTimeOffset? startAt = null,
		string initialSelect = "Hjemme",
		Action<FakeHaContext>? seed = null,
		ILastPeriodStore? lastPeriod = null,
		MovableSun? sun = null,
		bool watchSun = true,
		bool afterSave = false,
		ILogger? logger = null)
	{
		Rig rig = Build(global, periods, motion, startAt, ha =>
		{
			ha.SetState(Select, initialSelect);
			seed?.Invoke(ha);
		}, lastPeriod, sun, watchSun, afterSave, logger: logger);
		rig.Monitor.Start();
		return rig;
	}

	/// <summary>The rig a restart test wants: a note saying the previous run ended in <paramref name="periodName"/>.</summary>
	private static FakeLastPeriodStore EndedIn(string periodName) => new(periodName);

	private static void Activate(Rig rig, string value) => rig.Ha.Trigger(Select, value);

	private static void Advance(Rig rig, TimeSpan by) => rig.Scheduler.AdvanceBy(by.Ticks);

	private static int SelectCalls(FakeHaContext ha, string option) =>
		ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option" && c.Option() == option);

	// ---- Kind / scene derivation --------------------------------------------------------------

	[TestMethod]
	public void ActiveKindAndScene_DeriveFromOption()
	{
		Rig rig = Build();

		rig.Ha.SetState(Select, "Sover");
		Assert.AreEqual(ModeKind.Sleep, rig.Monitor.ActiveKind);
		Assert.IsNull(rig.Monitor.ActiveScene, "a sleep option carries no scene");

		rig.Ha.SetState(Select, "Borte");
		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind);
		Assert.AreEqual("scene.borte", rig.Monitor.ActiveScene);

		rig.Ha.SetState(Select, "Hjemme");
		Assert.AreEqual(ModeKind.Normal, rig.Monitor.ActiveKind);
		Assert.IsNull(rig.Monitor.ActiveScene);
	}

	[TestMethod]
	public void ActiveScene_IsReturnedForAnyKind_IncludingSleep()
	{
		HouseModeConfig mode = Mode();
		mode.OptionFor("Sover")!.Scene = "scene.natt";   // a scene on a Sleep option
		Rig rig = Build(new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode });

		rig.Ha.SetState(Select, "Sover");
		Assert.AreEqual(ModeKind.Sleep, rig.Monitor.ActiveKind);
		Assert.AreEqual("scene.natt", rig.Monitor.ActiveScene, "a scene applies on entry to any kind now, sleep included");
	}

	[TestMethod]
	public void CurrentModeValue_IsNullUntilTheSelectHasEverAnswered()
	{
		FakeHaContext ha = new FakeHaContext();

		using ModeMonitor unconfigured = new ModeMonitor(ha, new GlobalConfig(), NullLogger.Instance,
			new TestScheduler(), [], () => SunTimes.Unknown, [], Latch([]));
		Assert.IsNull(unconfigured.CurrentModeValue);

		Rig rig = Build();
		Assert.IsNull(rig.Monitor.CurrentModeValue, "no state reported yet");

		rig.Ha.SetState(Select, "unavailable");
		Assert.IsNull(rig.Monitor.CurrentModeValue);

		rig.Ha.SetState(Select, "Sover");
		Assert.AreEqual("Sover", rig.Monitor.CurrentModeValue);
	}

	[TestMethod]
	public void AnUnreadableSelect_HoldsTheModeItLastRead()
	{
		Rig rig = Build();

		rig.Ha.SetState(Select, "Borte");
		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind);

		rig.Ha.SetState(Select, "unavailable");
		Assert.AreEqual("Borte", rig.Monitor.CurrentModeValue, "a blind read is not the select answering Normal");
		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind, "an unreadable helper must not take the house out of away");

		rig.Ha.SetState(Select, "unknown");
		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind, "unknown reads the same way as unavailable");

		rig.Ha.SetState(Select, "Hjemme");
		Assert.AreEqual(ModeKind.Normal, rig.Monitor.ActiveKind, "the select answering again is what decides");
	}

	[TestMethod]
	public void AnUnreadableSelect_WarnsOncePerBlindSpell()
	{
		FakeHaContext ha = new FakeHaContext();
		CountingLogger logger = new CountingLogger();
		using ModeMonitor monitor = new ModeMonitor(ha, new GlobalConfig { HouseMode = Mode() }, logger,
			new TestScheduler(), Periods(), () => SunTimes.Unknown, [], Latch());

		ha.SetState(Select, "Borte");
		_ = monitor.ActiveKind;

		ha.SetState(Select, "unavailable");
		_ = monitor.ActiveKind;
		_ = monitor.ActiveKind;
		_ = monitor.CurrentModeValue;

		Assert.AreEqual(1, logger.Warnings, "one warning for the spell, not one per read");

		ha.SetState(Select, "Hjemme");
		_ = monitor.ActiveKind;
		ha.SetState(Select, "unavailable");
		_ = monitor.ActiveKind;

		Assert.AreEqual(2, logger.Warnings, "a second spell is a second thing to say");
	}

	/// <summary>Starts a monitor on <paramref name="mode"/> and answers how many warnings the start-up wrote.</summary>
	private static int WarningsOnStart(HouseModeConfig mode)
	{
		TestScheduler scheduler = new TestScheduler();
		scheduler.AdvanceTo(Evening.Ticks);

		FakeHaContext ha = new FakeHaContext();
		ha.SetState(Select, "Hjemme");

		CountingLogger logger = new CountingLogger();
		using ModeMonitor monitor = new ModeMonitor(ha, new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode },
			logger, scheduler, Periods(), () => SunTimes.Unknown, [], Latch(), zone: TimeZoneInfo.Utc);

		monitor.Start();
		return logger.Warnings;
	}

	[TestMethod]
	public void AHouseWithNoAwayOption_SaysSoAtStartUp()
	{
		HouseModeConfig mode = Mode();
		mode.OptionFor("Borte")!.Kind = ModeKind.Guest;   // nothing left is Away

		Assert.AreEqual(1, WarningsOnStart(mode),
			"the leaving sweep and the away scene can never run, and the start-up log is where a household would look");

		Assert.AreEqual(0, WarningsOnStart(Mode()), "the control: an ordinary house has nothing to say here");
	}

	[TestMethod]
	public void UnrecognisedValue_WarnsOncePerValue()
	{
		FakeHaContext ha = new FakeHaContext();
		CountingLogger logger = new CountingLogger();
		ModeMonitor monitor = new ModeMonitor(ha, new GlobalConfig { HouseMode = Mode() }, logger,
			new TestScheduler(), Periods(), () => SunTimes.Unknown, [], Latch());

		ha.SetState(Select, "Natt");   // a live value nothing classifies

		Assert.AreEqual("Natt", monitor.CurrentModeValue);
		Assert.AreEqual(ModeKind.Normal, monitor.ActiveKind);
		_ = monitor.CurrentModeValue;
		_ = monitor.ActiveKind;

		Assert.AreEqual(1, logger.Warnings, "warns once per distinct unclassified value");
	}

	// ---- Retention ----------------------------------------------------------------------------

	[TestMethod]
	public void Retention_NoTrigger_StaysSet()
	{
		Rig rig = Started(startAt: Evening, initialSelect: "Hjemme");
		Activate(rig, "Sover");    // sleep, and Mode()'s Sover has no reset trigger

		Advance(rig, TimeSpan.FromHours(6));   // crosses night (SetsModeId Sover, already Sover) and beyond

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Hjemme"), "nothing resets a retained mode");
	}

	// ---- Period entry → SetsModeId --------------------------------------------------------------

	[TestMethod]
	public void PeriodEntry_SetsMode_FiresOnceAtEntry()
	{
		Rig rig = Started(startAt: new DateTimeOffset(2026, 1, 15, 22, 0, 0, TimeSpan.Zero), initialSelect: "Hjemme");

		Advance(rig, TimeSpan.FromMinutes(90));   // past night@23:00

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "SetsModeId fires exactly once on entry");
	}

	/// <summary>The boundary is its own wake-up, so a slow tick no longer decides how late a period arrives.</summary>
	// At a 300 s tick six boundaries landed between zero and four minutes late, which is why this asserts on the
	// seconds either side of 23:00 and not on the tick.
	[TestMethod]
	public void PeriodEntry_SetsMode_AtTheBoundaryAndNotAtTheNextTick()
	{
		GlobalConfig global = new GlobalConfig { CircadianTickSeconds = 300, HouseMode = Mode() };
		Rig rig = Started(global, startAt: new DateTimeOffset(2026, 1, 15, 22, 59, 0, TimeSpan.Zero), initialSelect: "Hjemme");

		Advance(rig, TimeSpan.FromSeconds(50));
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "night@23:00 has not come round yet");

		Advance(rig, TimeSpan.FromSeconds(15));
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"),
			"the boundary itself, four minutes before the 300 s tick would have reached it");
	}

	/// <summary>A table whose sleep boundary is anchored to sunset, so moving the sun moves the boundary.</summary>
	private static List<TimePeriodConfig> SunAnchoredNight() =>
	[
		new() { Id = "evening", Name = "evening", Start = "18:00", BrightnessPct = 60, ColorTempKelvin = 2700 },
		new() { Id = "night", Name = "night", Start = "sunset", BrightnessPct = 10, ColorTempKelvin = 2200, SetsModeId = "Sover" }
	];

	[TestMethod]
	public void A_Sun_Time_That_Moves_Rearms_The_Boundary_Without_Waiting_For_A_Tick()
	{
		MovableSun sun = new MovableSun();
		sun.SetQuietly(sunrise: new TimeOnly(8, 0), sunset: new TimeOnly(23, 0));
		GlobalConfig global = new GlobalConfig { CircadianTickSeconds = 300, HouseMode = Mode() };
		Rig rig = Started(global, SunAnchoredNight(), sun: sun);

		sun.MoveTo(sunrise: new TimeOnly(8, 0), sunset: new TimeOnly(20, 2));

		Advance(rig, TimeSpan.FromSeconds(125));   // 20:00 -> 20:02:05
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"),
			"night now begins at 20:02, three minutes before the 300 s tick would have looked");
	}

	/// <summary>Without the announcement the tick is what re-arms, which is the behaviour of a house with no sun.</summary>
	[TestMethod]
	public void An_Unwatched_Sun_Waits_For_The_Tick()
	{
		MovableSun sun = new MovableSun();
		sun.SetQuietly(sunrise: new TimeOnly(8, 0), sunset: new TimeOnly(23, 0));
		GlobalConfig global = new GlobalConfig { CircadianTickSeconds = 300, HouseMode = Mode() };
		Rig rig = Started(global, SunAnchoredNight(), sun: sun, watchSun: false);

		sun.MoveTo(sunrise: new TimeOnly(8, 0), sunset: new TimeOnly(20, 2));

		Advance(rig, TimeSpan.FromSeconds(125));   // 20:00 -> 20:02:05
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "the boundary armed at 23:00 has not moved");

		Advance(rig, TimeSpan.FromSeconds(180));   // -> 20:05:05, the first tick
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "the tick is the safety net and still catches it");
	}

	/// <summary>A sun that stops resolving takes its own boundaries out of the table and nothing else.</summary>
	[TestMethod]
	public void A_Sun_That_Becomes_Unreadable_Leaves_The_Monitor_Running()
	{
		MovableSun sun = new MovableSun();
		sun.SetQuietly(sunrise: new TimeOnly(8, 0), sunset: new TimeOnly(20, 2));
		GlobalConfig global = new GlobalConfig { CircadianTickSeconds = 300, HouseMode = Mode() };
		Rig rig = Started(global, SunAnchoredNight(), sun: sun);

		sun.MoveTo(sunrise: null, sunset: null);

		Advance(rig, TimeSpan.FromSeconds(600));   // past both the moved boundary and two ticks
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "night cannot be placed, so no boundary is crossed");

		Activate(rig, "Borte");
		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind, "the monitor is still reading the select");
	}

	[TestMethod]
	public void PeriodEntry_SetsMode_NotWhenAlreadyThatMode()
	{
		Rig rig = Started(startAt: new DateTimeOffset(2026, 1, 15, 22, 0, 0, TimeSpan.Zero), initialSelect: "Sover");

		Advance(rig, TimeSpan.FromMinutes(90));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "the select is already on Sover; no redundant set");
	}

	[TestMethod]
	public void PeriodEntry_SetsMode_HumanOverrideMidPeriodStands()
	{
		Rig rig = Started(startAt: new DateTimeOffset(2026, 1, 15, 22, 0, 0, TimeSpan.Zero), initialSelect: "Hjemme");

		Advance(rig, TimeSpan.FromMinutes(90));    // past night@23:00 → one Sover set
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"));

		Activate(rig, "Hjemme");                   // a human overrides mid-night
		Advance(rig, TimeSpan.FromMinutes(45));    // stays in night (to ~00:15)

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "entry is edge-triggered; the override stands");
	}

	// ---- Restart across a period boundary ------------------------------------------------------

	// 23:30, half an hour into night, whose SetsModeId is Sover. Every restart test starts here and varies only
	// which period the note says the previous run ended in.
	private static readonly DateTimeOffset HalfPastNight = new(2026, 1, 15, 23, 30, 0, TimeSpan.Zero);

	// Entry is edge-triggered, so a boundary crossed during an outage is a boundary nothing noticed.
	[TestMethod]
	public void StartAfterABoundaryWentBy_AppliesSetsMode_OnTheFirstTick()
	{
		Rig rig = Started(startAt: HalfPastNight, initialSelect: "Hjemme", lastPeriod: EndedIn("evening"));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "nothing is written before the first tick");

		Advance(rig, TimeSpan.FromMinutes(1));   // one tick, no boundary crossed while running

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "night began while the engine was down, so night's mode applies");
	}

	// The select's echo is asynchronous, so the flag has to be the guard, not the select's own value.
	[TestMethod]
	public void StartAfterABoundaryWentBy_AppliesSetsMode_OnlyOnce()
	{
		Rig rig = Started(startAt: HalfPastNight, initialSelect: "Hjemme", lastPeriod: EndedIn("evening"));

		Advance(rig, TimeSpan.FromMinutes(30));   // thirty ticks, still inside night

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "one call, however many ticks pass with HA silent");
	}

	// The protection against overruling a person is the boundary test, not the standing mode.
	[TestMethod]
	public void StartAfterABoundaryWentBy_AppliesSetsMode_OverANonNormalMode()
	{
		Rig rig = Started(startAt: HalfPastNight, initialSelect: "Gjester", lastPeriod: EndedIn("evening"));

		Advance(rig, TimeSpan.FromMinutes(5));

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "night began; night's mode wins over the standing option");
	}

	// A save rebuilds the engine, and an edit to the schedule can put a different period in force than the note
	// names. That looks exactly like a boundary crossed during an outage, and it is not one.
	[TestMethod]
	public void ASettingsSave_DoesNotApplyAPeriodsMode_AsIfABoundaryHadGoneBy()
	{
		Rig rig = Started(startAt: HalfPastNight, initialSelect: "Hjemme", lastPeriod: EndedIn("evening"),
			afterSave: true);

		Advance(rig, TimeSpan.FromMinutes(30));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"),
			"the engine was running the whole time; saving a schedule is not a boundary it slept through");
	}

	// The case a deploy produces most of the time.
	[TestMethod]
	public void StartInsideTheSamePeriod_LeavesAHandSetModeAlone()
	{
		Rig rig = Started(startAt: HalfPastNight, initialSelect: "Gjester", lastPeriod: EndedIn("night"));

		Advance(rig, TimeSpan.FromMinutes(30));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "same period as when it stopped: nothing happened to act on");
	}

	// The first start after the ids are renumbered: the note holds an id no period has any more.
	[TestMethod]
	public void StartWithANoteNamingNoPeriod_ReadsAsUnknown_AndSetsNoMode()
	{
		List<TimePeriodConfig> keyed =
		[
			new() { Id = "period_001", Name = "morning", Start = "06:30" },
			new() { Id = "period_002", Name = "evening", Start = "18:00" },
			new() { Id = "period_003", Name = "night", Start = "23:00", SetsModeId = "Sover" }
		];

		Rig rig = Started(startAt: HalfPastNight, periods: keyed, initialSelect: "Gjester", lastPeriod: EndedIn("evening-bbbb"));

		Advance(rig, TimeSpan.FromMinutes(30));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "an id naming no period is unknown, not a boundary crossed while stopped");
		Assert.AreEqual(0, rig.Ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option"),
			"the mode a person chose is left alone");
	}

	[TestMethod]
	public void StartWithNoNoteOfThePreviousRun_AppliesNothing()
	{
		Rig rig = Started(startAt: HalfPastNight, initialSelect: "Hjemme", lastPeriod: new FakeLastPeriodStore());

		Advance(rig, TimeSpan.FromMinutes(30));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "nothing is assumed from an absent note");
	}

	// The store is an interface a host supplies, so the monitor catches anyway: a throw out of Start or the tick
	// takes the engine with it.
	[TestMethod]
	public void StartWithAnUnreadableNote_DoesNotThrow_AndAppliesNothing()
	{
		Rig rig = Started(startAt: HalfPastNight, initialSelect: "Hjemme", lastPeriod: new ThrowingLastPeriodStore());

		Advance(rig, TimeSpan.FromMinutes(30));   // the write throws on every period change too

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "an unreadable note reads as 'we do not know'");
	}

	[TestMethod]
	public void ThePeriodIsRecorded_OnceWhenItChanges()
	{
		Rig rig = Started(startAt: new DateTimeOffset(2026, 1, 15, 22, 55, 0, TimeSpan.Zero),
			initialSelect: "Hjemme", lastPeriod: EndedIn("evening"));

		Advance(rig, TimeSpan.FromMinutes(3));   // three ticks, all still in evening
		CollectionAssert.AreEqual(Array.Empty<string>(), rig.LastPeriod.Saved,
			"the note already says evening, so there is nothing to write");

		Advance(rig, TimeSpan.FromMinutes(30));   // crosses 23:00 into night, then ticks on inside it
		CollectionAssert.AreEqual(new[] { "night" }, rig.LastPeriod.Saved,
			"one write on the change, and none for the ticks that follow it");
	}

	[TestMethod]
	public void StartAfterABoundaryWentBy_WithoutSetsMode_WritesNothing()
	{
		// evening@18:00 carries no SetsModeId; the note says the last run ended in morning.
		Rig rig = Started(startAt: Evening, initialSelect: "Hjemme", lastPeriod: EndedIn("morning"));

		Advance(rig, TimeSpan.FromMinutes(30));

		Assert.AreEqual(0, rig.Ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option"));
	}

	// Routing the restart through the entry path would cancel a retained Away or Guest mode as a side effect of a deploy.
	[TestMethod]
	public void StartAfterABoundaryWentBy_DoesNotFireThePeriodStartReset()
	{
		HouseModeConfig mode = Mode();
		mode.OptionFor("Borte")!.ResetOnPeriodStartId = "night";
		GlobalConfig global = new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode };

		Rig rig = Started(global, startAt: HalfPastNight, initialSelect: "Borte", lastPeriod: EndedIn("evening"));

		Advance(rig, TimeSpan.FromMinutes(30));

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "the boundary went by, so night's mode is applied");
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Hjemme"), "but the engine restarted mid-night; it did not enter night");
	}

	// After a Home Assistant restart an input_select can read unavailable for a while, and the restart's one chance
	// must not be spent on it.
	[TestMethod]
	public void StartAfterABoundaryWentBy_WaitsForASelectThatIsNotAnsweringYet()
	{
		Rig rig = Started(startAt: HalfPastNight, initialSelect: "unavailable", lastPeriod: EndedIn("evening"));

		Advance(rig, TimeSpan.FromMinutes(5));
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "nothing is written over a select that has not answered");

		rig.Ha.SetState(Select, "Hjemme");
		Advance(rig, TimeSpan.FromMinutes(1));

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "once it answers, the boundary it missed is acted on");
	}

	[TestMethod]
	public void StartJustBeforeABoundary_EntersNormally_WithoutDoubleSetting()
	{
		Rig rig = Started(startAt: new DateTimeOffset(2026, 1, 15, 22, 59, 30, TimeSpan.Zero),
			initialSelect: "Hjemme", lastPeriod: EndedIn("morning"));

		Advance(rig, TimeSpan.FromMinutes(5));   // the first tick lands inside night, having crossed 23:00

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "entry did the work; the restart rule did not repeat it");
	}

	// ---- Period-start reset -------------------------------------------------------------------

	[TestMethod]
	public void PeriodReset_EnteringNamedPeriod_ResetsToNormal()
	{
		HouseModeConfig mode = Mode();
		mode.OptionFor("Sover")!.ResetOnPeriodStartId = "morning";
		GlobalConfig global = new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode };

		Rig rig = Started(global, startAt: new DateTimeOffset(2026, 1, 16, 6, 0, 0, TimeSpan.Zero), initialSelect: "Sover");

		Advance(rig, TimeSpan.FromMinutes(40));   // past morning@06:30

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"), "the waking period ends the night");
	}

	[TestMethod]
	public void PeriodEntry_IssuesOneInstructionToTheSelect_NotTwo()
	{
		// The boundary both sets a mode of its own and is the reset trigger of the mode standing when it arrives.
		HouseModeConfig mode = Mode();
		mode.OptionFor("Sover")!.ResetOnPeriodStartId = "morning";

		List<TimePeriodConfig> periods = Periods();
		periods.Single(period => period.Name == "morning").SetsModeId = "Gjester";

		Rig rig = Started(new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode }, periods,
			startAt: new DateTimeOffset(2026, 1, 16, 6, 0, 0, TimeSpan.Zero), initialSelect: "Sover");

		Advance(rig, TimeSpan.FromMinutes(40));   // past morning@06:30

		Assert.AreEqual(1, rig.Ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option"),
			"two writes to one select in one call means the later one silently wins while both claim success");
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Gjester"),
			"the period's own mode switch is what that boundary says, so the reset does not run over it");
	}

	// ---- Presence reset -----------------------------------------------------------------------

	private static GlobalConfig AwayResetsOnPresence(IReadOnlyList<string> sensors)
	{
		HouseModeConfig mode = Mode();
		HouseModeOptionConfig borte = mode.OptionFor("Borte")!;
		borte.ResetOnPresence = true;
		borte.ResetPresenceSensors = [.. sensors];
		borte.ResetPresenceGraceMinutes = 15;
		return new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode };
	}

	[TestMethod]
	public void PresenceReset_WithinGrace_Ignored_ThenAfterGrace_Resets()
	{
		Rig rig = Started(AwayResetsOnPresence([Gang]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(5));
		rig.Ha.Trigger(Gang, "on");
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Hjemme"), "presence inside the grace is ignored");

		// Quiet again before the grace runs out, so nothing is being held when it does.
		rig.Ha.Trigger(Gang, "off");

		Advance(rig, TimeSpan.FromMinutes(11));    // now 16 min after activation
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Hjemme"), "the grace ran out with nothing reading presence");

		rig.Ha.Trigger(Gang, "on");                // a fresh turn-on after the grace
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"), "a fresh arrival after the grace resets");
	}

	[TestMethod]
	public void PresenceReset_SensorStillOnWhenTheGraceEnds_ResetsOnce()
	{
		// The one report Home Assistant makes about a sensor that comes on and stays on lands inside the grace. With
		// nothing looking again, the occupant who triggered the away mode is shut in it for the whole of their stay.
		Rig rig = Started(AwayResetsOnPresence([Gang]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(5));
		rig.Ha.Trigger(Gang, "on");                // turns on inside the grace, and stays on
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Hjemme"), "presence inside the grace is still ignored");

		Advance(rig, TimeSpan.FromMinutes(11));    // now 16 min after activation

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"), "a sensor still reading presence when the grace ends resets");

		Activate(rig, "Hjemme");                   // Home Assistant reporting the engine's own write back
		Assert.AreEqual(ModeKind.Normal, rig.Monitor.ActiveKind, "the house is home again");

		Advance(rig, TimeSpan.FromHours(2));       // the sensor is on the whole time

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"), "one look, not a poll: the reset does not repeat");
	}

	[TestMethod]
	public void PresenceReset_UnavailableSensorWhenTheGraceEnds_HoldsNothing()
	{
		Rig rig = Started(AwayResetsOnPresence([Gang]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");

		rig.Ha.Trigger(Gang, "unavailable");
		Advance(rig, TimeSpan.FromMinutes(20));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Hjemme"),
			"a sensor that has stopped answering reports no presence, so it holds nothing");
	}

	[TestMethod]
	public void PresenceReset_TrackerAlreadyHomeWhenTheGraceEnds_DoesNotReset()
	{
		// A phone that never left sits at "home" for ever. Reading that as presence held would cancel every away
		// mode the moment its grace ran out, and the house could never be away at all.
		Rig rig = Started(AwayResetsOnPresence([Tracker]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Tracker, "home"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(30));

		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind, "the house stays away");
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Hjemme"),
			"a tracker already at home is not an arrival, so the grace running out changes nothing");
	}

	[TestMethod]
	public void PresenceReset_PersonArrivingHome_Counts()
	{
		Rig rig = Started(AwayResetsOnPresence([Person]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Person, "not_home"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(20));
		rig.Ha.Trigger(Person, "home");

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"), "a person transitioning to home is an arrival");
	}

	[TestMethod]
	public void PresenceReset_DeviceTrackerArrivingHome_Counts()
	{
		Rig rig = Started(AwayResetsOnPresence([Tracker]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Tracker, "not_home"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(20));
		rig.Ha.Trigger(Tracker, "home");

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"),
			"a device_tracker transitioning to home is an arrival, not an on/off edge");
	}

	// ---- arriving home: a reset counts as done the moment it is written -------------------------

	[TestMethod]
	public void PresenceReset_LeavesAwayOnTheWriteItself_NotOnTheEcho()
	{
		Rig rig = Started(AwayResetsOnPresence([Gang]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");
		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind);

		Advance(rig, TimeSpan.FromMinutes(20));
		rig.Ha.Trigger(Gang, "on");

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"), "the arrival wrote the select");
		Assert.AreEqual(ModeKind.Normal, rig.Monitor.ActiveKind,
			"the house is home on the first movement; nothing waits for Home Assistant to report the select back");
	}

	[TestMethod]
	public void AnAssumedResetIsDropped_WhenTheSelectNeverTakesIt()
	{
		Rig rig = Started(AwayResetsOnPresence([Gang]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(20));
		rig.Ha.Trigger(Gang, "on");
		Assert.AreEqual(ModeKind.Normal, rig.Monitor.ActiveKind);

		// The select never moves: the write was lost. One tick later its own value is the answer again.
		Advance(rig, TimeSpan.FromMinutes(2));

		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind,
			"the select remains the source of truth, so a reading that disagrees wins over the assumption");
	}

	[TestMethod]
	public void AnAssumedReset_IsBeatenByThePersonMovingTheDialToSomethingElse()
	{
		Rig rig = Started(AwayResetsOnPresence([Gang]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(20));
		rig.Ha.Trigger(Gang, "on");
		Assert.AreEqual(ModeKind.Normal, rig.Monitor.ActiveKind);

		Activate(rig, "Sover");

		Assert.AreEqual(ModeKind.Sleep, rig.Monitor.ActiveKind,
			"the select moved to a third value, which is newer than anything the engine assumed");
	}

	// A control: it holds with or without the assumption, and is here so the pair either side of it mean something.
	[TestMethod]
	public void TheEchoOfAnAssumedReset_WritesTheSelectNoSecondTime()
	{
		Rig rig = Started(AwayResetsOnPresence([Gang]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(20));
		rig.Ha.Trigger(Gang, "on");

		Activate(rig, "Hjemme");   // Home Assistant reporting the engine's own write back
		Advance(rig, TimeSpan.FromMinutes(2));

		Assert.AreEqual(ModeKind.Normal, rig.Monitor.ActiveKind, "the echo settles what was already true");
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"), "and it does not write the select a second time");
	}

	// ---- auto-away by inactivity ---------------------------------------------------------------

	private static GlobalConfig AwayActivatesOnNoMotion(int minutes)
	{
		HouseModeConfig mode = Mode();
		mode.OptionFor("Borte")!.ActivateAfterNoMotionMinutes = minutes;
		return new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode };
	}

	// A single all-day period, so period entry and SetsModeId never interfere with the idle-timer tests.
	private static List<TimePeriodConfig> FlatPeriod() =>
		[new() { Id = "all", Name = "all", Start = "00:00", BrightnessPct = 50, ColorTempKelvin = 3000 }];

	[TestMethod]
	public void NoMotionActivation_AfterIdleWindow_SwitchesToTheMode_Once()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(360), periods: FlatPeriod(), motion: [Gang],
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));

		Advance(rig, TimeSpan.FromHours(5));
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Borte"), "before six quiet hours, nothing happens");

		Advance(rig, TimeSpan.FromHours(2));   // now seven hours idle
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Borte"),
			"six hours with no motion switches the house to Borte, and the latch holds it to one call");
	}

	[TestMethod]
	public void NoMotionActivation_MotionRestartsTheClock()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(360), periods: FlatPeriod(), motion: [Gang],
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));

		Advance(rig, TimeSpan.FromHours(5));
		rig.Ha.Trigger(Gang, "on");            // motion restarts the six-hour clock
		rig.Ha.Trigger(Gang, "off");

		Advance(rig, TimeSpan.FromHours(5));    // only five hours since the motion
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Borte"), "motion restarted the clock");

		Advance(rig, TimeSpan.FromHours(2));    // now past six hours since the motion
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Borte"), "a fresh six quiet hours activates");
	}

	[TestMethod]
	public void NoMotionActivation_AlreadyOnTheMode_DoesNothing()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(360), periods: FlatPeriod(), motion: [Gang],
			startAt: Evening, initialSelect: "Borte", seed: ha => ha.SetState(Gang, "off"));

		Advance(rig, TimeSpan.FromHours(7));
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Borte"), "already standing on Borte — no redundant switch");
	}

	// After a power cut every sensor reads unavailable, and the house must not go away because none of them can see.
	[TestMethod]
	public void NoMotionActivation_CountsNoQuietWhileEverySensorIsUnavailable()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(30), periods: FlatPeriod(), motion: [Gang],
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "unavailable"));

		Advance(rig, TimeSpan.FromHours(7));
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Borte"), "no quiet is measured while nothing can see");

		rig.Ha.SetState(Gang, "off");
		Advance(rig, TimeSpan.FromMinutes(20));
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Borte"), "the quiet spell starts when a sensor answers");

		Advance(rig, TimeSpan.FromMinutes(15));
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Borte"));
	}

	// NetDaemon's scheduler never runs a periodic job again once it has thrown.
	[TestMethod]
	public void A_House_Tick_That_Throws_Does_Not_Stop_The_Next_One()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(30), periods: FlatPeriod(), motion: [Gang],
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));

		rig.Ha.FailRead = id => id == Gang ? new InvalidOperationException("sensor read failed") : null;
		Advance(rig, TimeSpan.FromMinutes(1));
		rig.Ha.FailRead = null;

		Advance(rig, TimeSpan.FromMinutes(40));
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Borte"), "the ticks after the one that threw still run the house");
	}

	[TestMethod]
	public void NoMotionActivation_DoesNothingWhenNoMotionSensorsResolve()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(30), periods: FlatPeriod(), startAt: Evening, initialSelect: "Hjemme");

		Advance(rig, TimeSpan.FromHours(7));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Borte"),
			"with nothing watching for movement there is no quiet to measure, which is what the start-up warning says");
	}

	[TestMethod]
	public void PresenceReset_ToggleOff_DoesNotSubscribe_EvenWithSensorsListed()
	{
		HouseModeConfig mode = Mode();
		HouseModeOptionConfig borte = mode.OptionFor("Borte")!;
		borte.ResetOnPresence = false;         // the toggle is off
		borte.ResetPresenceSensors = [Gang];   // but a sensor is listed
		GlobalConfig global = new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode };

		Rig rig = Started(global, startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(30));
		rig.Ha.Trigger(Gang, "on");

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Hjemme"),
			"ResetOnPresence off means no subscription — a listed sensor alone must not reset");
	}

	[TestMethod]
	public void PresenceReset_EmptyList_UsesAreaMotionUnion()
	{
		Rig rig = Started(AwayResetsOnPresence([]), periods: Periods(), motion: [Kjokken],
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Kjokken, "off"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(20));
		rig.Ha.Trigger(Kjokken, "on");

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"), "an empty sensor list resets on any area motion sensor");
	}

	// ---- what a restart is not ------------------------------------------------------------------

	[TestMethod]
	public void Start_ReadsWhenTheModeWasSet_RatherThanStampingTheRestart()
	{
		// The mode was chosen forty minutes ago and the engine has only just been rebuilt by a save.
		Rig rig = Started(AwayResetsOnPresence([Gang]), startAt: Evening, initialSelect: "Hjemme",
			seed: ha =>
			{
				ha.SetState(Gang, "off");
				ha.SetStateReportedAt(Select, "Borte", Evening - TimeSpan.FromMinutes(40));
			});

		rig.Ha.Trigger(Gang, "on");

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"),
			"the fifteen-minute grace ran out long before the rebuild, so an arrival now resets");
	}

	[TestMethod]
	public void Start_ReadsWhenAnythingLastMoved_RatherThanStampingTheRestart()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(30), periods: FlatPeriod(), motion: [Gang],
			startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetStateReportedAt(Gang, "off", Evening - TimeSpan.FromHours(2)));

		Advance(rig, TimeSpan.FromMinutes(2));

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Borte"),
			"the house has been quiet for two hours, whatever time the engine happened to start");
	}

	// ---- ActivateWhileOn overlay --------------------------------------------------------------

	private static GlobalConfig WithActivation(string optionValue, params string[] entities)
	{
		HouseModeConfig mode = Mode();
		mode.OptionFor(optionValue)!.ActivateWhileOn = [.. entities];
		return new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode };
	}

	[TestMethod]
	public void ActivateWhileOn_EntityOn_OverridesSelect()
	{
		Rig rig = Build(WithActivation("Borte", SleepToggle));
		rig.Ha.SetState(Select, "Hjemme");
		rig.Ha.SetState(SleepToggle, "off");

		Assert.AreEqual(ModeKind.Normal, rig.Monitor.ActiveKind, "with the entity off the select decides");
		Assert.IsNull(rig.Monitor.ActiveScene);

		rig.Ha.SetState(SleepToggle, "on");
		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind, "the entity on forces Borte over the select's Hjemme");
		Assert.AreEqual("scene.borte", rig.Monitor.ActiveScene, "the effective option's scene is applied");
	}

	[TestMethod]
	public void ActivateWhileOn_Empty_LeavesSelectDeciding()
	{
		Rig rig = Build();   // Mode() lists no ActivateWhileOn anywhere
		rig.Ha.SetState(Select, "Borte");
		rig.Ha.SetState(SleepToggle, "on");   // an unrelated toggle is on

		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind, "empty ActivateWhileOn lists leave the select in charge");
	}

	[TestMethod]
	public void ActivateWhileOn_OnANormalOption_ForcesNothing()
	{
		Rig rig = Build(WithActivation("Hjemme", SleepToggle));
		rig.Ha.SetState(Select, "Borte");
		rig.Ha.SetState(SleepToggle, "on");

		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind, "a Normal option uses no forcing entities, whatever the file says");
	}

	[TestMethod]
	public void ActivateWhileOn_TwoActive_FirstOptionInListWins()
	{
		HouseModeConfig mode = Mode();   // list order: Hjemme, Sover, Borte, Gjester
		mode.OptionFor("Sover")!.ActivateWhileOn = [SleepToggle];
		mode.OptionFor("Gjester")!.ActivateWhileOn = [GuestToggle];
		Rig rig = Build(new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode });

		rig.Ha.SetState(Select, "Hjemme");
		rig.Ha.SetState(SleepToggle, "on");
		rig.Ha.SetState(GuestToggle, "on");

		Assert.AreEqual(ModeKind.Sleep, rig.Monitor.ActiveKind, "Sover precedes Gjester in the options list, so it wins");
	}

	[TestMethod]
	public void ActivateWhileOn_DoesNotWriteSelect_ButRepublishesOnChange()
	{
		Rig rig = Started(WithActivation("Borte", SleepToggle), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(SleepToggle, "off"));

		int changes = 0;
		using IDisposable subscription = rig.Monitor.Changed.Subscribe(_ => changes++);

		rig.Ha.Trigger(SleepToggle, "on");

		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind, "the mode re-evaluates when the listed entity turns on");
		Assert.IsTrue(changes >= 1, "a state change on a listed entity republishes house state");
		Assert.AreEqual(0, rig.Ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option"),
			"the overlay never writes the select back — no feedback loop");
	}

	// ---- what is forcing the mode --------------------------------------------------------------

	[TestMethod]
	public void Forced_SelectAlone_ReportsNothingForcing()
	{
		Rig rig = Build(WithActivation("Borte", SleepToggle));
		rig.Ha.SetState(Select, "Borte");
		rig.Ha.SetState(SleepToggle, "off");

		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind, "the select says Borte and nothing is overriding it");
		Assert.IsNull(rig.Monitor.Forced, "a mode somebody chose at the select is not a forced mode");
	}

	[TestMethod]
	public void Forced_WhileEntityOn_NamesTheEntityAndItsState()
	{
		Rig rig = Build(WithActivation("Borte", SleepToggle));
		rig.Ha.SetState(Select, "Hjemme");
		rig.Ha.SetState(SleepToggle, "on");

		ForcedMode forced = rig.Monitor.Forced!;

		Assert.IsNotNull(forced, "an entity holding Away over the select's Hjemme is a forced mode");
		Assert.AreEqual(ModeForceSource.WhileEntityOn, forced.Source);
		Assert.AreEqual(ModeKind.Away, forced.Kind);
		Assert.AreEqual("Borte", forced.OptionValue);
		Assert.AreEqual(SleepToggle, forced.EntityId, "the entity is named, or the reader is left hunting the house");
		Assert.AreEqual("on", forced.EntityState);
	}

	// Pinned verbatim: the sentence is the diagnosis, so its wording is the contract.
	[TestMethod]
	public void Forced_Describe_NamesTheEntityAndItsStateInOneSentence()
	{
		Rig rig = Build(WithActivation("Borte", "input_boolean.occupancy"));
		rig.Ha.SetState(Select, "Hjemme");
		rig.Ha.SetState("input_boolean.occupancy", "on");

		Assert.AreEqual(
			"Away mode is forced while input_boolean.occupancy is on.",
			rig.Monitor.Forced!.Describe());
	}

	[TestMethod]
	public void Forced_WhileEntityOn_ReportsSleepAsReadilyAsAway()
	{
		Rig rig = Build(WithActivation("Sover", SleepToggle));
		rig.Ha.SetState(Select, "Hjemme");
		rig.Ha.SetState(SleepToggle, "on");

		ForcedMode forced = rig.Monitor.Forced!;

		Assert.AreEqual(ModeKind.Sleep, forced.Kind);
		Assert.AreEqual("Sleep mode is forced while input_boolean.sover is on.", forced.Describe());
	}

	[TestMethod]
	public void Forced_EntityGoesOff_StopsReportingAForce()
	{
		Rig rig = Started(WithActivation("Borte", SleepToggle), startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(SleepToggle, "on"));

		Assert.IsNotNull(rig.Monitor.Forced);

		rig.Ha.Trigger(SleepToggle, "off");

		Assert.IsNull(rig.Monitor.Forced, "with the entity off the select decides again, and nothing is forced");
	}

	[TestMethod]
	public void Forced_NoMotionActivation_IsReportedAsTheEnginesDoing()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(360), periods: FlatPeriod(), motion: [Gang],
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));

		Advance(rig, TimeSpan.FromHours(7));
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Borte"), "seven quiet hours switched the house");

		// Home Assistant echoes the write back, as it would in the house.
		rig.Ha.Trigger(Select, "Borte");

		ForcedMode forced = rig.Monitor.Forced!;

		Assert.IsNotNull(forced, "a mode the idle timer wrote is the engine's doing, not a household decision");
		Assert.AreEqual(ModeForceSource.NoMotionTimeout, forced.Source);
		Assert.AreEqual(ModeKind.Away, forced.Kind);
		Assert.IsNull(forced.EntityId, "no entity is holding it — the house simply went quiet");
		Assert.AreEqual(
			"Borte was set after the configured time without movement.",
			forced.Describe());
	}

	[TestMethod]
	public void Forced_NoMotionActivation_ClaimEndsWhenTheSelectMovesAway()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(360), periods: FlatPeriod(), motion: [Gang],
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));

		Advance(rig, TimeSpan.FromHours(7));
		rig.Ha.Trigger(Select, "Borte");
		Assert.IsNotNull(rig.Monitor.Forced);

		// The dial is turned back, and the engine's claim on the value goes with it.
		rig.Ha.Trigger(Select, "Hjemme");
		Assert.IsNull(rig.Monitor.Forced);

		rig.Ha.Trigger(Select, "Borte");
		Assert.IsNull(rig.Monitor.Forced, "a hand-set Borte is not the idle rule's, whatever the rule did earlier");
	}

	// ---- the period select ---------------------------------------------------------------------

	private const string PeriodSelect = "input_select.tid_pa_dagen";

	private static GlobalConfig WithPeriodSelect(PeriodAuthority authority, params (string Value, string Period)[] options) =>
		new()
		{
			CircadianTickSeconds = 60,
			HouseMode = Mode(),
			PeriodSelect = new PeriodSelectConfig
			{
				Entity = PeriodSelect,
				Authority = authority,
				Options = [.. options.Select(row => new PeriodSelectOptionConfig { Value = row.Value, PeriodId = row.Period })]
			}
		};

	/// <summary>The three periods of <see cref="Periods"/>, mapped to a Norwegian dropdown.</summary>
	private static (string Value, string Period)[] PeriodsInNorwegian() =>
		[("Morgen", "morning"), ("Kveld", "evening"), ("Natt", "night")];

	/// <summary>A schedule carrying a daytime period, for the tests that need an option the clock disagrees with.</summary>
	private static List<TimePeriodConfig> PeriodsWithDay() =>
	[
		new() { Id = "morning", Name = "morning", Start = "06:30", BrightnessPct = 60, ColorTempKelvin = 3000 },
		new() { Id = "day", Name = "day", Start = "10:00", BrightnessPct = 80, ColorTempKelvin = 4000 },
		new() { Id = "evening", Name = "evening", Start = "18:00", BrightnessPct = 60, ColorTempKelvin = 2700 },
		new() { Id = "night", Name = "night", Start = "23:00", BrightnessPct = 10, ColorTempKelvin = 2200, SetsModeId = "Sover" }
	];

	/// <summary>Every period of <see cref="PeriodsWithDay"/>, mapped: no option here folds to nothing.</summary>
	private static (string Value, string Period)[] PeriodsWithDayInNorwegian() =>
		[("Morgen", "morning"), ("Dag", "day"), ("Kveld", "evening"), ("Natt", "night")];

	private static int PeriodSelectCalls(FakeHaContext ha, string option) =>
		ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option"
			&& c.Target?.EntityIds?.Contains(PeriodSelect) == true && c.Option() == option);

	private static int AnyPeriodSelectCalls(FakeHaContext ha) =>
		ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option"
			&& c.Target?.EntityIds?.Contains(PeriodSelect) == true);

	[TestMethod]
	public void PeriodSelect_UnderOurAuthority_IsWrittenAtStart_AndLeftAloneOnceItEchoes()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.AdaptiveLighting, PeriodsInNorwegian()),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Morgen"));

		Advance(rig, TimeSpan.FromMinutes(1));

		// Two: once from Start, once from the tick. The fake never echoes, so the tick still disagrees and asks again.
		Assert.AreEqual(2, PeriodSelectCalls(rig.Ha, "Kveld"), "20:00 is the evening period, and the select says so");

		// Home Assistant echoes the write back, as it would in the house.
		rig.Ha.Trigger(PeriodSelect, "Kveld");
		Advance(rig, TimeSpan.FromMinutes(5));

		Assert.AreEqual(2, PeriodSelectCalls(rig.Ha, "Kveld"),
			"the write is idempotent — a select already showing the period is left alone");
	}

	// Start writes it because SchedulePeriodic's first callback is a whole tick away: at a 300 s tick a restart
	// mid-period leaves the select naming the previous period for five minutes.
	[TestMethod]
	public void PeriodSelect_UnderOurAuthority_IsWrittenBeforeTheFirstTick()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.AdaptiveLighting, PeriodsInNorwegian()),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Morgen"));

		Assert.AreEqual(1, PeriodSelectCalls(rig.Ha, "Kveld"), "written on Start, with no tick advanced at all");
	}

	[TestMethod]
	public void PeriodSelect_UnderOurAuthority_FollowsTheBoundary()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.AdaptiveLighting, PeriodsInNorwegian()),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Kveld"));

		Advance(rig, TimeSpan.FromHours(2) + TimeSpan.FromMinutes(59));   // 22:59, still the evening
		Assert.AreEqual(0, AnyPeriodSelectCalls(rig.Ha), "the evening is already showing, so nothing is written");

		Advance(rig, TimeSpan.FromMinutes(1));   // 23:00, one tick inside the night

		Assert.AreEqual(1, PeriodSelectCalls(rig.Ha, "Natt"), "the boundary moved, so the mirror moved with it");

		rig.Ha.Trigger(PeriodSelect, "Natt");   // Home Assistant echoes it back
		Advance(rig, TimeSpan.FromMinutes(30));

		Assert.AreEqual(1, PeriodSelectCalls(rig.Ha, "Natt"), "and then it is left alone for the rest of the period");
	}

	// The write compares against what the select reads, not against what was last asked for, so a select that
	// never echoes is asked again on every tick. The log line is bounded separately, on the distinct option.
	[TestMethod]
	public void PeriodSelect_UnderOurAuthority_AsksAgainWhileTheSelectStillDisagrees()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.AdaptiveLighting, PeriodsInNorwegian()),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Morgen"));

		Advance(rig, TimeSpan.FromMinutes(3));   // three ticks, and the select never moves

		Assert.AreEqual(4, PeriodSelectCalls(rig.Ha, "Kveld"),
			"the Start write plus one per tick: a write that landed nowhere is retried, so the mirror cannot be "
			+ "left silently wrong");
	}

	// A remembered "already asked for this" latch would make a hand-moved select, and one that came back from a
	// Home Assistant restart on the wrong option, permanently wrong.
	[TestMethod]
	public void PeriodSelect_UnderOurAuthority_CorrectsADriftedSelect()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.AdaptiveLighting, PeriodsInNorwegian()),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Kveld"));

		Advance(rig, TimeSpan.FromMinutes(1));
		Assert.AreEqual(0, AnyPeriodSelectCalls(rig.Ha));

		rig.Ha.Trigger(PeriodSelect, "Morgen");   // somebody turns the dial at eight in the evening

		Assert.AreEqual(1, PeriodSelectCalls(rig.Ha, "Kveld"),
			"the flip is seen at once, and the engine says what the period actually is");
	}

	// The pause is shared per select for the whole process, and tests run in parallel, so each looping test owns
	// its select.
	private static GlobalConfig LoopingPeriodSelect(string entity)
	{
		GlobalConfig global = WithPeriodSelect(PeriodAuthority.AdaptiveLighting, PeriodsInNorwegian());
		global.PeriodSelect!.Entity = entity;
		return global;
	}

	private static Rig LoopingRig(string entity, DateTimeOffset startAt, ILogger logger, out Action pump)
	{
		Queue<string> echoes = new();

		Rig rig = Build(LoopingPeriodSelect(entity), startAt: startAt,
			seed: ha =>
			{
				ha.SetState(Select, "Hjemme");
				ha.SetState(entity, "Morgen");
			},
			logger: logger);

		rig.Ha.WhenCalled = call =>
		{
			if (call.Target?.EntityIds?.Contains(entity) == true && call.Option() is { } option)
				echoes.Enqueue(option);
		};

		// Drained here, not inside the call, so an unbounded loop ends the test instead of the stack.
		pump = () =>
		{
			for (int round = 0; round < 500 && echoes.TryDequeue(out string? written); round++)
			{
				rig.Ha.Trigger(entity, written);
				rig.Ha.Trigger(entity, "Morgen");
			}
		};

		return rig;
	}

	private static int SelectCallsTo(FakeHaContext ha, string entity, string option) =>
		ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option"
			&& c.Target?.EntityIds?.Contains(entity) == true && c.Option() == option);

	// Something outside the engine sets the select back after every write. Each flip is a state change the engine
	// answers with another write, so unbounded this runs at Home Assistant's round-trip speed.
	[TestMethod]
	public void PeriodSelect_SetBackAfterEveryWrite_StopsAfterAFewWrites_WarnsOnce_ReportsThePause_AndTriesAgainLater()
	{
		const string Looping = "input_select.looping_period";
		RecordingLogger logger = new();
		Rig rig = LoopingRig(Looping, Evening, logger, out Action pump);

		rig.Monitor.Start();
		pump();

		Assert.AreEqual(3, SelectCallsTo(rig.Ha, Looping, "Kveld"), "three writes, then it stops asking");
		Assert.IsTrue(SelectWrites.IsPaused(Looping, rig.Scheduler.Now), "the page reads the pause from here");
		Assert.IsFalse(SelectWrites.IsPaused("input_select.another_select", rig.Scheduler.Now), "only the select that looped");
		Assert.AreEqual(1, logger.Warnings.Count, "one warning for the whole burst");
		StringAssert.Contains(logger.Warnings[0], Looping);
		StringAssert.Contains(logger.Warnings[0], "'Morgen'");
		StringAssert.Contains(logger.Warnings[0], "'Kveld'");

		Advance(rig, TimeSpan.FromMinutes(4));
		pump();
		Assert.AreEqual(3, SelectCallsTo(rig.Ha, Looping, "Kveld"), "the ticks inside the pause write nothing");
		Assert.IsTrue(SelectWrites.IsPaused(Looping, rig.Scheduler.Now), "still paused inside the five minutes");

		Advance(rig, TimeSpan.FromMinutes(1));   // the tick at the end of the pause
		pump();
		Assert.AreEqual(6, SelectCallsTo(rig.Ha, Looping, "Kveld"), "after the pause it tries again, and stops again");
		Assert.AreEqual(2, logger.Warnings.Count, "one warning per pause");
	}

	// Every save builds a new orchestrator and with it new mirrors.
	[TestMethod]
	public void PeriodSelect_PausedByALoop_StaysPausedForAMonitorBuiltBySaveInsideThePause()
	{
		const string Looping = "input_select.looping_period_across_save";
		RecordingLogger first = new();
		Rig before = LoopingRig(Looping, Evening, first, out Action pumpBefore);
		before.Monitor.Start();
		pumpBefore();
		Assert.AreEqual(3, SelectCallsTo(before.Ha, Looping, "Kveld"), "the loop is stopped first");

		RecordingLogger second = new();
		Rig after = LoopingRig(Looping, Evening.AddMinutes(2), second, out Action pumpAfter);
		after.Monitor.Start();
		pumpAfter();

		Assert.AreEqual(0, SelectCallsTo(after.Ha, Looping, "Kveld"), "the rebuilt monitor writes nothing inside the pause");
		Assert.AreEqual(0, second.Warnings.Count, "and warns nothing more");
	}

	[TestMethod]
	public void PeriodSelect_UnderOurAuthority_WritesNothing_ForAnUnmappedPeriod()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.AdaptiveLighting, [("Natt", "night")]),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Morgen"));

		Advance(rig, TimeSpan.FromMinutes(1));

		Assert.AreEqual(0, AnyPeriodSelectCalls(rig.Ha),
			"no row maps the evening, so there is nothing to write — and guessing at an option is not the answer");
	}

	[TestMethod]
	public void PeriodSelect_UnderHomeAssistantAuthority_IsNeverWritten()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.HomeAssistant, PeriodsInNorwegian()),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Morgen"));

		Advance(rig, TimeSpan.FromHours(6));   // across two of the table's boundaries

		Assert.AreEqual(0, AnyPeriodSelectCalls(rig.Ha),
			"the engine follows this select; writing it would have it chasing its own tail through Home Assistant");
	}

	// Under Home Assistant's authority the select is the period boundary, so SetsModeId fires on the flip and not up
	// to a tick later.
	[TestMethod]
	public void PeriodSelect_UnderHomeAssistantAuthority_AFlipFiresSetsMode()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.HomeAssistant, PeriodsInNorwegian()),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Kveld"));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "the evening sets no mode");

		// Periods() gives night SetsModeId: Sover. The clock has not moved at all.
		rig.Ha.Trigger(PeriodSelect, "Natt");

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"),
			"the household selected the night, so the night's mode applies — without waiting for the tick");

		Advance(rig, TimeSpan.FromMinutes(5));

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"),
			"and the scheduler's own ticks find the boundary already taken — the flip claimed it");
	}

	// Single-threaded: this pins what its name says and nothing about the locking.
	[TestMethod]
	public void PeriodSelect_UnderHomeAssistantAuthority_AFlipWithinOnePeriod_ChangesNothing()
	{
		Rig rig = Started(
			WithPeriodSelect(PeriodAuthority.HomeAssistant, [("Kveld", "evening"), ("Natt", "night"), ("Senkveld", "night")]),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Kveld"));

		rig.Ha.Trigger(PeriodSelect, "Natt");
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "entering the night applied the night's mode, once");

		rig.Ha.Trigger(PeriodSelect, "Senkveld");   // a different option, the same period
		Advance(rig, TimeSpan.FromMinutes(5));

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"),
			"the period did not move, so nothing entered it a second time");
	}

	[TestMethod]
	public void PeriodSelect_UnderHomeAssistantAuthority_AnUnmappedOptionLeavesTheScheduleInCharge()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.HomeAssistant, PeriodsInNorwegian()),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Siesta"));

		Advance(rig, TimeSpan.FromHours(4));   // 20:00 → midnight, over the 23:00 night boundary

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"),
			"an option nothing maps is not an opinion, so the clock's own night boundary still arrives");
	}

	// The asymmetry: when the helper goes unavailable the override reads null and the clock answers instead.
	// Levels revert on their own when it comes back; a SetsModeId latch does not, because "day" sets no mode.
	[TestMethod]
	public void PeriodSelect_UnreadableForAMoment_DoesNotLatchTheClocksPeriodMode()
	{
		Rig rig = Started(WithPeriodSelect(PeriodAuthority.HomeAssistant, PeriodsWithDayInNorwegian()),
			periods: PeriodsWithDay(),
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(PeriodSelect, "Dag"));

		// "Dag" maps to a period the schedule defines, so the override really is holding the house in the day at
		// 20:00. The helper drops out, and the clock crosses into night.
		rig.Ha.SetState(PeriodSelect, "unavailable");

		Advance(rig, TimeSpan.FromHours(4));   // 20:00 → midnight, over the 23:00 boundary

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"),
			"the clock's answer is a fallback, not a choice — it must not fire the night's SetsModeId");

		rig.Ha.Trigger(PeriodSelect, "Dag");   // the helper comes back on the option it went away on

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"),
			"and the period never moved, so the recovery is not an entry either");
	}

	[TestMethod]
	public void PeriodSelect_Absent_ChangesNothing()
	{
		Rig rig = Started(startAt: Evening, initialSelect: "Hjemme");

		Advance(rig, TimeSpan.FromHours(4));

		Assert.AreEqual(0, AnyPeriodSelectCalls(rig.Ha), "no select is configured, so none is written");
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Sover"), "and the schedule drives the mode exactly as it always did");
	}

	// ---- house-mode authority -------------------------------------------------------------------
	//
	// Under HouseModeAuthority.HomeAssistant the dropdown decides alone: the engine reads the select, never writes
	// it, and every rule of its own that would move the mode stands down.

	private static GlobalConfig HandedToHomeAssistant(HouseModeConfig mode)
	{
		mode.Authority = HouseModeAuthority.HomeAssistant;
		return new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode };
	}

	private static int AnyHouseSelectCalls(FakeHaContext ha) =>
		ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option"
			&& c.Target?.EntityIds?.Contains(Select) == true);

	[TestMethod]
	public void HomeAssistantAuthority_StillReadsTheSelect()
	{
		Rig rig = Build(HandedToHomeAssistant(Mode()));

		rig.Ha.SetState(Select, "Sover");

		Assert.AreEqual(ModeKind.Sleep, rig.Monitor.ActiveKind, "standing down is about writing, not about reading");
		Assert.AreEqual("Sover", rig.Monitor.CurrentModeValue);
	}

	[TestMethod]
	public void HomeAssistantAuthority_PeriodSetsMode_IsDormant()
	{
		Rig rig = Started(HandedToHomeAssistant(Mode()),
			startAt: new DateTimeOffset(2026, 1, 15, 22, 0, 0, TimeSpan.Zero), initialSelect: "Hjemme");

		Advance(rig, TimeSpan.FromMinutes(90));   // past night@23:00, whose SetsModeId is Sover

		Assert.AreEqual(0, AnyHouseSelectCalls(rig.Ha), "the schedule does not move a select Home Assistant owns");
	}

	[TestMethod]
	public void HomeAssistantAuthority_RestartAcrossABoundary_AppliesNothing()
	{
		Rig rig = Started(HandedToHomeAssistant(Mode()), startAt: HalfPastNight, initialSelect: "Hjemme",
			lastPeriod: EndedIn("evening"));

		Advance(rig, TimeSpan.FromMinutes(30));

		Assert.AreEqual(0, AnyHouseSelectCalls(rig.Ha),
			"the boundary went by, but applying its mode is still a write of somebody else's select");
	}

	[TestMethod]
	public void HomeAssistantAuthority_NoMotionAutoAway_IsDormant()
	{
		Rig rig = Started(HandedToHomeAssistant(AwayActivatesOnNoMotion(360).HouseMode!), periods: FlatPeriod(),
			motion: [Gang], startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));

		Advance(rig, TimeSpan.FromHours(7));

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Borte"), "the idle timer stands down; the dropdown decides alone");
	}

	// The same table under this application's own authority, so the dormancy above is the authority and not the rig.
	[TestMethod]
	public void AdaptiveLightingAuthority_NoMotionAutoAway_IsLive()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(360), periods: FlatPeriod(), motion: [Gang],
			startAt: Evening, initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));

		Advance(rig, TimeSpan.FromHours(7));

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Borte"), "the default authority is unchanged by the new key");
	}

	[TestMethod]
	public void HomeAssistantAuthority_ActivateWhileOn_IsDormant()
	{
		Rig rig = Build(HandedToHomeAssistant(WithActivation("Borte", SleepToggle).HouseMode!));
		rig.Ha.SetState(Select, "Hjemme");
		rig.Ha.SetState(SleepToggle, "on");

		Assert.AreEqual(ModeKind.Normal, rig.Monitor.ActiveKind,
			"forcing a mode is the engine deciding one, so the overlay stands down with the rest");
		Assert.IsNull(rig.Monitor.Forced, "and nothing is reported as forcing the house");
	}

	[TestMethod]
	public void HomeAssistantAuthority_PresenceReset_IsDormant()
	{
		Rig rig = Started(HandedToHomeAssistant(AwayResetsOnPresence([Gang]).HouseMode!), startAt: Evening,
			initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(20));
		rig.Ha.Trigger(Gang, "on");

		Assert.AreEqual(0, AnyHouseSelectCalls(rig.Ha), "a reset is a write, and nothing here writes this select");
	}

	[TestMethod]
	public void HomeAssistantAuthority_PeriodStartReset_IsDormant()
	{
		HouseModeConfig mode = Mode();
		mode.OptionFor("Sover")!.ResetOnPeriodStartId = "morning";

		Rig rig = Started(HandedToHomeAssistant(mode),
			startAt: new DateTimeOffset(2026, 1, 16, 6, 0, 0, TimeSpan.Zero), initialSelect: "Sover");

		Advance(rig, TimeSpan.FromMinutes(40));   // past morning@06:30

		Assert.AreEqual(0, AnyHouseSelectCalls(rig.Ha), "the waking period does not end a night Home Assistant owns");
	}

	// The authority is about the house-mode select alone; the period select answers to its own.
	[TestMethod]
	public void HomeAssistantAuthority_StillMirrorsThePeriodSelect()
	{
		GlobalConfig global = WithPeriodSelect(PeriodAuthority.AdaptiveLighting, PeriodsInNorwegian());
		global.HouseMode!.Authority = HouseModeAuthority.HomeAssistant;

		Rig rig = Started(global, startAt: Evening, initialSelect: "Hjemme",
			seed: ha => ha.SetState(PeriodSelect, "Morgen"));

		Advance(rig, TimeSpan.FromMinutes(1));

		// Two: Start and the tick. The house select stays untouched throughout.
		Assert.AreEqual(2, PeriodSelectCalls(rig.Ha, "Kveld"), "two selects, two authorities");
		Assert.AreEqual(0, AnyHouseSelectCalls(rig.Ha));
	}

	// An authority set on a document with no select at all changes nothing: HomeAssistantDecides needs both.
	[TestMethod]
	public void HomeAssistantAuthority_WithNoSelectConfigured_IsInert()
	{
		HouseModeConfig mode = Mode();
		mode.Entity = null;
		mode.Authority = HouseModeAuthority.HomeAssistant;
		mode.OptionFor("Borte")!.ActivateWhileOn = [SleepToggle];

		Rig rig = Build(new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode });
		rig.Ha.SetState(SleepToggle, "on");

		Assert.AreEqual(ModeKind.Away, rig.Monitor.ActiveKind,
			"with no select there is nothing to hand over, so the overlay still decides");
	}

	// ---- Master-switch default ----------------------------------------------------------------

	[TestMethod]
	public void KillSwitch_EnabledFlagPolarity_ByDefault()
	{
		Rig rig = Build(new GlobalConfig { KillSwitchEntity = "input_boolean.enabled", HouseMode = Mode() });

		rig.Ha.SetState("input_boolean.enabled", "on");
		Assert.IsFalse(rig.Monitor.KillSwitchActive);

		rig.Ha.SetState("input_boolean.enabled", "off");
		Assert.IsTrue(rig.Monitor.KillSwitchActive, "an enabled-flag off means muzzled");
	}

	[TestMethod]
	public void KillSwitch_TrueKillPolarity_WhenActiveWhenOffFalse()
	{
		Rig rig = Build(new GlobalConfig { KillSwitchEntity = "input_boolean.kill", KillSwitchActiveWhenOff = false, HouseMode = Mode() });

		rig.Ha.SetState("input_boolean.kill", "off");
		Assert.IsFalse(rig.Monitor.KillSwitchActive);

		rig.Ha.SetState("input_boolean.kill", "on");
		Assert.IsTrue(rig.Monitor.KillSwitchActive);
	}

	[TestMethod]
	public void KillSwitch_Unavailable_FailsOpen()
	{
		Rig rig = Build(new GlobalConfig { KillSwitchEntity = "input_boolean.missing", HouseMode = Mode() });
		Assert.IsFalse(rig.Monitor.KillSwitchActive, "an entity that vanished must not muzzle the house");
	}

	[TestMethod]
	public void KillSwitch_HonoursDefaultedEntity()
	{
		GlobalConfig global = new GlobalConfig
		{
			KillSwitchEntity = null,
			HouseMode = Mode()
		};
		Rig rig = Build(global, defaultKillSwitch: "input_boolean.enable");

		rig.Ha.SetState("input_boolean.enable", "off");
		Assert.IsTrue(rig.Monitor.KillSwitchActive, "the defaulted enable switch off means the engine is muzzled");

		rig.Ha.SetState("input_boolean.enable", "on");
		Assert.IsFalse(rig.Monitor.KillSwitchActive);
	}

	[TestMethod]
	public void KillSwitch_DefaultedForcesEnabledFlagPolarity_EvenWhenActiveWhenOffFalse()
	{
		// KillSwitchActiveWhenOff governs an explicit entity only. With a defaulted built-in switch the polarity is
		// forced to the enabled-flag reading: off means muzzled.
		GlobalConfig global = new GlobalConfig
		{
			KillSwitchEntity = null,
			KillSwitchActiveWhenOff = false,
			HouseMode = Mode()
		};
		Rig rig = Build(global, defaultKillSwitch: "input_boolean.enable");

		rig.Ha.SetState("input_boolean.enable", "on");
		Assert.IsFalse(rig.Monitor.KillSwitchActive, "the defaulted enable switch on means the engine is NOT killed");

		rig.Ha.SetState("input_boolean.enable", "off");
		Assert.IsTrue(rig.Monitor.KillSwitchActive, "off means muzzled");
	}

	// ---- Reset with no Normal target ----------------------------------------------------------

	[TestMethod]
	public void Reset_NoOp_WhenNoOptionIsNormal()
	{
		// Every option is tagged, so nothing is Normal and a reset trigger has no target to write.
		HouseModeConfig mode = new HouseModeConfig
		{
			Entity = Select,
			Options =
			[
				new() { Value = "Sover", Kind = ModeKind.Sleep },
				new() { Value = "Borte", Kind = ModeKind.Away, ResetOnPresence = true, ResetPresenceSensors = [Gang], ResetPresenceGraceMinutes = 0 }
			]
		};
		GlobalConfig global = new GlobalConfig { CircadianTickSeconds = 60, HouseMode = mode };
		Rig rig = Started(global, startAt: Evening, initialSelect: "Sover", seed: ha => ha.SetState(Gang, "off"));
		Activate(rig, "Borte");

		Advance(rig, TimeSpan.FromMinutes(1));
		rig.Ha.Trigger(Gang, "on");

		Assert.AreEqual(0, rig.Ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option"),
			"no Normal option resolves, so the reset is a no-op — no select_option is dispatched");
	}

	// ---- the master switch ---------------------------------------------------------------------

	private const string Master = "input_boolean.styring";

	// Wired as the built-in enabled flag is: off is the app muzzled.
	private static GlobalConfig Muzzled(HouseModeConfig mode) =>
		new() { CircadianTickSeconds = 60, HouseMode = mode, KillSwitchEntity = Master };

	[TestMethod]
	public void MasterSwitch_StopsAPresenceReset_AndTheResetRunsOnceItLifts()
	{
		HouseModeConfig mode = Mode();
		HouseModeOptionConfig borte = mode.OptionFor("Borte")!;
		borte.ResetOnPresence = true;
		borte.ResetPresenceSensors = [Gang];
		borte.ResetPresenceGraceMinutes = 0;

		Rig rig = Started(Muzzled(mode), startAt: Evening, initialSelect: "Borte",
			seed: ha =>
			{
				ha.SetState(Gang, "off");
				ha.SetState(Master, "off");
			});

		rig.Ha.Trigger(Gang, "on");
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Hjemme"), "the app says it is paused, so it does not move the house mode");

		rig.Ha.Trigger(Master, "on");
		rig.Ha.Trigger(Gang, "off");
		rig.Ha.Trigger(Gang, "on");

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Hjemme"), "the control: the same arrival resets once the switch is back on");
	}

	[TestMethod]
	public void MasterSwitch_StopsAPeriodSettingTheMode()
	{
		Rig rig = Started(Muzzled(Mode()), startAt: new DateTimeOffset(2026, 1, 15, 22, 30, 0, TimeSpan.Zero),
			initialSelect: "Hjemme", seed: ha => ha.SetState(Master, "off"));

		Advance(rig, TimeSpan.FromMinutes(45));   // past night@23:00, whose SetsModeId is Sover

		Assert.AreEqual(0, SelectCalls(rig.Ha, "Sover"), "a period's mode switch is a write, so the muzzle stops it too");
	}

	[TestMethod]
	public void MasterSwitch_StopsTheQuietTimeRule_AndItFiresOnceTheSwitchLifts()
	{
		HouseModeConfig mode = Mode();
		mode.OptionFor("Borte")!.ActivateAfterNoMotionMinutes = 30;

		Rig rig = Started(Muzzled(mode), motion: [Gang], startAt: Evening, initialSelect: "Hjemme",
			seed: ha =>
			{
				ha.SetState(Gang, "off");
				ha.SetState(Master, "off");
			});

		Advance(rig, TimeSpan.FromMinutes(45));
		Assert.AreEqual(0, SelectCalls(rig.Ha, "Borte"), "muzzled, so the quiet house does not write the select");

		rig.Ha.Trigger(Master, "on");
		Advance(rig, TimeSpan.FromMinutes(2));

		Assert.AreEqual(1, SelectCalls(rig.Ha, "Borte"),
			"a write that never went out latches nothing, so the next tick asks again and it lands");
	}

	[TestMethod]
	public void QuietTimeRule_DoesNotSwallowMovementThatArrivedWhileTheWriteWasOut()
	{
		Rig rig = Started(AwayActivatesOnNoMotion(30), motion: [Gang], startAt: Evening,
			initialSelect: "Hjemme", seed: ha => ha.SetState(Gang, "off"));

		// Home Assistant's own thread, delivering movement while the select write is in flight.
		rig.Ha.WhenCalled = _ =>
		{
			rig.Ha.WhenCalled = null;
			rig.Ha.Trigger(Gang, "on");
			rig.Ha.Trigger(Gang, "off");
		};

		Advance(rig, TimeSpan.FromMinutes(35));
		Assert.AreEqual(1, SelectCalls(rig.Ha, "Borte"), "the house had been quiet long enough, so the write goes out");

		// Somebody moved, so the quiet spell is over and the next one has to be counted afresh. A latch set over
		// the top of that movement would refuse for ever.
		Activate(rig, "Hjemme");
		Advance(rig, TimeSpan.FromMinutes(35));

		Assert.AreEqual(2, SelectCalls(rig.Ha, "Borte"),
			"the movement ended the spell; a fresh quiet half-hour is a fresh reason to set the mode");
	}

	/// <summary>An <see cref="ILogger"/> that counts warnings.</summary>
	private sealed class CountingLogger : ILogger
	{
		public int Warnings { get; private set; }

		public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel == LogLevel.Warning)
				Warnings++;
		}
	}
}
