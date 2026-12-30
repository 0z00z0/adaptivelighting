using System.Reactive.Linq;
using System.Text.Json;

using AdaptiveLighting.Abstractions;
using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Tests.Common;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Reactive.Testing;

using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>A motion sensor's battery: found on the sensor's own device, and reported low on the room's snapshot.</summary>
[TestClass]
public sealed class SensorBatteryTests
{
	private const string Motion = AreaTestBuilder.Motion;
	private const string LowFlag = "binary_sensor.area_motion_battery_low";
	private const string Level = "sensor.area_motion_battery";
	private const string GroupLight = "light.area_reading";
	private const string GroupMotion = "binary_sensor.area_reading_motion";
	private const string GroupLevel = "sensor.area_reading_motion_battery";

	[TestMethod]
	public void A_Devices_Low_Flag_Is_Found_And_Decides_Over_Its_Level()
	{
		FakeHaContext ha = new();
		FakeAreaRegistry registry = new();
		registry.Areas["area"] = ["light.area", Motion];
		registry.Devices[Motion] = "sensor_device";
		registry.Devices[LowFlag] = "sensor_device";
		registry.Devices[Level] = "sensor_device";
		ha.SetState("light.area", "off");
		ha.SetState(Motion, "off", new() { ["device_class"] = "motion" });
		ha.SetState(LowFlag, "on", new() { ["device_class"] = "battery" });
		ha.SetState(Level, "80", new() { ["device_class"] = "battery" });

		Assert.IsTrue(Resolve(ha, registry, out ResolvedArea? area));
		CollectionAssert.AreEqual(new[] { new MotionBattery(Motion, LowFlag, Level) }, area!.MotionBatteries.ToArray());

		AreaFixture room = Build(area.MotionBatteries, states =>
		{
			states.SetState(LowFlag, "on");
			states.SetState(Level, "80");
		});

		CollectionAssert.AreEqual(new[] { new SensorBattery(Motion, 80) }, LowOnLastSnapshot(room),
			"the device says low, so 80 % is low for this sensor");

		room.Ha.Trigger(LowFlag, "off");

		Assert.AreEqual(0, LowOnLastSnapshot(room).Length, "the flag clearing clears the warning");
	}

	[TestMethod]
	public void A_Level_At_Twenty_Percent_Is_Low()
	{
		AreaFixture room = Build([new MotionBattery(Motion, null, Level)], ha => ha.SetState(Level, "50"));

		room.Ha.Trigger(Level, "20");

		CollectionAssert.AreEqual(new[] { new SensorBattery(Motion, 20) }, LowOnLastSnapshot(room));
	}

	[TestMethod]
	public void A_Level_At_Twenty_One_Percent_Is_Not_Low()
	{
		AreaFixture room = Build([new MotionBattery(Motion, null, Level)], ha => ha.SetState(Level, "21"));

		Assert.AreEqual(0, LowOnLastSnapshot(room).Length);
	}

	[TestMethod]
	public void A_Sensor_With_No_Battery_Entity_Has_No_Warning()
	{
		FakeHaContext ha = new();
		FakeAreaRegistry registry = new();
		registry.Areas["area"] = ["light.area", Motion];
		registry.Devices[Motion] = "sensor_device";
		ha.SetState("light.area", "off");
		ha.SetState(Motion, "off", new() { ["device_class"] = "motion" });

		Assert.IsTrue(Resolve(ha, registry, out ResolvedArea? area));
		Assert.AreEqual(0, area!.MotionBatteries.Count);

		AreaFixture room = Build(area.MotionBatteries, seed: null);

		Assert.AreEqual(0, LowOnLastSnapshot(room).Length);
	}

