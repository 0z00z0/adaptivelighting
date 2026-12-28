using AdaptiveLighting.Abstractions;
using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Ha;
using AdaptiveLighting.Hosting;
using AdaptiveLighting.Web.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using NetDaemon.HassModel;

namespace AdaptiveLighting.Tests.Web;

/// <summary>The room page's rules, with no renderer: the save timer, a refused write, and a running level test.</summary>
// The model is a plain class precisely so these can be asserted without a component. Its dispatcher runs the work
// inline here, which is what makes the delayed write observable in a test.
[TestClass]
public sealed class RoomPageModelTests
{
	private const string AreaId = "stue";
	private const string PeriodId = "evening-test";

	private string _directory = "";
	private string _path = "";
	private FakeHaContext _ha = new();
	private ServiceProvider? _provider;
	private AreaSnapshotCache? _cache;
	private ActivityLog _activity = new();

	// The cache subscribes before any test publishes, because a report raised before it is listening is a report
	// nobody heard.
	[TestInitialize]
	public void CreateTempDirectory()
	{
		_directory = Path.Combine(Path.GetTempPath(), $"lighting-tests-{Guid.NewGuid():N}");
		Directory.CreateDirectory(_directory);
		_path = Path.Combine(_directory, "AdaptiveLighting.yaml");
		_ha = new FakeHaContext();
		_activity = new ActivityLog();

		_provider = new ServiceCollection()
			.AddSingleton<IHaContext>(_ha)
			.BuildServiceProvider();

		_cache = new AreaSnapshotCache(
			_provider.GetRequiredService<IServiceScopeFactory>(),
			NullLogger<AreaSnapshotCache>.Instance,
			_activity);

		_cache.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
	}

	[TestCleanup]
	public void RemoveTempDirectory()
	{
		if (_cache is { } cache)
			cache.DisposeAsync().AsTask().GetAwaiter().GetResult();

		_provider?.Dispose();

		if (Directory.Exists(_directory))
			Directory.Delete(_directory, recursive: true);
	}

	[TestMethod]
	public async Task AnEditArmsTheSaveAndWritesAfterTheQuietWindow()
	{
		RoomPageModel model = OpenRoom(out LightingEngineHost host);

		await model.SetLuxSensor("sensor.stue_lux");

		Assert.IsTrue(model.Dirty, "the edit has to arm the save");
		Assert.AreEqual(RoomSaveState.Waiting, model.SaveState, "the save line has to say a write is coming");
		Assert.IsNull(
			Room(host.Store.Load()).LuxSensor,
			"nothing may reach the file until the quiet window runs out");

		await WaitUntil(() => !model.Dirty);

		Assert.AreEqual("sensor.stue_lux", Room(host.Store.Load()).LuxSensor, "the write has to land on its own");
		Assert.IsNull(model.Failure, "a write that landed leaves no refusal behind");

		model.Dispose();
	}

	[TestMethod]
	public async Task ARefusedSaveKeepsTheEdit()
	{
		RoomPageModel model = OpenRoom(out LightingEngineHost host);

		// The same room changed somewhere else while the page was open. The page's token no longer matches the
		// file, which is what the write refuses on.
		AdaptiveLightingConfig elsewhere = host.Store.Load();
		Room(elsewhere).VacancyTimeoutSeconds = 777;
		Assert.IsTrue(host.Save(elsewhere).Written, "the competing write has to reach the disk first");

		await model.SetLuxSensor("sensor.stue_lux");
		model.Commit();

		Assert.IsNotNull(model.Failure, "the write has to be refused");
		Assert.AreEqual(SaveStatus.Conflicted, model.Failure!.Status);
		Assert.IsTrue(model.Dirty, "a refused write must not throw the edit away");
		Assert.AreEqual(RoomSaveState.Refused, model.SaveState);
		Assert.AreEqual("sensor.stue_lux", model.LuxSensor, "the edit stays on screen");
		Assert.IsTrue(model.HasRefusedEdit, "leaving the page now has something to warn about");

		model.Dispose();
	}

	[TestMethod]
	public void ARunningTestIsReadFromTheReport()
	{
		DateTimeOffset now = DateTimeOffset.Now;

		Report(TestingUntil(now.AddSeconds(20)));

		RoomPageModel model = OpenRoom(out _);

		Assert.AreEqual(PeriodId, model.TestingPeriod, "the report says a test is running");
		Assert.AreEqual("light.stue_taklys", model.TestingLight);
		Assert.IsTrue(model.TestSecondsLeft > 0, "a running test has time left");

		model.Dispose();
	}

