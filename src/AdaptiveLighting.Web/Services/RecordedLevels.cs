using System.Text.Json;

using AdaptiveLighting.Configuration;

namespace AdaptiveLighting.Web.Services;

/// <summary>One lamp's report: its brightness in percent, 0 when off, <c>null</c> when unavailable or unknown.</summary>
public readonly record struct LampSample(DateTimeOffset At, double? BrightnessPct, int? ColorTempKelvin);

/// <summary>What the house's lamps reported over the last day, read from the recorder for every open dashboard at once.</summary>
// At most once per RefreshEvery, and only the stretch since the last answer once the day has been read.
public sealed class RecordedLevels : IDisposable
{
	public static readonly TimeSpan Span = TimeSpan.FromHours(24);

	public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(5);

	private readonly IRecorderHistory _recorder;
	private readonly ILogger _logger;
	private readonly Func<DateTimeOffset> _clock;
	private readonly SemaphoreSlim _one = new(1, 1);
	private readonly Dictionary<string, List<LampSample>> _samples = new(StringComparer.OrdinalIgnoreCase);
	private readonly CancellationTokenSource _stopping = new();

	private DateTimeOffset? _askedAt;
	private DateTimeOffset? _coveredFrom;

	public RecordedLevels(IRecorderHistory recorder, ILogger<RecordedLevels> logger)
		: this(recorder, logger, () => DateTimeOffset.UtcNow)
	{
	}

	public RecordedLevels(IRecorderHistory recorder, ILogger logger, Func<DateTimeOffset> clock)
	{
		_recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
		_clock = clock ?? throw new ArgumentNullException(nameof(clock));
	}

	/// <summary>Each lamp's reports in time order; a lamp the recorder has nothing for is absent.</summary>
	public async Task<IReadOnlyDictionary<string, IReadOnlyList<LampSample>>> ReadAsync(IReadOnlyCollection<string> lamps, CancellationToken cancel)
	{
		ArgumentNullException.ThrowIfNull(lamps);

		await _one.WaitAsync(cancel).ConfigureAwait(false);
		try
		{
			DateTimeOffset now = _clock();
			if (lamps.Count > 0 && (_askedAt is null || now - _askedAt >= RefreshEvery))
				await AskAsync(lamps, now).ConfigureAwait(false);

			Dictionary<string, IReadOnlyList<LampSample>> read = new(StringComparer.OrdinalIgnoreCase);

			foreach (string lamp in lamps)
				if (_samples.TryGetValue(lamp, out List<LampSample>? samples) && samples.Count > 0)
					read[lamp] = [.. samples];

			return read;
		}
		finally
		{
			_one.Release();
		}
	}

	// Cancelled, not disposed: a read in flight still asks for its token.
	public void Dispose() => _stopping.Cancel();

	// Shared by every page, so it runs on this singleton's token: a page closing must not cancel the others' read.
	private async Task AskAsync(IReadOnlyCollection<string> lamps, DateTimeOffset now)
	{
		// A lamp not asked for before needs the whole day, and then every lamp is asked from the day's start in one call.
		bool whole = _coveredFrom is null || lamps.Any(lamp => !_samples.ContainsKey(lamp));
		DateTimeOffset since = whole ? now - Span : _coveredFrom!.Value;

		JsonElement? answer;
		try
		{
			answer = await _recorder.ReadAsync(lamps, since, _stopping.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// Unanswered, so not stamped: the next caller asks again.
			return;
		}
		catch (Exception error)
		{
			_askedAt = now;
			_logger.LogWarning(error, "The recorder could not be read for the room graphs; trying again in {Minutes} minutes.", RefreshEvery.TotalMinutes);
			return;
		}

		_askedAt = now;

		if (answer is not { ValueKind: JsonValueKind.Object } rows)
			return;

		// A lamp left out of this ask is not covered to now; dropping it makes its return a whole-day read.
		if (whole)
			_samples.Clear();
		else
			foreach (string left in _samples.Keys.Where(lamp => !lamps.Contains(lamp, StringComparer.OrdinalIgnoreCase)).ToList())
				_samples.Remove(left);

		foreach (string lamp in lamps)
			if (!_samples.ContainsKey(lamp))
				_samples[lamp] = [];

		foreach (JsonProperty entity in rows.EnumerateObject())
		{
			if (!_samples.TryGetValue(entity.Name, out List<LampSample>? samples))
				continue;

			foreach (LampSample sample in Parse(entity.Value))
				if (samples.Count == 0 || sample.At > samples[^1].At)
					samples.Add(sample);
		}

		_coveredFrom = now;
		Trim(now - Span);
	}

	// The last report before the cut stays: it is what the lamp showed when the day began.
	private void Trim(DateTimeOffset cut)
	{
		foreach (List<LampSample> samples in _samples.Values)
		{
			int before = samples.FindLastIndex(sample => sample.At <= cut);
			if (before > 0)
				samples.RemoveRange(0, before);
		}
	}

	/// <summary>One entity's rows in the compressed history format: <c>s</c> state, <c>a</c> attributes, <c>lu</c> seconds since 1970.</summary>
	internal static IEnumerable<LampSample> Parse(JsonElement rows)
	{
		if (rows.ValueKind is not JsonValueKind.Array)
			yield break;

		foreach (JsonElement row in rows.EnumerateArray())
		{
			if ((Seconds(row, "lu") ?? Seconds(row, "lc")) is not { } seconds)
				continue;

			DateTimeOffset at = DateTimeOffset.UnixEpoch.AddSeconds(seconds);
			string? state = row.TryGetProperty("s", out JsonElement s) ? s.GetString() : null;

			if (state == "off")
			{
				yield return new LampSample(at, 0, null);
				continue;
			}

			if (state != "on")
			{
				yield return new LampSample(at, null, null);
				continue;
			}

			JsonElement attributes = row.TryGetProperty("a", out JsonElement a) ? a : default;

			// A switch-only lamp reports no brightness, and on is all of it.
			double brightness = Number(attributes, "brightness") is { } raw ? RawBrightness.ToPercent((int)Math.Round(raw)) : 100;
			int? kelvin = Number(attributes, "color_temp_kelvin") is { } k ? (int)Math.Round(k) : null;

			yield return new LampSample(at, brightness, kelvin);
		}
	}

	private static double? Seconds(JsonElement row, string name) =>
		row.TryGetProperty(name, out JsonElement value) && value.ValueKind is JsonValueKind.Number ? value.GetDouble() : null;

	private static double? Number(JsonElement attributes, string name) =>
		attributes.ValueKind is JsonValueKind.Object
		&& attributes.TryGetProperty(name, out JsonElement value)
		&& value.ValueKind is JsonValueKind.Number
			? value.GetDouble()
			: null;
}
