using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.Extensions.DependencyInjection;

using NetDaemon.Client;
using NetDaemon.Client.HomeAssistant.Model;

namespace AdaptiveLighting.Web.Services;

/// <summary>Home Assistant's recorder, asked for what some entities reported since an instant.</summary>
public interface IRecorderHistory
{
	/// <summary>The compressed <c>history/history_during_period</c> result, or <c>null</c> without a connection.</summary>
	Task<JsonElement?> ReadAsync(IReadOnlyCollection<string> entityIds, DateTimeOffset since, CancellationToken cancel);
}

/// <summary>The recorder over the app's own NetDaemon connection.</summary>
internal sealed class NetDaemonRecorderHistory(IServiceProvider services) : IRecorderHistory
{
	public async Task<JsonElement?> ReadAsync(IReadOnlyCollection<string> entityIds, DateTimeOffset since, CancellationToken cancel)
	{
		// Resolved per call: the runner replaces its connection on every reconnect.
		if (services.GetService<IHomeAssistantRunner>()?.CurrentConnection is not { } connection)
			return null;

		return await connection.SendCommandAndReturnResponseRawAsync(new HistoryCommand(since, [.. entityIds]), cancel).ConfigureAwait(false);
	}

	// Attributes are needed for brightness, and attribute-only changes are not significant to the recorder.
	private sealed record HistoryCommand : CommandMessage
	{
		public HistoryCommand(DateTimeOffset since, IReadOnlyList<string> entityIds)
		{
			Type = "history/history_during_period";
			StartTime = since.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
			EntityIds = entityIds;
		}

		[JsonPropertyName("start_time")]
		public string StartTime { get; }

		[JsonPropertyName("entity_ids")]
		public IReadOnlyList<string> EntityIds { get; }

		[JsonPropertyName("minimal_response")]
		public bool MinimalResponse => false;

		[JsonPropertyName("no_attributes")]
		public bool NoAttributes => false;

		[JsonPropertyName("significant_changes_only")]
		public bool SignificantChangesOnly => false;
	}
}
