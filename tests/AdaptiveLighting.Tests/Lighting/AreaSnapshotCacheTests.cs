using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Text.Json;

using AdaptiveLighting.Abstractions;
using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Ha;
using AdaptiveLighting.Hosting;
using AdaptiveLighting.Web.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Reactive.Testing;

using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>The snapshot cache's lifetime.</summary>
/// <remarks>NetDaemon's scoped <see cref="IHaContext"/> is <see cref="IAsyncDisposable"/> only, so the cache must own no synchronous disposal route.</remarks>
[TestClass]
public sealed class AreaSnapshotCacheTests
{
	/// <summary>An <see cref="IHaContext"/> that can only be disposed asynchronously, as NetDaemon's scoped context is.</summary>
	private sealed class AsyncOnlyHaContext : IHaContext, IAsyncDisposable
	{
		private readonly Subject<Event> _events = new();

		public bool Disposed { get; private set; }

		IObservable<Event> IHaContext.Events => _events;

		public ValueTask DisposeAsync()
		{
			Disposed = true;
			_events.Dispose();
			return ValueTask.CompletedTask;
		}

		public IObservable<StateChange> StateAllChanges() => Observable.Empty<StateChange>();

		public EntityState? GetState(string entityId) => null;

		public IReadOnlyList<Entity> GetAllEntities() => [];

		public void CallService(string domain, string service, ServiceTarget? target = null, object? data = null)
		{
		}

		public Task<JsonElement?> CallServiceWithResponseAsync(
			string domain, string service, ServiceTarget? target = null, object? data = null) =>
			Task.FromResult<JsonElement?>(null);

		public Area? GetAreaFromEntityId(string entityId) => null;

		public Entity Entity(string entityId) => new(this, entityId);

		public EntityRegistration? GetEntityRegistration(string entityId) => null;

		public void SendEvent(string eventType, object? data)
		{
		}
	}

	private static ServiceProvider Provider(AsyncOnlyHaContext ha)
	{
		ServiceCollection services = new();
		services.AddScoped<IHaContext>(_ => ha);

		return services.BuildServiceProvider();
	}

	private static AreaSnapshotCache Cache(ServiceProvider provider) =>
		new(
			provider.GetRequiredService<IServiceScopeFactory>(),
			NullLogger<AreaSnapshotCache>.Instance,
			new ActivityLog());

	[TestMethod]
	public async Task A_Scope_Holding_An_Async_Only_Context_Refuses_To_Be_Disposed_Synchronously()
	{
		await using ServiceProvider provider = Provider(new AsyncOnlyHaContext());

		IServiceScope scope = provider.CreateScope();
		scope.ServiceProvider.GetRequiredService<IHaContext>();

		Assert.ThrowsException<InvalidOperationException>(scope.Dispose);
	}

	[TestMethod]
	public async Task Stopping_Disposes_The_Scope_Through_The_Async_Path()
	{
		AsyncOnlyHaContext ha = new();
		using ServiceProvider provider = Provider(ha);

		AreaSnapshotCache cache = Cache(provider);

		await cache.StartAsync(CancellationToken.None);
		await cache.StopAsync(CancellationToken.None);

		Assert.IsTrue(ha.Disposed, "the cache's own scope goes away with it, rather than being held for the process");
	}

	// Teardown runs twice in a normal shutdown: the host stops the hosted service, the container then disposes
	// the singleton.
	[TestMethod]
	public async Task Tearing_Down_Twice_Is_Not_An_Error()
	{
		AsyncOnlyHaContext ha = new();
		using ServiceProvider provider = Provider(ha);

		AreaSnapshotCache cache = Cache(provider);

		await cache.StartAsync(CancellationToken.None);
		await cache.StopAsync(CancellationToken.None);
		await cache.DisposeAsync();
		await cache.DisposeAsync();

		Assert.IsTrue(ha.Disposed);
	}

