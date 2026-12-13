using AdaptiveLighting.Abstractions;
using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Reactive.Testing;

using NetDaemon.HassModel;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>The scene applied on entry to an Away or Guest mode, once per entry and never re-asserted.</summary>
[TestClass]
public sealed class LightingOrchestratorTests
{
	private const string Person = "person.a";
	private const string Select = "input_select.husmodus";
	private const string Master = "input_boolean.styring";

	private sealed record Fixture(TestScheduler Scheduler, FakeHaContext Ha, FakeLightActuator Actuator, LightingOrchestrator Orchestrator);

	// paused wires the master switch as an enabled flag: off is the app muzzled.
	private static Fixture Build(HouseModeConfig houseMode, string selectState, bool paused = false, CommandLog? commandLog = null)
	{
		TestScheduler scheduler = new TestScheduler();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		FakeHaContext ha = new FakeHaContext();
		ha.SetState(Person, "home");
		ha.SetState(Select, selectState);
		ha.SetState(Master, paused ? "off" : "on");

		// A scene Home Assistant does not have reads as none.
		foreach (HouseModeOptionConfig option in houseMode.Options)
			if (option.Scene is { Length: > 0 } scene)
				ha.SetState(scene, "unknown");

		AdaptiveLightingConfig config = new AdaptiveLightingConfig
		{
			Global = new GlobalConfig
			{
				Persons = [Person],
				AwayDebounceMinutes = 5,
				HouseMode = houseMode,
				KillSwitchEntity = Master
			},
			// A baseline period so the document is otherwise ordinary; no areas, so the registry is never touched.
			Periods = [new TimePeriodConfig { Id = "day", Name = "day", Start = "07:00" }]
		};

		FakeLightActuator actuator = new FakeLightActuator();
		LightingOrchestrator orchestrator = new LightingOrchestrator(
			ha, new FakeHaRegistry(), scheduler, config,
			actuator, new FakeStatePublisher(), new FakeNotifier(), NullLoggerFactory.Instance, commandLog: commandLog);

		orchestrator.Start();
		return new Fixture(scheduler, ha, actuator, orchestrator);
	}

	private static HouseModeConfig WithScenes() => new()
	{
		Entity = Select,
		Options =
		[
			new() { Value = "Normal", Kind = ModeKind.Normal },
			new() { Value = "Borte", Kind = ModeKind.Away, Scene = "scene.borte" },
			new() { Value = "Gjester", Kind = ModeKind.Guest, Scene = "scene.gjest" }
		]
	};

	[TestMethod]
	public void SceneMode_AppliesTheSceneOnceOnEntry_AndDoesNotReassert()
	{
		Fixture t = Build(WithScenes(), selectState: "Normal");
		Assert.AreEqual(0, t.Actuator.Scenes.Count, "the Normal baseline names no scene");

		t.Ha.Trigger(Select, "Borte");
		CollectionAssert.AreEqual(new[] { "scene.borte" }, t.Actuator.Scenes, "the away scene is applied exactly once on entry");

		// An unrelated house change (presence, while the away mode stands) must not re-assert the standing scene.
		t.Ha.Trigger(Person, "not_home");
		t.Scheduler.AdvanceBy(TimeSpan.FromMinutes(5).Ticks);

		Assert.AreEqual(1, t.Actuator.Scenes.Count, "the scene is applied once per entry, never re-asserted");
	}

	[TestMethod]
	public void SceneMode_ReappliesOnAFreshEntry()
	{
		Fixture t = Build(WithScenes(), selectState: "Normal");

		t.Ha.Trigger(Select, "Gjester");
		t.Ha.Trigger(Select, "Normal");
		t.Ha.Trigger(Select, "Gjester");

		Assert.AreEqual(2, t.Actuator.Scenes.Count(s => s == "scene.gjest"),
			"each fresh entry to the scene mode applies the scene again");
	}

	[TestMethod]
	public void ANormalMode_AppliesNoScene()
	{
		Fixture t = Build(WithScenes(), selectState: "Normal");

		t.Ha.Trigger(Select, "Borte");
		t.Ha.Trigger(Select, "Normal");

		Assert.AreEqual(1, t.Actuator.Scenes.Count, "leaving the scene mode for Normal applies nothing new");
		CollectionAssert.DoesNotContain(t.Actuator.Scenes, "scene.normal");
	}