	// Real time on the model's own one-second ticker. The levels editor sits outside every clock region, so the
	// Test button counts down only if the model raises Changed as the seconds move.
	[TestMethod]
	public async Task ARunningTestRedrawsEverySecondAndClearsAtTheDeadline()
	{
		Report(TestingUntil(DateTimeOffset.Now.AddSeconds(4)));

		RoomPageModel model = OpenRoom(out _);
		List<int> secondsDrawn = [];

		model.Changed += () =>
		{
			lock (secondsDrawn)
				secondsDrawn.Add(model.TestSecondsLeft);
		};

		Assert.IsTrue(model.TestSecondsLeft > 0, "the test has to be running when the page opens");

		await WaitUntil(() => model.TestingPeriod is null, attempts: 80);

		// The model's value clears before its beat has raised Changed for it.
		await Task.Delay(300);

		lock (secondsDrawn)
		{
			Assert.IsTrue(secondsDrawn.Count >= 2, $"the clock alone has to redraw the page, saw {secondsDrawn.Count}");
			Assert.IsTrue(secondsDrawn[0] > secondsDrawn[^1], "the drawn value has to move down");
			Assert.AreEqual(0, secondsDrawn[^1], "the last redraw is the one that clears the countdown");
		}

		Assert.AreEqual(0, model.TestSecondsLeft);
		Assert.IsNull(model.TestingLight, "the lone light clears with the period");

		model.Dispose();
	}

	[TestMethod]
	public void ARefusedPressArmsNothingAndLeavesTheReportToDecide()
	{
		DateTimeOffset now = DateTimeOffset.Now;

		Report(TestingUntil(now.AddSeconds(20)));

		RoomPageModel model = OpenRoom(out _);

		// Nothing is attached, so the engine refuses. The press must not leave the page claiming a test of its own.
		model.TestPeriod("some-other-period");

		Assert.IsTrue(model.TestRefusal is { Length: > 0 }, "the press has to be refused");
		Assert.AreEqual(PeriodId, model.TestingPeriod, "the report still decides which test is running");

		model.Dispose();
	}

	[TestMethod]
	public void AFinishedTestStopsBeingReported()
	{
		DateTimeOffset now = DateTimeOffset.Now;

		Report(TestingUntil(now.AddSeconds(-1)));

		RoomPageModel model = OpenRoom(out _);

		Assert.IsNull(model.TestingPeriod, "a deadline in the past is not a running test");
		Assert.AreEqual(0, model.TestSecondsLeft);

		model.Dispose();
	}

	[TestMethod]
	public void ARoomWhoseOnlyLightIsAPlainSwitchHidesDimmingAndWarmth()
	{
		// No Home Assistant area named here: TryResolve only checks the registry for a stated area id, and
		// FakeHaRegistry cannot register one (its Area type has no public constructor). An explicit light list
		// resolves without it, which is enough to reach ResolvedArea and its capability flags.
		const string noArea = "";
		_ha.SetState("light.stue_taklys", "off", new() { ["supported_color_modes"] = new[] { "onoff" } });

		LightingEngineHost host = new(
			new LightingConfigStore(_path, NullLogger<LightingConfigStore>.Instance),
			NullLoggerFactory.Instance);

		Assert.IsTrue(host.Save(new AdaptiveLightingConfig
		{
			ConfigName = "Adaptive lighting [test]",
			Periods = [new TimePeriodConfig { Id = PeriodId, Name = "evening", Start = "18:00", BrightnessPct = 70 }],
			Areas = [new AreaConfig { AreaId = noArea, Name = "Switch room", Lights = ["light.stue_taklys"] }]
		}).Written, "the test document has to reach the disk first");

		HaCatalog catalog = new(_ha, new FakeHaRegistry(), NullLoggerFactory.Instance);

		RoomPageModel model = new(
			host, catalog, _cache!, _activity, NullLogger.Instance,
			work =>
			{
				work();

				return Task.CompletedTask;
			});

		model.Start();
		model.Show(noArea);

		Assert.IsNotNull(model.Resolved, "the light list resolves without needing a Home Assistant area at all");
		Assert.IsFalse(model.ShowBrightnessControls, "a plain on/off switch has nothing to dim");
		Assert.IsFalse(model.ShowColorControls, "a plain on/off switch has no colour of any kind");
		Assert.IsFalse(model.ShowLevelsCard, "with neither left, the whole card has nothing to show");

		model.Dispose();
	}

