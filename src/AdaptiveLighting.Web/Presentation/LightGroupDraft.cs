namespace AdaptiveLighting.Web.Presentation;

/// <summary>A light group being created or edited on the room page, kept out of the document until it is saved.</summary>
public sealed class LightGroupDraft
{
	public LightGroupDraft(int? index, string? name, IEnumerable<string> lights, IEnumerable<string> motionSensors)
	{
		ArgumentNullException.ThrowIfNull(lights);
		ArgumentNullException.ThrowIfNull(motionSensors);

		Index = index;
		Name = name ?? "";
		Lights = [.. lights];
		MotionSensors = [.. motionSensors];
	}

	/// <summary>Where the group sits in the room's list, or <c>null</c> for a new one.</summary>
	public int? Index { get; }

	public string Name { get; set; }

	public List<string> Lights { get; }

	public List<string> MotionSensors { get; }

	/// <summary>Named, with a lamp and a sensor: the least the validator accepts.</summary>
	public bool IsComplete => Name.Trim().Length > 0 && Lights.Count > 0 && MotionSensors.Count > 0;

	public static LightGroupDraft Of(IReadOnlyList<LightGroupConfig> groups, int index)
	{
		ArgumentNullException.ThrowIfNull(groups);

		LightGroupConfig group = groups[index];

		return new LightGroupDraft(index, group.Name, group.Lights, group.MotionSensors);
	}

	public static void Toggle(List<string> list, string entityId, bool on)
	{
		ArgumentNullException.ThrowIfNull(list);

		list.RemoveAll(entry => string.Equals(entry, entityId, StringComparison.OrdinalIgnoreCase));

		if (on)
			list.Add(entityId);
	}

	/// <summary>The room's groups with this one written in. An edited group keeps its id; a new one has none until the save issues it.</summary>
	public List<LightGroupConfig> AppliedTo(IReadOnlyList<LightGroupConfig>? groups)
	{
		List<LightGroupConfig> result = [.. groups ?? []];
		LightGroupConfig written = new()
		{
			Name = Name.Trim(),
			Lights = [.. Lights],
			MotionSensors = [.. MotionSensors]
		};

		if (Index is int index && index < result.Count)
		{
			written.Id = result[index].Id;
			result[index] = written;
		}
		else
		{
			result.Add(written);
		}

		return result;
	}
}