	[TestMethod]
	public void The_Scene_Found_At_Start_Is_Logged_As_Start_Up_And_A_Later_Change_As_A_Mode_Change()
	{
		string directory = Path.Combine(Path.GetTempPath(), $"house-scene-log-tests-{Guid.NewGuid():N}");

		try
		{
			Fixture t = Build(WithScenes(), selectState: "Borte", commandLog: new CommandLog(directory, NullLogger.Instance));
			t.Ha.Trigger(Select, "Gjester");

			string[] lines = File.ReadAllLines(Path.Combine(directory, CommandLog.HouseFolder, "_scene.log"));

			Assert.AreEqual(3, lines.Length, string.Join(Environment.NewLine, lines));
			StringAssert.Contains(lines[1], " reason=Startup state=none action=scene.turn_on scene=scene.borte ");
			StringAssert.Contains(lines[2], " reason=HouseModeChanged state=none action=scene.turn_on scene=scene.gjest ");
		}
		finally
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void The_Master_Switch_Stops_The_Away_And_Guest_Scenes()
	{
		Fixture running = Build(WithScenes(), selectState: "Normal");
		running.Ha.Trigger(Select, "Borte");
		CollectionAssert.AreEqual(new[] { "scene.borte" }, running.Actuator.Scenes,
			"the control: with the switch on, entering away applies the away scene");

		Fixture paused = Build(WithScenes(), selectState: "Normal", paused: true);
		paused.Ha.Trigger(Select, "Borte");
		paused.Ha.Trigger(Select, "Gjester");

		Assert.AreEqual(0, paused.Actuator.Scenes.Count,
			"the app says it is paused, so no scene may change a light");
	}

	[TestMethod]
	public void A_Scene_The_Master_Switch_Refused_Is_Not_Replayed_When_It_Lifts()
	{
		Fixture t = Build(WithScenes(), selectState: "Normal", paused: true);

		t.Ha.Trigger(Select, "Borte");
		Assert.AreEqual(0, t.Actuator.Scenes.Count);

		t.Ha.Trigger(Master, "on");

		Assert.AreEqual(0, t.Actuator.Scenes.Count,
			"nothing queues a command the muzzle refused; the away mode still stands and the rooms take it from there");
	}

	// ===================== composing house state =====================

	/// <summary>Holds every thread that reaches a named log line, so a test can see how many got there at once.</summary>
	private sealed class HoldingLoggerFactory(string atMessage) : ILoggerFactory
	{
		private readonly ManualResetEventSlim _release = new(initialState: false);
		private int _inside;
		private int _armed;

		/// <summary>Signalled each time a thread reaches the line.</summary>
		public SemaphoreSlim Arrived { get; } = new(0);

		/// <summary>How many threads are inside the held region right now.</summary>
		public int Inside => Volatile.Read(ref _inside);

		/// <summary>Starts holding. Nothing before this blocks, so the engine can come up.</summary>
		public void Arm() => Volatile.Write(ref _armed, 1);

		public void Release() => _release.Set();

		public ILogger CreateLogger(string categoryName) => new Holder(this);

		public void AddProvider(ILoggerProvider provider) { }

		public void Dispose()
		{
			_release.Dispose();
			Arrived.Dispose();
		}

		private sealed class Holder(HoldingLoggerFactory owner) : ILogger
		{
			public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(
				LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			{
				ArgumentNullException.ThrowIfNull(formatter);

				if (Volatile.Read(ref owner._armed) == 0
					|| !formatter(state, exception).StartsWith(owner._atMessage, StringComparison.Ordinal))
					return;

				Interlocked.Increment(ref owner._inside);
				owner.Arrived.Release();
				owner._release.Wait(TimeSpan.FromSeconds(20));
				Interlocked.Decrement(ref owner._inside);
			}
		}

		private readonly string _atMessage = atMessage;
	}

	// Composing the state, comparing it with the standing one and publishing it has to be one step. Two threads
	// interleaved through it leave the house on the older answer, and the equality guard then suppresses the
	// recompute that would put it right, so the divergence is permanent rather than a flicker.
	[TestMethod]
	[Timeout(30_000)]
	public void House_State_Is_Composed_And_Published_By_One_Thread_At_A_Time()
	{
		FakeHaContext ha = new();
		ha.SetState(Person, "home");
		ha.SetState(Select, "Normal");
		ha.SetState(Master, "on");

		AdaptiveLightingConfig config = new()
		{
			Global = new GlobalConfig
			{
				Persons = [Person],
				AwayDebounceMinutes = 5,
				HouseMode = WithScenes(),
				KillSwitchEntity = Master
			},
			Periods = [new TimePeriodConfig { Id = "day", Name = "day", Start = "07:00" }]
		};

		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		using HoldingLoggerFactory logs = new("House is now");
		LightingOrchestrator engine = new(
			ha, new FakeHaRegistry(), scheduler, config,
			new FakeLightActuator(), new FakeStatePublisher(), new FakeNotifier(), logs);

		engine.Start();
		logs.Arm();

		Task first = Task.Run(() => ha.Trigger(Select, "Borte"));
		Assert.IsTrue(logs.Arrived.Wait(TimeSpan.FromSeconds(10)), "the first publication reached the point of publishing");

		// A second change, while the first has composed but not yet published.
		Task second = Task.Run(() => ha.Trigger(Select, "Gjester"));
		bool secondGotIn = logs.Arrived.Wait(TimeSpan.FromSeconds(3));

		logs.Release();
		Assert.IsTrue(Task.WaitAll([first, second], TimeSpan.FromSeconds(10)), "both publications finished");

		Assert.IsFalse(secondGotIn,
			"two threads were composing and publishing the house state at once, so one can publish over the other");

		engine.Dispose();
	}

	// The refusal row and the engine's log line read this name; the select's spelling is Home Assistant's, not the document's.
	[TestMethod]
	public void The_House_Carries_The_Sleep_Options_Own_Name_Not_The_Selects_Spelling()
	{
		const string Nap = "input_boolean.nap";

		FakeHaContext ha = new();
		ha.SetState(Person, "home");
		ha.SetState(Select, "night");
		ha.SetState(Master, "on");
		ha.SetState(Nap, "off");
		ha.SetState(Stue, "off");
		ha.SetState(StueMotion, "off");

		AdaptiveLightingConfig config = new()
		{
			Global = new GlobalConfig
			{
				Persons = [Person],
				HouseMode = new HouseModeConfig
				{
					Entity = Select,
					Options =
					[
						new() { Value = "Normal", Kind = ModeKind.Normal },
						new() { Value = " Night ", Kind = ModeKind.Sleep },
						new() { Value = " Nap ", Kind = ModeKind.Sleep, ActivateWhileOn = [Nap] }
					]
				},
				KillSwitchEntity = Master
			},
			Periods = [new TimePeriodConfig { Id = "evening", Name = "evening", Start = "18:00", BrightnessPct = 70, ColorTempKelvin = 2700 }],
			Areas = [new AreaConfig { Id = "stue", Name = "Stue", Lights = [Stue], MotionSensors = [StueMotion] }]
		};

		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		FakeStatePublisher publisher = new();
		using LightingOrchestrator engine = new(
			ha, new FakeHaRegistry(), scheduler, config,
			new FakeLightActuator(), publisher, new FakeNotifier(), NullLoggerFactory.Instance);
		engine.Start();

		Assert.AreEqual("Night", publisher.Snapshots[^1].ActiveModeName, "the option's trimmed name, not the select's 'night'");

		// The forced option wins over the select, and its name goes with it.
		ha.Trigger(Nap, "on");
		scheduler.AdvanceBy(TimeSpan.FromSeconds(config.Global.CircadianTickSeconds + 1).Ticks);

		Assert.AreEqual("Nap", publisher.Snapshots[^1].ActiveModeName);
	}

	// ===================== the opening house state =====================

	/// <summary>One lit room, with the select and the master switch wherever a test puts them.</summary>
	private static (LightingOrchestrator Engine, FakeStatePublisher Publisher) LitRoomAtStartUp(
		string selectState, bool paused)
	{
		FakeHaContext ha = new();
		ha.SetState(Person, "home");
		ha.SetState(Select, selectState);
		ha.SetState(Master, paused ? "off" : "on");
		ha.SetState(Stue, "on");
		ha.SetState(StueMotion, "off");

		AdaptiveLightingConfig config = new()
		{
			Global = new GlobalConfig
			{
				Persons = [Person],
				HouseMode = new HouseModeConfig
				{
					Entity = Select,
					Options =
					[
						new() { Value = "Normal", Kind = ModeKind.Normal },
						new() { Value = "Borte", Kind = ModeKind.Away }
					]
				},
				KillSwitchEntity = Master,
				CircadianTickSeconds = 600
			},
			Periods = [new TimePeriodConfig { Id = "evening", Name = "evening", Start = "18:00", BrightnessPct = 70, ColorTempKelvin = 2700 }],
			Areas = [new AreaConfig { Id = "stue", Name = "Stue", Lights = [Stue], MotionSensors = [StueMotion] }]
		};

		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		FakeStatePublisher publisher = new();
		LightingOrchestrator engine = new(
			ha, new FakeHaRegistry(), scheduler, config,
			new FakeLightActuator(), publisher, new FakeNotifier(), NullLoggerFactory.Instance);

		engine.Start();
		return (engine, publisher);
	}

	[TestMethod]
	public void A_Paused_House_Does_Not_Take_Charge_Of_Lit_Rooms_At_Start_Up()
	{
		(LightingOrchestrator engine, FakeStatePublisher publisher) = LitRoomAtStartUp("Normal", paused: true);

		Assert.AreEqual(AreaState.Disabled, engine.Areas[0].State);
		Assert.IsFalse(publisher.Snapshots.Any(snapshot => snapshot.State == AreaState.AutoActive),
			"a paused room must not take charge of lights, nor arm a countdown that ends in a command");
		Assert.IsFalse(publisher.Snapshots.Any(snapshot => !snapshot.KillSwitchActive),
			"and no snapshot may reach Home Assistant claiming the app is running");

		engine.Dispose();
	}

	[TestMethod]
	public void An_Away_House_Does_Not_Take_Charge_Of_Lit_Rooms_At_Start_Up()
	{
		(LightingOrchestrator engine, FakeStatePublisher publisher) = LitRoomAtStartUp("Borte", paused: false);

		Assert.AreEqual(AreaState.Away, engine.Areas[0].State);
		Assert.IsFalse(publisher.Snapshots.Any(snapshot => snapshot.State == AreaState.AutoActive),
			"the house was away before the first room started, so no room ever adopted");
		Assert.IsFalse(publisher.Snapshots.Any(snapshot => snapshot.Mode != ModeKind.Away),
			"and no snapshot says the house is home");

		engine.Dispose();
	}

	// The control for the two above: an ordinary running house still adopts what it finds lit.
	[TestMethod]
	public void An_Ordinary_House_Still_Takes_Charge_Of_Lit_Rooms_At_Start_Up()
	{
		(LightingOrchestrator engine, FakeStatePublisher publisher) = LitRoomAtStartUp("Normal", paused: false);

		Assert.AreEqual(AreaState.AutoActive, engine.Areas[0].State);
		Assert.IsTrue(publisher.Snapshots.Any(snapshot => snapshot.Reason == TransitionReason.AdoptedAtStartup));

		engine.Dispose();
	}

	// A Normal or Sleep scene leaves the rooms running, so its light changes reach a room that is still automating,
	// and the room retargets for the new mode in the same instant.
	[TestMethod]
	public void The_Houses_Own_Scene_Is_Not_Read_As_A_Hand_At_The_Switch()
	{
		FakeHaContext ha = new();
		ha.SetState(Person, "home");
		ha.SetState(Select, "Normal");
		ha.SetState(Stue, "on");
		ha.SetState(StueMotion, "off");
		ha.SetState("scene.natt", "unknown");

		HouseModeConfig mode = new()
		{
			Entity = Select,
			Options =
			[
				new() { Value = "Normal", Kind = ModeKind.Normal },
				new() { Value = "Sover", Kind = ModeKind.Sleep, Scene = "scene.natt" }
			]
		};

		AdaptiveLightingConfig config = new()
		{
			Global = new GlobalConfig { Persons = [Person], HouseMode = mode, CircadianTickSeconds = 60 },
			Periods = [new TimePeriodConfig { Id = "evening", Name = "evening", Start = "18:00", BrightnessPct = 70, ColorTempKelvin = 2700 }],
			Areas = [new AreaConfig { Id = "stue", Name = "Stue", Lights = [Stue], MotionSensors = [StueMotion] }]
		};

		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		FakeLightActuator actuator = new();
		LightingOrchestrator engine = new(
			ha, new FakeHaRegistry(), scheduler, config,
			actuator, new FakeStatePublisher(), new FakeNotifier(), NullLoggerFactory.Instance);

		engine.Start();
		Assert.AreEqual(AreaState.AutoActive, engine.Areas[0].State, "the lit room is taken charge of");

		scheduler.AdvanceBy(TimeSpan.FromSeconds(30).Ticks);
		ha.Trigger(Select, "Sover");
		CollectionAssert.AreEqual(new[] { "scene.natt" }, actuator.Scenes);

		// The scene's own change as Home Assistant reports it: no user and no parent.
		ha.Trigger(Stue, "off", null, new Context { Id = "scene" });
		Assert.AreEqual(AreaState.AutoActive, engine.Areas[0].State,
			"the house's own bedtime scene is not a person switching the room off");

		// The control: once the window has passed, the same kind of change is a hand at the switch.
		scheduler.AdvanceBy(TimeSpan.FromMinutes(3).Ticks);
		ha.Trigger(Stue, "on", null, new Context { Id = "wall" });
		Assert.AreEqual(AreaState.OverriddenOn, engine.Areas[0].State, "a real change after the scene is still read as a person");

		engine.Dispose();
	}

	// ===================== arriving home =====================

	private const string Stue = "light.stue";
	private const string StueMotion = "binary_sensor.stue_m";

	/// <summary>A house away, with one room, whose away option resets on any movement with no grace.</summary>
	private static (LightingOrchestrator Engine, FakeHaContext Ha, FakeStatePublisher Publisher) AwayHouseWithOneRoom()
	{
		FakeHaContext ha = new();
		ha.SetState(Person, "home");
		ha.SetState(Select, "Borte");
		ha.SetState(Stue, "off");
		ha.SetState(StueMotion, "off");

		HouseModeConfig mode = new()
		{
			Entity = Select,
			Options =
			[
				new() { Value = "Normal", Kind = ModeKind.Normal },
				new() { Value = "Borte", Kind = ModeKind.Away, ResetOnPresence = true, ResetPresenceGraceMinutes = 0 }
			]
		};

		AdaptiveLightingConfig config = new()
		{
			Global = new GlobalConfig { Persons = [Person], HouseMode = mode, CircadianTickSeconds = 60 },
			Periods = [new TimePeriodConfig { Id = "evening", Name = "evening", Start = "18:00", BrightnessPct = 70, ColorTempKelvin = 2700 }],
			Areas = [new AreaConfig { Id = "stue", Name = "Stue", Lights = [Stue], MotionSensors = [StueMotion] }]
		};

		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		FakeStatePublisher publisher = new();
		LightingOrchestrator engine = new(
			ha, new FakeHaRegistry(), scheduler, config,
			new FakeLightActuator(), publisher, new FakeNotifier(), NullLoggerFactory.Instance);

		engine.Start();
		return (engine, ha, publisher);
	}

	[TestMethod]
	public void Arriving_Home_Takes_One_Movement_And_The_Echo_Adds_Nothing()
	{
		(LightingOrchestrator engine, FakeHaContext ha, FakeStatePublisher publisher) = AwayHouseWithOneRoom();
		Assert.AreEqual(AreaState.Away, engine.Areas[0].State, "the house started away");

		ha.Trigger(StueMotion, "on");

		Assert.AreNotEqual(AreaState.Away, engine.Areas[0].State,
			"the first movement resets the mode and the room leaves away with it");

		int published = publisher.Snapshots.Count;
		ha.Trigger(Select, "Normal");   // Home Assistant reporting the engine's own write back

		Assert.AreEqual(published, publisher.Snapshots.Count,
			"the echo carries nothing the house has not already acted on, so no room is told twice");
	}

	// Decided at start-up, once per light per run: the registry cannot move underneath.
	[TestMethod]
	public void Two_Rooms_Commanding_One_Light_Are_Reported_Once_At_Start_Up()
	{
		FakeHaContext ha = new();
		ha.SetState("light.stue_taklys", "off");
		ha.SetState("light.kjokken_taklys", "off");
		ha.SetState("light.benklys", "off", new() { ["friendly_name"] = "Benklys" });
		ha.SetState("binary_sensor.stue_m", "off");
		ha.SetState("binary_sensor.kjokken_m", "off");

		// Both rooms name the shared light by hand, the same end state a shared group reaches; the registry knows no
		// areas, so nothing has a room of its own.
		AdaptiveLightingConfig config = new()
		{
			Periods = [new TimePeriodConfig { Id = "day", Name = "day", Start = "07:00" }],
			Areas =
			[
				new AreaConfig
				{
					Id = "stue",
					Name = "Stue",
					Lights = ["light.stue_taklys", "light.benklys"],
					MotionSensors = ["binary_sensor.stue_m"]
				},
				new AreaConfig
				{
					Id = "kjokken",
					Name = "Kjøkken",
					Lights = ["light.kjokken_taklys", "light.benklys"],
					MotionSensors = ["binary_sensor.kjokken_m"]
				}
			]
		};

		RecordingLoggerFactory logs = new();
		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		LightingOrchestrator orchestrator = new(
			ha, new FakeHaRegistry(), scheduler, config,
			new FakeLightActuator(), new FakeStatePublisher(), new FakeNotifier(), logs);

		orchestrator.Start();

		Assert.AreEqual(1, orchestrator.SharedLights.Count, "one light is shared, so there is one thing to say");
		Assert.AreEqual("light.benklys", orchestrator.SharedLights[0].EntityId);
		Assert.AreEqual("Benklys", orchestrator.SharedLights[0].Name, "named as the household named it");
		StringAssert.Contains(orchestrator.SharedLights[0].Reason, "Stue");
		StringAssert.Contains(orchestrator.SharedLights[0].Reason, "Kjøkken");

		Assert.AreEqual(1, logs.Warnings.Count(warning => warning.Contains("light.benklys", StringComparison.Ordinal)),
			"one warning per light per run, not one per room and not one per tick");
	}

	[TestMethod]
	public void Rooms_With_Their_Own_Lights_Report_No_Sharing()
	{
		FakeHaContext ha = new();
		ha.SetState("light.stue_taklys", "off");
		ha.SetState("light.kjokken_taklys", "off");
		ha.SetState("binary_sensor.stue_m", "off");
		ha.SetState("binary_sensor.kjokken_m", "off");

		AdaptiveLightingConfig config = new()
		{
			Periods = [new TimePeriodConfig { Id = "day", Name = "day", Start = "07:00" }],
			Areas =
			[
				new AreaConfig { Id = "stue", Name = "Stue", Lights = ["light.stue_taklys"], MotionSensors = ["binary_sensor.stue_m"] },
				new AreaConfig { Id = "kjokken", Name = "Kjøkken", Lights = ["light.kjokken_taklys"], MotionSensors = ["binary_sensor.kjokken_m"] }
			]
		};

		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		LightingOrchestrator orchestrator = new(
			ha, new FakeHaRegistry(), scheduler, config,
			new FakeLightActuator(), new FakeStatePublisher(), new FakeNotifier(), NullLoggerFactory.Instance);

		orchestrator.Start();

		Assert.AreEqual(0, orchestrator.SharedLights.Count);
	}

	// ===================== the sun moving =====================

	private const string Sun = "sun.sun";
	private const string SunLight = "light.stue";
	private const string SunMotion = "binary_sensor.stue_m";

	/// <summary>A house whose sleep boundary is anchored to sunset, started at <paramref name="startAt"/> with the sun set to <paramref name="setting"/>.</summary>
	// Every boundary is written relative to the same instant and resolved in the same zone, so the table means the
	// same thing on a UTC build agent.
	private static Fixture SunAnchored(DateTimeOffset startAt, DateTimeOffset? setting, out FakeHaContext ha)
	{
		TimeOnly localNow = TimeOnly.FromDateTime(startAt.ToLocalTime().DateTime);

		ha = new FakeHaContext();
		ha.SetState(Person, "home");
		ha.SetState(Select, "Normal");
		ha.SetState(SunLight, "off");
		ha.SetState(SunMotion, "off");
		if (setting is { } instant)
			ha.SetState(Sun, "above_horizon", new() { ["next_setting"] = instant.ToString("O"), ["elevation"] = -3.0 });

		AdaptiveLightingConfig config = new AdaptiveLightingConfig
		{
			Global = new GlobalConfig
			{
				Persons = [Person],
				CircadianTickSeconds = 300,
				SmoothTransitions = false,
				HouseMode = new HouseModeConfig
				{
					Entity = Select,
					Options = [new() { Value = "Normal", Kind = ModeKind.Normal }, new() { Value = "Sover", Kind = ModeKind.Sleep }]
				}
			},
			Periods =
			[
				new TimePeriodConfig { Id = "evening", Name = "evening", Start = localNow.AddMinutes(-30).ToString("HH:mm"), BrightnessPct = 60 },
				new TimePeriodConfig { Id = "night", Name = "night", Start = "sunset", BrightnessPct = 10, SetsModeId = "Sover" }
			],
			// One room, so the per-area sun the areas are built with is exercised beside the house-wide one.
			Areas =
			[
				new AreaConfig
				{
					Name = "Stue",
					Lights = [SunLight],
					MotionSensors = [SunMotion],
					VacancyTimeoutSeconds = 60 * 60 * 5
				}
			]
		};

		TestScheduler scheduler = new TestScheduler();
		scheduler.AdvanceTo(startAt.Ticks);

		FakeLightActuator actuator = new FakeLightActuator();
		LightingOrchestrator orchestrator = new LightingOrchestrator(
			ha, new FakeHaRegistry(), scheduler, config,
			actuator, new FakeStatePublisher(), new FakeNotifier(), NullLoggerFactory.Instance);

		orchestrator.Start();
		return new Fixture(scheduler, ha, actuator, orchestrator);
	}

	private static int SleepCalls(FakeHaContext ha) =>
		ha.Calls.Count(c => c.Domain == "input_select" && c.Service == "select_option" && c.Option() == "Sover");

	/// <summary>The sun entity moving its own next setting is what re-arms every boundary anchored to it.</summary>
	[TestMethod]
	public void A_Sun_Entity_That_Moves_Its_Setting_Rearms_Before_The_Next_Tick()
	{
		DateTimeOffset startAt = new(2026, 1, 15, 20, 0, 0, TimeSpan.Zero);
		Fixture t = SunAnchored(startAt, startAt.AddHours(3), out FakeHaContext ha);
		ha.Trigger(SunMotion, "on");
		t.Actuator.Clear();

		ha.Trigger(Sun, "above_horizon",
			new() { ["next_setting"] = startAt.AddMinutes(2).ToString("O"), ["elevation"] = -3.5 });

		t.Scheduler.AdvanceBy(TimeSpan.FromSeconds(125).Ticks);
		Assert.AreEqual(1, SleepCalls(ha), "sunset moved to two minutes out, well inside the 300 s tick");
		Assert.IsTrue(t.Actuator.Last is { On: true, BrightnessPct: 10 }, "the lit room moved with it");
	}

	/// <summary>A house whose sun entity Home Assistant does not have starts, runs, and adopts one when it appears.</summary>
	[TestMethod]
	public void A_Missing_Sun_Entity_Leaves_The_House_Running_And_Is_Adopted_When_It_Appears()
	{
		DateTimeOffset startAt = new(2026, 1, 15, 20, 0, 0, TimeSpan.Zero);
		Fixture t = SunAnchored(startAt, setting: null, out FakeHaContext ha);

		t.Scheduler.AdvanceBy(TimeSpan.FromMinutes(20).Ticks);
		Assert.AreEqual(0, SleepCalls(ha), "night has no sunset to be placed at, so its boundary is never crossed");

		ha.Trigger(Sun, "above_horizon",
			new() { ["next_setting"] = startAt.AddMinutes(22).ToString("O"), ["elevation"] = -3.0 });

		t.Scheduler.AdvanceBy(TimeSpan.FromSeconds(125).Ticks);
		Assert.AreEqual(1, SleepCalls(ha), "the sun the house was missing places night two minutes out");
	}

	[TestMethod]
	public void SunAnchors_MoveWithTheRisingAndTheSetting_AndNotWithTheElevation()
	{
		FakeHaContext ha = new();
		Dictionary<string, object> attributes = new()
		{
			["next_rising"] = "2026-01-16T07:41:00+00:00",
			["next_setting"] = "2026-01-15T21:12:00+00:00",
			["elevation"] = -3.0,
			["azimuth"] = 241.7
		};

		ha.SetState(Sun, "above_horizon", attributes);
		(DateTimeOffset? Rising, DateTimeOffset? Setting) before = LightingOrchestrator.SunAnchorsOf(ha.GetState(Sun));

		ha.SetState(Sun, "above_horizon", new(attributes) { ["elevation"] = -3.4, ["azimuth"] = 242.1 });
		Assert.AreEqual(before, LightingOrchestrator.SunAnchorsOf(ha.GetState(Sun)),
			"elevation and azimuth move every half minute and no boundary is anchored to either");

		ha.SetState(Sun, "above_horizon", new(attributes) { ["next_setting"] = "2026-01-15T21:13:00+00:00" });
		Assert.AreNotEqual(before, LightingOrchestrator.SunAnchorsOf(ha.GetState(Sun)),
			"a setting a minute later is every sunset-anchored boundary a minute later");

		ha.SetState(Sun, "above_horizon", new(attributes) { ["next_rising"] = "2026-01-16T07:42:00+00:00" });
		Assert.AreNotEqual(before, LightingOrchestrator.SunAnchorsOf(ha.GetState(Sun)));
	}

	[TestMethod]
	public void SunAnchors_OfAnEntityWithNothingToRead_AreBothNull()
	{
		FakeHaContext ha = new();
		ha.SetState(Sun, "unavailable");

		Assert.AreEqual((null, null), LightingOrchestrator.SunAnchorsOf(ha.GetState(Sun)));
		Assert.AreEqual((null, null), LightingOrchestrator.SunAnchorsOf(ha.GetState("sun.absent")));
	}

	/// <summary><c>sun.sun</c> republishes elevation and azimuth every half minute, and no boundary is anchored to either.</summary>
	[TestMethod]
	public void SunMoved_AnnouncesTheAnchorsMoving_AndNotTheElevation()
	{
		DateTimeOffset startAt = new(2026, 1, 15, 20, 0, 0, TimeSpan.Zero);
		Fixture t = SunAnchored(startAt, startAt.AddHours(3), out FakeHaContext ha);
		string setting = startAt.AddHours(3).ToString("O");

		int announced = 0;
		using IDisposable subscription = t.Orchestrator.SunMoved(Sun)!.Subscribe(_ => announced++);

		// The first change after subscribing has nothing behind it to be the same as, so it always announces.
		ha.Trigger(Sun, "above_horizon", new() { ["next_setting"] = setting, ["elevation"] = -3.5 });
		int primed = announced;

		ha.Trigger(Sun, "above_horizon", new() { ["next_setting"] = setting, ["elevation"] = -4.0 });
		ha.Trigger(Sun, "above_horizon", new() { ["next_setting"] = setting, ["elevation"] = -4.5 });
		Assert.AreEqual(primed, announced, "the elevation moved twice more and the setting did not");

		ha.Trigger(Sun, "above_horizon",
			new() { ["next_setting"] = startAt.AddHours(2).ToString("O"), ["elevation"] = -4.5 });
		Assert.AreEqual(primed + 1, announced,
			"a setting an hour earlier is every sunset-anchored boundary an hour earlier");
	}

	/// <summary>A house or a room that names no sun entity watches nothing, never an entity called "".</summary>
	[TestMethod]
	public void SunMoved_WithoutASunEntityToName_IsNull()
	{
		DateTimeOffset startAt = new(2026, 1, 15, 20, 0, 0, TimeSpan.Zero);
		Fixture t = SunAnchored(startAt, startAt.AddHours(3), out FakeHaContext _);

		Assert.IsNull(t.Orchestrator.SunMoved(""));
		Assert.IsNull(t.Orchestrator.SunMoved(null));
		Assert.IsNotNull(t.Orchestrator.SunMoved(Sun), "a named sun is watched");
	}

	// ===================== one room's exception costs that room =====================

	private const string Kitchen = "light.kjokken";
	private const string KitchenMotion = "binary_sensor.kjokken_m";

	private static (LightingOrchestrator Engine, FakeHaContext Ha, FakeLightActuator Actuator, FakeNotifier Notifier) TwoRooms(
		FakeHaContext ha, IStatePublisher publisher)
	{
		ha.SetState(Person, "home");
		ha.SetState(Stue, "off");
		ha.SetState(StueMotion, "off");
		ha.SetState(Kitchen, "off");
		ha.SetState(KitchenMotion, "off");

		AdaptiveLightingConfig config = new()
		{
			Global = new GlobalConfig { Persons = [Person] },
			Periods = [new TimePeriodConfig { Id = "evening", Name = "evening", Start = "18:00", BrightnessPct = 70, ColorTempKelvin = 2700 }],
			Areas =
			[
				new AreaConfig { Id = "stue", Name = "Stue", Lights = [Stue], MotionSensors = [StueMotion] },
				new AreaConfig { Id = "kjokken", Name = "Kjokken", Lights = [Kitchen], MotionSensors = [KitchenMotion] }
			]
		};

		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		FakeLightActuator actuator = new();
		FakeNotifier notifier = new();
		LightingOrchestrator engine = new(
			ha, new FakeHaRegistry(), scheduler, config, actuator, publisher, notifier, NullLoggerFactory.Instance);

		engine.Start();
		return (engine, ha, actuator, notifier);
	}

	[TestMethod]
	public void A_Room_That_Throws_While_Being_Built_Fails_Alone()
	{
		FakeHaContext ha = new() { FailRead = id => id == Kitchen ? new InvalidOperationException("radio gone") : null };

		(LightingOrchestrator engine, _, FakeLightActuator actuator, FakeNotifier notifier) = TwoRooms(ha, new FakeStatePublisher());
		ha.FailRead = null;

		CollectionAssert.AreEqual(new[] { "Stue" }, engine.Areas.Select(area => area.Name).ToArray());
		AreaSetupFault failed = engine.Failures.Single();
		Assert.AreEqual("kjokken", failed.Key);
		StringAssert.Contains(failed.Problem, "radio gone");
		StringAssert.Contains(notifier.Notifications.Single().Message, "Kjokken");

		ha.Trigger(StueMotion, "on");
		Assert.IsTrue(actuator.Applied.Any(applied => applied.EntityId == Stue), "the other room still lights");

		engine.Dispose();
	}

	[TestMethod]
	public void A_Room_That_Throws_While_Starting_Fails_Alone_And_Commands_Nothing()
	{
		(LightingOrchestrator engine, FakeHaContext ha, FakeLightActuator actuator, _) =
			TwoRooms(new FakeHaContext(), new PublisherThatThrowsOnce("Kjokken"));

		CollectionAssert.AreEqual(new[] { "Stue" }, engine.Areas.Select(area => area.Name).ToArray());
		Assert.AreEqual("kjokken", engine.Failures.Single().Key);

		ha.Trigger(KitchenMotion, "on");
		Assert.IsFalse(actuator.Applied.Any(applied => applied.EntityId == Kitchen),
			"a room that failed to start is disposed, not left half-running");

		engine.Dispose();
	}

	/// <summary>Throws on the first snapshot of one room, as an unexpected fault in its opening report would.</summary>
	private sealed class PublisherThatThrowsOnce(string room) : IStatePublisher
	{
		private bool _thrown;

		public void Publish(AreaSnapshot snapshot)
		{
			if (_thrown || snapshot.AreaName != room)
				return;

			_thrown = true;
			throw new InvalidOperationException("publish failed");
		}
	}

	/// <summary>Captures the warnings the engine writes, across every category, in one shared recorder.</summary>
	private sealed class RecordingLoggerFactory : ILoggerFactory
	{
		private readonly RecordingLogger _logger = new();

		public IReadOnlyList<string> Warnings => _logger.Warnings;

		public ILogger CreateLogger(string categoryName) => _logger;

		public void AddProvider(ILoggerProvider provider) { }

		public void Dispose() { }
	}
}
