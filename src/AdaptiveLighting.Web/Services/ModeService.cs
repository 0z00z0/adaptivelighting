using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Hosting;
using AdaptiveLighting.Web.Services;

using Microsoft.Extensions.Logging.Abstractions;

using NetDaemon.HassModel.Entities;

namespace Adaptive.Engine;

/// <summary>What a mode would do to the lights right now, so a card can say what it means before anyone selects it.</summary>
public sealed record ModePreview(
	string? ActivePeriodName,
	bool IsOffPreview,
	string EffectSummary);

/// <summary>One live option of the house-mode select, with the single kind and reset summary the config gave it.</summary>
public sealed record HouseModeOptionView(
	string Value,
	ModeKind Kind,
	bool IsCurrent,
	string? Scene,
	string? ClampPeriod,
	string? ResetSummary,
	ModePreview Preview);

/// <summary>The derived house state the modes produce: the same <c>ActiveKind</c> the engine's <see cref="Engine.ModeMonitor"/> reads.</summary>
public sealed record HouseDerivedState(ModeKind ActiveKind, bool IsAvailable);

/// <summary>The house-mode select as the Modes page shows it: its options, current value, and Normal-fallback note.</summary>
public sealed record HouseModeView(
	string Entity,
	string? CurrentValue,
	IReadOnlyList<HouseModeOptionView> Options,
	bool NoNormalOption,
	string? NormalFallbackValue,
	bool IsAvailable);

/// <summary>One watched person, for the dashboard's who's-home panel.</summary>
public sealed record PersonView(string EntityId, string Name, bool IsHome, bool IsAvailable);

/// <summary>One room as the dashboard reads it: how to recognise its live reports, and how many lights it drives.</summary>
/// <remarks>
///     A projection over a cached document shared by every read on the page. Handing a page a mutable room invites
///     an edit outside the save pipeline, which is the only write path. Reports are matched back by <c>Key</c>
///     (<see cref="AreaConfig.Key"/>), which survives a rename mid-session where a name does not.
/// </remarks>
public sealed record RoomView(string? AreaId, string Name, bool IsEnabled, int LightCount, string Key);

/// <summary>Reads the house's modes and people, and sets the house mode, for the pages.</summary>
/// <remarks>
///     The one Home Assistant write is <see cref="SelectHouseMode"/>, whose entity comes only from
///     <see cref="AdaptiveLightingConfig"/>, which keeps this from becoming a general service-call proxy.
/// </remarks>
public sealed class ModeService
{
	// Both match Engine.PresenceMonitor; drift shows different people from the ones whose presence drives Home
	// and Away.
	private const string PersonDomain = "person";
	private const string HomeState = "home";

	private readonly IHaContext _ha;
	private readonly AdaptiveLightingConfig _seedConfig;
	private readonly HaCatalog _catalog;
	private readonly LightingEngineHost _engine;
	private readonly ILogger<ModeService> _logger;
	private readonly DocumentCache _documents;

	/// <summary>Whether Home Assistant's state cache answered the last time <see cref="GetHouseMode"/> asked.</summary>
	/// <remarks>
	///     NetDaemon connects asynchronously and its state cache throws until that finishes, while Kestrel serves
	///     from the moment the process is up, so this is a condition to render and never an error to throw on.
	/// </remarks>
	public bool IsHomeAssistantReady { get; private set; } = true;

	/// <summary>Creates the service with a document cache of its own.</summary>
	public ModeService(IHaContext ha, IAppConfig<AdaptiveLightingConfig> config, HaCatalog catalog, LightingEngineHost engine, ILogger<ModeService> logger)
		: this(ha, config, catalog, engine, new DocumentCache(engine, NullLogger<DocumentCache>.Instance), logger)
	{
	}

	/// <summary>Creates the service over the circuit's shared document cache.</summary>
	public ModeService(IHaContext ha, IAppConfig<AdaptiveLightingConfig> config, HaCatalog catalog, LightingEngineHost engine, DocumentCache documents, ILogger<ModeService> logger)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(engine);

