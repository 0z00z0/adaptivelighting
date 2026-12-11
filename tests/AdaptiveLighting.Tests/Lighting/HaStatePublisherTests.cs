using System.Text.Json;

using AdaptiveLighting.Abstractions;
using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Ha;
using AdaptiveLighting.Web.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using NetDaemon.HassModel;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>The wire contract between <see cref="HaStatePublisher"/> and <see cref="AreaSnapshotEvent"/>: every field has to survive the round trip.</summary>
[TestClass]
public sealed class HaStatePublisherTests
{
	[TestMethod]
	public void HouseModeValue_Survives_The_Serialize_Event_ToSnapshot_Round_Trip()
	{
		FakeHaContext ha = new FakeHaContext();
		HaStatePublisher publisher = new HaStatePublisher(ha, NullLogger.Instance);

		AreaSnapshot snapshot = new AreaSnapshot(
			"Stue", AreaState.AutoActive, TransitionReason.Motion, ModeKind.Sleep,
			KillSwitchActive: false, IsDark: true, PeriodName: "evening", BrightnessPct: 70, ColorTempKelvin: 2700,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null, HouseModeValue: "Sover");

		publisher.Publish(snapshot);

		(string? type, object? data) = ha.SentEvents.Single();
		Assert.AreEqual(HaStatePublisher.EventType, type);

		// Round-trip through JSON the way NetDaemon's Event<T>.Data does: serialize the published payload,
		// then bind it into the web-side event record and rebuild the snapshot.
		string json = JsonSerializer.Serialize(data);
		AreaSnapshotEvent? wire = JsonSerializer.Deserialize<AreaSnapshotEvent>(json);
		Assert.IsNotNull(wire);
		Assert.AreEqual("Sover", wire!.HouseModeValue, "house_mode_value survives serialisation into the event");

		AreaSnapshot? rebuilt = wire.ToSnapshot();
		Assert.IsNotNull(rebuilt);
		Assert.AreEqual("Sover", rebuilt!.HouseModeValue, "…and back out into the snapshot the card reads");
	}

