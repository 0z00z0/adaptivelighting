using AdaptiveLighting.Configuration;
using AdaptiveLighting.Web.Services;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>The house's own behaviour as English: the blend, the away debounce, and one sentence per house mode.</summary>
/// <remarks>The blend token folds a switch and a number into one value, so zero means "step at the boundary" without writing a zero into the minute count.</remarks>
[TestClass]
public sealed class HouseSentencesTests
{
	private static string Text(Sentence sentence) => sentence.PlainText;

	private static SentenceToken[] Tokens(Sentence sentence) =>
		[.. sentence.Parts.OfType<SentenceToken>()];

	// ===================== blending =====================

	[TestMethod]
	public void Blending_Reads_As_A_Span()
	{
		GlobalConfig global = new() { SmoothTransitions = true, BlendMinutes = 30 };

		Assert.AreEqual("Lights ease over 30 min between periods.", Text(HouseSentences.Blend(global)));
	}

	[TestMethod]
	public void Blending_Off_Reads_As_A_Step()
	{
		GlobalConfig global = new() { SmoothTransitions = false, BlendMinutes = 30 };

		Assert.AreEqual("Lights step at the boundary between periods.", Text(HouseSentences.Blend(global)));
	}

	[TestMethod]
	public void The_Blend_Shortlist_Always_Offers_The_Current_Value()
	{
		IReadOnlyList<TokenChoice> curated = HouseSentences.BlendChoices(22);

		CollectionAssert.Contains(curated.Select(choice => choice.Value).ToArray(), "22");
		CollectionAssert.AreEqual(
			new[] { "0", "15", "22", "30", "60" },
			curated.Select(choice => choice.Value).ToArray(),
			"the offered spans stay in order however the current value lands among them");

		Assert.AreEqual("step at the boundary", curated[0].Text);
	}

	[TestMethod]
	public void The_Blend_Shortlist_Does_Not_Repeat_A_Curated_Value()
	{
		Assert.AreEqual(4, HouseSentences.BlendChoices(30).Count);
		Assert.AreEqual(4, HouseSentences.BlendChoices(0).Count);
	}

	// ===================== the away debounce =====================

	// Stored in minutes, carried in seconds.
	[TestMethod]
	public void The_Away_Debounce_Reads_And_Carries_The_Same_Span()
	{
		Sentence sentence = HouseSentences.AwayDebounce(new GlobalConfig { AwayDebounceMinutes = 5 });

		StringAssert.StartsWith(Text(sentence), "Show the house as empty 5 min after the last person leaves");

		SentenceToken token = Tokens(sentence).Single();

		Assert.AreEqual(nameof(GlobalConfig.AwayDebounceMinutes), token.Key);
		Assert.AreEqual(TokenKind.Duration, token.Kind);
		CollectionAssert.Contains(token.Choices.Select(choice => choice.Value).ToArray(), "300");
	}

	// ===================== the modes =====================

	[TestMethod]
	public void A_House_With_No_Mode_Select_Has_No_Mode_Lines()
	{
		Assert.AreEqual(0, HouseSentences.Modes(null, []).Count);
		Assert.AreEqual(0, HouseSentences.Modes(new HouseModeConfig(), []).Count);
	}

	[TestMethod]
	public void A_Mode_Line_Carries_Its_Name_Beside_Its_Sentence()
	{
		HouseModeConfig modes = new()
		{
			Entity = "input_select.husmodus",
			Options = [new HouseModeOptionConfig { Value = "Hjemme", Kind = ModeKind.Normal }]
		};

		ModeLine line = HouseSentences.Modes(modes, []).Single();

		Assert.AreEqual("Hjemme", line.Name);
		Assert.AreEqual(ModeKind.Normal, line.Kind);
		Assert.AreEqual(
			"is everyday lighting; other modes end here.",
			Text(line.Sentences.Single()));
	}

	// HouseModeOptionConfig.Kind defaults to Normal, so a list can hold several Normals. The engine returns to
	// the first one only.
	[TestMethod]
	public void Only_The_First_Normal_Mode_Is_Called_The_One_The_House_Returns_To()
	{
		HouseModeConfig modes = new()
		{
			Entity = "input_select.husmodus",
			Options =
			[
				new HouseModeOptionConfig { Value = "Hjemme", Kind = ModeKind.Normal },
				new HouseModeOptionConfig { Value = "Ferie", Kind = ModeKind.Normal }
			]
		};

		IReadOnlyList<ModeLine> lines = HouseSentences.Modes(modes, []);

		StringAssert.Contains(Text(lines[0].Sentences.Single()), "other modes end here");
		StringAssert.Contains(Text(lines[1].Sentences.Single()), "the first Normal above");
	}

	private static HouseModeConfig WithNormal(params HouseModeOptionConfig[] options) => new()
	{
		Entity = "input_select.husmodus",
		Options = [new HouseModeOptionConfig { Value = "Hjemme", Kind = ModeKind.Normal }, .. options]
	};

