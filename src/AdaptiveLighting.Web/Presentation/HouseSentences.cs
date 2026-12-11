using AdaptiveLighting.Configuration;

namespace AdaptiveLighting.Web.Presentation;

/// <summary>One house mode as the House tab reads it: its name, its kind, and what it does as a sentence.</summary>
public sealed record ModeLine(string Name, ModeKind Kind, IReadOnlyList<Sentence> Sentences);

/// <summary>The house's own behaviour written as prose: its modes, its schedule blending, its idea of an empty house.</summary>
public static class HouseSentences
{
	public static IReadOnlyList<TokenChoice> AwayDebounceChoices { get; } =
		TokenChoices.DurationsInMinutes(1, 5, 10, 15, 30);

	/// <summary>The quiet times offered for switching to a mode after no movement, in minutes.</summary>
	public static IReadOnlyList<int> NoMovementPresets { get; } = [60, 120, 240, 360, 720];

	/// <summary>How long after a mode starts movement is ignored, in minutes.</summary>
	public static IReadOnlyList<int> ResetDelayPresets { get; } = [0, 5, 15, 30, 60];

	/// <summary>How lights cross a period boundary, as one value instead of a switch beside a number.</summary>
	public static Sentence Blend(GlobalConfig global)
	{
		ArgumentNullException.ThrowIfNull(global);

		// SmoothTransitions and BlendMinutes fold into one token keyed on BlendMinutes. Zero carries "step at the
		// boundary", so whoever applies the edit sets the switch from the number too.
		int minutes = global.SmoothTransitions ? Math.Max(0, global.BlendMinutes) : 0;

		return SentenceBuilder.Start("Lights ")
			.Choice(
				nameof(GlobalConfig.BlendMinutes),
				"Blend between periods",
				TokenFormat.Carry(minutes),
				BlendChoices(minutes))
			.Text(" between periods.")
			.Build();
	}

	/// <summary>The blend options, always including the value the document holds so the popover opens on it.</summary>
	public static IReadOnlyList<TokenChoice> BlendChoices(int minutes)
	{
		List<int> offered = [0, 15, 30, 60];

		if (minutes > 0 && !offered.Contains(minutes))
			offered.Add(minutes);

		offered.Sort();

		return TokenChoices.Of([.. offered.Select(value =>
			(value == 0 ? "step at the boundary" : $"ease over {TokenFormat.DurationFromMinutes(value)}", TokenFormat.Carry(value)))]);
	}

	public static Sentence AwayDebounce(GlobalConfig global)
	{
		ArgumentNullException.ThrowIfNull(global);

		return SentenceBuilder.Start("Show the house as empty ")
			.Duration(
				nameof(GlobalConfig.AwayDebounceMinutes),
				"Show the house as empty after",
				global.AwayDebounceMinutes * 60,
				AwayDebounceChoices)
			.Text(" after the last person leaves.")
			.Build();
	}

	/// <summary>One sentence per house-mode option: what it does, what turns it on, and what ends it.</summary>
	// Read-only: each option's own fold is the one place its times are edited.
	public static IReadOnlyList<ModeLine> Modes(HouseModeConfig? houseMode, IReadOnlyList<TimePeriodConfig> periods)
	{
		ArgumentNullException.ThrowIfNull(periods);

		if (houseMode is not { Options.Count: > 0 })
			return [];

		List<ModeLine> lines = new(houseMode.Options.Count);

		foreach (HouseModeOptionConfig option in houseMode.Options)
			lines.Add(new ModeLine(Name(option), option.Kind, [Mode(option, houseMode, periods)]));

		return lines;
	}