	[TestMethod]
	public void A_Null_HouseModeValue_Round_Trips_As_Null()
	{
		FakeHaContext ha = new FakeHaContext();
		HaStatePublisher publisher = new HaStatePublisher(ha, NullLogger.Instance);

		AreaSnapshot snapshot = new AreaSnapshot(
			"Stue", AreaState.AutoVacant, TransitionReason.Startup, ModeKind.Normal,
			KillSwitchActive: false, IsDark: false, PeriodName: "day", BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null, HouseModeValue: null);

		publisher.Publish(snapshot);

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);
		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.IsNull(rebuilt!.HouseModeValue, "no select configured → the raw value stays null through the round trip");
	}

	// The area id is the stable join between live state and the document. Names are editable mid-session.
	[TestMethod]
	public void AreaId_Survives_The_Serialize_Event_ToSnapshot_Round_Trip()
	{
		FakeHaContext ha = new();
		HaStatePublisher publisher = new(ha, NullLogger.Instance);

		AreaSnapshot snapshot = new(
			"Living room", AreaState.AutoActive, TransitionReason.Motion, ModeKind.Normal,
			KillSwitchActive: false, IsDark: true, PeriodName: "evening", BrightnessPct: 70, ColorTempKelvin: 2700,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null, HouseModeValue: null, DarknessDetail: null, AreaId: "stue");

		publisher.Publish(snapshot);

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);

		StringAssert.Contains(json, "\"area_id\":\"stue\"", "the id goes on the wire beside the display name");

		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.AreEqual("stue", rebuilt!.AreaId);
		Assert.AreEqual("Living room", rebuilt.AreaName, "and the name it is joined to is unchanged");
	}

	// The word is the contract with Home Assistant: automations match on it, so the everyday kind must not start
	// going out under its own name.
	[TestMethod]
	public void The_Everyday_Kind_Is_Published_As_Home_And_Read_Back_As_Itself()
	{
		FakeHaContext ha = new();
		HaStatePublisher publisher = new(ha, NullLogger.Instance);

		publisher.Publish(new AreaSnapshot(
			"Stue", AreaState.AutoVacant, TransitionReason.Startup, ModeKind.Normal,
			KillSwitchActive: false, IsDark: null, PeriodName: null, BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null));

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);

		StringAssert.Contains(json, "\"mode\":\"Home\"", "the everyday kind goes out as Home, never under its own name");

		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot();

		Assert.AreEqual(ModeKind.Normal, rebuilt!.Mode, "and Home reads back as the kind it stands for");
	}

	// The field is additive: an event from a build that predates it still has to rebuild.
	[TestMethod]
	public void An_Event_From_A_Build_Without_An_Area_Id_Still_Yields_A_Snapshot()
	{
		const string OldEvent =
			"""
			{
			  "area": "Living room",
			  "state": "AutoActive",
			  "reason": "Motion",
			  "mode": "Home",
			  "kill_switch_active": false,
			  "is_dark": true,
			  "period": "evening",
			  "brightness_pct": 70,
			  "color_temp_kelvin": 2700,
			  "timestamp": "1970-01-01T00:00:00+00:00"
			}
			""";

		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(OldEvent)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.AreEqual("Living room", rebuilt!.AreaName);
		Assert.AreEqual(AreaState.AutoActive, rebuilt.State);
		Assert.IsNull(rebuilt.AreaId, "absent means null, not a broken payload");
	}

	[TestMethod]
	public void The_Auto_On_Gate_Survives_The_Serialize_Event_ToSnapshot_Round_Trip()
	{
		FakeHaContext ha = new();
		HaStatePublisher publisher = new(ha, NullLogger.Instance);

		AreaSnapshot snapshot = new(
			"Stue", AreaState.AutoVacant, TransitionReason.CircadianTick, ModeKind.Normal,
			KillSwitchActive: false, IsDark: true, PeriodName: "evening", BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null, HouseModeValue: null, DarknessDetail: "lux 12, dark below 40", AreaId: "stue",
			AutoOnBlockedBy: AutoOnBlock.EntityOn, AutoOnBlockingEntity: "media_player.stue_tv");

		publisher.Publish(snapshot);

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);
		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.AreEqual(AutoOnBlock.EntityOn, rebuilt!.AutoOnBlockedBy);
		Assert.AreEqual("media_player.stue_tv", rebuilt.AutoOnBlockingEntity);
	}

	// Null verdict means the report cannot say. The zero value would claim nothing was blocking.
	[TestMethod]
	public void An_Event_From_A_Build_Without_The_Auto_On_Gate_Rebuilds_With_No_Verdict()
	{
		const string OldEvent =
			"""
			{
			  "area": "Stue",
			  "state": "AutoVacant",
			  "reason": "CircadianTick",
			  "mode": "Home",
			  "kill_switch_active": false,
			  "is_dark": true,
			  "timestamp": "1970-01-01T00:00:00+00:00"
			}
			""";

		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(OldEvent)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.IsNull(rebuilt!.AutoOnBlockedBy, "absent means the report cannot say, not that nothing blocked");
		Assert.IsNull(rebuilt.AutoOnBlockingEntity);
	}

	[TestMethod]
	public void The_Room_Scene_Survives_The_Serialize_Event_ToSnapshot_Round_Trip()
	{
		FakeHaContext ha = new();
		HaStatePublisher publisher = new(ha, NullLogger.Instance);

		AreaSnapshot snapshot = new(
			"Stue", AreaState.AutoVacant, TransitionReason.VacancyTimeout, ModeKind.Normal,
			KillSwitchActive: false, IsDark: true, PeriodName: "evening", BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null, AreaId: "stue", SceneApplied: "scene.stue_natt");

		publisher.Publish(snapshot);

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);
		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.AreEqual("scene.stue_natt", rebuilt!.SceneApplied);
	}

	[TestMethod]
	public void The_Options_Own_Name_Survives_The_Serialize_Event_ToSnapshot_Round_Trip()
	{
		FakeHaContext ha = new();
		HaStatePublisher publisher = new(ha, NullLogger.Instance);

		AreaSnapshot snapshot = new(
			"Stue", AreaState.AutoVacant, TransitionReason.Motion, ModeKind.Sleep,
			KillSwitchActive: false, IsDark: true, PeriodName: "evening", BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null, HouseModeValue: "night", AreaId: "stue", AutoOnBlockedBy: AutoOnBlock.Sleep,
			ActiveModeName: "Night");

		publisher.Publish(snapshot);

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);
		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.AreEqual("Night", rebuilt!.ActiveModeName, "the refusal row reads the option's name off the event");
	}

	// The pair a page reads to redraw the countdown after a reload or a navigate-back. See Room.razor's
	// TestingPeriod. Without this round trip, only the page that clicked Test ever draws it.
	[TestMethod]
	public void The_Running_Test_Survives_The_Serialize_Event_ToSnapshot_Round_Trip()
	{
		FakeHaContext ha = new();
		HaStatePublisher publisher = new(ha, NullLogger.Instance);
		DateTimeOffset ends = DateTimeOffset.UnixEpoch.AddSeconds(10);

		AreaSnapshot snapshot = new(
			"Stue", AreaState.AutoVacant, TransitionReason.LevelTestStarted, ModeKind.Normal,
			KillSwitchActive: false, IsDark: true, PeriodName: "evening", BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null, AreaId: "stue", TestingPeriodId: "day", TestEndsAt: ends);

		publisher.Publish(snapshot);

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);
		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.AreEqual("day", rebuilt!.TestingPeriodId);
		Assert.AreEqual(ends, rebuilt.TestEndsAt);
	}

	// The field is additive: an event from a build that predates it still has to rebuild, with no test reported.
	[TestMethod]
	public void An_Event_From_A_Build_Without_A_Running_Test_Rebuilds_With_None_Reported()
	{
		const string OldEvent =
			"""
			{
			  "area": "Stue",
			  "state": "AutoVacant",
			  "reason": "CircadianTick",
			  "mode": "Home",
			  "kill_switch_active": false,
			  "is_dark": true,
			  "timestamp": "1970-01-01T00:00:00+00:00"
			}
			""";

		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(OldEvent)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.IsNull(rebuilt!.TestingPeriodId);
		Assert.IsNull(rebuilt.TestEndsAt);
	}

	[TestMethod]
	public void IsAnyoneHome_And_Forced_Survive_The_Serialize_Event_ToSnapshot_Round_Trip()
	{
		FakeHaContext ha = new();
		HaStatePublisher publisher = new(ha, NullLogger.Instance);

		AreaSnapshot snapshot = new(
			"Stue", AreaState.SceneHold, TransitionReason.HouseModeChanged, ModeKind.Away,
			KillSwitchActive: false, IsDark: true, PeriodName: "evening", BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null, AreaId: "stue", IsAnyoneHome: false,
			Forced: new ForcedMode(ModeKind.Away, "Away", ModeForceSource.WhileEntityOn, "input_boolean.cabin", "on"));

		publisher.Publish(snapshot);

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);
		AreaSnapshotEvent? wire = JsonSerializer.Deserialize<AreaSnapshotEvent>(json);
		Assert.IsNotNull(wire);
		Assert.AreEqual(false, wire!.IsAnyoneHome);
		Assert.AreEqual("Away", wire.ModeForcedKind);
		Assert.AreEqual("Away", wire.ModeForcedOption);
		Assert.AreEqual("WhileEntityOn", wire.ModeForcedSource);
		Assert.AreEqual("input_boolean.cabin", wire.ModeForcedBy);
		Assert.AreEqual("on", wire.ModeForcedByState);

		AreaSnapshot? rebuilt = wire.ToSnapshot();
		Assert.IsNotNull(rebuilt);
		Assert.AreEqual(false, rebuilt!.IsAnyoneHome);
		Assert.AreEqual(new ForcedMode(ModeKind.Away, "Away", ModeForceSource.WhileEntityOn, "input_boolean.cabin", "on"), rebuilt.Forced);
	}

	// Neither field existed in an older build, so both have to come back null rather than a misleading default.
	[TestMethod]
	public void An_Event_From_A_Build_Without_Presence_Or_Forced_Mode_Rebuilds_With_Neither()
	{
		const string OldEvent =
			"""
			{
			  "area": "Stue",
			  "state": "AutoVacant",
			  "reason": "CircadianTick",
			  "mode": "Home",
			  "kill_switch_active": false,
			  "is_dark": true,
			  "timestamp": "1970-01-01T00:00:00+00:00"
			}
			""";

		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(OldEvent)!.ToSnapshot();

		Assert.IsNotNull(rebuilt);
		Assert.IsNull(rebuilt!.IsAnyoneHome);
		Assert.IsNull(rebuilt.Forced);
	}

	[TestMethod]
	public void An_Area_With_No_Registry_Area_Publishes_A_Null_Id()
	{
		FakeHaContext ha = new();
		new HaStatePublisher(ha, NullLogger.Instance).Publish(new AreaSnapshot(
			"Hand-built", AreaState.AutoVacant, TransitionReason.Startup, ModeKind.Normal,
			KillSwitchActive: false, IsDark: null, PeriodName: null, BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null));

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);

		Assert.IsNull(JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot()!.AreaId);
	}

	[TestMethod]
	public async Task Two_Rooms_Without_An_Area_Keep_Their_Own_Cache_Entries_Through_The_Event()
	{
		FakeHaContext ha = new();
		await using ServiceProvider provider = new ServiceCollection().AddSingleton<IHaContext>(ha).BuildServiceProvider();
		AreaSnapshotCache cache = new(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<AreaSnapshotCache>.Instance, new ActivityLog());
		await cache.StartAsync(CancellationToken.None);
		HaStatePublisher publisher = new(ha, NullLogger.Instance);

		foreach ((string name, string roomId) in new[] { ("Shed", "room_001"), ("Porch", "room_002") })
		{
			publisher.Publish(new AreaSnapshot(
				name, AreaState.AutoVacant, TransitionReason.Startup, ModeKind.Normal,
				KillSwitchActive: false, IsDark: null, PeriodName: null, BrightnessPct: null, ColorTempKelvin: null,
				Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
				NextChangeFrom: null, RoomId: roomId));
			(string type, object? data) = ha.SentEvents[^1];
			ha.RaiseEvent(type, data);
		}

		Assert.AreEqual(2, cache.Snapshots.Count, "two rooms without an area must not overwrite each other");
		Assert.AreEqual("Porch", cache.Find("room_002")?.AreaName);
		Assert.AreEqual("Shed", cache.Find("room_001")?.AreaName);

		await cache.DisposeAsync();
	}

	[TestMethod]
	public void An_Event_From_A_Build_Without_A_Room_Id_Is_Known_By_Its_Area_Id()
	{
		const string OldEvent =
			"""
			{
			  "area": "Living room",
			  "area_id": "living_room",
			  "state": "AutoActive",
			  "timestamp": "1970-01-01T00:00:00+00:00"
			}
			""";

		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(OldEvent)!.ToSnapshot();

		Assert.IsNull(rebuilt!.RoomId);
		Assert.AreEqual("living_room", rebuilt.RoomKey);
	}

	// The page reads a group's lit state from this round trip; losing it paints a lit corner as off.
	[TestMethod]
	public void Light_Groups_Survive_The_Round_Trip()
	{
		FakeHaContext ha = new();
		HaStatePublisher publisher = new(ha, NullLogger.Instance);

		publisher.Publish(new AreaSnapshot(
			"Living room", AreaState.AutoVacant, TransitionReason.Motion, ModeKind.Normal,
			KillSwitchActive: false, IsDark: true, PeriodName: null, BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null,
			Groups: [
				new LightGroupSnapshot("group_001", "Reading", AreaState.AutoActive, true, null),
				new LightGroupSnapshot("group_002", "Door", AreaState.AutoVacant, false, null)]));

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);
		AreaSnapshot? rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot();

		Assert.IsNotNull(rebuilt?.Groups);
		Assert.AreEqual(2, rebuilt.Groups.Count);
		Assert.AreEqual(new LightGroupSnapshot("group_001", "Reading", AreaState.AutoActive, true, null), rebuilt.Groups[0]);
		Assert.AreEqual(new LightGroupSnapshot("group_002", "Door", AreaState.AutoVacant, false, null), rebuilt.Groups[1]);
	}

	[TestMethod]
	public void The_Facts_Lists_Readings_Survive_The_Round_Trip()
	{
		FakeHaContext ha = new();
		HaStatePublisher publisher = new(ha, NullLogger.Instance);
		LightGroupSnapshot group = new("group_001", "Reading", AreaState.AutoActive, true, null,
			[new LightStanding("light.a", 40, 2700), new LightStanding("light.b", null, null)]);

		publisher.Publish(new AreaSnapshot(
			"Living room", AreaState.AutoVacant, TransitionReason.Motion, ModeKind.Normal,
			KillSwitchActive: false, IsDark: true, PeriodName: null, BrightnessPct: null, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null, Groups: [group], DarknessMeasured: true));

		string json = JsonSerializer.Serialize(ha.SentEvents.Single().Data);
		AreaSnapshot rebuilt = JsonSerializer.Deserialize<AreaSnapshotEvent>(json)!.ToSnapshot()!;

		Assert.AreEqual(true, rebuilt.DarknessMeasured);
		Assert.AreEqual(group, rebuilt.Groups!.Single());
	}
}
