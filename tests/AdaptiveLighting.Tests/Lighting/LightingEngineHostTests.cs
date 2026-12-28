using AdaptiveLighting.Abstractions;
using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Hosting;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Reactive.Testing;

using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>The save path: validate first, write second, and never the other way round.</summary>
// A refused save must reach no byte of the disk, so "the file is untouched" is the assertion that matters. With
// nothing attached the host validates without the referential checks.
[TestClass]
public sealed class LightingEngineHostTests
{
	private string _directory = "";
	private string _path = "";

	[TestInitialize]
	public void CreateTempDirectory()
	{
		_directory = Path.Combine(Path.GetTempPath(), $"lighting-tests-{Guid.NewGuid():N}");
		Directory.CreateDirectory(_directory);
		_path = Path.Combine(_directory, "AdaptiveLighting.yaml");
	}

	[TestCleanup]
	public void RemoveTempDirectory()
	{
		if (Directory.Exists(_directory))
			Directory.Delete(_directory, recursive: true);
	}

	private LightingEngineHost BuildHost() =>
		new(new LightingConfigStore(_path, NullLogger<LightingConfigStore>.Instance), NullLoggerFactory.Instance);

	/// <summary>A document the validator accepts: a circadian table and one area naming a registry area id.</summary>
	private static AdaptiveLightingConfig Valid() => new()
	{
		ConfigName = "Adaptive lighting [test]",
		Periods = [new TimePeriodConfig { Id = "period_001", Name = "day", Start = "06:00", BrightnessPct = 80, ColorTempKelvin = 3500 }],
		Areas = [new AreaConfig { Name = "Stue", AreaId = "stue" }]
	};

	[TestMethod]
	public void Save_WithNoPeriods_IsRefusedAndNothingIsWritten()
	{
		AdaptiveLightingConfig config = Valid();
		config.Periods = [];

		SaveResult result = BuildHost().Save(config);

		Assert.AreEqual(SaveStatus.Rejected, result.Status);
		Assert.IsFalse(result.Written);
		Assert.IsFalse(File.Exists(_path), "A document the engine cannot run must never reach the disk.");
		Assert.IsFalse(result.Validation.IsValid);
	}

	// The reader ignores an unknown key, so a minimum the schema dropped would load as no minimum at all.
	[TestMethod]
	public void A_Lamp_Minimum_Survives_A_Save_And_A_Reload_And_An_Empty_One_Is_Dropped()
	{
		AdaptiveLightingConfig config = Valid();
		config.Lamps = new() { ["light.reading"] = new LampConfig { MinimumPct = 12.5 }, ["light.other"] = new LampConfig() };

		Assert.IsTrue(BuildHost().Save(config).Written);
		AdaptiveLightingConfig reloaded = BuildHost().Store.Load();

		Assert.AreEqual(12.5, reloaded.Lamps?["light.reading"].MinimumPct);
		Assert.IsFalse(reloaded.Lamps!.ContainsKey("light.other"));
	}

	[TestMethod]
	[DataRow(0d)]
	[DataRow(101d)]
	public void A_Lamp_Minimum_Outside_1_To_100_Is_Refused(double minimum)
	{
		AdaptiveLightingConfig config = Valid();
		config.Lamps = new() { ["light.reading"] = new LampConfig { MinimumPct = minimum } };

		Assert.AreEqual(SaveStatus.Rejected, BuildHost().Save(config).Status);
	}

	[TestMethod]
	public void Save_WithNoAreas_IsAccepted()
	{
		AdaptiveLightingConfig config = Valid();
		config.Areas = [];

		SaveResult result = BuildHost().Save(config);

		Assert.AreNotEqual(SaveStatus.Rejected, result.Status, "an area-less document is valid, just idle");
		Assert.IsTrue(File.Exists(_path), "and it reaches the disk");
	}

	/// <summary>The page renders these messages verbatim, so the refusal has to carry the validator's own words.</summary>
	[TestMethod]
	public void Save_WhenRefused_ReportsTheValidatorsOwnMessages()
	{
		AdaptiveLightingConfig config = Valid();
		config.Defaults.PreOffSeconds = 900;
		config.Defaults.VacancyTimeoutSeconds = 600;

		SaveResult result = BuildHost().Save(config);

		Assert.AreEqual(SaveStatus.Rejected, result.Status);
		Assert.IsTrue(
			result.Validation.Errors.Any(error => error.Contains("PreOffSeconds", StringComparison.Ordinal)),
			$"Expected the validator's PreOffSeconds message, got: {result.Validation}");
	}

	[TestMethod]
	public void Save_WhenRefused_LeavesTheExistingDocumentExactlyAsItWas()
	{
		LightingEngineHost host = BuildHost();
		Assert.AreEqual(SaveStatus.Saved, host.Save(Valid()).Status);

		string before = File.ReadAllText(_path);

		AdaptiveLightingConfig broken = Valid();
		broken.Periods = [];

		Assert.AreEqual(SaveStatus.Rejected, host.Save(broken).Status);
		Assert.AreEqual(before, File.ReadAllText(_path));
	}

	[TestMethod]
	public void Save_OfAValidDocument_WritesItAndItLoadsBack()
	{
		LightingEngineHost host = BuildHost();

		SaveResult result = host.Save(Valid());

		Assert.AreEqual(SaveStatus.Saved, result.Status);
		Assert.IsTrue(result.Written);
		Assert.IsTrue(File.Exists(_path));

		AdaptiveLightingConfig reloaded = host.Store.Load();

		Assert.AreEqual("Adaptive lighting [test]", reloaded.ConfigName);
		Assert.AreEqual("stue", reloaded.Areas.Single().AreaId);
	}

	[TestMethod]
	public void Save_WithNoHomeAssistantAttached_SavesButDoesNotClaimToBeRunning()
	{
		LightingEngineHost host = BuildHost();

		SaveResult result = host.Save(Valid());

		Assert.AreEqual(SaveStatus.Saved, result.Status);
		Assert.IsFalse(host.IsRunning);
		Assert.IsFalse(host.IsAttached);
		Assert.AreEqual(0, host.RunningAreaCount);
	}