	private static string Line(HouseModeConfig modes, IReadOnlyList<TimePeriodConfig> periods, int index = 1) =>
		Text(HouseSentences.Modes(modes, periods)[index].Sentences.Single());

	[TestMethod]
	public void An_Away_Mode_Says_What_Starts_It_And_What_Ends_It()
	{
		HouseModeConfig modes = WithNormal(new HouseModeOptionConfig
		{
			Value = "Borte",
			Kind = ModeKind.Away,
			ActivateAfterNoMotionMinutes = 360,
			ResetOnPresence = true,
			ResetPresenceGraceMinutes = 15
		});

		Assert.AreEqual(
			"starts after 6 h without movement, then sweeps the lights off and pauses automatic lighting. Ends on movement. Not in the first 15 min.",
			Line(modes, []));
	}

	// The no-movement switch is read by the engine for every kind but Normal, so the sentence says it for each.
	[TestMethod]
	public void Sleep_And_Guest_Say_They_Start_After_No_Movement()
	{
		HouseModeConfig modes = WithNormal(
			new HouseModeOptionConfig { Value = "Natt", Kind = ModeKind.Sleep, ActivateAfterNoMotionMinutes = 120 },
			new HouseModeOptionConfig { Value = "Gjester", Kind = ModeKind.Guest, ActivateAfterNoMotionMinutes = 60 });

		StringAssert.StartsWith(Line(modes, [], 1), "starts after 2 h without movement, then holds night-gentle rooms");
		StringAssert.StartsWith(Line(modes, [], 2), "starts after 1 h without movement, then holds every room");
	}

	[TestMethod]
	public void A_Mode_Nothing_Ends_Stays_Until_The_House_Mode_Is_Changed()
	{
		HouseModeConfig modes = WithNormal(new HouseModeOptionConfig { Value = "Borte", Kind = ModeKind.Away, Scene = "scene.natt" });

		Assert.AreEqual(
			"runs the scene.natt scene and pauses automatic lighting. Stays until the house mode is changed.",
			Line(modes, []));
		Assert.IsFalse(Line(modes, []).Contains("yourself", StringComparison.Ordinal));
	}

	[TestMethod]
	public void A_Period_That_Switches_To_Another_Mode_Is_Named_As_The_End()
	{
		HouseModeConfig modes = WithNormal(new HouseModeOptionConfig { Value = "Borte", Kind = ModeKind.Away });
		List<TimePeriodConfig> periods =
		[
			new TimePeriodConfig { Id = "Morning", Name = "Morning", Start = "07:00", SetsModeId = "Hjemme" },
			new TimePeriodConfig { Id = "Away", Name = "Day", Start = "09:00", SetsModeId = "Borte" }
		];

		StringAssert.EndsWith(Line(modes, periods), "Ends when the Morning period starts.");
	}

	// A reset writes the dropdown, so with Home Assistant owning it nothing set here ends the mode.
	[TestMethod]
	public void Under_Home_Assistant_Resets_Are_Not_Promised()
	{
		HouseModeConfig modes = WithNormal(new HouseModeOptionConfig { Value = "Borte", Kind = ModeKind.Away, ResetOnPresence = true });
		modes.Authority = HouseModeAuthority.HomeAssistant;

		StringAssert.EndsWith(Line(modes, []), "Stays until the house mode is changed.");
	}

	[TestMethod]
	public void A_Sleep_Mode_Names_Its_Clamp_Period()
	{
		HouseModeConfig modes = new()
		{
			Entity = "input_select.husmodus",
			Options = [new HouseModeOptionConfig { Value = "Natt", Kind = ModeKind.Sleep, ClampPeriodId = "Night" }]
		};

		List<TimePeriodConfig> periods = [new TimePeriodConfig { Id = "Night", Name = "Night", Start = "23:00" }];

		StringAssert.Contains(Text(HouseSentences.Modes(modes, periods).Single().Sentences.Single()), "to Night levels");
		StringAssert.Contains(Text(HouseSentences.Modes(modes, []).Single().Sentences.Single()), "no period named");
	}

	[TestMethod]
	public void Several_Endings_Are_Joined_With_Movement_Last()
	{
		HouseModeConfig modes = WithNormal(new HouseModeOptionConfig
		{
			Value = "Natt",
			Kind = ModeKind.Sleep,
			ClampPeriodId = "Night",
			ResetOnPeriodStartId = "Morning",
			ResetOnPresence = true,
		});

		StringAssert.EndsWith(Line(modes, []), "Ends when the Morning period starts, or on movement. Not in the first 15 min.");
	}

	[TestMethod]
	public void A_Nameless_Option_Still_Gets_A_Line()
	{
		HouseModeConfig modes = new()
		{
			Entity = "input_select.husmodus",
			Options = [new HouseModeOptionConfig { Kind = ModeKind.Guest }]
		};

		Assert.AreEqual("This option", HouseSentences.Modes(modes, []).Single().Name);
	}
}
