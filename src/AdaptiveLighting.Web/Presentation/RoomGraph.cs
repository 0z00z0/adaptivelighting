using AdaptiveLighting.Engine;
using AdaptiveLighting.Web.Services;

namespace AdaptiveLighting.Web.Presentation;

/// <summary>A stretch of the colour band under a room's line, in percent of the graph's width.</summary>
public sealed record GraphBand(double LeftPct, double WidthPct, int Kelvin, bool IsAhead);

/// <summary>A clock mark across a room's graph, in percent of its width.</summary>
public sealed record GraphMark(double LeftPct, string Label);

/// <summary>A room's day as its tile draws it: what the lamps reported, and what the schedule holds next.</summary>
/// <remarks>Coordinates are in a 100 × <see cref="Height"/> box; a design scales the box and never the numbers.</remarks>
public sealed record RoomGraph(
	IReadOnlyList<string> Past,
	string? Planned,
	double NowPct,
	int Lowest,
	int Highest,
	IReadOnlyList<GraphMark> Marks,
	IReadOnlyList<GraphBand> Band)
{
	public const double Height = 40;

	/// <summary>What the (i) beside the Rooms heading says, in both designs.</summary>
	public const string Help =
		"Solid: the brightness the lamps reported over the last day. Dashed: the level planned for the next 6 hours, "
		+ "the one the room would use if somebody is there. The band underneath is the colour temperature. "
		+ "The upright line is now.";

	public static readonly TimeSpan Ahead = TimeSpan.FromHours(6);

	private const double Pad = 3;

	/// <summary>The graph for one room, or <c>null</c> where it has no lamps or the recorder holds nothing for them.</summary>
	public static RoomGraph? Build(
		IReadOnlyList<string> lamps,
		IReadOnlyDictionary<string, IReadOnlyList<LampSample>> recorded,
		IReadOnlyList<PlannedLevel>? planned,
		DateTimeOffset now,
		TimeZoneInfo? zone = null)
	{
		DateTimeOffset from = now - RecordedLevels.Span;
		DateTimeOffset to = now + Ahead;

		List<(DateTimeOffset At, double? Pct, int? Kelvin)> past = RoomLine(lamps, recorded, from, now);
		if (!past.Any(point => point.Pct is not null))
			return null;

		List<PlannedLevel> ahead = [.. (planned ?? []).Where(step => step.At < to)];

		List<double> values = [.. past.Where(point => point.Pct is not null).Select(point => point.Pct!.Value), .. ahead.Select(step => step.BrightnessPct)];
		double low = values.Min();
		double high = values.Max();

		double X(DateTimeOffset at) => Math.Clamp((at - from) / (to - from) * 100, 0, 100);
		double Y(double pct) => high - low < 0.5
			? Height / 2
			: Height - Pad - ((pct - low) / (high - low) * (Height - (2 * Pad)));

		List<string> paths = [];
		List<GraphBand> band = [];
		System.Text.StringBuilder path = new();

		for (int index = 0; index < past.Count; index++)
		{
			(DateTimeOffset at, double? pct, int? kelvin) = past[index];
			DateTimeOffset until = index + 1 < past.Count ? past[index + 1].At : now;

			if (pct is not { } value)
			{
				Flush();
				continue;
			}

			path.Append(path.Length == 0 ? "M" : " L").Append(Num(X(at))).Append(' ').Append(Num(Y(value)))
				.Append(" L").Append(Num(X(until))).Append(' ').Append(Num(Y(value)));

			if (value > 0 && kelvin is { } k)
				Extend(band, new GraphBand(X(at), X(until) - X(at), k, false));
		}

		Flush();

		System.Text.StringBuilder plan = new();
		for (int index = 0; index < ahead.Count; index++)
		{
			PlannedLevel step = ahead[index];
			DateTimeOffset start = step.At < now ? now : step.At;
			DateTimeOffset until = index + 1 < ahead.Count ? ahead[index + 1].At : to;

			plan.Append(plan.Length == 0 ? "M" : " L").Append(Num(X(start))).Append(' ').Append(Num(Y(step.BrightnessPct)))
				.Append(" L").Append(Num(X(until))).Append(' ').Append(Num(Y(step.BrightnessPct)));

			if (step.BrightnessPct > 0 && step.ColorTempKelvin is { } k)
				Extend(band, new GraphBand(X(start), X(until) - X(start), k, true));
		}

		return new RoomGraph(
			paths,
			plan.Length > 0 ? plan.ToString() : null,
			X(now),
			(int)Math.Round(low, MidpointRounding.AwayFromZero),
			(int)Math.Round(high, MidpointRounding.AwayFromZero),
			MarksAcross(from, to, zone ?? TimeZoneInfo.Local, X),
			band);

		void Flush()
		{
			if (path.Length > 0)
				paths.Add(path.ToString());

			path.Clear();
		}
	}

	/// <summary>The room's level at each instant any lamp reported: the mean over lamps that answer, a gap where none does.</summary>
	private static List<(DateTimeOffset At, double? Pct, int? Kelvin)> RoomLine(
		IReadOnlyList<string> lamps,
		IReadOnlyDictionary<string, IReadOnlyList<LampSample>> recorded,
		DateTimeOffset from,
		DateTimeOffset now)
	{
		List<IReadOnlyList<LampSample>> series = [.. lamps.Select(lamp => recorded.GetValueOrDefault(lamp)).OfType<IReadOnlyList<LampSample>>()];
		List<DateTimeOffset> instants = [.. series.SelectMany(samples => samples.Select(sample => sample.At < from ? from : sample.At))
			.Where(at => at <= now).Distinct().Order()];

		List<(DateTimeOffset, double?, int?)> line = new(instants.Count);
		int[] cursor = new int[series.Count];

		foreach (DateTimeOffset at in instants)
		{
			List<LampSample> standing = [];

			for (int lamp = 0; lamp < series.Count; lamp++)
			{
				IReadOnlyList<LampSample> samples = series[lamp];
				while (cursor[lamp] < samples.Count && samples[cursor[lamp]].At <= at)
					cursor[lamp]++;

				if (cursor[lamp] > 0 && samples[cursor[lamp] - 1] is { BrightnessPct: not null } sample)
					standing.Add(sample);
			}

			List<int> kelvin = [.. standing.Where(sample => sample.BrightnessPct > 0 && sample.ColorTempKelvin is not null)
				.Select(sample => sample.ColorTempKelvin!.Value)];

			line.Add((
				at,
				standing.Count > 0 ? standing.Average(sample => sample.BrightnessPct!.Value) : null,
				kelvin.Count > 0 ? (int)Math.Round(kelvin.Average()) : null));
		}

		return line;
	}

	private static List<GraphMark> MarksAcross(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone, Func<DateTimeOffset, double> x)
	{
		List<GraphMark> marks = [];
		DateTime local = TimeZoneInfo.ConvertTime(from, zone).Date;

		for (DateTime mark = local; mark <= TimeZoneInfo.ConvertTime(to, zone).DateTime; mark = mark.AddHours(12))
		{
			DateTimeOffset at = new(mark, zone.GetUtcOffset(mark));
			if (at > from && at < to)
				marks.Add(new GraphMark(x(at), mark.Hour == 0 ? "00:00" : "12:00"));
		}

		return marks;
	}

	// One stretch per warmth, or every report draws a seam across the band.
	private static void Extend(List<GraphBand> band, GraphBand next)
	{
		if (band.Count > 0 && band[^1] is { } last && last.Kelvin == next.Kelvin && last.IsAhead == next.IsAhead
			&& Math.Abs(last.LeftPct + last.WidthPct - next.LeftPct) < 0.01)
			band[^1] = last with { WidthPct = last.WidthPct + next.WidthPct };
		else
			band.Add(next);
	}

	private static string Num(double value) => InvariantNumber.Format(value, 2);
}