	/// <summary>A file that does not parse back after the write reaches the page as a failed save, never as an exception.</summary>
	[TestMethod]
	public void Save_WhenTheWrittenFileDoesNotReadBack_FailsWithoutThrowing()
	{
		LightingEngineHost host = new(
			new LightingConfigStore(_path, new CorruptsAfterWrite(_path)), NullLoggerFactory.Instance);

		SaveResult result = host.Save(Valid());

		Assert.AreEqual(SaveStatus.Failed, result.Status);
		Assert.IsFalse(result.Written);
		Assert.IsFalse(string.IsNullOrWhiteSpace(result.Message));
		Assert.IsNotNull(host.Fault, "the page shows why nothing is running");
		Assert.IsFalse(host.IsRunning);
	}

	// Overwrites the document the moment the store reports its write, before the host re-reads it.
	private sealed class CorruptsAfterWrite(string path) : Microsoft.Extensions.Logging.ILogger<LightingConfigStore>
	{
		private bool _done;

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

		public void Log<TState>(
			Microsoft.Extensions.Logging.LogLevel logLevel,
			Microsoft.Extensions.Logging.EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter)
		{
			if (_done || !formatter(state, exception).StartsWith("Wrote lighting configuration", StringComparison.Ordinal))
				return;

			_done = true;
			File.WriteAllText(path, "not: [valid");
		}
	}

	// ---- the record's only sight of a rebuild ---------------------------------------------------
	// One notice per rebuild is what puts the cause in the timeline; the activity log is fed from per-area events.

	/// <summary>A scheduler on a real date, because from tick zero the engine's periodic timers overflow.</summary>
	private static TestScheduler Clocked()
	{
		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);