	[TestMethod]
	public void A_Battery_Added_To_The_Sensor_Later_Is_Seen_Without_A_Save()
	{
		IReadOnlyList<MotionBattery> onDevice = [];
		int elsewhere = 0;
		AreaFixture room = new AreaTestBuilder().FindBatteries(() => onDevice).Build();
		AreaFixture other = new AreaTestBuilder().FindBatteries(() => { elsewhere++; return []; }).Build();
		Dictionary<string, object> battery = new() { ["device_class"] = "battery" };
		FakeAreaRegistry registry = new();
		registry.Devices[Motion] = "sensor_device";
		using IDisposable listener = BatteryListener.Listen(
			room.Ha,
			registry,
			new Dictionary<string, List<AreaController>> { [Motion] = [room.Area], ["binary_sensor.other_motion"] = [other.Area] },
			NullLogger.Instance);

		// Reported before the registry names its device: nothing to show yet, and the next report asks again.
		room.Ha.Trigger(Level, "15", battery);
		Assert.AreEqual(0, LowOnLastSnapshot(room).Length);

		registry.Devices[Level] = "sensor_device";
		onDevice = [new MotionBattery(Motion, null, Level)];
		room.Ha.Trigger(Level, "15", battery);

		CollectionAssert.AreEqual(new[] { new SensorBattery(Motion, 15) }, LowOnLastSnapshot(room),
			"the battery Home Assistant added is on the room's warning without a save or restart");

		room.Ha.Trigger(Level, "60", battery);
		Assert.AreEqual(0, LowOnLastSnapshot(room).Length, "and it is followed from then on");
		Assert.AreEqual(0, elsewhere, "a room with no sensor on the battery's device is not asked");
	}

	[TestMethod]
	public void A_Later_Lookup_Lists_Each_Battery_Once_In_A_Room_With_A_Light_Group()
	{
		MotionBattery grouped = new(GroupMotion, null, GroupLevel);

		// The lookup answers over every sensor in the room, the group's included.
		AreaFixture room = new AreaTestBuilder()
			.Seed(ha => ha.SetState(GroupLight, "off"))
			.Lights([AreaTestBuilder.Light, GroupLight])
			.MotionSensors([Motion, GroupMotion])
			.FindBatteries(() => [new MotionBattery(Motion, null, Level), grouped])
			.Shape(area => area with
			{
				MotionBatteries = [grouped],
				Groups = [new ResolvedLightGroup("group_001", "Reading", [GroupLight], [GroupMotion], []) { MotionBatteries = [grouped] }]
			})
			.Build();
		FakeAreaRegistry registry = new();
		registry.Devices[Motion] = registry.Devices[Level] = "room_device";
		registry.Devices[GroupMotion] = registry.Devices[GroupLevel] = "group_device";
		using IDisposable listener = BatteryListener.Listen(
			room.Ha,
			registry,
			new Dictionary<string, List<AreaController>> { [Motion] = [room.Area], [GroupMotion] = [room.Area] },
			NullLogger.Instance);
		Dictionary<string, object> battery = new() { ["device_class"] = "battery" };

		room.Ha.Trigger(GroupLevel, "10", battery);
		CollectionAssert.AreEqual(new[] { new SensorBattery(GroupMotion, 10) }, LowOnLastSnapshot(room));

		room.Ha.Trigger(Level, "15", battery);
		CollectionAssert.AreEquivalent(
			new[] { new SensorBattery(Motion, 15), new SensorBattery(GroupMotion, 10) },
			LowOnLastSnapshot(room));

		room.Ha.Trigger(GroupLevel, "8", battery);
		room.Ha.Trigger(GroupLevel, "60", battery);
		CollectionAssert.AreEqual(new[] { new SensorBattery(Motion, 15) }, LowOnLastSnapshot(room));
		Assert.IsTrue(
			room.Publisher.Snapshots.All(report => (report.LowBatteries ?? []).GroupBy(low => low.SensorId).All(sensor => sensor.Count() == 1)),
			"no report on the way lists a sensor twice either");
	}

	[TestMethod]
	public void A_Room_Adds_No_Listener_On_The_House_And_No_Battery_Lookup()
	{
		(int oneListeners, _) = CostOfRooms(1);
		(int sixListeners, int sixLookups) = CostOfRooms(6);

		// Light, motion sensor and sun for each added room.
		Assert.AreEqual(oneListeners + (5 * 3), sixListeners, "no room listens to the whole house itself");
		Assert.AreEqual(1, sixLookups, "one registry lookup for a battery report, not one per room");
	}

