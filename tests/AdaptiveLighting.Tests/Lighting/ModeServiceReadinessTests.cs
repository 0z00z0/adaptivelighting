using System.Reactive.Subjects;
using System.Text.Json;

using AdaptiveLighting.Configuration;
using AdaptiveLighting.Hosting;
using AdaptiveLighting.Web.Services;

using Microsoft.Extensions.Logging.Abstractions;

using NetDaemon.AppModel;
using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>What <see cref="ModeService.GetHouseMode"/> finds out about the connection stands for the rest of the render.</summary>
[TestClass]
public sealed class ModeServiceReadinessTests
{
	/// <summary>An <see cref="IHaContext"/> whose state cache is not up yet, so <see cref="GetState"/> throws.</summary>
	private sealed class DisconnectedHaContext : IHaContext
	{
		private readonly Subject<StateChange> _changes = new();
		private readonly Subject<Event> _events = new();

		IObservable<Event> IHaContext.Events => _events;

		public EntityState? GetState(string entityId) =>
			throw new InvalidOperationException("Home Assistant is not connected yet.");

		public IObservable<StateChange> StateAllChanges() => _changes;
		public IReadOnlyList<Entity> GetAllEntities() => [];
		public void CallService(string domain, string service, ServiceTarget? target = null, object? data = null) { }
		public Task<JsonElement?> CallServiceWithResponseAsync(string domain, string service, ServiceTarget? target = null, object? data = null) => Task.FromResult<JsonElement?>(null);
		public Area? GetAreaFromEntityId(string entityId) => null;
		public Entity Entity(string entityId) => new(this, entityId);
		public EntityRegistration? GetEntityRegistration(string entityId) => null;
		public void SendEvent(string eventType, object? data) { }
	}

	[TestMethod]
	public void A_House_Mode_Only_Setup_With_HA_Down_Still_Reports_Not_Connected()
	{
		AdaptiveLightingConfig config = new AdaptiveLightingConfig
		{
			Global = new GlobalConfig
			{
				HouseMode = new HouseModeConfig
				{
					Entity = "input_select.husmodus",
					Options = [new() { Value = "Normal", Kind = ModeKind.Normal }, new() { Value = "Sover", Kind = ModeKind.Sleep }]
				}
			}
		};

		DisconnectedHaContext ha = new DisconnectedHaContext();
		HaCatalog catalog = new HaCatalog(ha, new FakeHaRegistry(), NullLoggerFactory.Instance);
		LightingEngineHost host = new LightingEngineHost(
			new LightingConfigStore(
				Path.Combine(Path.GetTempPath(), $"modeservice-{Guid.NewGuid():N}.yaml"),
				NullLogger<LightingConfigStore>.Instance),
			NullLoggerFactory.Instance);
		ModeService service = new ModeService(ha, new FakeAppConfig(config), catalog, host, NullLogger<ModeService>.Instance);

		// The page reads both, in this order.
		_ = service.GetHouseMode();
		_ = service.GetPeople();

		Assert.IsFalse(service.IsHomeAssistantReady,
			"GetPeople must not reset the false that GetHouseMode set when HA is down");
	}
}
