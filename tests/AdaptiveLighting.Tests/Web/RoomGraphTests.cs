using System.Globalization;
using System.Text.Json;

using AdaptiveLighting.Engine;
using AdaptiveLighting.Web.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AdaptiveLighting.Tests.Web;

/// <summary>The day graph on a room tile, from the recorder's rows to what is drawn.</summary>
[TestClass]
public sealed class RoomGraphTests
{
	private const string Lamp = "light.rom";

	private static readonly DateTimeOffset Now = new(2026, 1, 15, 20, 0, 0, TimeSpan.Zero);

	private static double Seconds(DateTimeOffset at) => (at - DateTimeOffset.UnixEpoch).TotalSeconds;

	private static string Row(string state, DateTimeOffset at, int? brightness = null) =>
		brightness is { } raw
			? $$"""{"s":"{{state}}","a":{"brightness":{{raw}},"color_temp_kelvin":2700},"lu":{{Seconds(at).ToString(CultureInfo.InvariantCulture)}}}"""
			: $$"""{"s":"{{state}}","a":{},"lu":{{Seconds(at).ToString(CultureInfo.InvariantCulture)}}}""";

	private static JsonElement History(params string[] rows) =>
		JsonDocument.Parse($$"""{"{{Lamp}}":[{{string.Join(",", rows)}}]}""").RootElement;

	[TestMethod]
	public async Task An_Unavailable_Lamp_Breaks_The_Line_Instead_Of_Drawing_It_Off()
	{
		FakeRecorder recorder = new(History(
			Row("on", Now.AddHours(-10), 128),
			Row("unavailable", Now.AddHours(-6)),
			Row("off", Now.AddHours(-3))));
		RecordedLevels levels = new(recorder, NullLogger.Instance, () => Now);

		IReadOnlyDictionary<string, IReadOnlyList<LampSample>> read = await levels.ReadAsync([Lamp], CancellationToken.None);
		RoomGraph? graph = RoomGraph.Build([Lamp], read, null, Now, TimeZoneInfo.Utc);

		Assert.IsNotNull(graph);
		Assert.AreEqual(2, graph.Past.Count, "the stretch the lamp was unavailable is a gap between two lines");
		Assert.AreEqual(50, graph.Highest, "brightness 128 of 255 reads as 50 %");
		Assert.AreEqual(0, graph.Lowest, "off reads as 0 %");
		Assert.IsNull(graph.Planned);
		Assert.AreEqual(3, graph.Marks.Count, "two midnights and the noon between, across the last day and the next six hours");
	}

	[TestMethod]
	public void A_Room_The_Recorder_Knows_Nothing_About_Has_No_Graph()
	{
		PlannedLevel[] ahead = [new(Now, 40, 2700)];

		Assert.IsNull(RoomGraph.Build([Lamp], new Dictionary<string, IReadOnlyList<LampSample>>(), ahead, Now, TimeZoneInfo.Utc));
		Assert.IsNull(RoomGraph.Build([], new Dictionary<string, IReadOnlyList<LampSample>>(), ahead, Now, TimeZoneInfo.Utc));
	}

	[TestMethod]
	public async Task The_Recorder_Is_Asked_At_Most_Every_Five_Minutes_And_Then_Only_Since_The_Last_Answer()
	{
		DateTimeOffset clock = Now;
		FakeRecorder recorder = new(History(Row("on", Now.AddHours(-2), 255)));
		RecordedLevels levels = new(recorder, NullLogger.Instance, () => clock);

		await levels.ReadAsync([Lamp], CancellationToken.None);
		clock = Now.AddMinutes(4);
		await levels.ReadAsync([Lamp], CancellationToken.None);
		clock = Now.AddMinutes(5);
		await levels.ReadAsync([Lamp], CancellationToken.None);

		CollectionAssert.AreEqual(new[] { Now - RecordedLevels.Span, Now }, recorder.Since.ToArray());
	}

	[TestMethod]
	public async Task A_Cancelled_Read_Is_Asked_Again_By_The_Next_Caller()
	{
		FakeRecorder recorder = new(History(Row("on", Now.AddHours(-2), 255))) { CancelFirst = true };
		RecordedLevels levels = new(recorder, NullLogger.Instance, () => Now);

		try
		{
			await levels.ReadAsync([Lamp], CancellationToken.None);
		}
		catch (OperationCanceledException)
		{
		}

		IReadOnlyDictionary<string, IReadOnlyList<LampSample>> read = await levels.ReadAsync([Lamp], CancellationToken.None);

		Assert.AreEqual(2, recorder.Since.Count);
		Assert.IsTrue(read.ContainsKey(Lamp));
	}

	[TestMethod]
	public async Task The_Read_Does_Not_Run_On_The_Asking_Page_Token()
	{
		FakeRecorder recorder = new(History(Row("on", Now.AddHours(-2), 255)));
		RecordedLevels levels = new(recorder, NullLogger.Instance, () => Now);
		using CancellationTokenSource page = new();

		await levels.ReadAsync([Lamp], page.Token);
		page.Cancel();

		Assert.IsFalse(recorder.Tokens.Single().IsCancellationRequested);
	}

	[TestMethod]
	public async Task A_Lamp_Left_Out_Of_One_Read_Is_Read_For_The_Whole_Day_When_It_Returns()
	{
		const string other = "light.other";
		DateTimeOffset clock = Now;
		FakeRecorder recorder = new(History(Row("on", Now.AddHours(-2), 255)));
		RecordedLevels levels = new(recorder, NullLogger.Instance, () => clock);

		await levels.ReadAsync([Lamp, other], CancellationToken.None);
		clock = Now.AddMinutes(5);
		await levels.ReadAsync([Lamp], CancellationToken.None);
		clock = Now.AddMinutes(10);
		await levels.ReadAsync([Lamp, other], CancellationToken.None);

		Assert.AreEqual(clock - RecordedLevels.Span, recorder.Since[^1]);
	}

	private sealed class FakeRecorder(JsonElement answer) : IRecorderHistory
	{
		public List<DateTimeOffset> Since { get; } = [];

		public List<CancellationToken> Tokens { get; } = [];

		public bool CancelFirst { get; set; }

		public Task<JsonElement?> ReadAsync(IReadOnlyCollection<string> entityIds, DateTimeOffset since, CancellationToken cancel)
		{
			Since.Add(since);
			Tokens.Add(cancel);

			if (CancelFirst && Since.Count == 1)
				throw new OperationCanceledException();

			return Task.FromResult<JsonElement?>(answer);
		}
	}
}
