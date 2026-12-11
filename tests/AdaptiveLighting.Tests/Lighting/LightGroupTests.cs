using System.Text.Json;

using AdaptiveLighting.Abstractions;
using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Hosting;
using AdaptiveLighting.Tests.Common;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Reactive.Testing;

using NetDaemon.HassModel;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>Lamps inside a room lit by sensors of their own, apart from the rest of the room.</summary>
[TestClass]
public sealed class LightGroupTests
{
	private const string Motion = AreaTestBuilder.Motion;
	private const string Light = AreaTestBuilder.Light;
	private const string Reading = "light.area_reading";
	private const string ReadingMotion = "binary_sensor.area_reading_motion";
	private const string Steps = "binary_sensor.front_steps_motion";

	private static readonly ResolvedLightGroup ReadingGroup = new("group_001", "Reading", [Reading], [ReadingMotion], []);

	private static AreaFixture Build(
		Action<AreaSettings>? tweak = null,
		bool grouped = true,
		IReadOnlyList<string>? leadIn = null,
		IReadOnlyList<LightLevelOverride>? lampLevels = null)
	{
		AreaTestBuilder builder = new AreaTestBuilder()
			.Seed(ha =>
			{
				ha.SetState(Reading, "off");
				ha.SetState(ReadingMotion, "off");
				ha.SetState(Steps, "off");
			})
			.Settings(tweak)
			.Lights([Light, Reading])
			// Discovery finds every sensor in the area, the group's own included.
			.MotionSensors(grouped ? [Motion, ReadingMotion] : [Motion])
			.Shape(area => area with { Groups = grouped ? [ReadingGroup] : [], LeadInSensors = leadIn ?? [] });

		return (lampLevels is null ? builder : builder.LightLevels(lampLevels)).Build();
	}

	private static void Advance(AreaFixture t, TimeSpan by) => t.Scheduler.AdvanceBy(by.Ticks);

	private static void Pulse(AreaFixture t, string sensor)
	{
		t.Ha.Trigger(sensor, "on");
		t.Ha.Trigger(sensor, "off");
	}

	private static string[] Commanded(AreaFixture t) => [.. t.Actuator.Applied.Select(sent => sent.EntityId).Distinct()];

	private static LightGroupSnapshot Group(AreaFixture t) => t.Publisher.Snapshots[^1].Groups!.Single();

	[TestMethod]
	public void A_Groups_Sensor_Lights_Its_Own_Lamps_And_Nothing_Else()
	{
		AreaFixture t = Build();

		Pulse(t, ReadingMotion);

		CollectionAssert.AreEqual(new[] { Reading }, Commanded(t));
		Assert.AreEqual(AreaState.AutoVacant, t.Area.State, "the rest of the room stays dark");
		Assert.IsTrue(Group(t) is { Id: "group_001", State: AreaState.AutoActive, IsLit: true });
	}

	[TestMethod]
	public void A_Group_Reports_What_Each_Of_Its_Lamps_Was_Told()
	{
		AreaFixture t = Build();

		Assert.AreEqual(0, t.Publisher.Snapshots.Count(report => report.Groups?[0].Lamps?[0].BrightnessPct is not null));

		Pulse(t, ReadingMotion);

		LightStanding lamp = Group(t).Lamps!.Single();
		Assert.AreEqual(Reading, lamp.EntityId);
		Assert.AreEqual(70d, lamp.BrightnessPct);
		Assert.AreEqual(true, t.Publisher.Snapshots[^1].DarknessMeasured);
	}

	[TestMethod]
	public void A_Group_Lamp_On_Levels_Of_Its_Own_Is_Reported_At_Them()
	{
		AreaFixture t = Build(lampLevels:
			[new LightLevelOverride { EntityId = Reading, Levels = [new RoomLevelOverride { PeriodId = "evening", BrightnessPct = 40 }] }]);

		Pulse(t, ReadingMotion);

		Assert.AreEqual(40d, Group(t).Lamps!.Single().BrightnessPct);
	}

	// What the "Light off" beside a partially-on switch presses.
	[TestMethod]
	public void Switching_The_Room_Off_Takes_A_Group_That_Is_Lit_Alone()
	{
		AreaFixture t = Build();
		Pulse(t, ReadingMotion);

		Assert.IsNull(t.Area.LightOff());

		Assert.IsFalse(Group(t).IsLit);
		Assert.IsNull(Group(t).Lamps!.Single().BrightnessPct);
	}