	// The listeners on the house stream once started, and the registry lookups one unused battery's report costs.
	private static (int Listeners, int Lookups) CostOfRooms(int rooms)
	{
		FakeHaContext ha = new();
		AdaptiveLightingConfig config = new() { Periods = [new TimePeriodConfig { Id = "day", Name = "day", Start = "07:00" }] };

		for (int room = 1; room <= rooms; room++)
		{
			ha.SetState($"light.room_{room}", "off");
			ha.SetState($"binary_sensor.room_{room}_motion", "off", new() { ["device_class"] = "motion" });
			config.Areas.Add(new AreaConfig
			{
				Name = $"Room {room}",
				Lights = [$"light.room_{room}"],
				MotionSensors = [$"binary_sensor.room_{room}_motion"]
			});
		}

		CountingHaContext counted = new(ha);
		CountingRegistry registry = new();
		TestScheduler scheduler = new();
		scheduler.AdvanceTo(AreaTestBuilder.StartsAt.Ticks);
		using LightingOrchestrator orchestrator = new(
			counted, registry, scheduler, config,
			new FakeLightActuator(), new FakeStatePublisher(), new FakeNotifier(), NullLoggerFactory.Instance);
		orchestrator.Start();
		Assert.AreEqual(rooms, orchestrator.Areas.Count);

		registry.Lookups = 0;
		ha.Trigger("sensor.remote_battery", "80", new() { ["device_class"] = "battery" });

		return (counted.Listeners, registry.Lookups);
	}

	private sealed class CountingHaContext(FakeHaContext inner) : IHaContext
	{
		public int Listeners { get; private set; }

		IObservable<Event> IHaContext.Events => ((IHaContext)inner).Events;

		public IObservable<StateChange> StateAllChanges() => Observable.Create<StateChange>(observer =>
		{
			Listeners++;
			return inner.StateAllChanges().Subscribe(observer);
		});

		public EntityState? GetState(string entityId) => inner.GetState(entityId);

		public IReadOnlyList<Entity> GetAllEntities() => [.. inner.GetAllEntities().Select(entity => new Entity(this, entity.EntityId))];

		public void CallService(string domain, string service, ServiceTarget? target = null, object? data = null) =>
			inner.CallService(domain, service, target, data);

		public Task<JsonElement?> CallServiceWithResponseAsync(string domain, string service, ServiceTarget? target = null, object? data = null) =>
			inner.CallServiceWithResponseAsync(domain, service, target, data);

		public Area? GetAreaFromEntityId(string entityId) => inner.GetAreaFromEntityId(entityId);

		public EntityRegistration? GetEntityRegistration(string entityId) => inner.GetEntityRegistration(entityId);

		public void SendEvent(string eventType, object? data) => inner.SendEvent(eventType, data);
	}

	private sealed class CountingRegistry : IHaRegistry
	{
		public int Lookups { get; set; }

		public IReadOnlyCollection<EntityRegistration> Entities => [];

		public IReadOnlyCollection<Device> Devices => [];

		public IReadOnlyCollection<Area> Areas => [];

		public IReadOnlyCollection<Floor> Floors => [];

		public IReadOnlyCollection<Label> Labels => [];

		public EntityRegistration? GetEntityRegistration(string entityId)
		{
			Lookups++;
			return null;
		}

		public Device? GetDevice(string deviceId)
		{
			Lookups++;
			return null;
		}

		public Area? GetArea(string areaId) => null;

		public Floor? GetFloor(string floorId) => null;

		public Label? GetLabel(string labelId) => null;
	}

	private static bool Resolve(FakeHaContext ha, FakeAreaRegistry registry, out ResolvedArea? area) =>
		new AreaEntityResolver(ha, registry, new GlobalConfig(), NullLogger.Instance)
			.TryResolve(new AreaConfig { Name = "Area", AreaId = "area" }, new AreaSettings(), out area, out _);

	private static AreaFixture Build(IReadOnlyList<MotionBattery> batteries, Action<FakeHaContext>? seed) =>
		new AreaTestBuilder()
			.Seed(seed)
			.Shape(area => area with { MotionBatteries = batteries })
			.Build();

	private static SensorBattery[] LowOnLastSnapshot(AreaFixture room) =>
		[.. room.Publisher.Snapshots[^1].LowBatteries ?? []];
}
