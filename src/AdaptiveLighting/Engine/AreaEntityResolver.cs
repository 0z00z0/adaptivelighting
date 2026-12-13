using System.Diagnostics.CodeAnalysis;

using AdaptiveLighting.Abstractions;
using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using NetDaemon.HassModel.Entities;

namespace Adaptive.Engine;

/// <summary>An area with every entity reference turned into a concrete id, ready to build a controller from.</summary>
// Lights are never empty; MotionSensors and LuxSensors may be. FollowOutdoorLux stays unresolved so a room that
// follows the house keeps following when the house changes its mind. LightsSupportColorTemp is read once here,
// because the alternative is a state read per light per tick.
public sealed record ResolvedArea(
	string Name,
	AreaSettings Settings,
	IReadOnlyList<string> Lights,
	IReadOnlyList<string> MotionSensors,
	IReadOnlyList<string> LuxSensors,
	IReadOnlyList<string> IgnoreWhenOn,
	bool FollowOutdoorLux = false,
	bool? LightsSupportColorTemp = null)
{
	/// <summary>Entities that stop the engine switching this area's lights off while they apply.</summary>
	public IReadOnlyList<string> KeepLitWhenOn { get; init; } = [];

	/// <summary>Sensors outside the area whose movement lights it dimly before anyone comes in.</summary>
	public IReadOnlyList<string> LeadInSensors { get; init; } = [];

	/// <summary>The battery entities found on each motion sensor's device. A sensor with none is absent.</summary>
	public IReadOnlyList<MotionBattery> MotionBatteries { get; init; } = [];

	/// <summary>Whether <see cref="IgnoreWhenOn"/> applies while its entities read off instead of on.</summary>
	public bool IgnoreWhenOnInverted { get; init; }

	/// <summary>Whether <see cref="KeepLitWhenOn"/> applies while its entities read off instead of on.</summary>
	public bool KeepLitWhenOnInverted { get; init; }

	/// <summary>A scene run in place of this area's levels when movement lights it, or <c>null</c>.</summary>
	public string? SceneOnMotion { get; init; }

	/// <summary>A scene run in place of switching this area off when it goes empty, or <c>null</c>.</summary>
	public string? SceneWhenEmpty { get; init; }

	/// <summary>Which sensor the daylight curve reads here; <c>null</c> reads the house's outdoor sensor.</summary>
	// Left unresolved for the same reason FollowOutdoorLux is: a room that says nothing keeps following the
	// house when the house changes its mind.
	public string? DaylightSensor { get; init; }

	/// <summary>The room's own answer to whether an automation's change is manual, or <c>null</c> to follow the house.</summary>
	public bool? TreatAutomationsAsManual { get; init; }

	/// <summary>Whether any of the area's lights offers colour of any kind, or <c>null</c> when none answered.</summary>
	// False is the brightness-only room, which is a different fact from LightsSupportColorTemp being null: that
	// one covers both "nobody answered" and "nobody has colour", and only this separates them.
	public bool? LightsSupportAnyColour { get; init; }

	/// <summary>Whether any of the area's lights can be dimmed at all, or <c>null</c> when none answered.</summary>
	// A plain on/off switch reports "onoff" and nothing else; every other mode implies brightness, so this is a
	// straight capability fact for the room page, unrelated to ColorControl and never overruled by it.
	public bool? LightsSupportBrightness { get; init; }

	/// <summary>How this area's warmth is commanded, with <see cref="ColorControl.Auto"/> already decided.</summary>
	// Null capability means no light could be read, which is no evidence that none has a colour temperature, so
	// Auto stays on Kelvin until a fixture says otherwise.
	public ColorControl EffectiveColorControl =>
		Settings.ColorControl is not ColorControl.Auto ? Settings.ColorControl
		: LightsSupportColorTemp == false ? ColorControl.EqualChannels
		: ColorControl.Kelvin;

	/// <summary>Whether the area sends any colour command at all.</summary>
	// ColorControl's ordinals are pinned and take no third member, so "no colour" is carried here instead. Only
	// Auto consults the fixtures; a stated Kelvin or EqualChannels is an owner overruling them.
	public bool CommandsColour =>
		Settings.ColorControl is not ColorControl.Auto || LightsSupportAnyColour is not false;

	/// <summary>Whether the schedule's colour temperature reaches this area's lights.</summary>
	public bool CommandsKelvin => CommandsColour && EffectiveColorControl is ColorControl.Kelvin;

	/// <summary>Every entry in <see cref="Lights"/> mapped to the leaf lights beneath it.</summary>
	// Read once here for the same reason the colour capability is: the alternative is walking group membership on
	// every command. Empty means the fan-out has nothing to explode and every entry is commanded as it always was.
	public IReadOnlyDictionary<string, IReadOnlySet<string>> LeavesOfEntry { get; init; } =
		new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);

	/// <summary>Every leaf light that states levels of its own, mapped to the rows it states.</summary>
	// Keyed on the leaf and never on a group, so a bulb reached through two groups holds one answer.
	public IReadOnlyDictionary<string, IReadOnlyList<RoomLevelOverride>> LightLevels { get; init; } =
		new Dictionary<string, IReadOnlyList<RoomLevelOverride>>(StringComparer.OrdinalIgnoreCase);

	/// <summary>The room's light groups; <see cref="Lights"/> still lists every lamp, grouped or not.</summary>
	public IReadOnlyList<ResolvedLightGroup> Groups { get; init; } = [];

	/// <summary>Whether this is one light group's share of a room, which welcome home never lights.</summary>
	public bool IsLightGroup { get; init; }

	/// <summary>The lowest brightness each leaf light is sent while on, by entity id; a light absent has none.</summary>
	public IReadOnlyDictionary<string, double> MinimumPct { get; init; } =
		new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

	/// <summary>The lamp minimums <paramref name="lamps"/> states, ready for <see cref="MinimumPct"/>.</summary>
	public static Dictionary<string, double> MinimumsOf(IReadOnlyDictionary<string, LampConfig>? lamps)
	{
		Dictionary<string, double> minimums = new(StringComparer.OrdinalIgnoreCase);

		if (lamps is null)
			return minimums;

		foreach ((string entityId, LampConfig? lamp) in lamps)
			if (lamp?.MinimumPct is { } minimum and >= 1 and <= 100)
				minimums[entityId.Trim()] = minimum;

		return minimums;
	}
}

/// <summary>One light group as the room resolves it: its lamps in the room, and those named but not in it.</summary>
public sealed record ResolvedLightGroup(
	string Id,
	string Name,
	IReadOnlyList<string> Lights,
	IReadOnlyList<string> MotionSensors,
	IReadOnlyList<string> Orphans)
{
	public IReadOnlyList<MotionBattery> MotionBatteries { get; init; } = [];
}

/// <summary>What discovery finds in one area, before that area's explicit lists have had their say.</summary>
// Lets the configuration page ask what an area would resolve to through the engine's own rules, so no second
// approximation can drift from them. LuxSensors is the candidate list, never a chosen sensor.
public sealed record AreaDiscovery(
	IReadOnlyList<string> Lights,
	IReadOnlyList<string> MotionSensors,
	IReadOnlyList<string> LuxSensors);

