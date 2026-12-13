namespace Adaptive.Settings;

/// <summary>The light groups inside rooms: ids, and that every lamp answers to one group's sensors.</summary>
internal static class LightGroupRules
{
	internal static void Validate(
		AdaptiveLightingConfig config,
		Func<string, IReadOnlySet<string>>? leavesOf,
		Func<string, IReadOnlySet<string>, IReadOnlySet<string>>? keptLeavesOf,
		ValidationResult result)
	{
		IEnumerable<IGrouping<string, string>> sharedIds = ReadableId.GroupIds(config.Areas)
			.Select(id => id?.Trim() ?? "")
			.Where(id => id.Length > 0)
			.GroupBy(id => id, StringComparer.OrdinalIgnoreCase)
			.Where(same => same.Count() > 1);

		foreach (IGrouping<string, string> shared in sharedIds)
			result.AddError($"Two light groups share the id '{shared.Key}'. Ids are issued once and never edited; give one of them back its own.");

		ReadableId.ValidateCounter(
			"light group", ReadableId.GroupPrefix, config.Global.IdCounters.Groups, ReadableId.GroupIds(config.Areas), result);

		foreach (AreaConfig area in config.Areas)
			ValidateRoom(area, BulbsOf(area, leavesOf, keptLeavesOf), result);
	}

	// A discovered room splits left-out bulbs out of its groups; an explicit Lights list keeps raw membership.
	private static Func<string, IReadOnlySet<string>>? BulbsOf(
		AreaConfig area,
		Func<string, IReadOnlySet<string>>? leavesOf,
		Func<string, IReadOnlySet<string>, IReadOnlySet<string>>? keptLeavesOf)
	{
		if (area.Lights is { Count: > 0 } || keptLeavesOf is null)
			return leavesOf;

		HashSet<string> leftOut = new(
			(area.ExcludeEntities ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()), StringComparer.Ordinal);
		return light => keptLeavesOf(light, leftOut);
	}

	private static void ValidateRoom(AreaConfig area, Func<string, IReadOnlySet<string>>? leavesOf, ValidationResult result)
	{
		// Each bulb, followed through Home Assistant light groups where known, and the group that claimed it first.
		Dictionary<string, LightGroupConfig> claimedBy = new(StringComparer.OrdinalIgnoreCase);

		foreach (LightGroupConfig group in area.Groups ?? [])
		{
			string name = $"[{area.DisplayName}] light group '{group.Name ?? group.Id}'";

			if (string.IsNullOrWhiteSpace(group.Id))
				result.AddError($"{name} has no id. Save it from the browser to have one issued.");

			if (!group.Lights.Any(light => !string.IsNullOrWhiteSpace(light)))
				result.AddError($"{name} has no lamps. Add one, or delete the group.");

			if (!group.MotionSensors.Any(sensor => !string.IsNullOrWhiteSpace(sensor)))
				result.AddError($"{name} has no motion sensor, so nothing would ever light it. Add one, or delete the group.");

			foreach (string light in group.Lights.Where(light => !string.IsNullOrWhiteSpace(light)).Select(light => light.Trim()))
				foreach (string bulb in leavesOf?.Invoke(light) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { light })
				{
					if (claimedBy.TryAdd(bulb, group) || ReferenceEquals(claimedBy[bulb], group))
						continue;

					result.AddError(
						$"{name} takes '{bulb}', which another light group in the room already has. A lamp belongs to one group at most.");
				}
		}
	}
}
