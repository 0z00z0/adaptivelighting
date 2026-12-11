using System.Reactive.Concurrency;
using System.Reactive.Disposables;

using AdaptiveLighting.Abstractions;

namespace AdaptiveLighting.Engine;

/// <summary>Puts one area's commands on its lights, declaring each one before it is applied.</summary>
// The rule this class exists to keep: a command reaching Home Assistant before the expectation that explains
// it defeats the detector's primary heuristic, and the area reads its own work as a hand at the switch. The
// entry and leaf maps are read off the resolved area, never Home Assistant, so they are settled before Start.
// Called only from inside AreaController's lock and takes none of its own.
internal sealed class CommandFanOut
{
	private readonly ResolvedArea _area;
	private readonly IHaContext _ha;
	private readonly OverrideDetector _detector;
	private readonly ILightActuator _actuator;

	// Every light beneath a group entry, and the entries it sits under.
	private readonly Dictionary<string, List<string>> _entriesOfMember = new(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _leaves;

	private readonly IScheduler _scheduler;
	private readonly Func<Action, Action> _underLock;

	// A soft start's second step per lamp, until it fires or a newer command replaces it.
	private readonly Dictionary<string, SerialDisposable> _pendingSteps = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Between a soft start's step at the minimum and its fade to the target. Not measured.</summary>
	public static readonly TimeSpan SoftStartGap = TimeSpan.FromSeconds(1);

	public CommandFanOut(
		ResolvedArea area,
		IHaContext ha,
		OverrideDetector detector,
		ILightActuator actuator,
		IScheduler scheduler,
		Func<Action, Action> underLock)
	{
		_area = area;
		_ha = ha;
		_detector = detector;
		_actuator = actuator;
		_scheduler = scheduler;
		_underLock = underLock;

		foreach (string entry in area.Lights)
			foreach (string leaf in LeavesOf(entry))
			{
				if (string.Equals(leaf, entry, StringComparison.OrdinalIgnoreCase))
					continue;

				if (!_entriesOfMember.TryGetValue(leaf, out List<string>? entries))
					_entriesOfMember[leaf] = entries = [];

				entries.Add(entry);
			}

		_leaves = AllLeaves();
	}

	/// <summary>Every light the room commands, groups followed to the bottom.</summary>
	public IReadOnlySet<string> Leaves => _leaves;

	/// <summary>The lights this room reaches only beneath a group entry.</summary>
	public IEnumerable<string> GroupMembers => _entriesOfMember.Keys;

	/// <summary>Declares a member's availability change on every entry above it.</summary>
	// Must run before the group's own change is classified; the caller hears the member first.
	public void ExpectMemberAvailability(string member)
	{
		if (!_entriesOfMember.TryGetValue(member, out List<string>? entries))
			return;

		foreach (string entry in entries)
			_detector.ExpectMemberAvailabilityChange(entry);
	}

	/// <summary>Puts <paramref name="command"/> on the area's lights, each light stating its own where it does.</summary>
	public void Send(LightCommand command, IReadOnlyDictionary<string, LightCommand>? lightCommands = null)
	{
		lightCommands = WithMinimums(command, lightCommands);

		// Nothing in this room states a level of its own, so membership is not consulted and every entry gets the
		// room's command. This branch is the safety property.
		if (lightCommands is not { Count: > 0 } stated)
		{
			foreach (string light in _area.Lights)
				Put(light, command);

			return;
		}

		HashSet<string> sent = new(StringComparer.OrdinalIgnoreCase);

		foreach (string entry in _area.Lights)
		{
			IReadOnlySet<string> leaves = LeavesOf(entry);

			if (!leaves.Any(stated.ContainsKey))
			{
				// An explicit Lights list can hold a group and one of its own members, so a leaf already commanded
				// under another entry is not commanded again.
				if (leaves.All(sent.Contains))
					continue;

				Put(entry, command);
				sent.UnionWith(leaves);
				continue;
			}

			// The entry itself is not commanded, and the expectation on it is still load-bearing: a group entity
			// re-publishes a member's change under the group's id, and an echo nothing explains classifies as a
			// hand at the switch. The detector matches polarity only, so the entry is expected on while anything
			// beneath it is being switched on, and off when every light under it is going out.
			bool anyLeafOn = leaves.Any(leaf => CommandForLeaf(leaf, stated, command).On);

			_detector.ExpectCommand(entry, anyLeafOn == command.On ? command : command with { On = anyLeafOn });

			foreach (string leaf in leaves.Order(StringComparer.Ordinal))
			{
				if (!sent.Add(leaf))
					continue;

				Put(leaf, CommandForLeaf(leaf, stated, command));
			}
		}
	}

	/// <summary>The command <paramref name="light"/> is actually sent: raised to its minimum while on, never from off.</summary>
	public LightCommand Floored(string light, LightCommand command) =>
		command is { On: true, BrightnessPct: > 0 and double pct }
		&& _area.MinimumPct.TryGetValue(light, out double minimum)
		&& pct < minimum
			? command with { BrightnessPct = minimum }
			: command;

	// A lamp with a minimum beneath a group entry is commanded on its own, through the per-leaf path.
	private IReadOnlyDictionary<string, LightCommand>? WithMinimums(
		LightCommand command,
		IReadOnlyDictionary<string, LightCommand>? stated)
	{
		if (!command.On || _area.MinimumPct.Count == 0 || !_leaves.Any(_area.MinimumPct.ContainsKey))
			return stated;

		Dictionary<string, LightCommand> own = new(StringComparer.OrdinalIgnoreCase);

		foreach (string leaf in _leaves)
			if (stated?.TryGetValue(leaf, out LightCommand? its) == true)
				own[leaf] = its;
			else if (_area.MinimumPct.ContainsKey(leaf))
				own[leaf] = command;

		return own;
	}

	// The one place a light is commanded. From off: no fade, or with a minimum the minimum at once and the fade
	// from there. The detector sees what is sent.
	private void Put(string entity, LightCommand command)
	{
		CancelStep(entity);
		command = Floored(entity, command);

		if (!command.On || !IsOff(entity))
		{
			Apply(entity, command);
			return;
		}

		if (_area.MinimumPct.TryGetValue(entity, out double minimum) && command.BrightnessPct is { } pct && pct > minimum)
		{
			Apply(entity, command with { BrightnessPct = minimum, TransitionSeconds = 0 });
			ScheduleStep(entity, command);
			return;
		}

		Apply(entity, command with { TransitionSeconds = 0 });
	}

	private void Apply(string entity, LightCommand command)
	{
		_detector.ExpectCommand(entity, command);
		_actuator.Apply(entity, command);
	}

	// Unknown and unavailable count as off. A group is off only while every light beneath it is.
	private bool IsOff(string entity) => !LeavesOf(entity).Any(_ha.IsOn);

	private void ScheduleStep(string entity, LightCommand command)
	{
		if (!_pendingSteps.TryGetValue(entity, out SerialDisposable? pending))
			_pendingSteps[entity] = pending = new SerialDisposable();

		// Not gated on the lamp's state: the first step's echo can arrive after the gap. A hand at the switch cancels.
		pending.Disposable = _scheduler.Schedule(SoftStartGap, _underLock(() => Apply(entity, command)));
	}

	private void CancelStep(string entity)
	{
		if (_pendingSteps.TryGetValue(entity, out SerialDisposable? pending))
			pending.Disposable = Disposable.Empty;
	}

	/// <summary>Drops every soft start still waiting for its second step.</summary>
	public void CancelSteps()
	{
		foreach (SerialDisposable pending in _pendingSteps.Values)
			pending.Disposable = Disposable.Empty;
	}

	/// <summary>Commands one light alone, declaring an expectation on it and on every entry that reaches it.</summary>
	// A group re-publishes a member's change under its own id and the room subscribes to the group, so without the
	// entry's expectation the echo reads as a hand at the switch. Polarity only: the group stays on while any light
	// under it is on.
	public void SendToLight(string light, LightCommand command)
	{
		foreach (string entry in _area.Lights)
		{
			if (string.Equals(entry, light, StringComparison.OrdinalIgnoreCase))
				continue;

			IReadOnlySet<string> leaves = LeavesOf(entry);

			if (!leaves.Contains(light))
				continue;

			bool groupOn = command.On
				|| leaves.Any(other => !string.Equals(other, light, StringComparison.OrdinalIgnoreCase) && _ha.IsOn(other));

			_detector.ExpectCommand(entry, groupOn == command.On ? command : command with { On = groupOn });
		}

		Put(light, command);
	}

	/// <summary>Commands one entity, with no expectation on any entry above it.</summary>
	// For a room-wide return, whose captured entities are the area's own entries. A group holding a lamp with a
	// minimum is returned light by light, so the floor reaches it.
	public void SendAlone(string entityId, LightCommand command)
	{
		IReadOnlySet<string> leaves = LeavesOf(entityId);

		if (command.On && !leaves.Contains(entityId) && leaves.Any(_area.MinimumPct.ContainsKey))
		{
			_detector.ExpectCommand(entityId, command);

			foreach (string leaf in leaves.Order(StringComparer.Ordinal))
				Put(leaf, command);

			return;
		}

		Put(entityId, command);
	}

	/// <summary>Runs a scene on this area's lights: no fade when every one of them is off.</summary>
	// Declared before the call, as a command would be: the scene's own light changes carry neither a user nor a
	// parent, which the detector reads as a hand at the switch.
	public void RunScene(string sceneId, double transitionSeconds)
	{
		double? transition = _leaves.Any(_ha.IsOn) ? null : 0;

		ExpectSceneOnEveryLight(transition ?? transitionSeconds);
		_actuator.ActivateScene(sceneId, transition);
	}

	/// <summary>Declares a scene about to run, so its changes are not read as a person's.</summary>
	public void ExpectSceneOnEveryLight(double transitionSeconds)
	{
		CancelSteps();

		foreach (string light in _area.Lights)
			_detector.ExpectScene(light, transitionSeconds);
	}

	/// <summary>What one light under an entry is told to be: its own command where it has one, the room's where not.</summary>
	private static LightCommand CommandForLeaf(
		string leaf,
		IReadOnlyDictionary<string, LightCommand> stated,
		LightCommand room) =>
		stated.TryGetValue(leaf, out LightCommand? own) ? own : room;

	/// <summary>The lights beneath one of the area's entries; the entry itself when it groups nothing.</summary>
	private IReadOnlySet<string> LeavesOf(string entry) =>
		_area.LeavesOfEntry.TryGetValue(entry, out IReadOnlySet<string>? leaves) && leaves.Count > 0
			? leaves
			: new HashSet<string>(StringComparer.Ordinal) { entry };

	private HashSet<string> AllLeaves()
	{
		HashSet<string> leaves = new(StringComparer.OrdinalIgnoreCase);

		foreach (string entry in _area.Lights)
			leaves.UnionWith(LeavesOf(entry));

		return leaves;
	}
}