	// Hosted services stop in reverse registration order, so this cache stops before Kestrel and pages keep
	// arriving. Subject.Subscribe on a disposed subject throws, and SubscribeSafe guards the handler, not the
	// subscription. The chain here is the pages' own, sampling included: Sample subscribes to the source.
	[TestMethod]
	public async Task A_Page_Opened_While_The_Host_Stops_Can_Still_Subscribe()
	{
		AsyncOnlyHaContext ha = new();
		using ServiceProvider provider = Provider(ha);

		AreaSnapshotCache cache = Cache(provider);

		await cache.StartAsync(CancellationToken.None);
		await cache.StopAsync(CancellationToken.None);

		using IDisposable subscription = cache.Changes
			.Sample(TimeSpan.FromMilliseconds(400))
			.SubscribeSafe((AreaSnapshot _) => { }, NullLogger.Instance);

		Assert.IsNotNull(subscription, "a circuit that starts during shutdown reads a quiet stream, not an exception");
	}

	[TestMethod]
	public async Task A_Start_That_Failed_Or_Never_Happened_Still_Tears_Down()
	{
		using ServiceProvider empty = new ServiceCollection().BuildServiceProvider();

		AreaSnapshotCache never = Cache(empty);
		await never.DisposeAsync();

		AreaSnapshotCache failed = Cache(empty);

		// No IHaContext is registered, so subscribing throws inside StartAsync. The host must still come up.
		await failed.StartAsync(CancellationToken.None);

		Assert.IsFalse(failed.HasData, "nothing was subscribed, so nothing arrives");

		await failed.StopAsync(CancellationToken.None);
	}

	// A group's lamps move on their own ticks; each such report would otherwise add a row saying the room was retuned.
	[TestMethod]
	public async Task A_Report_That_Only_Moves_The_Pages_Readings_Is_Not_Logged()
	{
		FakeHaContext ha = new();
		ServiceCollection services = new();
		services.AddScoped<IHaContext>(_ => ha);
		using ServiceProvider provider = services.BuildServiceProvider();
		ActivityLog log = new();
		AreaSnapshotCache cache = new(
			provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<AreaSnapshotCache>.Instance, log);
		await cache.StartAsync(CancellationToken.None);

		void Deliver(AreaSnapshot snapshot)
		{
			FakeHaContext sent = new();
			new HaStatePublisher(sent, NullLogger.Instance).Publish(snapshot);
			ha.RaiseEvent(HaStatePublisher.EventType, sent.SentEvents.Single().Data);
		}

		AreaSnapshot Report(double lamp, bool measured, double room) => new(
			"Living room", AreaState.AutoActive, TransitionReason.CircadianTick, ModeKind.Normal,
			KillSwitchActive: false, IsDark: true, PeriodName: null, BrightnessPct: room, ColorTempKelvin: null,
			Timestamp: DateTimeOffset.UnixEpoch, LastCommandAt: null, LastMotionAt: null, NextChangeAt: null,
			NextChangeFrom: null,
			Groups: [new LightGroupSnapshot("group_001", "Reading", AreaState.AutoActive, true, null,
				[new LightStanding("light.a", lamp, null)])],
			DarknessMeasured: measured);

		Deliver(Report(lamp: 40, measured: true, room: 50));
		Deliver(Report(lamp: 35, measured: true, room: 50));
		Deliver(Report(lamp: 35, measured: false, room: 50));

		Assert.AreEqual(1, log.Count);
		Assert.AreEqual(35d, cache.Snapshots.Single().Groups![0].Lamps![0].BrightnessPct, "the page still gets the report");

		Deliver(Report(lamp: 30, measured: false, room: 45));

		Assert.AreEqual(2, log.Count, "the room itself moved");

		await cache.StopAsync(CancellationToken.None);
	}