	[TestMethod]
	public async Task ATestPressedRightAfterALevelEdit_SavesTheEditFirst()
	{
		RoomPageModel model = OpenRoom(out LightingEngineHost host);

		RoomLevels.SetBrightness(model.Area!, PeriodId, 40);
		await model.MarkDirty();

		model.TestPeriod(PeriodId);

		Assert.IsFalse(model.Dirty, "the edit is written before the test, not a second later");
		double? saved = Room(host.Store.Load()).Levels.SingleOrDefault(level => level.PeriodId == PeriodId)?.BrightnessPct;
		Assert.AreEqual(40, saved ?? 0, 0.5, "so the test shows the level just set, not the one before it");

		model.Dispose();
	}

	[TestMethod]
	public void ASilentSensorIsNamedWhereAHealthyRoomIsLeftAlone()
	{
		DateTimeOffset recently = DateTimeOffset.Now.AddHours(-1);

		_ha.SetStateReportedAt("light.stue_taklys", "off", recently);
		_ha.SetStateReportedAt("binary_sensor.stue_motion_a", "off", recently, SensorAttributes("Motion A", "motion"));
		_ha.SetStateReportedAt("binary_sensor.stue_motion_b", "off", recently, SensorAttributes("Motion B", "motion"));
		_ha.SetStateReportedAt("sensor.stue_lux_a", "120", recently, SensorAttributes("Lux A", "illuminance"));

		RoomPageModel healthy = OpenRoomWithSensors();
		Assert.AreEqual(0, healthy.SensorWarnings.Count, "a room whose sensors all answer and move has nothing to say");
		healthy.Dispose();

		// Discovered, not listed in the document: the engine keeps it and reads it as no motion, so only this warning shows it.
		_ha.SetStateReportedAt("binary_sensor.stue_motion_b", "unavailable", recently, SensorAttributes("Motion B", "motion"));
		_ha.SetStateReportedAt("sensor.stue_lux_a", "120", DateTimeOffset.Now.AddHours(-25), SensorAttributes("Lux A", "illuminance"));

		RoomPageModel silent = OpenRoomWithSensors();

		Assert.AreEqual(2, silent.SensorWarnings.Count, "one warning per kind");

		SensorWarning motion = silent.SensorWarnings.Single(warning => warning.Kind == SensorWarningKind.MotionUnavailable);
		CollectionAssert.AreEqual(new[] { "Motion B" }, motion.Names.ToArray(), "only the dead sensor is named");
		Assert.IsTrue(silent.Resolved!.MotionSensors.Contains("binary_sensor.stue_motion_b"), "the engine keeps it, to hear it when it answers");

		SensorWarning light = silent.SensorWarnings.Single(warning => warning.Kind == SensorWarningKind.LightNotChanging);
		CollectionAssert.AreEqual(new[] { "Lux A" }, light.Names.ToArray(), "a sensor that kept one state for 25 hours is named");

		silent.Dispose();
	}

	private static Dictionary<string, object> SensorAttributes(string name, string deviceClass) =>
		new() { ["friendly_name"] = name, ["device_class"] = deviceClass };

	/// <summary>Opens the room with discovery doing the finding: two motion sensors and one light-level sensor in its area.</summary>
	[TestMethod]
	public void What_Blocks_A_Room_Opens_On_What_Usually_Does_And_Never_Offers_A_Number()
	{
		_ha.SetState("media_player.tv", "off");
		_ha.SetState("input_boolean.meeting", "off");
		_ha.SetState("switch.lamp_plug", "off");
		_ha.SetState("binary_sensor.washer", "off", new() { ["device_class"] = "running" });
		_ha.SetState("binary_sensor.computer", "off", new() { ["device_class"] = "power" });
		_ha.SetState("binary_sensor.front_door", "off", new() { ["device_class"] = "door" });
		_ha.SetState("sensor.washer_power", "12", new() { ["device_class"] = "power" });

		RoomPageModel model = OpenRoom(out _);

		CollectionAssert.IsSubsetOf(
			new[] { "media_player.tv", "input_boolean.meeting", "binary_sensor.washer", "binary_sensor.computer" },
			model.BlockerOptions.Select(option => option.EntityId).ToArray());

		string[] rest = [.. EntityPickList.Beyond(model.BlockerOthers, model.BlockerOptions).Select(option => option.EntityId)];
		CollectionAssert.IsSubsetOf(new[] { "switch.lamp_plug", "binary_sensor.front_door" }, rest);
		CollectionAssert.DoesNotContain(rest, "sensor.washer_power", "a reading is neither on nor off, so it would never block");
		model.Dispose();
	}

