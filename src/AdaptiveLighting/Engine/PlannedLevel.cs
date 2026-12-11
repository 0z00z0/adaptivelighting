using AdaptiveLighting.Configuration;

namespace AdaptiveLighting.Engine;

/// <summary>The level a room would take from <see cref="At"/> if somebody is there: the mean over its lamps, an off lamp counting 0.</summary>
public sealed record PlannedLevel(DateTimeOffset At, double BrightnessPct, int? ColorTempKelvin);

/// <summary>A running room's bulbs, groups included, and one step per period start ahead; no steps where a dropdown picks the period.</summary>
public sealed record RoomPlan(IReadOnlyList<string> Lamps, IReadOnlyList<PlannedLevel>? Ahead);

/// <summary>The house state a period start leaves behind.</summary>
internal static class HouseAhead
{
	// Mirrors PeriodTracker.OnPeriodEntered: the period's own mode first, else the active option's reset.
	public static HouseState After(HouseState house, TimePeriodConfig period, HouseModeConfig? modes)
	{
		if (modes is null || modes.HomeAssistantDecides || house.Forced is { Source: ModeForceSource.WhileEntityOn })
			return house;

		string? written = period.SetsModeId is { Length: > 0 } sets ? modes.OptionValueFor(sets)
			: modes.OptionFor(house.ModeValue) is { Kind: not ModeKind.Normal, ResetOnPeriodStartId: { Length: > 0 } reset }
				&& reset.SameName(period.Key) ? modes.NormalOption?.Value
			: null;

		if (written is not { Length: > 0 })
			return house;

		HouseModeOptionConfig? option = modes.OptionFor(written);

		return house with
		{
			ActiveKind = option?.Kind ?? ModeKind.Normal,
			ModeValue = written,
			ActiveModeName = option?.Value,
			Forced = null
		};
	}
}