	[TestMethod]
	public async Task A_Room_That_Fails_At_A_Rebuild_Loses_Its_Card()
	{
		string directory = Path.Combine(Path.GetTempPath(), $"lighting-tests-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);

		try
		{
			FakeHaContext ha = new();
			ha.SetState("light.lounge", "off");

			LightingEngineHost host = new(
				new LightingConfigStore(Path.Combine(directory, "AdaptiveLighting.yaml"), NullLogger<LightingConfigStore>.Instance),
				NullLoggerFactory.Instance);

			TestScheduler scheduler = new();
			scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);
			host.Attach(ha, new FakeHaRegistry(), scheduler);

			await using ServiceProvider provider = new ServiceCollection().AddSingleton<IHaContext>(ha).BuildServiceProvider();
			AreaSnapshotCache cache = new(
				provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<AreaSnapshotCache>.Instance, new ActivityLog(), host);
			await cache.StartAsync(CancellationToken.None);

			AdaptiveLightingConfig config = new()
			{
				ConfigName = "Adaptive lighting [test]",
				Periods = [new TimePeriodConfig { Id = "period_001", Name = "day", Start = "06:00", BrightnessPct = 80, ColorTempKelvin = 3500 }],
				Areas = [new AreaConfig { Name = "Lounge", Id = "room_001", Lights = ["light.lounge"] }]
			};

			Assert.AreEqual(SaveStatus.Saved, host.Save(config).Status);

			// The engine's reports reach the cache through Home Assistant, so each one sent is raised back.
			foreach ((string type, object? data) in ha.SentEvents.ToList())
				ha.RaiseEvent(type, data);

			Assert.IsNotNull(cache.Find("room_001"), "a running room has its card");

			config.Areas[0].Lights = [];
			host.Save(config);

			Assert.AreEqual(RoomRun.Failed, host.RoomRunOf("room_001").Run);
			Assert.IsNull(cache.Find("room_001"), "the card of a room that is not running goes at the rebuild");

			await cache.DisposeAsync();
			host.Dispose();
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task A_Late_Report_From_A_Removed_Room_Is_Refused_And_One_From_A_Switched_Off_Room_Is_Kept()
	{
		string directory = Path.Combine(Path.GetTempPath(), $"lighting-tests-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);

		try
		{
			FakeHaContext ha = new();
			ha.SetState("light.lounge", "off");
			ha.SetState("light.hall", "off");

			LightingEngineHost host = new(
				new LightingConfigStore(Path.Combine(directory, "AdaptiveLighting.yaml"), NullLogger<LightingConfigStore>.Instance),
				NullLoggerFactory.Instance);

			TestScheduler scheduler = new();
			scheduler.AdvanceTo(new DateTimeOffset(2026, 1, 15, 20, 0, 0, TimeSpan.Zero).Ticks);
			host.Attach(ha, new FakeHaRegistry(), scheduler);

			await using ServiceProvider provider = new ServiceCollection().AddSingleton<IHaContext>(ha).BuildServiceProvider();
			AreaSnapshotCache cache = new(
				provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<AreaSnapshotCache>.Instance, new ActivityLog(), host);
			await cache.StartAsync(CancellationToken.None);

			AdaptiveLightingConfig config = new()
			{
				ConfigName = "Adaptive lighting [test]",
				Periods = [new TimePeriodConfig { Id = "period_001", Name = "day", Start = "06:00", BrightnessPct = 80, ColorTempKelvin = 3500 }],
				Areas =
				[
					new AreaConfig { Name = "Lounge", Id = "room_001", Lights = ["light.lounge"] },
					new AreaConfig { Name = "Hall", Id = "room_002", Lights = ["light.hall"] }
				]
			};

			Assert.AreEqual(SaveStatus.Saved, host.Save(config).Status);
			List<(string Type, object? Data)> sent = [.. ha.SentEvents];

			config.Areas[0].Enabled = false;
			config.Areas.RemoveAt(1);
			Assert.AreEqual(SaveStatus.Saved, host.Save(config).Status);

			// Sent by the replaced engine, echoed by Home Assistant after the rebuild.
			foreach ((string type, object? data) in sent)
				ha.RaiseEvent(type, data);

			Assert.IsNull(cache.Find("room_002"), "a room the document no longer holds shows no card");
			Assert.IsNotNull(cache.Find("room_001"), "a switched-off room is still filed for the activity log");

			await cache.DisposeAsync();
			host.Dispose();
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