/// <summary>Turns an <see cref="AreaConfig"/> into a <see cref="ResolvedArea"/>, discovering what the config left out.</summary>
// Discovery-first: an area id and a device class stay true across a rename, where a hand-listed entity does not.
public sealed class AreaEntityResolver
{
	private const string LightDomain = "light";
	private const string BinarySensorDomain = "binary_sensor";
	private const string SensorDomain = "sensor";
	private const string DeviceClassAttribute = "device_class";
	private const string BatteryDeviceClass = "battery";
	private const string GroupMembersAttribute = "entity_id";
	private const string SupportedColorModesAttribute = "supported_color_modes";
	private const string ColorTempMode = "color_temp";
	private const string OnOffMode = "onoff";

	// The modes that give equal channels somewhere to land. Nothing else counts as evidence against kelvin.
	// Internal: HaLightActuator reads the same list to tell "not in colour mode" from "has no colour".
	internal static readonly string[] ColourChannelModes = ["rgb", "rgbw", "rgbww", "hs", "xy"];
	private const string UnavailableState = "unavailable";
	private const string UnknownState = "unknown";

	private readonly IHaContext _ha;
	private readonly IAreaRegistry _registry;
	private readonly GlobalConfig _global;
	private readonly ILogger _logger;

	// Device classes and group membership come from ha; the registry answers areas, labels and devices.
	public AreaEntityResolver(IHaContext ha, IAreaRegistry registry, GlobalConfig global, ILogger logger)
	{
		_ha = ha ?? throw new ArgumentNullException(nameof(ha));
		_registry = registry ?? throw new ArgumentNullException(nameof(registry));
		_global = global ?? throw new ArgumentNullException(nameof(global));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
	}

	/// <summary>What <paramref name="areaId"/> yields on its own, by the same rules <see cref="TryResolve"/> uses.</summary>
	// The exclude label, the group de-duplication and the state checks all apply. An area the registry does not
	// know yields nothing, and so does one whose own registration carries the exclude label, which keeps
	// auto-discovery from proposing it.
	public AreaDiscovery DiscoverArea(string areaId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(areaId);

		if (IsExcludedArea(areaId))
			return new AreaDiscovery([], [], []);

		return new AreaDiscovery(
			WithoutLeftOut(areaId, DiscoverLights(areaId), null, GroupRules.Lights, IsLight),
			WithoutLeftOut(areaId, DiscoverMotionSensors(areaId), null, GroupRules.Motion, IsBinarySensor),
			WithoutLeftOut(areaId, DiscoverLuxSensors(areaId), null, GroupRules.Illuminance, IsIlluminance));
	}

	private static bool IsLight(string entityId) => entityId.HasDomain(LightDomain);

	private static bool IsBinarySensor(string entityId) => entityId.HasDomain(BinarySensorDomain);

	/// <summary>Why <paramref name="areaId"/> is not offered as a room, in the order <see cref="DiscoverArea"/> applies
	/// its own gates, so the answer can never disagree with what discovery actually decided.</summary>
	// Read for the "set up rooms again" dialog, which otherwise drops a non-qualifying area with no word said.
	public string ExplainWhyNotARoom(string areaId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(areaId);

		if (!_registry.AreaExists(areaId))
			return "no longer exists in Home Assistant.";

		if (IsExcludedArea(areaId))
			return $"carries the label '{LabelText(_global.ExcludeLabel)}' in Home Assistant, so the engine treats it as not there.";

		List<string> lightsHere = [.. _registry.EntitiesInArea(areaId).Where(id => id.HasDomain(LightDomain))];

		if (lightsHere.Count == 0)
			return "has no light in Home Assistant, and a room with no light has nothing to command.";

		List<string> notExcluded = [.. lightsHere.Where(id => !IsExcluded(id))];

		if (notExcluded.Count == 0)
			return $"has {Plural(lightsHere.Count, "light")} here, all carrying the label '{LabelText(_global.ExcludeLabel)}'.";

		if (_global.IncludeLabel is { Length: > 0 } include)
		{
			List<string> included = [.. notExcluded.Where(IsIncluded)];

			if (included.Count == 0)
				return $"has {Plural(notExcluded.Count, "light")} here, but none carries the label '{LabelText(include)}' that Home Assistant is set to require.";

			notExcluded = included;
		}

		if (notExcluded.Where(HasState).ToList() is { Count: 0 })
			return notExcluded.Count == 1
				? "has one light here, but Home Assistant has it disabled or not loaded."
				: $"has {notExcluded.Count} lights here, but Home Assistant has them all disabled or not loaded.";

		// The group and per-device passes only ever narrow a non-empty candidate list or fall back to it, never
		// empty it, so this is unreached in practice. Kept as the honest answer if that ever stops holding.
		return "has lights that discovery still did not turn into a room.";
	}

	private static string Plural(int count, string noun) => $"{count} {(count == 1 ? noun : noun + "s")}";

