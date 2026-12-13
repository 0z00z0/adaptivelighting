namespace Adaptive.Settings;

/// <summary>One setting a house-mode option can carry.</summary>
public enum ModeSetting
{
	Scene,
	SleepPeriod,
	ActivateWhileOn,
	NoMovementSwitch,
	PeriodReset,
	MovementReset
}

/// <summary>How movement ends a mode: never, on any room's motion sensor, or on sensors named for it.</summary>
public enum MovementReset
{
	Never,
	AnySensor,
	SpecificSensors
}

/// <summary>Which settings each kind of house mode uses, the only ones the editor shows and the engine reads.</summary>
// A value a kind does not use stays stored, so switching back restores it, and never runs. The editor clears them on Normal.
public static class HouseModeSettings
{
	public static bool Uses(ModeKind kind, ModeSetting setting) => kind switch
	{
		ModeKind.Normal => setting is ModeSetting.Scene,
		ModeKind.Sleep => true,
		_ => setting is not ModeSetting.SleepPeriod
	};

	/// <summary>The period whose start ends this option, or <c>null</c> when its kind has none.</summary>
	public static string? ResetPeriodOf(HouseModeOptionConfig? option) =>
		option is not null && Uses(option.Kind, ModeSetting.PeriodReset) && option.ResetOnPeriodStartId is { Length: > 0 } period
			? period
			: null;

	public static bool ResetsOnMovement(HouseModeOptionConfig? option) =>
		option is not null && Uses(option.Kind, ModeSetting.MovementReset) && option.ResetOnPresence;

	/// <summary>The quiet time after which the house switches to this option, or <c>null</c> when its kind has none.</summary>
	public static int? NoMovementMinutesOf(HouseModeOptionConfig? option) =>
		option is not null && Uses(option.Kind, ModeSetting.NoMovementSwitch) && option.ActivateAfterNoMotionMinutes is > 0 and int minutes
			? minutes
			: null;

	public static IReadOnlyList<string> ForcingEntitiesOf(HouseModeOptionConfig? option) =>
		option is not null && Uses(option.Kind, ModeSetting.ActivateWhileOn) ? option.ActivateWhileOn : [];

	public static MovementReset MovementResetOf(HouseModeOptionConfig option)
	{
		ArgumentNullException.ThrowIfNull(option);

		if (!option.ResetOnPresence)
			return MovementReset.Never;

		return option.ResetPresenceSensors.Any(sensor => !string.IsNullOrWhiteSpace(sensor))
			? MovementReset.SpecificSensors
			: MovementReset.AnySensor;
	}

	/// <summary>Writes the choice onto the stored fields; never and any sensor clear the list.</summary>
	// Specific with nothing picked yet stores as any sensor, which is what the engine does with an empty list.
	public static void SetMovementReset(HouseModeOptionConfig option, MovementReset choice)
	{
		ArgumentNullException.ThrowIfNull(option);

		option.ResetOnPresence = choice is not MovementReset.Never;

		if (choice is not MovementReset.SpecificSensors)
			option.ResetPresenceSensors = [];
	}
}
