using AdaptiveLighting.Engine;

namespace AdaptiveLighting.Web.Presentation;

/// <summary>The house mode in force, what set it, since when, and whether nothing will move it off.</summary>
public sealed record HouseModeStatus(string Mode, string SetBy, string? Since, bool Stuck)
{
	/// <summary>The line for this house, or <c>null</c> when no mode is readable. <c>now</c> is local, to drop the date from a time today.</summary>
	public static HouseModeStatus? Of(
		HouseModeConfig? houseMode,
		IReadOnlyList<TimePeriodConfig> periods,
		string? selectValue,
		DateTimeOffset? selectChanged,
		ForcedMode? forced,
		string? forcingName,
		DateTimeOffset? forcingChanged,
		SelectWrite? lastWrite,
		DateTimeOffset now)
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
			&& !CanMoveOff(option, houseMode, periods);

		return new HouseModeStatus(mode, setBy, SinceText(since, now), stuck);
	}

	/// <summary>Whether a reset, a period or a forcing entity can move the house off <paramref name="option"/>.</summary>
	// The quiet-house switch acts only from Normal, so it never moves a house off another mode.
	internal static bool CanMoveOff(HouseModeOptionConfig option, HouseModeConfig houseMode, IReadOnlyList<TimePeriodConfig> periods)
	{
		bool resets = houseMode.NormalOption is not null
			&& (HouseModeSettings.ResetPeriodOf(option) is not null || HouseModeSettings.ResetsOnMovement(option));

		bool period = periods.Any(candidate =>
			candidate.SetsModeId is { Length: > 0 } sets
			&& houseMode.OptionValueFor(sets) is { Length: > 0 } target
			&& !target.SameName(option.Value));

		bool forcing = houseMode.Options.Any(candidate => HouseModeSettings.ForcingEntitiesOf(candidate).Any(id => !string.IsNullOrWhiteSpace(id)));

		return resets || period || forcing;
	}

	private static string? SinceText(DateTimeOffset? changed, DateTimeOffset now)
	{
		if (changed is not { } at)
			return null;

		DateTimeOffset local = at.ToOffset(now.Offset);

		return local.Date == now.Date
			? $"since {local.ToString("HH:mm", CultureInfo.InvariantCulture)}"
			: $"since {local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}";
	}
}