	/// <summary>Resolves <paramref name="area"/>, or explains why it cannot be.</summary>
	/// <returns><c>false</c> when the area must be skipped. A skipped area is never a reason to fail the house.</returns>
	public bool TryResolve(
		AreaConfig area,
		AreaSettings defaults,
		[NotNullWhen(true)] out ResolvedArea? resolved,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(area);
		ArgumentNullException.ThrowIfNull(defaults);

		resolved = null;
		error = null;

		// The one place a name enters the engine. Everything downstream reads the snapshot's AreaName.
		string name = AreaNaming.DisplayName(area, _registry);
		string? areaId = null;

		if (area.AreaId is { Length: > 0 } configuredArea)
		{
			if (!_registry.AreaExists(configuredArea))
			{
				// A registry that has not answered yet lists nothing, and "Known ids: ." reads as a fault here
				// and not as a connection still coming up.
				error = _registry.AreaIds.Count > 0
					? $"Home Assistant has no area '{configuredArea}'. It must be the area's id, the slug, not its display name. Known ids: {string.Join(", ", _registry.AreaIds.Order(StringComparer.Ordinal))}."
					: $"Home Assistant has no area '{configuredArea}', and lists no areas at all yet; it may still be starting up.";
				return false;
			}

			// Before any discovery, so a labelled area logs no group-settling warnings on the way to being skipped.
			if (IsExcludedArea(configuredArea))
			{
				error = $"Area '{configuredArea}' carries the label '{LabelText(_global.ExcludeLabel)}' in Home Assistant, so the engine treats it as not there. Remove the label to run it.";
				return false;
			}

			areaId = configuredArea;
		}

		// An explicit list bypasses both labels, discovery and the per-room exclude. The rules get no veto.
		Dictionary<string, List<string>> split = new(StringComparer.OrdinalIgnoreCase);
		List<string> lights = area.Lights is { Count: > 0 } explicitLights
			? [.. explicitLights]
			: WithoutLeftOut(areaId, DiscoverLights(areaId), area.ExcludeEntities, GroupRules.Lights, IsLight, split);

		if (lights.Count == 0)
		{
			error = NoLightsError(areaId);
			return false;
		}

		// No motion sensor is not a fault. Such a room never lights itself, and a hand at its switch drives it
		// through the ordinary manual path: OverriddenOn, then off when that hold runs out.
		List<string> motion = area.NoMotionSensors == true ? []
			: area.MotionSensors is { Count: > 0 } explicitMotion ? [.. explicitMotion]
			: WithoutLeftOut(areaId, DiscoverMotionSensors(areaId), area.ExcludeEntities, GroupRules.Motion, IsBinarySensor);

		// One sensor by construction, which is how a room opts out of an average it disagrees with.
		List<string> lux = area.NoLuxSensor == true ? []
			: area.LuxSensor is { Length: > 0 } explicitLux ? [explicitLux]
			: DiscoverLuxSensorsFor(areaId, area);

		AreaSettings settings = area.Effective(defaults);

		// Counts are entries, not devices: one group reads as "1 motion sensors" and hides that the room is
		// watching several. Naming the membership is what stops that line being read as one sensor.
		_logger.LogInformation(
			"Area {Area}: {LightCount} lights ({Lights}), {MotionCount} motion sensors ({Motion}), lux sensors {Lux}.",
			name, lights.Count, string.Join(", ", lights.Select(Describe)), motion.Count,
			motion.Count > 0 ? string.Join(", ", motion.Select(Describe)) : "(none)",
			lux.Count > 0
				? string.Join(", ", lux)
				: area.FollowOutdoorLux == true ? "(the house's outdoor sensor)" : "(none)");

		if (motion.Count == 0)
			_logger.LogInformation(
				"Area {Area} has no motion sensor, so nothing there ever lights itself. Switching its lights on by "
				+ "hand puts it on the manual hold, and it goes off when that hold runs out.",
				name);

		(bool? colorTemp, bool? anyColour, bool? anyBrightness) = ColourCapabilityOf(lights);

		if (settings.ColorControl is ColorControl.Auto && anyColour == false)
			_logger.LogInformation(
				"Area {Area}: no light reports a colour mode of any kind, so it is driven on brightness alone and no "
				+ "colour command reaches it. Set ColorControl to Kelvin or EqualChannels to overrule that.",
				name);
		else if (settings.ColorControl is ColorControl.Auto && colorTemp == false)
			_logger.LogInformation(
				"Area {Area}: no light reports a '{Mode}' colour mode, so its warmth is driven as equal colour channels "
				+ "and the schedule's kelvin figure does not reach it. Set ColorControl to Kelvin to overrule that.",
				name, ColorTempMode);

		Dictionary<string, IReadOnlySet<string>> leaves = new(StringComparer.Ordinal);
		foreach (string entry in lights)
			leaves[entry] = LeavesOf(entry);

		if (!TryResolveGroups(name, area, lights, leaves, split, out List<ResolvedLightGroup> groups, out error))
			return false;

		resolved = new ResolvedArea(
			name, settings, lights, motion, lux, [.. area.IgnoreWhenOn ?? []], area.FollowOutdoorLux == true, colorTemp)
		{
			LeavesOfEntry = leaves,
			LightLevels = SettleLightLevels(name, area, leaves),
			LightsSupportAnyColour = anyColour,
			LightsSupportBrightness = anyBrightness,
			KeepLitWhenOn = [.. area.KeepLitWhenOn ?? []],
			LeadInSensors = [.. area.LeadInSensors ?? []],
			MotionBatteries = BatteriesOf(motion),
			IgnoreWhenOnInverted = area.IgnoreWhenOnInverted == true,
			KeepLitWhenOnInverted = area.KeepLitWhenOnInverted == true,
			SceneOnMotion = Trimmed(area.SceneOnMotion),
			SceneWhenEmpty = Trimmed(area.SceneWhenEmpty),
			DaylightSensor = Trimmed(area.DaylightSensor),
			TreatAutomationsAsManual = area.TreatAutomationsAsManual,
			Groups = groups
		};

		return true;
	}

