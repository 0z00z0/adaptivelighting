using AdaptiveLighting.Engine;

namespace AdaptiveLighting.Web.Presentation;

/// <summary>The house mode in force, what set it, since when, and whether nothing will move it off.</summary>
public sealed record HouseModeStatus(string Mode, string SetBy, string? Since, bool Stuck)
{
	/// <summary>The line for this house, or <c>null</c> when no mode is readable. Times read in <c>zone</c>, the local zone by default.</summary>
	public static HouseModeStatus? Of(
		HouseModeConfig? houseMode,
		IReadOnlyList<TimePeriodConfig> periods,
		string? selectValue,
		DateTimeOffset? selectChanged,
		ForcedMode? forced,
		string? forcingName,
		DateTimeOffset? forcingChanged,
		SelectWrite? lastWrite,
		DateTimeOffset now,
		TimeZoneInfo? zone = null)
	{
		ArgumentNullException.ThrowIfNull(periods);

		if (houseMode is null)
			return null;

		bool engineDecides = !houseMode.HomeAssistantDecides;

		// Under Home Assistant's authority the engine forces nothing, whatever an old snapshot still says.
		ForcedMode? held = engineDecides ? forced : null;
		string? mode = held?.OptionValue is { Length: > 0 } heldValue ? heldValue : selectValue?.Trim();

		if (mode is not { Length: > 0 })
			return null;

		(string setBy, DateTimeOffset? since) = held switch
		{
			{ Source: ModeForceSource.WhileEntityOn } => ($"held by {forcingName ?? held.EntityId}", forcingChanged),
			{ Source: ModeForceSource.NoMotionTimeout } => ("set by adaptive lighting after no movement", selectChanged),
			_ when engineDecides && SelectWrites.Explains(lastWrite, mode, selectChanged) => ("set by adaptive lighting", selectChanged),
			_ => ("set in Home Assistant", selectChanged)
		};

		HouseModeOptionConfig? option = houseMode.OptionFor(mode);
		bool stuck = engineDecides
			&& option is { Kind: not ModeKind.Normal }
			&& !CanMoveOff(option, houseMode, periods, held);

		return new HouseModeStatus(mode, setBy, SinceText(since, now, zone ?? TimeZoneInfo.Local), stuck);
	}

	/// <summary>Whether a reset, a period or the switch holding it can move the house off <paramref name="option"/>.</summary>
	// The quiet-house switch acts only from Normal, so it never moves a house off another mode.
	// A forcing switch never writes the select, so it ends only the mode it holds.
	internal static bool CanMoveOff(HouseModeOptionConfig option, HouseModeConfig houseMode, IReadOnlyList<TimePeriodConfig> periods, ForcedMode? held)
	{
		bool resets = houseMode.NormalOption is not null
			&& (HouseModeSettings.ResetPeriodOf(option) is not null || HouseModeSettings.ResetsOnMovement(option));

		bool period = periods.Any(candidate =>
			candidate.SetsModeId is { Length: > 0 } sets
			&& houseMode.OptionValueFor(sets) is { Length: > 0 } target
			&& !target.SameName(option.Value));

		bool forcing = held is { Source: ModeForceSource.WhileEntityOn };

		return resets || period || forcing;
	}

	// The instant's own offset in the zone: one changed before a clock change keeps that day's hour.
	private static string? SinceText(DateTimeOffset? changed, DateTimeOffset now, TimeZoneInfo zone)
	{
		if (changed is not { } at)
			return null;

		DateTimeOffset local = TimeZoneInfo.ConvertTime(at, zone);

		return local.Date == TimeZoneInfo.ConvertTime(now, zone).Date
			? $"since {local.ToString("HH:mm", CultureInfo.CurrentCulture)}"
			: $"since {local.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture)}";
	}
}