		_ha = ha ?? throw new ArgumentNullException(nameof(ha));
		_seedConfig = config.Value;
		_catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
		_engine = engine;
		_documents = documents ?? throw new ArgumentNullException(nameof(documents));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
	}

	/// <summary>The live configuration document, re-read whenever it changes on disk.</summary>
	/// <remarks>
	///     Reads the store, never <c>IAppConfig</c>, which is frozen at process start and would hide anything
	///     configured since. The seed stands in only until a file has parsed.
	/// </remarks>
	private AdaptiveLightingConfig Config => _documents.Read() ?? _seedConfig;

	/// <summary>The master switch as the document holds it.</summary>
	public bool AdaptiveLightingOn => Config.Global.Enabled;

	/// <summary>The house-mode select's live options and current value, or <c>null</c> when none is configured.</summary>
	/// <remarks>The options are the live ones unioned with the configured, so a disconnected HA cannot blank a known one.</remarks>
	public HouseModeView? GetHouseMode()
	{
		// Before the return, or a stale false never clears in a house without a select. Nothing else resets it.
		IsHomeAssistantReady = true;

		HouseModeConfig? houseMode = Config.Global.HouseMode;
		if (houseMode?.Entity is not { Length: > 0 } entity)
			return null;

		EntityState? state = TryGetState(entity);
		var current = state.AsUsableState();

		var values = _catalog.SelectOptionsOf(entity)
			.Concat(houseMode.Options.Select(option => option.Value))
			.Where(value => !string.IsNullOrWhiteSpace(value))
			.Select(value => value.Trim())
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();

		// One instant and one set of sun times, read once, so every card on the page describes the same "now".
		(TimeOnly? sunrise, TimeOnly? sunset) = _catalog.SunTimesToday();
		var sun = new SunTimes(sunrise, sunset);
		DateTimeOffset now = DateTimeOffset.Now;

		// Identical for every non-Away option, so one calculator serves the whole page.
		LightTarget? sharedTarget = Schedule
			.CalculatorFor(Config.Periods, Config.Global, sun, PeriodSelectValue(), HeldBack())
			.GetTarget(now);

		var options = values
			.Select(value =>
			{
				HouseModeOptionConfig? option = houseMode.OptionFor(value);
				ModeKind kind = option?.Kind ?? ModeKind.Normal;

				var scene = kind is ModeKind.Away or ModeKind.Guest ? Blank(option?.Scene) : null;
				var clamp = kind == ModeKind.Sleep
					? HouseModeConfig.SleepClampPeriodFor(option ?? new HouseModeOptionConfig { Value = value }, Config.Periods)?.Name
					: null;
				var resetSummary = kind == ModeKind.Normal ? null : ResetSummary(option, houseMode, Config.Periods);

				return new HouseModeOptionView(
					value,
					kind,
					current is not null && string.Equals(value, current, StringComparison.OrdinalIgnoreCase),
					scene,
					clamp,
					resetSummary,
					BuildPreview(Config, kind, kind == ModeKind.Away ? null : sharedTarget));
			})
			.ToList();

		// No Normal option means no reset target at all; the engine no-ops instead of falling back to a tagged one.
		// Sourced from NormalOption so the banner, the cards and the engine agree.
		var noNormal = values.Count > 0 && houseMode.NormalOption is null;

		return new HouseModeView(
			entity,
			current,
			options,
			noNormal,
			houseMode.NormalOption?.Value,
			IsAvailable: state is not null);
	}

	private const string StaysUntilSwitchedBack = "stays until you switch the house back yourself";

	private static string ResetSummary(
		HouseModeOptionConfig? option,
		HouseModeConfig houseMode,
		IReadOnlyList<TimePeriodConfig> periods)
	{
		// Asked off the trigger fields, so an early return builds no sentence it throws away. This runs per option
		// on a page that ticks once a second.
		string? periodId = Blank(option?.ResetOnPeriodStartId);
		var onPresence = option?.ResetOnPresence == true;

		if (periodId is null && !onPresence)
			return StaysUntilSwitchedBack;

		// ModeAuthority.Dormant counts these same triggers as stood down, so describing them as live would have the
		// card and the dormant-rules notice contradict each other on one page.
		if (houseMode.HomeAssistantDecides)
			return $"{StaysUntilSwitchedBack} — its automatic reset rules are paused while Home Assistant decides the mode";

		var parts = new List<string>(2);

		if (periodId is not null)
		{
			string named = periods.ByKey(periodId)?.Name ?? periodId;

			parts.Add($"when '{named}' starts");
		}

		if (onPresence)
		{
			var where = option!.ResetPresenceSensors.Count > 0
				? $"{option.ResetPresenceSensors.Count} chosen {(option.ResetPresenceSensors.Count == 1 ? "sensor" : "sensors")}"
				: "any room's motion";
			parts.Add($"on presence ({where}, after {option.ResetPresenceGraceMinutes} min)");
		}

		// With no Normal option the engine has nothing to reset to and the trigger will not fire.
		return houseMode.NormalOption?.Value is { Length: > 0 } normal
			? $"switches back to {normal} {string.Join("; ", parts)}"
			: $"would switch back {string.Join("; ", parts)}, but no option is marked Normal — fix this under Configuration → House modes";
	}

	private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

	/// <summary>The derived house state the live hero shows.</summary>
	/// <remarks>
	///     Only downgrades <see cref="IsHomeAssistantReady"/>, never resets it, so calling it after
	///     <see cref="GetHouseMode"/> cannot mask a disconnection that found.
	/// </remarks>
	public HouseDerivedState GetHouseState()
	{
		HouseModeConfig? houseMode = Config.Global.HouseMode;

		HouseModeOptionConfig? currentOption = null;
		if (houseMode?.Entity is { Length: > 0 } entity)
			currentOption = houseMode.OptionFor(TryGetState(entity).AsUsableState());

		return new HouseDerivedState(currentOption?.Kind ?? ModeKind.Normal, IsHomeAssistantReady);
	}

	/// <summary>The people the engine watches for Home/Away: the configured persons when non-empty, otherwise the whole <c>person</c> domain.</summary>
	/// <remarks>Mirrors <see cref="Engine.PresenceMonitor"/>. Only downgrades readiness, never resets it.</remarks>
	public IReadOnlyList<PersonView> GetPeople()
	{
		IReadOnlyList<string> entityIds;

		if (Config.Global.Persons.Count > 0)
		{
			entityIds = Config.Global.Persons;
		}
		else
		{
			try
			{
				entityIds = _ha.EntityIdsInDomain(PersonDomain);
			}
			catch (InvalidOperationException)
			{
				// The registry is not up yet. An empty list renders the panel's "no people to watch" state.
				IsHomeAssistantReady = false;
				return [];
			}
		}

		List<PersonView> people = new(entityIds.Count);

		foreach (string entityId in entityIds)
		{
			EntityState? state = TryGetState(entityId);
			people.Add(new PersonView(
				entityId,
				_catalog.FriendlyNameOrId(entityId),
				state.StateIs(HomeState),
				state is not null));
		}

		return people;
	}

	/// <summary>The rooms the document names, in document order, so a room a disconnected Home Assistant never reported still counts.</summary>
	public IReadOnlyList<RoomView> GetRooms()
	{
		AdaptiveLightingConfig config = Config;

		return
		[
			.. config.Areas.Select(area => new RoomView(
				area.AreaId,
				AreaNaming.DisplayName(area, _catalog.AreaRegistry),
				AreaView.IsEnabled(area, config.Defaults),
				LightCountOf(area, config.Global),
				area.Key))
		];
	}

	/// <summary>How many lights a room drives; a pinned list replaces discovery for that room entirely.</summary>
	private int LightCountOf(AreaConfig area, GlobalConfig global) =>
		area.Lights is { Count: > 0 } pinned ? pinned.Count : _catalog.LightCountIn(area.AreaId, global);

	/// <summary>What a mode would drive right now: the active period, its target, and what it does to the areas.</summary>
	/// <remarks>
	///     Pure with respect to time and Home Assistant: the instant and the sun times are arguments, and the
	///     period maths is the engine's own <see cref="CircadianCalculator"/>. The counts honour each area's
	///     overrides and only enabled areas, matching the engine's <c>IsEngineAllowed</c> gate. A <c>null</c>
	///     <c>periodHold</c> places every period on its clock start.
	/// </remarks>
	public static ModePreview ComputePreview(
		AdaptiveLightingConfig config,
		ModeKind kind,
		DateTimeOffset now,
		SunTimes sun,
		string? periodSelectValue = null,
		Func<string, DateOnly, PeriodHold>? periodHold = null)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(sun);

		// Away beats everything: the areas pause and sweep, so there is no period colour to resolve.
		if (kind == ModeKind.Away)
			return BuildPreview(config, kind, null);

		return BuildPreview(
			config,
			kind,
			Schedule.CalculatorFor(config.Periods, config.Global, sun, periodSelectValue, periodHold).GetTarget(now));
	}

	/// <summary>What the period select reads right now, or <c>null</c> when this house's own schedule decides.</summary>
	/// <remarks>
	///     <c>null</c> under <see cref="PeriodAuthority.AdaptiveLighting"/>, never the select's value: there the
	///     engine writes that select as a mirror of what its schedule resolved, so reading it back as an input
	///     lets a stale mirror decide what the page shows.
	/// </remarks>
	private string? PeriodSelectValue() =>
		Schedule.HomeAssistantDecides(Config.Global)
			? _catalog.CurrentStateOf(Config.Global.PeriodSelect!.EntityId)
			: null;

	private Func<string, DateOnly, PeriodHold>? HeldBack() => Schedule.PeriodHoldRule(_engine);

	/// <summary>Split from <see cref="ComputePreview"/> so the card loop resolves one target and reuses it across every non-Away option.</summary>
	private static ModePreview BuildPreview(AdaptiveLightingConfig config, ModeKind kind, LightTarget? target)
	{
		if (kind == ModeKind.Away)
			return new ModePreview(null, IsOffPreview: true, AwayEffect(config));

		var effect = kind switch
		{
			ModeKind.Sleep => SleepEffect(config),
			ModeKind.Guest => GuestEffect(config),
			_ => NormalEffect(target?.PeriodName)
		};

		return new ModePreview(target?.PeriodName, IsOffPreview: false, effect);
	}

	private static string GuestEffect(AdaptiveLightingConfig config)
	{
		var count = EnabledAreaSettings(config).Count();
		return count == 0
			? "guests over — normal lighting, once rooms are configured"
			: "guests over — normal lighting";
	}

	/// <summary>The leaving sweep, counted over enabled areas honouring each area's <c>SkipAwaySweep</c> override.</summary>
	private static string AwayEffect(AdaptiveLightingConfig config)
	{
		var settings = EnabledAreaSettings(config).ToList();
		if (settings.Count == 0)
			return "turns everything off — no rooms configured yet";

		var kept = settings.Count(area => area.SkipAwaySweep);
		var swept = settings.Count - kept;

		return kept == 0
			? $"turns all {settings.Count} rooms off"
			: $"turns {swept} of {settings.Count} rooms off, keeps {kept} on";
	}

	/// <summary>The sleep clamp, counted over enabled areas honouring <c>RespectSleepMode</c> / <c>SleepBlocksAutoOn</c>.</summary>
	private static string SleepEffect(AdaptiveLightingConfig config)
	{
		var settings = EnabledAreaSettings(config).ToList();
		if (settings.Count == 0)
			return "night levels — no rooms configured yet";

		var clamped = settings.Count(area => area.RespectSleepMode);
		var blocked = settings.Count(area => area.SleepBlocksAutoOn);

		var clause = clamped == 1 ? "night levels in 1 room" : $"night levels in {clamped} rooms";
		return blocked == 0 ? clause : $"{clause}, {blocked} never turn on by themselves";
	}

	private static string NormalEffect(string? activePeriodName) =>
		activePeriodName is { Length: > 0 } name
			? $"everyday lighting — the \"{name}\" period right now"
			: "everyday lighting";

	private static IEnumerable<AreaSettings> EnabledAreaSettings(AdaptiveLightingConfig config) =>
		config.Areas
			.Select(area => area.Effective(config.Defaults))
			.Where(settings => settings.Enabled);

	/// <summary>Sets the house mode, re-resolving the entity from config and checking the option against the select's live options.</summary>
	/// <returns><c>true</c> when the call was dispatched; <c>false</c> when refused or HA is not connected.</returns>
	public bool SelectHouseMode(string option)
	{
		ArgumentNullException.ThrowIfNull(option);

		if (Config.Global.HouseMode?.Entity is not { Length: > 0 } entity)
		{
			_logger.LogWarning("Refused to set the house mode: no HouseMode.Entity is configured.");
			return false;
		}

		if (!string.Equals(entity.Domain(), "input_select", StringComparison.Ordinal))
		{
			_logger.LogWarning("Refused to set the house mode: {Entity} is not an input_select.", entity);
			return false;
		}

		if (!_catalog.SelectOptionsOf(entity).Any(live => live.SameName(option)))
		{
			_logger.LogWarning("Refused to set the house mode to '{Option}': it is not one of {Entity}'s live options.", option, entity);
			return false;
		}

		try
		{
			_ha.CallService("input_select", "select_option", ServiceTarget.FromEntity(entity), new { option = option.Trim() });
			_logger.LogInformation("Set the house mode {Entity} to {Option} from the lighting web UI.", entity, option);
			return true;
		}
		catch (InvalidOperationException exception)
		{
			_logger.LogWarning(exception, "Could not set the house mode {Entity}: no connection to Home Assistant.", entity);
			return false;
		}
	}

	// IHaContext.GetState throws until NetDaemon's initial connection completes, which is no state, not a fault.
	private EntityState? TryGetState(string entityId)
	{
		try
		{
			return _ha.GetState(entityId);
		}
		catch (InvalidOperationException)
		{
			IsHomeAssistantReady = false;
			return null;
		}
	}
}