	[TestMethod]
	public void The_Rooms_Sensor_Never_Lights_A_Group_Lamp()
	{
		AreaFixture t = Build();

		Pulse(t, Motion);

		CollectionAssert.AreEqual(new[] { Light }, Commanded(t));
		Assert.IsTrue(Group(t) is { State: AreaState.AutoVacant, IsLit: false });
	}

	[TestMethod]
	public void The_Room_And_A_Group_Count_Down_Apart()
	{
		AreaFixture t = Build();
		Pulse(t, Motion);
		Advance(t, TimeSpan.FromMinutes(5));
		Pulse(t, ReadingMotion);
		t.Actuator.Clear();

		Advance(t, TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

		Assert.AreEqual(AreaState.PreOff, t.Area.State);
		CollectionAssert.AreEqual(new[] { Light }, Commanded(t), "only the room's own lamp dims at the room's countdown");
		Assert.AreEqual(AreaState.AutoActive, Group(t).State);

		Advance(t, TimeSpan.FromSeconds(31));
		t.Actuator.Clear();
		Advance(t, TimeSpan.FromSeconds(270));

		CollectionAssert.AreEqual(new[] { Reading }, Commanded(t), "the group dims at its own");
		Assert.AreEqual(AreaState.PreOff, Group(t).State);
	}

	[TestMethod]
	public void A_Hand_On_A_Group_Lamp_Holds_That_Group_Only()
	{
		AreaFixture t = Build();
		Pulse(t, Motion);
		Pulse(t, ReadingMotion);
		Advance(t, TimeSpan.FromSeconds(30));

		t.Ha.Trigger(Reading, "on", new() { ["brightness"] = 255 }, new Context { Id = "physical" });

		Assert.AreEqual(AreaState.OverriddenOn, Group(t).State);
		Assert.AreEqual(AreaState.AutoActive, t.Area.State, "the rest of the room carries on");

		t.Actuator.Clear();
		Advance(t, TimeSpan.FromMinutes(11));

		CollectionAssert.AreEqual(new[] { Light }, Commanded(t), "the room goes dark around the held lamp");
		Assert.AreEqual(AreaState.OverriddenOn, Group(t).State);
	}

	[TestMethod]
	public void Lead_In_Lights_Only_The_Rooms_Own_Lamps()
	{
		AreaFixture t = Build(leadIn: [Steps]);

		t.Ha.Trigger(Steps, "on");

		Assert.AreEqual(AreaState.PreOff, t.Area.State);
		CollectionAssert.AreEqual(new[] { Light }, Commanded(t));
	}

	[TestMethod]
	public void Welcome_Home_Lights_Only_The_Rooms_Own_Lamps()
	{
		AreaFixture t = Build(settings => settings.WelcomeHome = true);
		t.House.OnNext(new HouseState(true, ModeKind.Away, false) { ModeValue = "Borte" });
		t.Actuator.Clear();

		t.House.OnNext(new HouseState(true, ModeKind.Normal, false));

		Assert.AreEqual(AreaState.AutoActive, t.Area.State);
		CollectionAssert.AreEqual(new[] { Light }, Commanded(t));
		Assert.AreEqual(AreaState.AutoVacant, Group(t).State);
	}

	// Lead-in, movement, the dim, the off, the leaving sweep and welcome home, with the commands a room sends today.
	[TestMethod]
	public void A_Room_Without_Groups_Sends_What_It_Always_Has()
	{
		AreaFixture t = Build(settings => settings.WelcomeHome = true, grouped: false, leadIn: [Steps]);

		t.Ha.Trigger(Steps, "on");
		Pulse(t, Motion);
		Advance(t, TimeSpan.FromSeconds(601));
		Advance(t, TimeSpan.FromSeconds(31));
		t.House.OnNext(new HouseState(true, ModeKind.Away, false) { ModeValue = "Borte" });
		t.House.OnNext(new HouseState(true, ModeKind.Normal, false));

		string[] sent = [.. t.Actuator.Applied.Select(applied => $"{applied.EntityId} {(applied.Command.On ? applied.Command.BrightnessPct?.ToString(System.Globalization.CultureInfo.InvariantCulture) : "off")}")];

		CollectionAssert.AreEqual(
			new[]
			{
				$"{Light} 35", $"{Reading} 35",
				$"{Light} 70", $"{Reading} 70",
				$"{Light} 35", $"{Reading} 35",
				$"{Light} off", $"{Reading} off",
				$"{Light} off", $"{Reading} off",
				$"{Light} 70", $"{Reading} 70"
			},
			sent);
		Assert.IsNull(t.Publisher.Snapshots[^1].Groups, "the room's report carries no group field");
	}

	[TestMethod]
	public void The_Event_Names_The_Lit_Groups()
	{
		FakeHaContext ha = new();
		AreaSnapshot snapshot = new(
			"Stue", AreaState.AutoVacant, TransitionReason.Motion, ModeKind.Normal, KillSwitchActive: false, IsDark: true,
			PeriodName: "evening", BrightnessPct: null, ColorTempKelvin: null, Timestamp: DateTimeOffset.UnixEpoch,
			LastCommandAt: null, LastMotionAt: null, NextChangeAt: null, NextChangeFrom: null,
			Groups: [new("group_001", "Reading", AreaState.AutoActive, IsLit: true, null), new("group_002", "Sofa", AreaState.AutoVacant, IsLit: false, null)]);

		new AdaptiveLighting.Ha.HaStatePublisher(ha, NullLogger.Instance).Publish(snapshot);

		JsonElement sent = JsonSerializer.SerializeToElement(ha.SentEvents.Single().Data);
		CollectionAssert.AreEqual(new[] { "group_001" }, sent.GetProperty("lit_groups").EnumerateArray().Select(id => id.GetString()).ToArray());
		Assert.AreEqual(2, sent.GetProperty("groups").GetArrayLength());
	}

	// ===================== the document =====================

	private static AdaptiveLightingConfig Document(params LightGroupConfig[] groups) => new()
	{
		Periods = [new TimePeriodConfig { Id = "period_001", Name = "day", Start = "06:00", BrightnessPct = 80, ColorTempKelvin = 3500 }],
		Areas = [new AreaConfig { Name = "Stue", Lights = [Light, Reading], MotionSensors = [Motion], Groups = [.. groups] }]
	};

	private static LightGroupConfig Lamps(string? id, string[] lights, string[] sensors) =>
		new() { Id = id, Name = "Reading", Lights = [.. lights], MotionSensors = [.. sensors] };

	private static IReadOnlyList<string> Errors(AdaptiveLightingConfig config, Func<string, IReadOnlySet<string>>? leavesOf = null)
	{
		ReadableId.RaiseCounters(config.Global.IdCounters, config.Periods, config.Areas);
		return ConfigValidator.Validate(config, new ValidationContext { LeavesOf = leavesOf }).Errors;
	}

	[TestMethod]
	public void Validation_Refuses_A_Group_With_No_Lamps_Or_No_Sensors()
	{
		Assert.IsTrue(Errors(Document(Lamps("group_001", [], [ReadingMotion]))).Any(error => error.Contains("no lamps")));
		Assert.IsTrue(Errors(Document(Lamps("group_001", [Reading], []))).Any(error => error.Contains("no motion sensor")));
		Assert.AreEqual(0, Errors(Document(Lamps("group_001", [Reading], [ReadingMotion]))).Count, "a whole group passes");
	}

	[TestMethod]
	public void Validation_Refuses_A_Lamp_In_Two_Groups_Directly_Or_Through_A_Light_Group()
	{
		const string Pair = "light.area_pair";

		Assert.IsTrue(Errors(Document(Lamps("group_001", [Reading], [ReadingMotion]), Lamps("group_002", [Reading], [Motion])))
			.Any(error => error.Contains("one group at most")));

		IReadOnlySet<string> LeavesOf(string entity) => entity == Pair
			? new HashSet<string> { Reading, Light }
			: new HashSet<string> { entity };

		Assert.IsTrue(Errors(Document(Lamps("group_001", [Reading], [ReadingMotion]), Lamps("group_002", [Pair], [Motion])), LeavesOf)
			.Any(error => error.Contains($"'{Reading}'")));
	}

	[TestMethod]
	public void Validation_Refuses_Two_Groups_Sharing_An_Id()
	{
		AdaptiveLightingConfig config = Document(Lamps("group_001", [Reading], [ReadingMotion]), Lamps("group_001", [Light], [Motion]));
		config.Global.IdCounters.Groups = 1;

		Assert.IsTrue(Errors(config).Any(error => error.Contains("share the id 'group_001'")));
	}

	[TestMethod]
	public void Ids_Are_Issued_Once_And_Survive_Writing_And_Reading_The_Document()
	{
		AdaptiveLightingConfig config = Document(Lamps(null, [Reading], [ReadingMotion]), Lamps(null, [Light], [Motion]));

		ConfigNormalizer.Normalize(config);
		AdaptiveLightingConfig read = LightingConfigDocument.Deserialize(LightingConfigDocument.Serialize(config)).Config;

		CollectionAssert.AreEqual(new[] { "group_001", "group_002" }, read.Areas[0].Groups!.Select(group => group.Id).ToArray());
		CollectionAssert.AreEqual(new[] { Reading }, read.Areas[0].Groups![0].Lights);
		CollectionAssert.AreEqual(new[] { ReadingMotion }, read.Areas[0].Groups![0].MotionSensors);
		Assert.AreEqual(2, read.Global.IdCounters.Groups);

		read.Areas[0].Groups!.RemoveAt(1);
		read.Areas[0].Groups!.Add(Lamps(null, [Light], [Motion]));
		ConfigNormalizer.Normalize(read);

		Assert.AreEqual("group_003", read.Areas[0].Groups![1].Id, "a deleted id is never issued again");
	}

	[TestMethod]
	public void A_Room_Light_Group_Reaching_A_Grouped_Bulb_Does_Not_Resolve()
	{
		const string Pair = "light.area_pair";
		FakeHaContext ha = new();
		ha.SetState(Pair, "off", new() { ["entity_id"] = new[] { Reading, Light } });
		ha.SetState(Reading, "off");
		ha.SetState(Light, "off");
		AreaEntityResolver resolver = new(ha, new FakeAreaRegistry(), new GlobalConfig(), NullLogger.Instance);

		AreaConfig room = new() { Name = "Stue", Lights = [Pair, Reading], MotionSensors = [Motion], Groups = [Lamps("group_001", [Reading], [ReadingMotion])] };

		Assert.IsFalse(resolver.TryResolve(room, new AreaSettings(), out _, out string? error));
		StringAssert.Contains(error, Pair);

		room.Groups = [Lamps("group_001", [Reading, "light.gone"], [ReadingMotion])];
		room.Lights = [Light, Reading];
		Assert.IsTrue(resolver.TryResolve(room, new AreaSettings(), out ResolvedArea? resolved, out _));
		CollectionAssert.AreEqual(new[] { "light.gone" }, resolved!.Groups[0].Orphans.ToArray(), "a lamp gone from the room is an orphan, not an error");
	}

	// ===================== a save =====================

	[TestMethod]
	public void A_Held_Group_Stays_Held_Across_A_Save_That_Renames_It()
	{
		string directory = Path.Combine(Path.GetTempPath(), $"light-group-tests-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);

		try
		{
			FakeHaContext ha = new();
			foreach (string entity in new[] { Light, Reading, Motion, ReadingMotion })
				ha.SetState(entity, "off");

			TestScheduler scheduler = new();
			scheduler.AdvanceTo(AreaTestBuilder.StartsAt.Ticks);

			using LightingEngineHost host = new(
				new LightingConfigStore(Path.Combine(directory, "AdaptiveLighting.yaml"), NullLogger<LightingConfigStore>.Instance),
				NullLoggerFactory.Instance);
			host.Attach(ha, new FakeHaRegistry(), scheduler);

			SaveResult first = host.Save(Document(Lamps(null, [Reading], [ReadingMotion])));
			Assert.AreEqual(1, host.RunningAreaCount, first.Message);

			ha.Trigger(Reading, "on", new() { ["brightness"] = 255 }, new Context { Id = "physical" });
			Assert.AreEqual(nameof(AreaState.OverriddenOn), GroupState(ha));

			AdaptiveLightingConfig renamed = Document(Lamps("group_001", [Reading], [ReadingMotion]));
			renamed.Areas[0].Groups![0].Name = "Corner";
			renamed.Global.IdCounters.Groups = 1;
			host.Save(renamed);

			Assert.AreEqual(nameof(AreaState.OverriddenOn), GroupState(ha), "the save must not undo the hand at the lamp");

			int calls = ha.Calls.Count;
			ha.Trigger(ReadingMotion, "on");
			Assert.AreEqual(calls, ha.Calls.Count, "movement right after the save did not re-aim the held lamp");
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}

		static string? GroupState(FakeHaContext ha) =>
			JsonSerializer.SerializeToElement(ha.SentEvents.Last(sent => sent.Type == "adaptive_lighting_area").Data)
				.GetProperty("groups")[0].GetProperty("state").GetString();
	}
}