		return scheduler;
	}

	/// <summary>A document with no areas, so the rebuild turns on the connection alone and not on the registry.</summary>
	private static AdaptiveLightingConfig Roomless()
	{
		AdaptiveLightingConfig config = Valid();
		config.Areas = [];

		return config;
	}

	/// <summary>The settings page resolves its preview through this latch, so a fresh one would call every held period not begun.</summary>
	[TestMethod]
	public void ARunningEngine_HandsOverItsLatchForPeriodsThatWaitForMovement()
	{
		LightingEngineHost host = BuildHost();
		host.Attach(new FakeHaContext(), new FakeHaRegistry(), Clocked());

		Assert.IsNull(host.MotionPeriods, "nothing is running yet, so there is nothing to ask");

		AdaptiveLightingConfig config = Roomless();

		// Ids, not names: the latch keys on Key.
		config.Periods[0].Id = "day";
		config.Periods.Add(new TimePeriodConfig
		{
			Id = "morning",
			Name = "morning",
			Start = "07:00",
			StartsOnMotion = true,
			BrightnessPct = 60,
			ColorTempKelvin = 3000
		});

		host.Save(config);

		Assert.IsNotNull(host.MotionPeriods);
		Assert.IsTrue(host.MotionPeriods.Holds("morning"), "the document says this period waits for movement");
		Assert.IsFalse(host.MotionPeriods.Holds("day"), "and this one does not");

		MotionPeriodLatch first = host.MotionPeriods;
		host.Reload();

		Assert.AreNotSame(first, host.MotionPeriods, "a rebuild is a new engine, so a cached reference would go stale");

		host.Dispose();

		Assert.IsNull(host.MotionPeriods);
	}

	// ---- a save is not a boundary that went by ---------------------------------------------------

	private const string ModeSelect = "input_select.husmodus";

	/// <summary>A roomless document whose "night" period sets the house asleep, with the two Starts a test picks.</summary>
	private static AdaptiveLightingConfig ScheduleSettingSleep(string eveningStart, string nightStart)
	{
		AdaptiveLightingConfig config = Roomless();

		config.Global.CircadianTickSeconds = 60;
		config.Global.HouseMode = new HouseModeConfig
		{
			Entity = ModeSelect,
			Options =
			[
				new() { Value = "Hjemme", Kind = ModeKind.Normal },
				new() { Value = "Sover", Kind = ModeKind.Sleep }
			]
		};

		config.Periods =
		[
			new TimePeriodConfig { Id = "period_001", Name = "evening", Start = eveningStart, BrightnessPct = 70, ColorTempKelvin = 2700 },
			new TimePeriodConfig { Id = "period_002", Name = "night", Start = nightStart, BrightnessPct = 15, ColorTempKelvin = 2200, SetsModeId = "Sover" }
		];

		return config;
	}

	private static int SleepWrites(FakeHaContext ha) =>
		ha.Calls.Count(call => call.Domain == "input_select" && call.Service == "select_option");

	[TestMethod]
	public void ASave_DoesNotApplyAPeriodsMode_AsIfABoundaryHadGoneBy()
	{
		FakeHaContext ha = new();
		ha.SetState(ModeSelect, "Hjemme");

		LightingEngineHost host = BuildHost();
		TestScheduler scheduler = Clocked();
		host.Attach(ha, new FakeHaRegistry(), scheduler);

		// 20:00 is inside "evening", so that is what the note beside the document ends up naming.
		host.Save(ScheduleSettingSleep(eveningStart: "18:00", nightStart: "23:00"));
		scheduler.AdvanceBy(TimeSpan.FromMinutes(5).Ticks);
		Assert.AreEqual(0, SleepWrites(ha), "nothing has changed the mode yet");

		// Somebody edits the schedule so 20:00 now falls inside "night". The note still names "evening", which
		// reads exactly like a boundary crossed while the engine was down.
		host.Save(ScheduleSettingSleep(eveningStart: "10:00", nightStart: "19:00"));
		scheduler.AdvanceBy(TimeSpan.FromMinutes(5).Ticks);

		Assert.AreEqual(0, SleepWrites(ha),
			"the engine was running the whole time; editing a schedule does not put the house to bed");

		host.Dispose();
	}

	// The control for the test above: the same note against the same document, coming up from nothing.
	[TestMethod]
	public void AStartFromNothing_StillAppliesAPeriodsMode_WhenTheNoteNamesAnEarlierPeriod()
	{
		FakeHaContext ha = new();
		ha.SetState(ModeSelect, "Hjemme");

		LightingEngineHost host = BuildHost();
		TestScheduler scheduler = Clocked();
		host.Attach(ha, new FakeHaRegistry(), scheduler);

		host.Save(ScheduleSettingSleep(eveningStart: "18:00", nightStart: "23:00"));
		scheduler.AdvanceBy(TimeSpan.FromMinutes(5).Ticks);

		// Written, but with no tick behind it, so the note still names "evening".
		host.Save(ScheduleSettingSleep(eveningStart: "10:00", nightStart: "19:00"));
		host.Reload();
		scheduler.AdvanceBy(TimeSpan.FromMinutes(5).Ticks);

		Assert.AreEqual(1, SleepWrites(ha), "night began while this engine was not running, so night's mode applies");

		host.Dispose();
	}

	[TestMethod]
	public void EachRebuild_RaisesOneNotice_SayingWhichKindItWas()
	{
		List<EngineNotice> notices = [];
		LightingEngineHost host = BuildHost();

		using IDisposable subscription = host.Notices.Subscribe(notices.Add);

		host.Attach(new FakeHaContext(), new FakeHaRegistry(), Clocked());
		host.Save(Roomless());
		host.Reload();

		CollectionAssert.AreEqual(
			new[] { EngineNoticeKind.SettingsSaved, EngineNoticeKind.Started },
			notices.ConvertAll(notice => notice.Kind),
			"a save and a start are the two rebuilds, and each is one notice");

		host.Dispose();
	}

	/// <summary>The engine is started by the bootstrap app, which can beat the web host's recorder to it.</summary>
	[TestMethod]
	public void TheStartNotice_ReachesARecorderThatSubscribedAfterwards()
	{
		LightingEngineHost host = BuildHost();
		host.Attach(new FakeHaContext(), new FakeHaRegistry(), Clocked());
		host.Save(Roomless());

		List<EngineNotice> notices = [];
		using IDisposable subscription = host.Notices.Subscribe(notices.Add);

		Assert.AreEqual(1, notices.Count, "the rebuild that already happened is still the one that explains the rows");

		host.Dispose();
	}

	[TestMethod]
	public void ARebuildThatCannotRun_RaisesNothing()
	{
		List<EngineNotice> notices = [];
		LightingEngineHost host = BuildHost();

		using IDisposable subscription = host.Notices.Subscribe(notices.Add);

		// Nothing attached, so the document is written and no engine is built.
		host.Save(Roomless());

		Assert.AreEqual(0, notices.Count, "nothing was rebuilt, so the record must not say the house was");
	}

	[TestMethod]
	public void Save_OverAnExistingDocument_KeepsOneBackup()
	{
		LightingEngineHost host = BuildHost();
		host.Save(Valid());

		string first = File.ReadAllText(_path);

		AdaptiveLightingConfig second = Valid();
		second.ConfigName = "Adaptive lighting [second]";
		host.Save(second);

		Assert.IsTrue(host.Store.HasBackup);
		Assert.AreEqual(first, File.ReadAllText(host.Store.BackupPath));
		StringAssert.Contains(File.ReadAllText(_path), "[second]");
	}

	[TestMethod]
	public void Save_LeavesNoTemporaryFilesBehind()
	{
		BuildHost().Save(Valid());

		Assert.AreEqual(0, Directory.GetFiles(_directory, "*.tmp").Length);
	}

	[TestMethod]
	public void Reload_WhenTheFileIsMissing_ReportsItRatherThanThrowing()
	{
		LightingEngineHost host = BuildHost();

		SaveResult result = host.Reload();

		Assert.AreEqual(SaveStatus.Failed, result.Status);
		Assert.IsFalse(host.IsRunning);
		Assert.IsNotNull(host.Fault);
	}

	[TestMethod]
	public void Reload_WhenTheFileIsCorrupt_ReportsItRatherThanThrowing()
	{
		File.WriteAllText(_path, "\tnot: [valid\n  yaml\n");

		SaveResult result = BuildHost().Reload();

		Assert.AreEqual(SaveStatus.Failed, result.Status);
		Assert.IsFalse(result.Validation.IsValid);
	}

	[TestMethod]
	public void Save_WithAnAreaThatCannotResolve_StillSaves()
	{
		AdaptiveLightingConfig config = Valid();
		config.Areas.Add(new AreaConfig { Name = "Broken" });

		SaveResult result = BuildHost().Save(config);

		Assert.AreEqual(SaveStatus.Saved, result.Status);
		Assert.IsTrue(result.Validation.IsValid, "An area error is not a document error.");
		Assert.AreEqual("Broken", result.Validation.AreaErrors.Single().AreaName);
		Assert.IsTrue(File.Exists(_path));
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void A_Room_Whose_Holder_Or_Blocker_Home_Assistant_Does_Not_Know_Runs_And_Is_Not_Called_Skipped(bool inverted)
	{
		FakeHaContext ha = new();
		ha.SetState("light.lounge", "off");
		LightingEngineHost host = BuildHost();
		host.Attach(ha, new FakeHaRegistry(), Clocked());

		AdaptiveLightingConfig config = Roomless();
		config.Areas =
		[
			new AreaConfig
			{
				Name = "Lounge",
				Id = "room_001",
				Lights = ["light.lounge"],
				KeepLitWhenOn = ["media_player.ghost"],
				KeepLitWhenOnInverted = inverted,
				IgnoreWhenOn = ["binary_sensor.ghost"],
				IgnoreWhenOnInverted = inverted
			}
		];

		SaveResult result = host.Save(config);

		Assert.AreEqual(1, host.RunningAreaCount, "the room runs");
		Assert.AreEqual(0, result.Validation.AreaErrors.Count, "so it must not be reported as skipped");
		Assert.AreEqual(2, result.Validation.AreaWarnings.Count, "but each missing entity is worth knowing");

		host.Dispose();
	}

	// The only lamp is the unknown one: the room still resolves, so nothing may call it skipped.
	[TestMethod]
	public void A_Room_Whose_Lamp_And_Sensors_Home_Assistant_Does_Not_Know_Runs_And_Is_Not_Called_Skipped()
	{
		FakeHaContext ha = new();
		ha.SetState("light.other", "off");
		LightingEngineHost host = BuildHost();
		host.Attach(ha, new FakeHaRegistry(), Clocked());

		AdaptiveLightingConfig config = Roomless();
		config.Areas =
		[
			new AreaConfig
			{
				Name = "Lounge",
				Id = "room_001",
				Lights = ["light.ghost"],
				MotionSensors = ["binary_sensor.ghost_motion"],
				LeadInSensors = ["binary_sensor.ghost_lead_in"],
				LuxSensor = "sensor.ghost_lux"
			}
		];

		SaveResult result = host.Save(config);

		Assert.AreEqual(1, host.RunningAreaCount, "the room runs");
		Assert.AreEqual(0, result.Validation.AreaErrors.Count, "so it must not be reported as skipped");
		Assert.AreEqual(4, result.Validation.AreaWarnings.Count);

		host.Dispose();
	}

	// A missing sensor beside the fault that stops the room must not turn the room into one that runs.
	[TestMethod]
	public void A_Room_That_Cannot_Run_Is_Still_Called_Skipped_Beside_Its_Missing_Sensor()
	{
		FakeHaContext ha = new();
		ha.SetState("light.other", "off");
		LightingEngineHost host = BuildHost();
		host.Attach(ha, new FakeHaRegistry(), Clocked());

		AdaptiveLightingConfig config = Roomless();
		config.Areas =
		[
			new AreaConfig { Name = "No lamps", Id = "room_001", MotionSensors = ["binary_sensor.ghost"] },
			new AreaConfig { Name = "No such area", AreaId = "nope", MotionSensors = ["binary_sensor.ghost"] }
		];

		SaveResult result = host.Save(config);

		Assert.AreEqual(0, host.RunningAreaCount);
		CollectionAssert.AreEqual(
			new[] { "No lamps", "No such area" },
			result.Validation.AreaErrors.Select(error => error.AreaName).ToArray(),
			"one error each, for what stops the room");

		host.Dispose();
	}

	[TestMethod]
	public void RoomRunOf_Says_Running_Failed_With_Its_Reason_Or_Neither()
	{
		FakeHaContext ha = new();
		ha.SetState("light.lounge", "off");
		LightingEngineHost host = BuildHost();
		host.Attach(ha, new FakeHaRegistry(), Clocked());

		AdaptiveLightingConfig config = Roomless();
		config.Areas =
		[
			new AreaConfig { Name = "Lounge", Id = "room_001", Lights = ["light.lounge"] },
			new AreaConfig { Name = "Broken", Id = "room_002", AreaId = "nope" },
			new AreaConfig { Name = "Off", Id = "room_003", AreaId = "gone", Enabled = false }
		];

		SaveResult result = host.Save(config);

		Assert.AreEqual(RoomRun.Running, host.RoomRunOf("room_001").Run);
		RoomRunState broken = host.RoomRunOf("nope");
		Assert.AreEqual(RoomRun.Failed, broken.Run);
		Assert.IsFalse(string.IsNullOrEmpty(broken.Reason));
		Assert.AreEqual(RoomRunState.NotRunning, host.RoomRunOf("gone"), "a room switched off is no failure");
		Assert.AreEqual(RoomRunState.NotRunning, host.RoomRunOf("room_999"));
		CollectionAssert.AreEqual(new[] { "Broken" }, result.Validation.AreaErrors.Select(error => error.AreaName).ToArray(),
			"and the switched-off room is not called skipped");
		Assert.IsFalse(ha.Calls.Any(call => call.Domain == "persistent_notification" && call.Data is Dictionary<string, object> data
			&& (data.GetValueOrDefault("message") as string ?? "").Contains("Off", StringComparison.Ordinal)),
			"nor named in a notification");

		host.Dispose();
		Assert.AreEqual(RoomRunState.NotRunning, host.RoomRunOf("room_001"), "nothing runs once the engine is gone");
	}

	// The engine is told to stop the moment its start throws, or its rooms keep commanding lights while the house
	// reads as stopped.
	[TestMethod]
	public void An_Engine_Whose_Start_Throws_Is_Disposed_And_Commands_Nothing()
	{
		FakeHaContext ha = new();
		ha.SetState("light.lounge", "off");
		ha.SetState("binary_sensor.lounge_motion", "off");
		ha.WhenCalled = call =>
		{
			if (call.Domain == "persistent_notification")
				throw new InvalidOperationException("notification failed");
		};

		LightingEngineHost host = BuildHost();
		host.Attach(ha, new FakeHaRegistry(), Clocked());

		AdaptiveLightingConfig config = Roomless();
		config.Areas =
		[
			new AreaConfig { Name = "Lounge", Id = "room_001", Lights = ["light.lounge"], MotionSensors = ["binary_sensor.lounge_motion"] },
			new AreaConfig { Name = "Broken", Id = "room_002", AreaId = "nope" }
		];

		host.Save(config);
		Assert.IsFalse(host.IsRunning, "the start threw, so the house reads as stopped");

		ha.Calls.Clear();
		ha.Trigger("binary_sensor.lounge_motion", "on");
		Assert.IsFalse(ha.Calls.Any(call => call.Domain == "light"), "and no room of that engine is left running");

		host.Dispose();
	}

	/// <summary>Re-pointing a room at an area another room already uses.</summary>
	// Room.razor navigates to the new area only on SaveResult.Written; downgrading this refusal to a warning makes
	// that guard dead code.
	[TestMethod]
	public void Save_WhenTwoRoomsWouldShareAnAreaId_IsRefusedAndNothingIsWritten()
	{
		AdaptiveLightingConfig config = Valid();
		config.Areas = [new AreaConfig { AreaId = "stue" }, new AreaConfig { AreaId = "kjokken" }];

		LightingEngineHost host = BuildHost();
		Assert.AreEqual(SaveStatus.Saved, host.Save(config).Status, "two distinct rooms save perfectly well");

		string before = File.ReadAllText(_path);

		config.Areas[1].AreaId = "stue";

		SaveResult result = host.Save(config);

		Assert.AreEqual(SaveStatus.Rejected, result.Status);
		Assert.IsFalse(result.Written);
		Assert.IsFalse(result.Validation.IsValid);
		Assert.IsTrue(
			result.Validation.Errors.Any(error => error.Contains("Duplicate area 'stue'", StringComparison.Ordinal)),
			$"Expected the validator's duplicate-area message, got: {result.Validation}");
		Assert.AreEqual(before, File.ReadAllText(_path), "a refused save leaves the document exactly as it was");
	}

	[TestMethod]
	public void Validate_DoesNotTouchTheDisk()
	{
		BuildHost().Validate(Valid());

		Assert.IsFalse(File.Exists(_path));
	}

	/// <summary>The pre-2.0 schema, as it sits on disk in a house that has not been upgraded yet.</summary>
	private const string LegacySchema =
		"""
		AdaptiveLighting.Configuration.AdaptiveLightingConfig:
		  ConfigName: "Adaptive lighting [test]"
		  Global:
		    ZonesAutoDiscovered: true
		  Periods:
		    - Id: day
		      Name: day
		      Start: "06:00"
		      BrightnessPct: 80
		      ColorTempKelvin: 3500
		  Zones:
		    - Name: Stue
		      AreaId: stue
		""";

	/// <summary>The migration is a write like any other, so the pre-upgrade file lands in the store's one backup slot.</summary>
	[TestMethod]
	public void Reload_OfALegacyDocument_RewritesItOnceAndLeavesThePreviousFileAtTheBackupPath()
	{
		File.WriteAllText(_path, LegacySchema);
		string original = File.ReadAllText(_path);

		LightingEngineHost host = BuildHost();

		SaveResult first = host.Reload();

		Assert.AreEqual(SaveStatus.Saved, first.Status, "the document is runnable; only its key names were old");
		Assert.AreEqual("stue", host.Store.Load().Areas.Single().AreaId, "and it loaded with its rooms");

		string migrated = File.ReadAllText(_path);

		StringAssert.Contains(migrated, "Areas:");
		StringAssert.Contains(migrated, "AreasAutoDiscovered:");
		StringAssert.DoesNotMatch(migrated, new System.Text.RegularExpressions.Regex("Zones"));

		Assert.IsTrue(host.Store.HasBackup);
		Assert.AreEqual(original, File.ReadAllText(host.Store.BackupPath),
			"the backup is the pre-migration file, byte for byte");

		// Once, not on every start: a second rewrite pushes the only pre-migration copy out of the backup slot.
		host.Reload();

		Assert.AreEqual(migrated, File.ReadAllText(_path));
		Assert.AreEqual(original, File.ReadAllText(host.Store.BackupPath));
	}

	/// <summary>A writer that never heard of the normaliser or the validator gets both anyway.</summary>
	// Both live in the host's one write step, so neither the person's save nor the migrating write can skip them.
	[TestMethod]
	public void TheWritePath_NormalisesAndValidatesWhoeverWrites()
	{
		LightingEngineHost host = BuildHost();

		AdaptiveLightingConfig broken = WithAnEmptyLevelsRow();

		SaveResult refused = host.Save(broken);

		Assert.AreEqual(SaveStatus.Rejected, refused.Status);
		Assert.IsFalse(refused.Validation.IsValid);
		Assert.IsFalse(File.Exists(_path), "a refused write reaches no byte of the disk");
		Assert.AreEqual(0, broken.Areas.Single().Levels!.Count, "and it was normalised on the way to being refused");

		// The migrating write is the other writer, and it goes out over a document the engine cannot run.
		File.WriteAllText(_path, LegacySchemaTheEngineCannotRun);

		SaveResult forced = host.Reload();

		Assert.IsFalse(forced.Validation.IsValid, "written, and the errors come back with it to be reported");
		StringAssert.Contains(File.ReadAllText(_path), "Areas:", "the write happened");
		Assert.IsFalse(string.IsNullOrWhiteSpace(host.Store.Load().Periods.Single().Id),
			"and it was normalised too: the ids every later reference resolves by are minted on the way out");
	}

	/// <summary>A document the engine cannot run, carrying the one row the normaliser is certain to drop.</summary>
	// A row that states nothing is what the settings page leaves behind when a value is cleared, so dropping it is
	// the plainest sign that a write went through the normaliser.
	private static AdaptiveLightingConfig WithAnEmptyLevelsRow()
	{
		AdaptiveLightingConfig config = Valid();
		config.Periods = [];
		config.Areas[0].Levels = [new RoomLevelOverride()];

		return config;
	}

	/// <summary>A warning is no error at any level: the write goes ahead and the dangling row survives it.</summary>
	[TestMethod]
	public void Save_WithADanglingLevelsRow_WarnsAndTheRowSurvivesTheWrite()
	{
		AdaptiveLightingConfig config = Valid();
		config.Periods[0].Id = "day";
		config.Areas[0].Levels = [new RoomLevelOverride { PeriodId = "deleted-period", BrightnessPct = 40 }];

		LightingEngineHost host = BuildHost();

		SaveResult result = host.Save(config);

		Assert.AreEqual(SaveStatus.Saved, result.Status);
		Assert.IsTrue(
			result.Validation.Warnings.Any(warning => warning.Contains("deleted-period", StringComparison.Ordinal)),
			$"Expected the dangling-row warning, got: {result.Validation}");
		Assert.AreEqual(40d, host.Store.Load().Areas.Single().Levels.Single().BrightnessPct,
			"the row is worth more than the tidiness, so it survives the write it did not block");
	}

	/// <summary>The pre-2.0 schema holding a document the engine cannot run: a brightness outside the physical range.</summary>
	private const string LegacySchemaTheEngineCannotRun =
		"""
		AdaptiveLighting.Configuration.AdaptiveLightingConfig:
		  ConfigName: "Adaptive lighting [test]"
		  Periods:
		    - Id: day
		      Name: day
		      Start: "06:00"
		      BrightnessPct: 500
		      ColorTempKelvin: 3500
		  Zones:
		    - Name: Stue
		      AreaId: stue
		""";

	/// <summary>The title the forced write reports itself under, its own card and not the invalid-document one.</summary>
	private const string ForcedWriteTitle = "Adaptive lighting: the settings file was written with errors";

	/// <summary>The titles Home Assistant was asked to raise a persistent notification card under.</summary>
	private static List<string> NotificationTitles(FakeHaContext ha) =>
	[
		.. ha.Calls
			.Where(call => call.Domain == "persistent_notification" && call.Service == "create")
			.Select(call => call.Data as Dictionary<string, object>)
			.OfType<Dictionary<string, object>>()
			.Select(data => data.GetValueOrDefault("title") as string)
			.OfType<string>()
	];

	/// <summary>The migrating write goes out over a document that does not validate, because refusing it would strand the house on an unreadable file.</summary>
	[TestMethod]
	public void Reload_OfALegacyDocumentTheEngineCannotRun_MigratesItAnywayAndReportsTheErrors()
	{
		File.WriteAllText(_path, LegacySchemaTheEngineCannotRun);

		FakeHaContext ha = new();
		LightingEngineHost host = BuildHost();
		host.Attach(ha, new FakeHaRegistry(), Clocked());

		SaveResult result = host.Reload();

		Assert.IsFalse(result.Validation.IsValid, "the document is exactly the one the engine cannot run");

		string migrated = File.ReadAllText(_path);

		StringAssert.Contains(migrated, "Areas:", "the write happened");
		StringAssert.DoesNotMatch(migrated, new System.Text.RegularExpressions.Regex("Zones"));

		CollectionAssert.Contains(NotificationTitles(ha), ForcedWriteTitle, "and it said so");

		host.Dispose();
	}

	/// <summary>A migrating write over a runnable document reports nothing: there is nothing to report.</summary>
	[TestMethod]
	public void Reload_OfALegacyDocumentThatRuns_MigratesItWithoutReportingAFault()
	{
		File.WriteAllText(_path, LegacySchema);

		FakeHaContext ha = new();
		LightingEngineHost host = BuildHost();
		host.Attach(ha, new FakeHaRegistry(), Clocked());

		host.Reload();

		CollectionAssert.DoesNotContain(NotificationTitles(ha), ForcedWriteTitle);

		host.Dispose();
	}

	/// <summary>A person's save is normalised, so what reaches the disk is the tidied document and not what the page sent.</summary>
	[TestMethod]
	public void Save_WritesTheNormalisedDocument()
	{
		LightingEngineHost host = BuildHost();

		AdaptiveLightingConfig config = Valid();
		config.Areas[0].Levels = [new RoomLevelOverride()];

		Assert.AreEqual(SaveStatus.Saved, host.Save(config).Status);

		Assert.AreEqual(0, config.Areas.Single().Levels!.Count, "the row that states nothing is dropped on the way out");
		Assert.AreEqual(0, host.Store.Load().Areas.Single().Levels?.Count ?? 0, "and the file holds no trace of it");
	}

	/// <summary>The migrating write is a write, so what lands on disk is the normalised document.</summary>
	[TestMethod]
	public void Reload_OfALegacyDocument_WritesTheNormalisedDocument()
	{
		File.WriteAllText(_path, LegacySchema);

		LightingEngineHost host = BuildHost();

		host.Reload();

		Assert.IsFalse(string.IsNullOrWhiteSpace(host.Store.Load().Periods.Single().Id),
			"the normaliser mints the ids every later reference resolves by");

		string migrated = File.ReadAllText(_path);

		// The document is current now, so there is no second migrating write and nothing left to normalise.
		host.Reload();

		Assert.AreEqual(migrated, File.ReadAllText(_path), "a reload that writes nothing normalises nothing");
	}

	/// <summary>A document whose period carries a slug-and-random id.</summary>
	private const string SchemaWithOldIds =
		"""
		AdaptiveLighting.Configuration.AdaptiveLightingConfig:
		  ConfigName: "Adaptive lighting [test]"
		  Periods:
		    - Id: day-ab12
		      Name: day
		      Start: "06:00"
		      BrightnessPct: 80
		      ColorTempKelvin: 3500
		  Areas:
		    - Name: Living room
		      AreaId: living_room
		      Levels:
		        - PeriodId: day-ab12
		          BrightnessPct: 40
		""";

	[TestMethod]
	public void Reload_OfADocumentWithOldIds_ConvertsItOnce_AndTheBackupIsTheOriginal()
	{
		File.WriteAllText(_path, SchemaWithOldIds);
		string original = File.ReadAllText(_path);

		LightingEngineHost host = BuildHost();

		Assert.AreEqual(SaveStatus.Saved, host.Reload().Status);

		string converted = File.ReadAllText(_path);
		AdaptiveLightingConfig config = host.Store.Load();

		Assert.AreEqual("period_001", config.Periods.Single().Id);
		Assert.AreEqual("period_001", config.Areas.Single().Levels.Single().PeriodId);
		Assert.AreEqual(40d, config.Areas.Single().Levels.Single().BrightnessPct, "and the row still says what it said");
		Assert.AreEqual(original, File.ReadAllText(host.Store.BackupPath), "the backup is the file before the conversion");

		// The root key is a literal every document stores; it must not follow the class's namespace.
		Assert.IsTrue(converted.Contains("AdaptiveLighting.Configuration.AdaptiveLightingConfig:", StringComparison.Ordinal));
		Assert.IsFalse(converted.Contains("Adaptive.Settings.AdaptiveLightingConfig", StringComparison.Ordinal));

		host.Reload();

		Assert.AreEqual(converted, File.ReadAllText(_path), "nothing to convert the second time");
		Assert.AreEqual(original, File.ReadAllText(host.Store.BackupPath), "so the one backup slot still holds it");
	}

	[TestMethod]
	public void Reload_OfADocumentWithOldIds_RepointsTheLastPeriodNote()
	{
		File.WriteAllText(_path, SchemaWithOldIds);
		new LastPeriodStore(_path, NullLogger<LastPeriodStore>.Instance).TrySave("day-ab12");

		LightingEngineHost host = BuildHost();
		host.Reload();
		host.Dispose();

		Assert.AreEqual("period_001", new LastPeriodStore(_path, NullLogger<LastPeriodStore>.Instance).Load(),
			"an old id names no period after the renumbering, so the start would read the period as unknown");
	}
	/// <summary><see cref="LightingEngineHost.Reload"/> never throws: its caller is the <c>[NetDaemonApp]</c> bootstrap, and an app that throws takes its DI scope and <c>IHaContext</c> with it.</summary>
	[TestMethod]
	public void Reload_OfADocumentWithASectionEmptiedByHand_LoadsItRatherThanThrowing()
	{
		File.WriteAllText(_path,
			$"""
			{LightingConfigDocument.RootKey}:
			  ConfigName: "Adaptive lighting [test]"
			  Global:
			  Defaults:
			  Areas:
			  Periods:
			    - Id: day
			      Name: day
			      Start: "06:00"
			      BrightnessPct: 80
			      ColorTempKelvin: 3500
			""");

		LightingEngineHost host = BuildHost();

		SaveResult result = host.Reload();

		Assert.AreEqual(SaveStatus.Saved, result.Status, "an emptied section is a document with nothing in it, not a broken one");
		Assert.AreEqual(0, host.Store.Load().Areas.Count);
		Assert.AreEqual("day", host.Store.Load().Periods.Single().Name, "and what the file does say is still read");
	}

	/// <summary>A stray <c>-</c> is a null inside the list every consumer iterates, which the emptied-section test does not cover.</summary>
	[TestMethod]
	public void Reload_OfADocumentWithABlankListEntry_LoadsItRatherThanThrowing()
	{
		File.WriteAllText(_path,
			$"""
			{LightingConfigDocument.RootKey}:
			  Periods:
			    - Id: day
			      Name: day
			      Start: "06:00"
			      BrightnessPct: 80
			      ColorTempKelvin: 3500
			  Areas:
			    -
			    - Name: Stue
			      AreaId: stue
			""");

		LightingEngineHost host = BuildHost();

		SaveResult result = host.Reload();

		Assert.AreEqual(SaveStatus.Saved, result.Status);
		Assert.AreEqual("stue", host.Store.Load().Areas.Single().AreaId, "the room that is really there survives");
	}

	/// <summary>Discovery runs on a timer with no caller left to catch anything, and an unobserved exception on a thread-pool scheduler ends the process.</summary>
	// NetDaemon's registry throws until its first connection completes, so a house on a slow link reaches this path.
	[TestMethod]
	public void AreaDiscovery_WhenTheRegistryIsStillUnreadable_IsAbandonedRatherThanThrownOntoTheScheduler()
	{
		File.WriteAllText(_path,
			$"""
			{LightingConfigDocument.RootKey}:
			  Periods:
			    - Id: day
			      Name: day
			      Start: "06:00"
			      BrightnessPct: 80
			      ColorTempKelvin: 3500
			  Areas: []
			""");

		TestScheduler scheduler = new();
		LightingEngineHost host = BuildHost();

		host.Attach(new FakeHaContext(), new UnreadableRegistry(), scheduler);
		host.Reload();

		// Fires the armed discovery; unguarded, the registry's exception comes straight back out here.
		scheduler.AdvanceBy(TimeSpan.FromMinutes(1).Ticks);

		Assert.IsFalse(host.Store.Load().Global.AreasAutoDiscovered,
			"and the once-only flag stays clear, so the rooms are proposed again on the next start");

		host.Dispose();
	}

	/// <summary>A document with no rooms in it, which is the whole precondition for discovery.</summary>
	private const string NoRoomsYet =
		"""
		AdaptiveLighting.Configuration.AdaptiveLightingConfig:
		  Periods:
		    - Id: day
		      Name: day
		      Start: "06:00"
		      BrightnessPct: 80
		      ColorTempKelvin: 3500
		  Areas: []
		""";

	/// <summary>Switching the app off in Home Assistant and on again is a house's only way to ask for the rooms a first scan was too early to see.</summary>
	// Discovery is once-only within one run, so the flag that says "already armed" has to be cleared by Detach.
	[TestMethod]
	public void AreaDiscovery_AfterTheAppIsSwitchedOffAndOnAgain_IsArmedAgain()
	{
		File.WriteAllText(_path, NoRoomsYet);

		TestScheduler scheduler = new();
		FakeHaContext ha = new();
		CountsAreaScans registry = new();
		LightingEngineHost host = BuildHost();

		host.Attach(ha, registry, scheduler);
		host.Reload();

		int armed = registry.AreaScans;
		scheduler.AdvanceBy(TimeSpan.FromMinutes(1).Ticks);

		Assert.IsTrue(registry.AreaScans > armed, "the control: the first scan runs, so a second one is a real difference");

		host.Detach();
		host.Attach(ha, registry, scheduler);
		host.Reload();

		int rearmed = registry.AreaScans;
		scheduler.AdvanceBy(TimeSpan.FromMinutes(1).Ticks);

		Assert.IsTrue(registry.AreaScans > rearmed,
			"the app was switched off and on again, so the registry is scanned again");

		Assert.IsFalse(host.Store.Load().Global.AreasAutoDiscovered,
			"a scan that found nothing leaves the once-only flag clear either way");

		host.Dispose();
	}

	/// <summary>An empty registry that says how often the area list was walked.</summary>
	// A fake cannot hand back areas: HassModel's Area has no public constructor. Counting the walk is what is
	// left to see a scan by.
	private sealed class CountsAreaScans : IHaRegistry
	{
		public int AreaScans { get; private set; }

		public IReadOnlyCollection<EntityRegistration> Entities => [];

		public IReadOnlyCollection<Device> Devices => [];

		public IReadOnlyCollection<Area> Areas
		{
			get
			{
				AreaScans++;

				return [];
			}
		}

		public IReadOnlyCollection<Floor> Floors => [];

		public IReadOnlyCollection<Label> Labels => [];

		public EntityRegistration? GetEntityRegistration(string entityId) => null;

		public Device? GetDevice(string deviceId) => null;

		public Area? GetArea(string areaId) => null;

		public Floor? GetFloor(string floorId) => null;

		public Label? GetLabel(string labelId) => null;
	}

	/// <summary>An <see cref="IHaRegistry"/> behaving as NetDaemon's does before its first connection completes.</summary>
	private sealed class UnreadableRegistry : IHaRegistry
	{
		public IReadOnlyCollection<EntityRegistration> Entities => throw new InvalidOperationException("not connected");

		public IReadOnlyCollection<Device> Devices => throw new InvalidOperationException("not connected");

		public IReadOnlyCollection<Area> Areas => throw new InvalidOperationException("not connected");

		public IReadOnlyCollection<Floor> Floors => throw new InvalidOperationException("not connected");

		public IReadOnlyCollection<Label> Labels => throw new InvalidOperationException("not connected");

		public EntityRegistration? GetEntityRegistration(string entityId) => throw new InvalidOperationException("not connected");

		public Device? GetDevice(string deviceId) => throw new InvalidOperationException("not connected");

		public Area? GetArea(string areaId) => throw new InvalidOperationException("not connected");

		public Floor? GetFloor(string floorId) => throw new InvalidOperationException("not connected");

		public Label? GetLabel(string labelId) => throw new InvalidOperationException("not connected");
	}

	[TestMethod]
	public void Reload_OfACurrentSchemaDocument_WritesNothing()
	{
		LightingEngineHost host = BuildHost();
		host.Save(Valid());

		string before = File.ReadAllText(_path);
		DateTime writtenAtUtc = File.GetLastWriteTimeUtc(_path);
		bool hadBackup = host.Store.HasBackup;

		host.Reload();

		Assert.AreEqual(before, File.ReadAllText(_path));
		Assert.AreEqual(writtenAtUtc, File.GetLastWriteTimeUtc(_path), "no write means no new timestamp");
		Assert.AreEqual(hadBackup, host.Store.HasBackup, "and nothing new lands in the backup slot");
	}

	// Every page open reads the file again, and a retired key stays in it until somebody saves.
	[TestMethod]
	public void A_Retired_Key_Is_Logged_Once_However_Often_The_File_Is_Read()
	{
		// Saved first, so start-up has nothing to convert: a rewrite would drop the key and the test could not fail.
		BuildHost().Save(Valid());
		File.WriteAllText(_path,
			File.ReadAllText(_path).Replace("  Global:", "  Global:\n    KillSwitchActiveWhenOff: true", StringComparison.Ordinal));
		RecordingLogger<LightingConfigStore> log = new();
		LightingEngineHost host = new(new LightingConfigStore(_path, log), NullLoggerFactory.Instance);

		host.Reload();
		host.Store.Load();
		AdaptiveLightingConfig page = host.Store.Load();

		StringAssert.Contains(File.ReadAllText(_path), "KillSwitchActiveWhenOff", StringComparison.Ordinal);
		Assert.AreEqual(1, log.Warnings.Count(warning => warning.Contains("KillSwitchActiveWhenOff", StringComparison.Ordinal)));
		Assert.IsTrue(host.Validate(page).Warnings.Any(warning => warning.Contains("KillSwitchActiveWhenOff", StringComparison.Ordinal)),
			"the pages still say it");

		Assert.IsTrue(host.Save(page).Written);
		Assert.IsFalse(host.Validate(page).Warnings.Any(warning => warning.Contains("KillSwitchActiveWhenOff", StringComparison.Ordinal)),
			"and stop saying it once the document is saved");
	}

	/// <summary>The Light on button must be closed, with a reason, wherever there is no running room behind it.</summary>
	[TestMethod]
	public void Lighting_A_Room_By_Hand_Is_Refused_While_Nothing_Is_Running()
	{
		LightingEngineHost host = BuildHost();

		Assert.IsNotNull(host.LightNowRefusal("stue"));
		Assert.IsNotNull(host.LightNow("stue"));
		Assert.IsNotNull(host.LightNowRefusal(null), "a room with no Home Assistant area cannot be lit either");
	}

	/// <summary>The save message compares rooms switched on with rooms switched on, so it never reads 2 of 1.</summary>
	[TestMethod]
	public void Save_WithOneRoomSwitchedOff_CountsRunningRoomsAgainstRoomsSwitchedOn()
	{
		FakeHaContext ha = new();
		ha.SetState("light.room_a", "off");
		ha.SetState("light.room_b", "off");
		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero).Ticks);

		LightingEngineHost host = BuildHost();
		host.Attach(ha, new FakeHaRegistry(), scheduler);

		AdaptiveLightingConfig config = Valid();
		config.Areas =
		[
			new AreaConfig { Id = "room_a", Name = "Room A", Lights = ["light.room_a"] },
			new AreaConfig { Id = "room_b", Name = "Room B", Lights = ["light.room_b"], Enabled = false }
		];

		SaveResult result = host.Save(config);

		Assert.AreEqual("Saved: 1 of 1 rooms are running.", result.Message);
		Assert.AreEqual(1, host.RunningAreaCount, "the page's count agrees with the save message");
	}

	[TestMethod]
	public void Save_WhileTheMasterSwitchPausesLighting_StillCountsEveryRoomSwitchedOnAsRunning()
	{
		FakeHaContext ha = new();
		ha.SetState("light.room_a", "off");
		ha.SetState("light.room_b", "off");
		TestScheduler scheduler = new();
		scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero).Ticks);

		LightingEngineHost host = BuildHost();
		host.Attach(ha, new FakeHaRegistry(), scheduler);

		AdaptiveLightingConfig config = Valid();
		config.Global.Enabled = false;
		config.Areas =
		[
			new AreaConfig { Id = "room_a", Name = "Room A", Lights = ["light.room_a"] },
			new AreaConfig { Id = "room_b", Name = "Room B", Lights = ["light.room_b"] }
		];

		SaveResult result = host.Save(config);

		Assert.AreEqual("Saved: 2 of 2 rooms are running.", result.Message, "paused is not failed to start");
		Assert.AreEqual(2, host.RunningAreaCount);
	}
}