	private RoomPageModel OpenRoomWithSensors()
	{
		LightingEngineHost host = new(
			new LightingConfigStore(_path, NullLogger<LightingConfigStore>.Instance),
			NullLoggerFactory.Instance);

		Assert.IsTrue(host.Save(OneRoom()).Written, "the test document has to reach the disk first");

		FakeAreaRegistry areas = new();
		areas.Areas[AreaId] =
		[
			"light.stue_taklys", "binary_sensor.stue_motion_a", "binary_sensor.stue_motion_b", "sensor.stue_lux_a"
		];

		RoomPageModel model = new(
			host,
			new HaCatalog(_ha, new FakeHaRegistry(), NullLoggerFactory.Instance, areas),
			_cache!,
			_activity,
			NullLogger.Instance,
			work =>
			{
				work();

				return Task.CompletedTask;
			});

		model.Start();
		model.Show(AreaId);

		return model;
	}

	/// <summary>A document the validator accepts, holding the one room these tests work on.</summary>
	private static AdaptiveLightingConfig OneRoom() => new()
	{
		ConfigName = "Adaptive lighting [test]",
		Periods =
		[
			new TimePeriodConfig { Id = PeriodId, Name = "evening", Start = "18:00", BrightnessPct = 70, ColorTempKelvin = 2700 }
		],
		Areas =
		[
			new AreaConfig { AreaId = AreaId, Name = "Living room", Lights = ["light.stue_taklys"] }
		]
	};

	private static AreaConfig Room(AdaptiveLightingConfig document) =>
		document.Areas.Single(area => string.Equals(area.AreaId, AreaId, StringComparison.Ordinal));

	// ===================== light groups =====================

	private const string Reading = "light.stue_reading";
	private const string Ceiling = "light.stue_ceiling";
	private const string Pair = "light.stue_pair";
	private const string DoorMotion = "binary_sensor.stue_door";
	private const string ChairMotion = "binary_sensor.stue_chair";

	[TestMethod]
	public async Task A_Group_Made_On_The_Page_Is_Saved_With_An_Id_A_Rename_Keeps()
	{
		RoomPageModel model = OpenGroupRoom([Reading, Ceiling], out LightingEngineHost host);

		model.NewGroup();
		model.RenameDraft("Reading");
		model.SetDraftLamp(Reading, true);
		model.SetDraftSensor(ChairMotion, true);
		await model.SaveGroup();
		await WaitUntil(() => !model.Dirty);

		LightGroupConfig saved = Room(host.Store.Load()).Groups!.Single();
		Assert.AreEqual("group_001", saved.Id);
		Assert.AreEqual("Reading", saved.Name);
		CollectionAssert.AreEqual(new[] { Reading }, saved.Lights);
		CollectionAssert.AreEqual(new[] { ChairMotion }, saved.MotionSensors);

		model.EditGroup(0);
		model.RenameDraft("Chair");
		await model.SaveGroup();
		await WaitUntil(() => !model.Dirty);

		LightGroupConfig renamed = Room(host.Store.Load()).Groups!.Single();
		Assert.AreEqual("group_001", renamed.Id, "a rename must keep the issued id");
		Assert.AreEqual("Chair", renamed.Name);

		model.Dispose();
	}

	[TestMethod]
	public async Task Only_A_Room_Lit_By_Its_Groups_Alone_Is_Partially_On()
	{
		AreaSnapshot groupOnly = TestingUntil(DateTimeOffset.Now) with
		{
			Groups = [new LightGroupSnapshot("group_001", "Reading", AreaState.AutoActive, true, null)]
		};
		Report(groupOnly);
		RoomPageModel model = OpenRoom(out _);

		Assert.IsTrue(model.IsPartiallyOn, "a lit group alone");
		Assert.IsFalse(model.IsLightOn, "the press still has to light the room");

		Report(groupOnly with { State = AreaState.AutoActive, BrightnessPct = 40 });
		await WaitUntil(() => model.IsLightOn);
		Assert.IsFalse(model.IsPartiallyOn, "the room's own lamps are lit too");

		Report(groupOnly with { Groups = [new LightGroupSnapshot("group_001", "Reading", AreaState.AutoVacant, false, null)] });
		await WaitUntil(() => !model.Lamp.IsLit);
		Assert.IsFalse(model.IsPartiallyOn, "nothing is lit");

		model.Dispose();
	}

	[TestMethod]
	public void A_Group_Without_A_Lamp_Or_A_Sensor_Is_Not_Offered_For_Saving()
	{
		RoomPageModel model = OpenGroupRoom([Reading, Ceiling], out _);

		model.NewGroup();
		model.RenameDraft("Reading");
		model.SetDraftLamp(Reading, true);
		Assert.IsFalse(model.CanSaveGroup, "no sensor");

		model.SetDraftLamp(Reading, false);
		model.SetDraftSensor(ChairMotion, true);
		Assert.IsFalse(model.CanSaveGroup, "no lamp");

		model.SetDraftLamp(Reading, true);
		Assert.IsTrue(model.CanSaveGroup, "control: lamp and sensor together are saveable");

		model.Dispose();
	}