	// Kind defaults to Normal, so a list can hold several; only the first is the reset target NormalOption returns.
	private static Sentence Mode(HouseModeOptionConfig option, HouseModeConfig houseMode, IReadOnlyList<TimePeriodConfig> periods)
	{
		SentenceBuilder builder = SentenceBuilder.Start();

		if (option.Kind == ModeKind.Normal)
		{
			return builder
				.Text(ReferenceEquals(option, houseMode.NormalOption)
					? "is everyday lighting; other modes end here."
					: "is everyday lighting; modes end at the first Normal above.")
				.Build();
		}

		// The engine's own switches stand down while Home Assistant owns the mode.
		bool engineDecides = !houseMode.HomeAssistantDecides;

		if (engineDecides && HouseModeSettings.NoMovementMinutesOf(option) is { } quiet)
			builder.Text($"starts after {TokenFormat.DurationFromMinutes(quiet)} without movement, then ");

		builder.Text(option.Kind switch
		{
			ModeKind.Sleep => HouseModeConfig.SleepClampPeriodFor(option, periods) is { Name: { Length: > 0 } clamp }
				? $"holds night-gentle rooms to {clamp} levels"
				: "holds night-gentle rooms — no period named, nothing held",
			ModeKind.Away => option.Scene is { Length: > 0 } scene
				? $"runs the {scene} scene and pauses automatic lighting"
				: "sweeps the lights off and pauses automatic lighting",
			_ => option.Scene is { Length: > 0 } guestScene
				? $"runs the {guestScene} scene and holds every room"
				: "holds every room, so nothing changes by itself"
		});

		builder.Text(". ").Text(Ends(option, houseMode, periods));

		return builder.Build();
	}

	/// <summary>What ends a mode, as short sentences. Only what the engine will actually do is named.</summary>
	public static string Ends(HouseModeOptionConfig option, HouseModeConfig houseMode, IReadOnlyList<TimePeriodConfig> periods)
	{
		ArgumentNullException.ThrowIfNull(option);
		ArgumentNullException.ThrowIfNull(houseMode);
		ArgumentNullException.ThrowIfNull(periods);

		bool engineDecides = !houseMode.HomeAssistantDecides;

		// A reset writes the Normal option, so with none, or with Home Assistant owning the dropdown, it does nothing.
		bool resets = engineDecides && houseMode.NormalOption is not null;
		List<string> periodNames = [];

		if (resets && HouseModeSettings.ResetPeriodOf(option) is { } resetPeriod)
			periodNames.Add(NameOf(periods, resetPeriod));

		// A period that switches the house to another mode ends this one too.
		if (engineDecides)
		{
			foreach (TimePeriodConfig period in periods)
			{
				if (period.SetsModeId is { Length: > 0 } sets
					&& houseMode.OptionValueFor(sets) is { Length: > 0 } target
					&& !target.SameName(option.Value)
					&& NameOf(periods, period.Key) is { } name
					&& !periodNames.Contains(name, StringComparer.OrdinalIgnoreCase))
				{
					periodNames.Add(name);
				}
			}
		}

		bool movement = resets && HouseModeSettings.ResetsOnMovement(option);

		if (periodNames.Count == 0 && !movement)
			return "Stays until the house mode is changed.";

		List<string> clauses = [];

		if (periodNames.Count > 0)
			clauses.Add($"when the {JoinOr(periodNames)} period starts");

		if (movement)
			clauses.Add("on movement");

		string ends = $"Ends {string.Join(", or ", clauses)}.";

		return movement && option.ResetPresenceGraceMinutes > 0
			? $"{ends} Not in the first {TokenFormat.DurationFromMinutes(option.ResetPresenceGraceMinutes)}."
			: ends;
	}

	private static string JoinOr(IReadOnlyList<string> names) =>
		names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} or {names[^1]}";

	private static string Name(HouseModeOptionConfig option) =>
		option.Value is { Length: > 0 } value ? value : "This option";

	private static string NameOf(IReadOnlyList<TimePeriodConfig> periods, string periodId) =>
		periods.ByKey(periodId)?.Name is { Length: > 0 } name
			? name
			: periodId.Trim();
}
