using AdaptiveLighting.Configuration;

namespace Adaptive.Settings;

/// <summary>The save-time normaliser: issues missing ids, drops deprecated and empty fields once they are provably redundant.</summary>
/// <remarks>Runs on write only, before validation. The load path must never rewrite a hand-edited file.</remarks>
public static class ConfigNormalizer
{
	/// <summary>Mutates and returns <paramref name="config"/> in place; the drops are the intended change.</summary>
	public static AdaptiveLightingConfig Normalize(AdaptiveLightingConfig config)
	{
		ArgumentNullException.ThrowIfNull(config);

		GlobalConfig global = config.Global;

		// An id in use was issued, so a hand-written one raises its counter. A row with no id gets one, or its key is empty.
		ReadableId.RaiseCounters(global.IdCounters, config.Periods, config.Areas);

		foreach (TimePeriodConfig period in config.Periods.Where(period => string.IsNullOrWhiteSpace(period.Id)))
			period.Id = ReadableId.NextPeriod(global.IdCounters, config.Periods);

		foreach (AreaConfig area in config.Areas.Where(area => string.IsNullOrWhiteSpace(area.AreaId) && string.IsNullOrWhiteSpace(area.Id)))
			area.Id = ReadableId.NextRoom(global.IdCounters, config.Areas);

		ReadableId.MintGroups(global.IdCounters, config.Areas);

		// Null when empty, so a room that never had a group acquires no Groups: key.
		foreach (AreaConfig area in config.Areas.Where(area => area.Groups is { Count: 0 }))
			area.Groups = null;

		// Written out as Lux, so a file passes through here on its first save and never says Either again.
		if (config.Defaults.Darkness is DarknessSource.Either)
			config.Defaults.Darkness = DarknessSource.Lux;

		foreach (AreaConfig retiring in config.Areas.Where(area => area.Darkness is DarknessSource.Either))
			retiring.Darkness = DarknessSource.Lux;

		// Drop pure-default option rows, except the designated Normal row and any row a period's SetsModeId names.
		// Dropping a named row would leave that SetsModeId pointing at nothing, which the validator rejects: a save
		// that unmakes itself.
		if (global.HouseMode is { } mode)
		{
			HouseModeOptionConfig? normal = mode.NormalOption;
			HashSet<string> referenced = config.Periods
				.Where(period => period.SetsModeId is { Length: > 0 })
				.Select(period => period.SetsModeId!.Trim())
				.ToHashSet(StringComparer.OrdinalIgnoreCase);

			mode.Options.RemoveAll(option =>
				!ReferenceEquals(option, normal)
				&& IsPureDefault(option)
				&& !referenced.Contains(option.Key));
		}

		// Trimmed but never dropped for being unreadable: the validator warns about a typo, and silently deleting
		// the line the operator is halfway through typing would hide it.
		for (int i = 0; i < global.EmbedFrom.Count; i++)
			global.EmbedFrom[i] = global.EmbedFrom[i]?.Trim() ?? string.Empty;

		global.EmbedFrom.RemoveAll(string.IsNullOrEmpty);

		// Drop an empty HouseMode so a never-adopted document acquires no HouseMode: block.
		if (global.HouseMode is { } houseMode
			&& string.IsNullOrWhiteSpace(houseMode.Entity)
			&& houseMode.Options.Count == 0)
			global.HouseMode = null;

		// Two steps, so a block that held only cleared rows can then be recognised as empty and dropped too.
		if (global.PeriodSelect is { } periodSelect)
		{
			periodSelect.Options.RemoveAll(option => option.IsEmpty);

			// Authority is not consulted: it means nothing without an entity, so a block carrying only a non-default
			// Authority is still a block saying nothing.
			if (string.IsNullOrWhiteSpace(periodSelect.Entity) && periodSelect.Options.Count == 0)
				global.PeriodSelect = null;
		}

		// Nothing reads the room list while StartsOnMotion is off, so it is dropped instead of rotting into a list of
		// rooms renamed years ago. ColorControl and HouseMode.Authority need nothing: their zero values are the old
		// behaviour, and OmitNull leaves a document that never set them untouched.
		foreach (TimePeriodConfig period in config.Periods)
		{
			if (!period.StartsOnMotion)
			{
				period.StartsOnMotionAreas = null;
				continue;
			}

			List<string> named =
			[
				.. (period.StartsOnMotionAreas ?? [])
					.Where(areaId => !string.IsNullOrWhiteSpace(areaId))
					.Select(areaId => areaId.Trim())
					.Distinct(StringComparer.Ordinal)
			];

			// Null and not an empty list. Both read as any room, and only null is omitted by the serialiser, so an
			// empty one would put the key back into every period of every document.
			period.StartsOnMotionAreas = named.Count > 0 ? named : null;
		}

		// Levels is null-coalesced where Areas, Periods and HouseMode.Options are dereferenced bare: those are structural
		// and the deserialiser repairs them, while AreaSetupService.Apply can hand Levels through as null.
		foreach (AreaConfig area in config.Areas)
		{
			area.Levels ??= [];
			area.Levels.RemoveAll(level => level.IsEmpty);

			foreach (RoomLevelOverride level in area.Levels)
				if (level.Brightness is { } brightness)
					level.BrightnessPct = RawBrightness.ToPercent(brightness);

			NormalizeLightLevels(area);
		}

		foreach (TimePeriodConfig period in config.Periods)
			period.BrightnessPct = RawBrightness.ToPercent(period.Brightness);

		NormalizeLamps(config);

		return config;
	}

	// Null when empty, so a document that never set a minimum acquires no Lamps: key.
	private static void NormalizeLamps(AdaptiveLightingConfig config)
	{
		if (config.Lamps is not { } lamps)
			return;

		Dictionary<string, LampConfig> kept = new(StringComparer.OrdinalIgnoreCase);

		foreach ((string entityId, LampConfig? lamp) in lamps)
			if (entityId?.Trim() is { Length: > 0 } trimmed && lamp?.MinimumPct is not null)
				kept[trimmed] = lamp;

		config.Lamps = kept.Count > 0 ? kept : null;
	}

	/// <summary>Drops empty rows, then lights with nothing left, then the list itself once it holds nothing.</summary>
	// Null and not an empty list: both read as "no light states anything", and only null is omitted by the
	// serialiser, so an empty one would put the key into every room of every document.
	private static void NormalizeLightLevels(AreaConfig area)
	{
		if (area.LightLevels is not { } lights)
			return;

		foreach (LightLevelOverride light in lights)
		{
			light.Levels ??= [];
			light.Levels.RemoveAll(level => level.IsEmpty);

			foreach (RoomLevelOverride level in light.Levels)
				if (level.Brightness is { } brightness)
					level.BrightnessPct = RawBrightness.ToPercent(brightness);

			light.EntityId = light.EntityId?.Trim() ?? "";
		}

		lights.RemoveAll(light => light.Levels.Count == 0);

		area.LightLevels = lights.Count > 0 ? lights : null;
	}

	/// <summary>A row that carries nothing but its value: Normal kind, no scene, no clamp, no reset trigger, no activation list.</summary>
	private static bool IsPureDefault(HouseModeOptionConfig option) =>
		option.Kind == ModeKind.Normal
		&& string.IsNullOrWhiteSpace(option.Scene)
		&& string.IsNullOrWhiteSpace(option.ClampPeriodId)
		&& option.ActivateWhileOn.Count == 0
		&& option.ActivateAfterNoMotionMinutes is null
		&& !option.HasResetTrigger;
}