	// Saving past this would leave the room not running: the pair would light the reading lamp on room movement.
	[TestMethod]
	public void A_Bulb_Left_With_The_Room_Through_A_Light_Group_Is_Refused_Before_Saving()
	{
		_ha.SetState(Pair, "off", new() { ["entity_id"] = new[] { Reading, Ceiling } });
		RoomPageModel model = OpenGroupRoom([Pair, Reading], out _);

		model.NewGroup();
		model.RenameDraft("Reading");
		model.SetDraftLamp(Reading, true);
		model.SetDraftSensor(ChairMotion, true);

		Assert.IsNotNull(model.GroupRefusal);
		Assert.IsFalse(model.CanSaveGroup);

		model.SetDraftLamp(Pair, true);
		Assert.IsNull(model.GroupRefusal, "control: taking the pair along resolves");

		model.Dispose();
	}

	private RoomPageModel OpenGroupRoom(List<string> lights, out LightingEngineHost host)
	{
		host = new LightingEngineHost(
			new LightingConfigStore(_path, NullLogger<LightingConfigStore>.Instance),
			NullLoggerFactory.Instance);

		AdaptiveLightingConfig document = OneRoom();
		Room(document).Lights = lights;
		Room(document).MotionSensors = [DoorMotion, ChairMotion];
		Assert.IsTrue(host.Save(document).Written, "the test document has to reach the disk first");

		FakeAreaRegistry areas = new();
		areas.Areas[AreaId] = [.. lights, DoorMotion, ChairMotion];

		RoomPageModel model = new(
			host,
			new HaCatalog(_ha, new FakeHaRegistry(), NullLoggerFactory.Instance, areas),
			_cache!,
			_activity,
			NullLogger.Instance,
			work =>
			{
				work();

				return Task.CompletedTask;
			});

		model.Start();
		model.Show(AreaId);
		Assert.IsNotNull(model.Resolved, model.PreviewError);

		return model;
	}

	/// <summary>Builds the model over a real store, a real catalog and a real snapshot cache, and opens the room.</summary>
	private RoomPageModel OpenRoom(out LightingEngineHost host)
	{
		host = new LightingEngineHost(
			new LightingConfigStore(_path, NullLogger<LightingConfigStore>.Instance),
			NullLoggerFactory.Instance);

		Assert.IsTrue(host.Save(OneRoom()).Written, "the test document has to reach the disk first");

		HaCatalog catalog = new(_ha, new FakeHaRegistry(), NullLoggerFactory.Instance);

		RoomPageModel model = new(
			host,
			catalog,
			_cache!,
			_activity,
			NullLogger.Instance,
			work =>
			{
				work();

				return Task.CompletedTask;
			});

		model.Start();
		model.Show(AreaId);

		return model;
	}

	/// <summary>Publishes a snapshot and echoes it back, which is the round trip the cache actually reads.</summary>
	private void Report(AreaSnapshot snapshot)
	{
		HaStatePublisher publisher = new(_ha, NullLogger.Instance);

		publisher.Publish(snapshot);

		(string type, object? data) = _ha.SentEvents[^1];
		_ha.RaiseEvent(type, data);
	}

	private static AreaSnapshot TestingUntil(DateTimeOffset ends) => new(
		"Living room",
		AreaState.AutoVacant,
		TransitionReason.LevelTestStarted,
		ModeKind.Normal,
		KillSwitchActive: false,
		IsDark: true,
		PeriodName: "evening",
		BrightnessPct: null,
		ColorTempKelvin: null,
		Timestamp: DateTimeOffset.Now,
		LastCommandAt: null,
		LastMotionAt: null,
		NextChangeAt: null,
		NextChangeFrom: null,
		AreaId: AreaId,
		TestingPeriodId: PeriodId,
		TestEndsAt: ends,
		TestingLightId: "light.stue_taklys");

	/// <summary>Waits for the model's own timer, with a ceiling well above the quiet window it is waiting on.</summary>
	private static async Task WaitUntil(Func<bool> settled, int attempts = 100)
	{
		for (int attempt = 0; attempt < attempts; attempt++)
		{
			if (settled())
				return;

			await Task.Delay(100).ConfigureAwait(false);
		}

		Assert.Fail("the model never finished what it was waiting on");
	}
}
