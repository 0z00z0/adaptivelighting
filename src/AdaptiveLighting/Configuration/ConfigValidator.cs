using AdaptiveLighting.Configuration;

namespace Adaptive.Settings;

/// <summary>
///     Checks an <see cref="AdaptiveLightingConfig"/> before the engine is built. Pure: what Home Assistant knows is
///     passed in, never read, so the whole validator is unit-testable without fakes. Nothing is written to the document.
/// </summary>
/// <remarks>
///     Document-level problems stop the engine. Referential problems are one area's business: an entity renamed in HA
///     costs that area, not the house. The rules live one section per class beside this file; this is the entry
///     point and the order they run in.
/// </remarks>
public static class ConfigValidator
{
	/// <summary>Validates <paramref name="config"/> against <paramref name="context"/>, or against nothing known when it is <c>null</c>.</summary>
	public static ValidationResult Validate(AdaptiveLightingConfig config, ValidationContext? context = null)
	{
		ArgumentNullException.ThrowIfNull(config);

		ValidationContext known = context ?? ValidationContext.None;
		ValidationResult result = new();

		GlobalSettingsRules.Validate(config.Global, known, result);
		GlobalSettingsRules.ValidateLabelsAreIds(config.Global, known.KnownLabelIds, result);
		PeriodRules.Validate(config.Periods, config.Global.IdCounters, result);
		PeriodRules.ValidateStartsOnMotion(config, result);
		HouseModeSectionRules.Validate(config, known.KnownEntityIds, known.LiveSelectOptions, result);
		PeriodSelectRules.Validate(config, known.KnownEntityIds, known.LivePeriodSelectOptions, result);
		AreaRules.ValidateSettings("Defaults", config.Defaults, result);
		AreaRules.Validate(config, known.KnownEntityIds, known.KnownAreaIds, result);
		LightGroupRules.Validate(config, known.LeavesOf, known.KeptLeavesOf, result);
		GlobalSettingsRules.ValidateOutdoorLuxOptIn(config, result);
		GlobalSettingsRules.ValidateLuxBrightnessSource(config, result);
		GlobalSettingsRules.ValidateRetiredKeys(known.RetiredKeys, result);
		ValidateLamps(config, result);

		return result;
	}

	private static void ValidateLamps(AdaptiveLightingConfig config, ValidationResult result)
	{
		if (config.Lamps is not { } lamps)
			return;

		foreach ((string entityId, LampConfig? lamp) in lamps)
			if (lamp?.MinimumPct is { } minimum && minimum is < 1 or > 100)
				result.AddError($"[Lamps.{entityId}] MinimumPct must be between 1 and 100 (is {minimum}).");
	}
}
