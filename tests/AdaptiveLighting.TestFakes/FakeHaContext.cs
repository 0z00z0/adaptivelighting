using System.Reactive.Subjects;
using System.Text.Json;

using Adaptive.Engine;

using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

namespace AdaptiveLighting.TestFakes;

/// <summary>One recorded <see cref="IHaContext.CallService"/>, kept so a test can assert on the wire format.</summary>
public sealed record ServiceCall(string Domain, string Service, ServiceTarget? Target, object? Data);

/// <summary>A hand-written <see cref="IHaContext"/>: a state dictionary, a subject of changes, and a list of calls.</summary>
/// <remarks>States go in through JSON: <see cref="EntityState"/> holds its attributes as a <see cref="JsonElement"/> and its constructor takes no dictionary.</remarks>
public sealed class FakeHaContext : IHaContext
{
	private readonly Subject<StateChange> _changes = new();
	private readonly Subject<Event> _events = new();
	private readonly Dictionary<string, EntityState> _states = new(StringComparer.Ordinal);

	// Measured 2026-09: the busiest legitimate fixture use (ModeMonitor's virtual-time simulation, hundreds of
	// scheduled ticks each polling state) tops out at 2821 reads; a group walk tops out at 46. 10000 carries
	// over 3x the widest measured, in a fixture whose reads are dictionary lookups, so raising it costs nothing
	// but headroom.
	public const int DefaultStateReadBudget = 10_000;

	public List<ServiceCall> Calls { get; } = [];

	public List<(string Type, object? Data)> SentEvents { get; } = [];

	/// <summary>How many times <see cref="GetState"/> has been asked, whatever it answered.</summary>
	// Group membership is read through the AttrStringList extension, which is GetState underneath, so for a walk
	// over groups this count is the number of nodes it visited.
	public int StateReads { get; private set; }

	/// <summary>A ceiling on <see cref="StateReads"/>, past which <see cref="GetState"/> throws. Defaults to
	/// <see cref="DefaultStateReadBudget"/>; set to a higher value for a test whose legitimate work exceeds it,
	/// or to <c>null</c> to disable the guard entirely.</summary>
	// Bounds a test by the work the code does instead of by the clock, so a loaded runner cannot turn it red.
	public int? StateReadBudget { get; set; } = DefaultStateReadBudget;

	IObservable<Event> IHaContext.Events => _events;

	/// <summary>Sets a state without announcing it. For arranging a fixture.</summary>
	public void SetState(string entityId, string state, Dictionary<string, object>? attributes = null, Context? context = null) =>
		_states[entityId] = Build(entityId, state, attributes, context);

	/// <summary>Sets a state Home Assistant last heard about at <paramref name="lastUpdated"/>, which only the staleness rule reads.</summary>
	public void SetStateReportedAt(string entityId, string state, DateTimeOffset lastUpdated, Dictionary<string, object>? attributes = null) =>
		_states[entityId] = Build(entityId, state, attributes, context: null, lastUpdated);

	/// <summary>Sets a state Home Assistant reported at <paramref name="lastUpdated"/>, optionally with a device class.</summary>
	public void Set(string entityId, string state, DateTimeOffset lastUpdated, string? deviceClass = null) =>
		SetStateReportedAt(entityId, state, lastUpdated, deviceClass is null ? null : new Dictionary<string, object> { ["device_class"] = deviceClass });

	/// <summary>Removes an entity, as if Home Assistant no longer reports it.</summary>
	public void Remove(string entityId) => _states.Remove(entityId);

	/// <summary>Moves every entity's timestamp to one instant, which is what a Home Assistant restart does.</summary>
	public void RestartHomeAssistant(DateTimeOffset startedAt)
	{
		foreach (string entityId in _states.Keys.ToList())
			Set(entityId, _states[entityId].State ?? "on", startedAt, DeviceClassOf(entityId));
	}

	/// <summary>The device class attribute of an entity, or null if it has none or is unknown.</summary>
	public string? DeviceClassOf(string entityId) => _states.TryGetValue(entityId, out EntityState? state)
		? state.AttrString("device_class")
		: null;

	/// <summary>Sets a state and pushes the change, as Home Assistant would.</summary>
	public void Trigger(string entityId, string newState, Dictionary<string, object>? attributes = null, Context? context = null)
	{
		_states.TryGetValue(entityId, out EntityState? old);
		EntityState updated = Build(entityId, newState, attributes, context);
		_states[entityId] = updated;
		_changes.OnNext(new StateChange(new Entity(this, entityId), old, updated));
	}

	private static EntityState Build(
		string entityId,
		string state,
		Dictionary<string, object>? attributes,
		Context? context,
		DateTimeOffset? lastUpdated = null)
	{
		JsonElement json = JsonSerializer.SerializeToElement(new
		{
			entity_id = entityId,
			state,
			attributes = attributes ?? [],
			last_updated = lastUpdated,
			last_changed = lastUpdated,
			context = context is null ? null : new { id = context.Id, parent_id = context.ParentId, user_id = context.UserId }
		});

		return json.Deserialize<EntityState>()!;
	}

	public IObservable<StateChange> StateAllChanges() => _changes;

	/// <summary>An exception to throw instead of answering a read of the given entity, or <c>null</c> to answer.</summary>
	public Func<string, Exception?>? FailRead { get; set; }

	public EntityState? GetState(string entityId)
	{
		StateReads++;

		if (FailRead?.Invoke(entityId) is { } failure)
			throw failure;

		if (StateReadBudget is int budget && StateReads > budget)
			throw new InvalidOperationException(
				$"Read {StateReads} entity states, one past the budget of {budget}, while reading '{entityId}'. "
				+ "A walk over group membership is revisiting entities it has already been to, so it will not "
				+ "terminate. Check that AreaEntityResolver.LeavesOf still keeps a visited set and still consults "
				+ "it before pushing every member.");

		return _states.GetValueOrDefault(entityId);
	}

	public IReadOnlyList<Entity> GetAllEntities() => [.. _states.Keys.Select(id => new Entity(this, id))];

	/// <summary>Runs once a call has been recorded, so a test can do what Home Assistant's own thread might do next.</summary>
	// For the races that only exist between a call going out and its echo coming back.
	public Action<ServiceCall>? WhenCalled { get; set; }

	public void CallService(string domain, string service, ServiceTarget? target = null, object? data = null)
	{
		ServiceCall call = new(domain, service, target, data);
		Calls.Add(call);
		WhenCalled?.Invoke(call);
	}

	public Task<JsonElement?> CallServiceWithResponseAsync(string domain, string service, ServiceTarget? target = null, object? data = null) =>
		Task.FromResult<JsonElement?>(null);

	public Area? GetAreaFromEntityId(string entityId) => null;

	public Entity Entity(string entityId) => new(this, entityId);

	public EntityRegistration? GetEntityRegistration(string entityId) => null;

	public void SendEvent(string eventType, object? data) => SentEvents.Add((eventType, data));

	/// <summary>Delivers an event, as Home Assistant would. Not the other end of <see cref="SendEvent"/>.</summary>
	public void RaiseEvent(string eventType, object? data, Context? context = null) =>
		_events.OnNext(new Event { EventType = eventType, DataElement = JsonSerializer.SerializeToElement(data), Context = context });

	/// <summary>Delivers an event with no data, as <c>FireEvent</c> on the old restart-only fake did.</summary>
	public void FireEvent(string eventType) => RaiseEvent(eventType, data: null);
}
