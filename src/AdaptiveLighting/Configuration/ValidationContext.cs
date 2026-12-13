namespace Adaptive.Settings;

/// <summary>What the validator is told about the world outside the document.</summary>
/// <remarks>
///     A <c>null</c> collection means Home Assistant could not be asked, and the checks that need it are skipped.
///     It never means "nothing exists"; a set that is genuinely empty is an empty collection.
/// </remarks>
public sealed record ValidationContext
{
	/// <summary>Nothing known: every referential check is skipped, and no default switch or retired key applies.</summary>
	public static ValidationContext None { get; } = new();

	public IReadOnlyCollection<string>? KnownEntityIds { get; init; }

	public IReadOnlyCollection<string>? KnownAreaIds { get; init; }

	/// <summary>The house-mode select's live options.</summary>
	// Kept apart from LivePeriodSelectOptions: crossing two different helpers would report renames that never happened.
	public IReadOnlyCollection<string>? LiveSelectOptions { get; init; }

	/// <summary>The ids of labels at least one entity carries.</summary>
	public IReadOnlyCollection<string>? LabelsInUse { get; init; }

	public IReadOnlyCollection<string>? LivePeriodSelectOptions { get; init; }

	/// <summary>Every label id the house has, carried or not.</summary>
	public IReadOnlyCollection<string>? KnownLabelIds { get; init; }

	/// <summary>The app's built-in enable switch, the kill switch when the document names none.</summary>
	public string? DefaultKillSwitchEntity { get; init; }

	/// <summary>One sentence per retired setting the document on disk still carries, from <see cref="DocumentReadResult.RetiredKeys"/>.</summary>
	public IReadOnlyList<string> RetiredKeys { get; init; } = [];

	/// <summary>The bulbs beneath a light entity, following Home Assistant light groups to the bottom.</summary>
	public Func<string, IReadOnlySet<string>>? LeavesOf { get; init; }

	/// <summary>The bulbs beneath a light entity that a discovered room keeps, given the room's ExcludeEntities.</summary>
	// The walk ends at an id in the set or one carrying the exclude label, at any depth, as discovery splits it.
	public Func<string, IReadOnlySet<string>, IReadOnlySet<string>>? KeptLeavesOf { get; init; }
}
