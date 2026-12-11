using System.Collections.Concurrent;

namespace Adaptive.Engine;

/// <summary>One option this engine wrote to a select, and when.</summary>
public sealed record SelectWrite(string Option, DateTimeOffset At);

/// <summary>The last option the engine wrote to each select, so a page can tell its own change from a person's.</summary>
// Process memory only: a restart forgets it, and the change then reads as made in Home Assistant.
public static class SelectWrites
{
	private static readonly ConcurrentDictionary<string, SelectWrite> Last = new(StringComparer.OrdinalIgnoreCase);

	public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

	internal static void Record(string entityId, string option, DateTimeOffset at) =>
		Last[entityId] = new SelectWrite(option, at);

	public static SelectWrite? LastTo(string? entityId) =>
		entityId is { Length: > 0 } && Last.TryGetValue(entityId.Trim(), out SelectWrite? write) ? write : null;

	/// <summary>Whether a select reading <paramref name="option"/> since <paramref name="changed"/> was put there by <paramref name="write"/>.</summary>
	public static bool Explains(SelectWrite? write, string? option, DateTimeOffset? changed) =>
		write is not null
		&& option is { Length: > 0 }
		&& string.Equals(write.Option.Trim(), option.Trim(), StringComparison.OrdinalIgnoreCase)
		&& changed is { } at
		&& at >= write.At - Window
		&& at <= write.At + Window;
}