	/// <summary>Splits the room's lamps into its light groups, refusing any bulb two owners would command.</summary>
	// Ungrouped lamps count as an owner: an HA group left with the room would light a grouped bulb on room movement.
	private bool TryResolveGroups(
		string name,
		AreaConfig area,
		List<string> lights,
		Dictionary<string, IReadOnlySet<string>> leaves,
		Dictionary<string, List<string>> split,
		out List<ResolvedLightGroup> groups,
		[NotNullWhen(false)] out string? error)
	{
		groups = [];
		error = null;

		if (area.Groups is not { Count: > 0 } configured)
			return true;

		HashSet<string> entries = new(lights, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> bulbOwner = new(StringComparer.OrdinalIgnoreCase);

		foreach (LightGroupConfig group in configured)
		{
			string groupName = group.Name is { Length: > 0 } named ? named : group.Id ?? "";
			List<string> own = [];
			List<string> orphans = [];

			foreach (string lamp in group.Lights.Where(lamp => !string.IsNullOrWhiteSpace(lamp)).Select(lamp => lamp.Trim()))
			{
				if (entries.Contains(lamp))
				{
					own.Add(lights.First(entry => string.Equals(entry, lamp, StringComparison.OrdinalIgnoreCase)));
					continue;
				}

				// A Home Assistant group split around a left-out lamp: this group takes what is left of it.
				if (split.TryGetValue(lamp, out List<string>? parts))
				{
					own.AddRange(parts.Where(part => !own.Contains(part, StringComparer.OrdinalIgnoreCase)));
					continue;
				}

				if (lights.FirstOrDefault(entry => leaves[entry].Contains(lamp)) is { } through)
				{
					error = $"Light group '{groupName}' takes '{lamp}', which the room reaches through '{through}'. Put '{through}' in the group instead.";
					return false;
				}

				orphans.Add(lamp);
				_logger.LogWarning(
					"Area {Area}: light group '{Group}' names '{Lamp}', which is not one of the room's lamps. It is kept in the "
					+ "document and lit by nothing until it is back in the room.",
					name, groupName, lamp);
			}

			foreach (string bulb in own.SelectMany(entry => leaves[entry]))
				if (!bulbOwner.TryAdd(bulb, groupName) && !string.Equals(bulbOwner[bulb], groupName, StringComparison.Ordinal))
				{
					error = $"'{bulb}' is in light group '{groupName}' and in '{bulbOwner[bulb]}'. A lamp belongs to one group at most.";
					return false;
				}

			List<string> sensors = [.. group.MotionSensors.Where(sensor => !string.IsNullOrWhiteSpace(sensor)).Select(sensor => sensor.Trim())];

			groups.Add(new ResolvedLightGroup(group.Id?.Trim() ?? "", groupName, own, sensors, orphans)
			{
				MotionBatteries = BatteriesOf(sensors)
			});
		}

		HashSet<string> grouped = new(groups.SelectMany(group => group.Lights), StringComparer.OrdinalIgnoreCase);

		foreach (string entry in lights.Where(entry => !grouped.Contains(entry)))
			if (leaves[entry].FirstOrDefault(bulbOwner.ContainsKey) is { } bulb)
			{
				error = $"'{entry}' is left to the room but reaches '{bulb}', which is in light group '{bulbOwner[bulb]}'. Put '{entry}' in that group, or take '{bulb}' out of it.";
				return false;
			}

		return true;
	}

	/// <summary>Which of the area's stated light levels reach a light this room actually commands.</summary>
	// Membership is the only thing that can answer this, so the check lives here and not in the validator. A row
	// naming a light the room does not reach is left in the document and named once; the room page lists it as an
	// orphan with a way to drop it.
	private Dictionary<string, IReadOnlyList<RoomLevelOverride>> SettleLightLevels(
		string name,
		AreaConfig area,
		Dictionary<string, IReadOnlySet<string>> leaves)
	{
		Dictionary<string, IReadOnlyList<RoomLevelOverride>> stated = new(StringComparer.OrdinalIgnoreCase);

		if (area.LightLevels is not { Count: > 0 } lightLevels)
			return stated;

		HashSet<string> commanded = new(StringComparer.OrdinalIgnoreCase);
		foreach (IReadOnlySet<string> beneath in leaves.Values)
			commanded.UnionWith(beneath);

		foreach (LightLevelOverride light in lightLevels)
		{
			if (light.EntityId?.Trim() is not { Length: > 0 } entityId || light.IsEmpty)
				continue;

			if (!commanded.Contains(entityId))
			{
				_logger.LogWarning(
					"Area {Area} states levels for '{Light}', which is not one of the lights it commands — most often a "
					+ "bulb moved to another room or dropped from a group. The levels are kept in the document and reach "
					+ "nothing until it is back in the room.",
					name, entityId);
				continue;
			}

			// First wins, matching what the validator reports.
			if (!stated.TryAdd(entityId, light.Levels))
				_logger.LogWarning(
					"Area {Area} states levels for '{Light}' more than once; the first entry wins.", name, entityId);
		}

		return stated;
	}

	// A blank scene id would reach scene.turn_on, which throws on one, from inside an area's lock.
	private static string? Trimmed(string? entityId) =>
		string.IsNullOrWhiteSpace(entityId) ? null : entityId.Trim();

	// What the area's fixtures say about colour and brightness. A light with no readable
	// supported_color_modes said nothing and is not counted, so every answer stays null while a house is still
	// starting up: absence of evidence must not resolve every room to equal channels, nor take a command away
	// from one that can still take it. Read once, so a silent lamp turns every "no" into null.
	private (bool? ColorTemp, bool? AnyColour, bool? Brightness) ColourCapabilityOf(List<string> lights)
	{
		bool anyAnswered = false;
		bool anySilent = false;
		bool anyColourTemp = false;
		bool anyColourChannel = false;
		bool anyBrightness = false;

		foreach (string light in lights)
		{
			IReadOnlyList<string> modes = _ha.AttrStringList(light, SupportedColorModesAttribute);
			if (modes.Count == 0)
			{
				anySilent |= IsSilent(light);
				continue;
			}

			anyAnswered = true;

			if (modes.Contains(ColorTempMode, StringComparer.OrdinalIgnoreCase))
				anyColourTemp = true;

			// Only a fixture with somewhere to put equal channels is evidence for them. A brightness-only dimmer
			// answers this attribute and offers no colour at all, and reading it as "no colour temperature" would
			// take the kelvin away from every room holding one beside a real lamp.
			else if (ColourChannelModes.Any(mode => modes.Contains(mode, StringComparer.OrdinalIgnoreCase)))
				anyColourChannel = true;

			// Every mode other than plain on/off implies brightness control, colour temperature and every colour
			// channel mode included. A fixture cannot mix "onoff" with another mode, so one non-onoff entry is
			// enough.
			if (modes.Any(mode => !string.Equals(mode, OnOffMode, StringComparison.OrdinalIgnoreCase)))
				anyBrightness = true;
		}

		if (!anyAnswered)
			return (null, null, null);

		bool? colorTemp = anyColourTemp ? true : anyColourChannel && !anySilent ? false : null;

		return (colorTemp, YesOrUnproven(anyColourTemp || anyColourChannel), YesOrUnproven(anyBrightness));

		bool? YesOrUnproven(bool yes) => yes ? true : anySilent ? null : false;
	}

	// Re-runs discovery without the include label, because an area with no lights at all must not be told to go
	// and label them.
	private string NoLightsError(string? areaId)
	{
		if (areaId is null)
			return "No lights: the area has neither an AreaId to discover from nor an explicit Lights list.";

		if (_global.IncludeLabel is { Length: > 0 } include && DiscoverLights(areaId, respectIncludeLabel: false).Count > 0)
			return $"No lights in '{areaId}' carry the label '{include}'. Remove the include-label filter or label the lights in Home Assistant.";

		return $"No lights discovered in area '{areaId}'. Assign lights to the area in HA, or list them explicitly.";
	}

	private List<string> DiscoverLights(string? areaId) => DiscoverLights(areaId, respectIncludeLabel: true);

	// respectIncludeLabel is false only on the failure path, to tell "no lights" from "all filtered out".
	private List<string> DiscoverLights(string? areaId, bool respectIncludeLabel)
	{
		if (areaId is null)
			return [];

		List<string> candidates = _registry.EntitiesInArea(areaId)
			.Where(id => id.HasDomain(LightDomain))
			.Where(id => !IsExcluded(id))
			.Where(id => !respectIncludeLabel || IsIncluded(id))
			.Where(HasState)
			.Distinct(StringComparer.Ordinal)
			.ToList();

		return PreferGroups(areaId, WithoutDarkGroups(areaId, candidates, GroupRules.Lights), GroupRules.Lights,
			id => id.HasDomain(LightDomain));
	}

	// An unavailable HA group has no entity_id attribute; beside dark members it may be theirs and count them twice.
	private List<string> WithoutDarkGroups(string areaId, List<string> candidates, GroupRules rules)
	{
		if (!candidates.Any(id => IsSilent(id) && HasDevice(id)))
			return candidates;

		List<string> held = [.. candidates.Where(id => IsSilent(id) && !HasDevice(id) && !IsGroup(id))];

		if (held.Count > 0)
			_logger.LogInformation(
				"Area '{Area}': {Held} is unavailable and has no device, so it may be a {Kind} group whose {Members} are here "
				+ "and unavailable too. Those {Members} are used on their own until the room is next built.",
				areaId, string.Join(", ", held), rules.Noun, rules.Members, rules.Members);

		return [.. candidates.Except(held, StringComparer.Ordinal)];
	}

	private bool HasDevice(string entityId) => _registry.DeviceOf(entityId) is { Length: > 0 };

	/// <summary>What one domain's groups are called, and what keeping a group alongside its own members costs there.</summary>
	// The selection is identical across the three domains; only the wording of the harm differs.
	// OneEntityPerDevice says whether several entities of this kind on one device are the same thing.
	private sealed record GroupRules(
		string Domain,
		string Noun,
		string Members,
		string DoubleCost,
		string ReachCost,
		bool OneEntityPerDevice)
	{
		public static readonly GroupRules Lights = new(
			LightDomain,
			"light",
			"bulbs",
			"commanding both would command those bulbs twice",
			"Two areas commanding the same bulbs set each other's brightness and switch each other off.",
			OneEntityPerDevice: true);

		// The device rule is off here. For a light a device is one lamp, while for motion it is a controller, and a
		// multi-zone presence sensor exposes genuinely different detection zones on one. Collapsing those blinds
		// the room wherever the dropped entity was watching, silently.
		public static readonly GroupRules Motion = new(
			BinarySensorDomain,
			"motion",
			"sensors",
			"listening to both would fire this room's motion two or three times for every movement",
			"Movement in the other room would light this one, and hold its lights on from empty.",
			OneEntityPerDevice: false);

		// The device rule is on because the area averages its sensors, and one instrument exposed as two entities
		// would carry double weight in that mean.
		public static readonly GroupRules Illuminance = new(
			SensorDomain,
			"illuminance",
			"sensors",
			"counting both would weight one instrument twice in the area's average",
			"The room would decide whether it is dark from another room's light level.",
			OneEntityPerDevice: true);
	}

	/// <summary>Settles an area's groups against each other and against their own members, in whichever domain.</summary>
	// A group and its members are the same entities twice; the members lose and the group wins. Three shapes
	// defeat a one-level comparison. Nesting: a group of groups lists groups, so membership is followed all the
	// way down through LeavesOf. Reach: a group may hold entities another room owns, which
	// WithoutGroupsReachingIntoAnotherArea decides. Overlap: two groups can share members without either
	// containing the other, so the widest coverage wins and the narrower group is traded for the members only it
	// holds. A bulb dropped from a room is worse than a bulb commanded twice. qualifies is the domain test a
	// promoted member must still pass.
	private List<string> PreferGroups(string areaId, List<string> candidates, GroupRules rules, Func<string, bool> qualifies)
	{
		// Nearly every room is plain bulbs, with nothing for the group pass to settle. The device pass still runs:
		// duplicate channels of one fixture need no group to exist.
		List<string> settled = candidates.Any(IsGroup)
			? SettleGroups(areaId, candidates, rules, qualifies)
			: candidates;

		return rules.OneEntityPerDevice ? OneEntityPerDevice(areaId, settled, rules) : settled;
	}

	private List<string> SettleGroups(string areaId, List<string> candidates, GroupRules rules, Func<string, bool> qualifies)
	{
		Dictionary<string, IReadOnlySet<string>> coverage =
			candidates.ToDictionary(id => id, LeavesOf, StringComparer.Ordinal);

		// Widest first, so the group holding the most members claims them before a narrower rival. OrderByDescending
		// is stable, so equally wide candidates keep the registry's order.
		List<string> ordered = [.. WithoutGroupsReachingIntoAnotherArea(areaId, candidates, coverage, rules)
			.OrderByDescending(id => coverage[id].Count)];

		List<string> kept = [];
		HashSet<string> claimed = new(StringComparer.Ordinal);

		foreach (string candidate in ordered)
		{
			IReadOnlySet<string> covers = coverage[candidate];
			List<string> unclaimed = [.. covers.Where(bulb => !claimed.Contains(bulb))];

			// Nothing of its own left: a member of a group already kept, or the same bulbs under another name.
			if (unclaimed.Count == 0)
				continue;

			if (unclaimed.Count == covers.Count)
			{
				kept.Add(candidate);
				claimed.UnionWith(covers);
				continue;
			}

			// Overlapping siblings: the members only this group holds are taken individually. The domain check is
			// load-bearing, because group membership is whatever Home Assistant put in the attribute. A switch
			// promoted out of a light group reaches ILightActuator, which calls light.turn_on unconditionally, so
			// every command is a service call HA rejects. For illuminance qualifies carries the device class too.
			List<string> alone = [.. unclaimed
				.Where(qualifies)
				.Where(member => !IsExcluded(member))
				.Where(HasState)];

			_logger.LogWarning(
				"Area '{Area}': {Kind} group '{Group}' shares {Shared} of its {Members} with {Rivals} while containing neither, "
				+ "so it is not used as a group here: {Cost}. The {Alone} {AloneMembers} only it holds are used on their own "
				+ "({Ids}). Nest the groups, or stop them overlapping, to settle it properly.",
				areaId, rules.Noun, candidate, covers.Count - unclaimed.Count, rules.Members,
				RivalsOf(kept, coverage, covers), rules.DoubleCost, alone.Count, rules.Members,
				alone.Count > 0 ? string.Join(", ", alone) : "none; the rest are excluded or have no state");

			kept.AddRange(alone);
			claimed.UnionWith(covers);
		}

		if (kept.Count != candidates.Count)
			_logger.LogDebug("Area {Area}: {Total} discovered {Kind} entities settle into {Count} once their groups have had their say.",
				areaId, candidates.Count, rules.Noun, kept.Count);

		return kept;
	}

	/// <summary>Keeps one entity per piece of hardware: several entities on one Home Assistant device are one thing.</summary>
	// A device id is a registry fact where a name suffix is a guess, so where both could answer the device id is
	// believed. A group helper has no device of its own, so it is never a duplicate; it stands for the devices
	// beneath it and, having claimed them, leaves nothing for the loose entities on the same hardware. For a
	// device no group covers the order is: group, then breadth, then the entity its siblings extend with an
	// underscore, then the shortest id ordinally. The last two keep the answer independent of registry order. A
	// candidate covering several devices of which only some are claimed is kept, or the hardware nobody else
	// holds would be lost.
	private List<string> OneEntityPerDevice(string areaId, List<string> candidates, GroupRules rules)
	{
		Dictionary<string, IReadOnlySet<string>> devices =
			candidates.ToDictionary(id => id, DevicesOf, StringComparer.Ordinal);

		// Answered before the ordering below, so a healthy room's list is never reshuffled by a rule with no work.
		if (!devices.Values.SelectMany(set => set).GroupBy(device => device, StringComparer.Ordinal).Any(same => same.Count() > 1))
			return candidates;

		HashSet<string> parents = ChannelParents(devices);

		List<string> ordered = [.. candidates
			.OrderByDescending(IsGroup)
			.ThenByDescending(id => devices[id].Count)
			.ThenByDescending(parents.Contains)
			.ThenBy(id => id.Length)
			.ThenBy(id => id, StringComparer.Ordinal)];

		Dictionary<string, string> claimedBy = new(StringComparer.Ordinal);
		Dictionary<string, List<string>> foldedInto = new(StringComparer.Ordinal);
		List<string> kept = [];

		foreach (string candidate in ordered)
		{
			IReadOnlySet<string> mine = devices[candidate];

			// No device beneath it: a group of template entities, or a helper. Nothing to duplicate, nothing to
			// claim, so it is kept and stays out of this rule's way.
			if (mine.Count == 0)
			{
				kept.Add(candidate);
				continue;
			}

			if (mine.All(claimedBy.ContainsKey))
			{
				string winner = claimedBy[mine.First()];

				if (!foldedInto.TryGetValue(winner, out List<string>? folded))
					foldedInto[winner] = folded = [];

				folded.Add(candidate);
				continue;
			}

			kept.Add(candidate);

			foreach (string device in mine)
				claimedBy.TryAdd(device, candidate);
		}

		foreach ((string winner, List<string> folded) in foldedInto)
			_logger.LogWarning(
				"Area '{Area}': {Count} further {Kind} entities sit on the same Home Assistant device as '{Winner}' "
				+ "({Folded}), so they are the same hardware and only '{Kept}' is used. Several entities on one device are "
				+ "one fixture, most often a combined entity beside its own colour channels, and using them separately "
				+ "sends one piece of hardware several commands at once.",
				areaId, folded.Count, rules.Noun, winner, string.Join(", ", folded.Order(StringComparer.Ordinal)), winner);

		return kept;
	}

	// The candidates whose siblings on the same device are named as extensions of them: the combined entity of a
	// multi-channel fixture. The underscore is load-bearing, or light.stue_tak_1 counts as the parent of
	// light.stue_tak_11, a different lamp on a different device.
	private static HashSet<string> ChannelParents(Dictionary<string, IReadOnlySet<string>> devices)
	{
		HashSet<string> parents = new(StringComparer.Ordinal);

		IEnumerable<IGrouping<string, string>> byDevice = devices
			.SelectMany(entry => entry.Value.Select(device => (Device: device, Id: entry.Key)))
			.GroupBy(pair => pair.Device, pair => pair.Id, StringComparer.Ordinal);

		foreach (IGrouping<string, string> device in byDevice)
		{
			List<string> siblings = [.. device];

			foreach (string id in siblings)
				if (siblings.Any(other => other.StartsWith(id + "_", StringComparison.Ordinal)))
					parents.Add(id);
		}

		return parents;
	}

	// Every device an entity stands for: its own, or those of everything it groups. A group has no device of its
	// own, so without following the membership it would stand for and claim nothing.
	private IReadOnlySet<string> DevicesOf(string entityId)
	{
		HashSet<string> devices = new(StringComparer.Ordinal);

		foreach (string leaf in LeavesOf(entityId))
			if (_registry.DeviceOf(leaf) is { Length: > 0 } device)
				devices.Add(device);

		return devices;
	}

	/// <summary>Whether a state could be a battery reading on some device, checked before any registry lookup.</summary>
	internal static bool CouldBeBattery(EntityState? state) =>
		state?.EntityId is { } entityId
		&& (entityId.HasDomain(BinarySensorDomain) || entityId.HasDomain(SensorDomain))
		&& string.Equals(state.AttrString(DeviceClassAttribute), BatteryDeviceClass, StringComparison.OrdinalIgnoreCase);

	/// <summary>The battery entities on each sensor's own device, read from the registry as it stands now.</summary>
	// A sensor with no device, a group or a template, has no battery and is left out.
	internal List<MotionBattery> BatteriesOf(IReadOnlyList<string> sensors)
	{
		List<MotionBattery> batteries = [];

		foreach (string sensor in sensors)
		{
			if (_registry.DeviceOf(sensor) is not { Length: > 0 } device)
				continue;

			IReadOnlyList<string> onDevice = [.. _registry.EntitiesOnDevice(device).Order(StringComparer.Ordinal)];
			string? low = onDevice.FirstOrDefault(id => id.HasDomain(BinarySensorDomain) && IsBattery(id));
			string? level = onDevice.FirstOrDefault(id => id.HasDomain(SensorDomain) && IsBattery(id));

			if (low is not null || level is not null)
				batteries.Add(new MotionBattery(sensor, low, level));
		}

		return batteries;
	}

	private bool IsBattery(string entityId) =>
		string.Equals(DeviceClassOf(entityId), BatteryDeviceClass, StringComparison.OrdinalIgnoreCase);

	/// <summary>Drops the groups that reach past the area's own walls, naming the room they were reaching into.</summary>
	// Home Assistant lets a group hold entities from anywhere, and there is no way to keep the group without
	// commanding what is inside it, so the area boundary wins and the room falls back to what it owns. Assigned
	// to no area at all does not count as foreign: an entity whose group carries the area assignment is the
	// ordinary way to set a house up, and treating it as another room's would clip nearly every group. An area
	// left with nothing after the clip keeps its reaching group, and the warning is the only signal.
	private List<string> WithoutGroupsReachingIntoAnotherArea(
		string areaId,
		List<string> candidates,
		Dictionary<string, IReadOnlySet<string>> coverage,
		GroupRules rules)
	{
		IReadOnlyDictionary<string, string> elsewhere =
			AreasHolding(areaId, [.. coverage.Values.SelectMany(bulbs => bulbs)]);

		if (elsewhere.Count == 0)
			return candidates;

		List<string> kept = [];
		List<(string Group, string Areas, string Bulbs)> reaching = [];

		foreach (string candidate in candidates)
		{
			List<string> foreign = [.. coverage[candidate].Where(elsewhere.ContainsKey).Order(StringComparer.Ordinal)];

			if (foreign.Count == 0)
			{
				kept.Add(candidate);
				continue;
			}

			reaching.Add((
				candidate,
				string.Join(", ", foreign.Select(bulb => elsewhere[bulb]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)),
				string.Join(", ", foreign)));
		}

		foreach ((string group, string areas, string members) in reaching)
			if (kept.Count > 0)
				_logger.LogWarning(
					"Area '{Area}': {Kind} group '{Group}' reaches into area '{Other}' ({Ids}), so the area uses what it owns "
					+ "instead of the group. {Cost} Split the group, or move those entities, to have the area use it again.",
					areaId, rules.Noun, group, areas, members, rules.ReachCost);
			else
				_logger.LogWarning(
					"Area '{Area}': {Kind} group '{Group}' reaches into area '{Other}' ({Ids}), and the area has nothing of its "
					+ "own to fall back on, so it keeps the group and both areas share it. {Cost} Split the group, or give the "
					+ "area its own {Members}.",
					areaId, rules.Noun, group, areas, members, rules.ReachCost, rules.Members);

		return kept.Count > 0 ? kept : candidates;
	}

	// A reverse sweep, because IAreaRegistry answers what is in an area and the question is the other way round.
	// An entity this area holds itself is never foreign, whatever another area claims.
	private IReadOnlyDictionary<string, string> AreasHolding(string areaId, HashSet<string> members)
	{
		HashSet<string> own = [.. _registry.EntitiesInArea(areaId)];
		Dictionary<string, string> holders = new(StringComparer.Ordinal);

		foreach (string other in _registry.AreaIds)
		{
			if (string.Equals(other, areaId, StringComparison.Ordinal))
				continue;

			foreach (string entityId in _registry.EntitiesInArea(other))
				if (members.Contains(entityId) && !own.Contains(entityId))
					holders.TryAdd(entityId, other);
		}

		return holders;
	}

	// A plain entity stands for itself, which is what makes a group and a member comparable at all, so one
	// selection pass settles every combination without special cases. A group may contain itself, so the walk
	// visits each id once; a loop bottoms out with no leaves, and such a group stands for itself and everything
	// it reaches. Public because the cross-room audit asks it too.
	/// <summary>Every leaf entity <paramref name="entityId"/> stands for, following group membership all the way down.</summary>
	/// <returns>The leaves, never empty.</returns>
	public IReadOnlySet<string> LeavesOf(string entityId) => LeavesOf(_ha, entityId);

	/// <inheritdoc cref="LeavesOf(string)"/>
	public static IReadOnlySet<string> LeavesOf(IHaContext ha, string entityId)
	{
		ArgumentNullException.ThrowIfNull(ha);

		HashSet<string> bulbs = new(StringComparer.Ordinal);
		HashSet<string> seen = new(StringComparer.Ordinal) { entityId };
		Stack<string> pending = new();
		pending.Push(entityId);

		while (pending.Count > 0)
		{
			string current = pending.Pop();
			IReadOnlyList<string> members = ha.AttrStringList(current, GroupMembersAttribute);

			if (members.Count == 0)
			{
				bulbs.Add(current);
				continue;
			}

			foreach (string member in members)
				if (seen.Add(member))
					pending.Push(member);
		}

		return bulbs.Count > 0 ? bulbs : seen;
	}

	/// <summary>The leaves of <paramref name="entityId"/> reached without passing through a left-out entity.</summary>
	/// <returns>The leaves, empty when <paramref name="entityId"/> is itself left out.</returns>
	public static IReadOnlySet<string> KeptLeavesOf(IHaContext ha, string entityId, Func<string, bool> isLeftOut)
	{
		ArgumentNullException.ThrowIfNull(ha);
		ArgumentNullException.ThrowIfNull(isLeftOut);

		HashSet<string> bulbs = new(StringComparer.Ordinal);
		HashSet<string> seen = new(StringComparer.Ordinal) { entityId };
		Stack<string> pending = new();
		pending.Push(entityId);

		while (pending.Count > 0)
		{
			string current = pending.Pop();

			if (isLeftOut(current))
				continue;

			IReadOnlyList<string> members = ha.AttrStringList(current, GroupMembersAttribute);

			if (members.Count == 0)
			{
				bulbs.Add(current);
				continue;
			}

			foreach (string member in members)
				if (seen.Add(member))
					pending.Push(member);
		}

		return bulbs;
	}

	// The entity_id attribute and nothing else. A name is no evidence: light.kontorlys_alle is a real group of two
	// ceiling lights while light.kontor_taklys_alle carries no membership at all despite reading like one.
	private bool IsGroup(string entityId) => _ha.AttrStringList(entityId, GroupMembersAttribute).Count > 0;

	// Counts leaves, never direct members, so a group of groups reports the sensors it actually watches.
	private string Describe(string entityId) =>
		IsGroup(entityId) ? $"{entityId} (a group of {LeavesOf(entityId).Count})" : entityId;

	private static string RivalsOf(List<string> kept, Dictionary<string, IReadOnlySet<string>> coverage, IReadOnlySet<string> covers) =>
		string.Join(", ", kept.Where(id => coverage.TryGetValue(id, out IReadOnlySet<string>? theirs) && theirs.Overlaps(covers)));

	// A disabled registry row has no state. Unavailable stays, lamp or sensor: rooms are rebuilt on every reconnect,
	// so dropping one offline then leaves the room without it until the next save.
	private bool HasState(string entityId)
	{
		if (_ha.GetState(entityId) is not null)
			return true;

		_logger.LogDebug("Ignoring {EntityId}: a registry entry with no state is not a device.", entityId);
		return false;
	}

	// Every motion source the area yields, groups already preferred over their own members: a group and its
	// members are the same movement two or three times, each re-arming the vacancy timer.
	private List<string> DiscoverMotionSensors(string? areaId)
	{
		if (areaId is null)
			return [];

		List<string> candidates = [.. MotionCandidates(areaId).Where(HasState)];

		return PreferGroups(areaId, WithoutDarkGroups(areaId, candidates, GroupRules.Motion), GroupRules.Motion,
			id => id.HasDomain(BinarySensorDomain));
	}

	// Everything discovery would take as a motion source, before the state check.
	private IEnumerable<string> MotionCandidates(string areaId)
	{
		IReadOnlyList<string> inArea = _registry.EntitiesInArea(areaId);

		IEnumerable<string> byDeviceClass = inArea
			.Where(id => id.HasDomain(BinarySensorDomain))
			.Where(id => _global.EffectiveMotionDeviceClasses.Contains(DeviceClassOf(id), StringComparer.OrdinalIgnoreCase));

		// mmWave and other presence hardware routinely reports an unexpected device class, so the label is how a
		// household says "this one counts".
		IEnumerable<string> byLabel = inArea.Where(id => HasLabel(id, _global.MotionLabel));

		return byDeviceClass.Concat(byLabel)
			.Where(id => !IsExcluded(id))
			.Distinct(StringComparer.Ordinal);
	}

	/// <summary>The room's motion and light-level sensors that read <c>unavailable</c> or <c>unknown</c> now:
	/// the explicit ones, or else the ones discovery would take but for that reading.</summary>
	// The engine keeps them and reads them as no motion and no light value, so nothing it publishes says one is
	// silent. Lights is always empty.
	public AreaDiscovery DiscoverSilentSensors(AreaConfig area)
	{
		ArgumentNullException.ThrowIfNull(area);

		bool discover = area.AreaId is { Length: > 0 } areaId && !IsExcludedArea(areaId);

		List<string> motion = area.NoMotionSensors == true ? []
			: area.MotionSensors is { Count: > 0 } explicitMotion
			? [.. explicitMotion.Where(IsSilent)]
			: discover ? WithoutExcluded([.. MotionCandidates(area.AreaId!).Where(IsSilent)], area) : [];

		List<string> lux = area.NoLuxSensor == true ? []
			: area.LuxSensor is { Length: > 0 } explicitLux
			? [.. new[] { explicitLux }.Where(IsSilent)]
			: discover ? WithoutExcluded([.. LuxCandidates(area.AreaId!).Where(IsSilent)], area) : [];

		return new AreaDiscovery([], motion, lux);
	}

	private bool IsSilent(string entityId) =>
		_ha.GetState(entityId) is { } state
		&& (string.Equals(state.State, UnavailableState, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(state.State, UnknownState, StringComparison.OrdinalIgnoreCase));

	// Two passes settle false plurality before anything counts the candidates: a group beats the sensors inside
	// it, and the device rule keeps one entity per instrument. What survives both is genuinely several
	// instruments, which is what the area averages.
	private List<string> DiscoverLuxSensors(string? areaId)
	{
		if (areaId is null)
			return [];

		List<string> candidates = [.. LuxCandidates(areaId).Where(HasState)];

		return PreferGroups(areaId, WithoutDarkGroups(areaId, candidates, GroupRules.Illuminance), GroupRules.Illuminance,
			IsIlluminance);
	}

	private IEnumerable<string> LuxCandidates(string areaId) =>
		_registry.EntitiesInArea(areaId)
			.Where(IsIlluminance)
			.Where(id => !IsExcluded(id))
			.Distinct(StringComparer.Ordinal);

	private bool IsIlluminance(string entityId) =>
		entityId.HasDomain(SensorDomain)
		&& string.Equals(DeviceClassOf(entityId), _global.IlluminanceDeviceClass, StringComparison.OrdinalIgnoreCase);

	/// <summary>The illuminance sensors the area will read, all of them, for the gate to average.</summary>
	// The per-room exclude is applied here so a household can take one sensor out of the mean by id: a fridge's
	// own probe is answered by naming it, and the whole room keeps its average.
	private List<string> DiscoverLuxSensorsFor(string? areaId, AreaConfig area)
	{
		if (areaId is null)
			return [];

		List<string> candidates = WithoutLeftOut(
			areaId, DiscoverLuxSensors(areaId), area.ExcludeEntities, GroupRules.Illuminance, IsIlluminance);

		if (candidates.Count > 1)
			_logger.LogInformation(
				"Area '{Area}' has {Count} illuminance sensors ({Candidates}) and none of them contains the others, so it "
				+ "reads the average of whichever are still reporting. Set LuxSensor on the area to use exactly one, or "
				+ "ExcludeEntities to drop one from the average.",
				areaId, candidates.Count, string.Join(", ", candidates));

		return candidates;
	}

	// The per-room twin of the exclude label, by id. Discovered lists only: an explicit Lights or MotionSensors
	// list is the owner overruling discovery, and no rule re-filters it.
	private static List<string> WithoutExcluded(List<string> discovered, AreaConfig area)
	{
		if (area.ExcludeEntities is not { Count: > 0 } excluded)
			return discovered;

		HashSet<string> drop = new(excluded, StringComparer.Ordinal);
		return [.. discovered.Where(id => !drop.Contains(id))];
	}

	// A group reaching a left-out entity (ExcludeEntities, or the exclude label at any depth) becomes its clean
	// sub-groups and loose members, which keeps a motion group's any-member and a mean group's weighting.
	// split records what each replaced group became, for the room's light groups.
	private List<string> WithoutLeftOut(
		string? areaId,
		List<string> discovered,
		IReadOnlyList<string>? leftOut,
		GroupRules rules,
		Func<string, bool> qualifies,
		Dictionary<string, List<string>>? split = null)
	{
		if (areaId is null || discovered.Count == 0)
			return discovered;

		HashSet<string> drop = new(
			(leftOut ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()), StringComparer.Ordinal);
		List<string> kept = [];

		foreach (string entry in discovered)
		{
			List<string> parts = [];
			Split(entry, drop, qualifies, parts, new HashSet<string>(StringComparer.Ordinal), promoted: false);

			if (split is not null && (parts is not [{ } same] || !string.Equals(same, entry, StringComparison.Ordinal)))
				split[entry] = parts;

			kept.AddRange(parts.Where(part => !kept.Contains(part, StringComparer.Ordinal)));
		}

		// An unavailable group lists no members and cannot be split; a left-out entity outside the area may be in it.
		// The room keeps it if it is all there is. A labelled entity elsewhere is unknown here, so no hold-back.
		HashSet<string> own = new(_registry.EntitiesInArea(areaId), StringComparer.Ordinal);

		if (!drop.Any(id => id.HasDomain(rules.Domain) && !own.Contains(id)))
			return kept;

		List<string> unreadable = [.. kept.Where(id => IsSilent(id) && !IsGroup(id) && !HasDevice(id))];

		if (unreadable.Count == 0 || unreadable.Count == kept.Count)
			return kept;

		_logger.LogInformation(
			"Area '{Area}': {Held} is unavailable and lists no members, so it may hold one of the {Members} the room "
			+ "leaves out. It is not used until the room is next built.",
			areaId, string.Join(", ", unreadable), rules.Members);

		// A light group naming a split group takes its parts, and a held-back part is no lamp of the room.
		if (split is not null)
			foreach (List<string> parts in split.Values)
				parts.RemoveAll(part => unreadable.Contains(part, StringComparer.Ordinal));

		return [.. kept.Except(unreadable, StringComparer.Ordinal)];
	}

	// seen guards a group that contains itself. A promoted member passes the same tests as one taken out of an
	// overlapping group.
	private void Split(
		string entity, HashSet<string> drop, Func<string, bool> qualifies, List<string> parts, HashSet<string> seen, bool promoted)
	{
		if (IsLeftOut(entity, drop) || !seen.Add(entity))
			return;

		if (promoted && (!qualifies(entity) || !HasState(entity)))
			return;

		if (!ReachesLeftOut(entity, drop))
		{
			parts.Add(entity);
			return;
		}

		foreach (string member in _ha.AttrStringList(entity, GroupMembersAttribute))
			Split(member, drop, qualifies, parts, seen, promoted: true);
	}

	private bool IsLeftOut(string entityId, HashSet<string> drop) => drop.Contains(entityId) || IsExcluded(entityId);

	// Sub-groups count as well as leaves: a labelled sub-group takes its whole membership out.
	private bool ReachesLeftOut(string entityId, HashSet<string> drop)
	{
		HashSet<string> seen = new(StringComparer.Ordinal) { entityId };
		Stack<string> pending = new();
		pending.Push(entityId);

		while (pending.Count > 0)
		{
			string current = pending.Pop();

			if (IsLeftOut(current, drop))
				return true;

			foreach (string member in _ha.AttrStringList(current, GroupMembersAttribute))
				if (seen.Add(member))
					pending.Push(member);
		}

		return false;
	}

	private string? DeviceClassOf(string entityId) => _ha.AttrString(entityId, DeviceClassAttribute);

	private bool IsExcluded(string entityId) => HasLabel(entityId, _global.ExcludeLabel);

	/// <summary>Whether the area's own registration carries the exclude label, which reads as the area not existing.</summary>
	public bool IsExcludedArea(string? areaId) =>
		areaId is { Length: > 0 }
		&& LabelMatch.Carries(_registry.LabelsOfArea(areaId), _global.ExcludeLabel);

	// No label configured means everything passes. Checked after the exclusion, never instead of it, so a light
	// carrying both labels stays out.
	private bool IsIncluded(string entityId) =>
		_global.IncludeLabel is not { Length: > 0 } include || HasLabel(entityId, include);

	private bool HasLabel(string entityId, string label) =>
		LabelMatch.Carries(_registry.LabelsOf(entityId), label);

	/// <summary>What to call <paramref name="label"/> in a sentence a person reads: its name, not its id.</summary>
	private string LabelText(string label) => LabelMatch.DisplayName(_registry.KnownLabels, label);
}
