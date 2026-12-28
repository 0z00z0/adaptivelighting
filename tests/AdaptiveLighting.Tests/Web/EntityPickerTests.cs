using AdaptiveLighting.Web.Components;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AdaptiveLighting.Tests.Web;

/// <summary>The entity picker, pressed and typed into without a browser: what it offers, and what it hands back.</summary>
[TestClass]
public sealed class EntityPickerTests
{
	private static readonly EntityOption Television = new("media_player.tv", "Television", "Lounge", "area-lounge");
	private static readonly EntityOption Speaker = new("media_player.speaker", "Speaker", "Attic", "area-attic");
	private static readonly EntityOption Holiday = new("input_boolean.holiday", "Holiday", null);
	private static readonly EntityOption Door = new("binary_sensor.door", "Door", "Lounge", "area-lounge");

	[TestMethod]
	public void The_Room_Being_Configured_Comes_First_And_The_Roomless_Last()
	{
		IReadOnlyList<EntityGroup> groups = EntityPickList.Groups([Holiday, Speaker, Television], currentAreaId: "area-lounge");

		CollectionAssert.AreEqual(new[] { "Lounge", "Attic", EntityPickList.NoRoom }, groups.Select(group => group.Title).ToArray());
	}

	[TestMethod]
	public void Two_Rooms_Sharing_A_Name_Stay_Two_Rooms()
	{
		EntityOption upstairs = new("media_player.upstairs", "Upstairs", "Lounge", "area-other");

		Assert.AreEqual(2, EntityPickList.Groups([Television, upstairs]).Count);
	}

	[TestMethod]
	[DataRow("tele")]
	[DataRow("lounge tv")]
	[DataRow("MEDIA_PLAYER.TV")]
	public void A_Search_Reads_The_Name_The_Room_And_The_Id(string search)
	{
		EntityOption found = EntityPickList.Groups([Holiday, Speaker, Television], search).Single().Options.Single();

		Assert.AreEqual(Television, found);
	}

	[TestMethod]
	public async Task The_Rest_Waits_Behind_The_Filter()
	{
		await using Page page = await Page.OpenAsync(List([]));

		await page.PressAsync("pick-open");
		StringAssert.Contains(page.Html, "Television");
		Assert.IsFalse(page.Html.Contains("binary_sensor.door", StringComparison.Ordinal), "only what belongs here, until asked");

		await page.PressAsync("pick-all");
		StringAssert.Contains(page.Html, "binary_sensor.door");
	}

	[TestMethod]
	public async Task Choosing_Adds_To_The_List_And_Closes()
	{
		await using Page page = await Page.OpenAsync(List(["input_boolean.holiday"]));

		await page.PressAsync("pick-open");
		await page.PressAsync("pick-row", "Television");

		CollectionAssert.AreEqual(new[] { "input_boolean.holiday", "media_player.tv" }, page.Written!.ToArray());
		Assert.IsFalse(page.Html.Contains("pick-panel", StringComparison.Ordinal));
	}

	[TestMethod]
	public async Task An_Id_No_List_Holds_Can_Still_Be_Typed()
	{
		await using Page page = await Page.OpenAsync(List([]));

		await page.PressAsync("pick-open");
		await page.TypeAsync("pick-search", "switch.not_here_yet");
		await page.PressAsync("pick-typed");

		CollectionAssert.AreEqual(new[] { "switch.not_here_yet" }, page.Written!.ToArray());
	}

	[TestMethod]
	public async Task A_Search_Says_What_The_Filter_Holds_Back()
	{
		await using Page page = await Page.OpenAsync(List([]));

		await page.PressAsync("pick-open");
		await page.TypeAsync("pick-search", "door");
		StringAssert.Contains(page.Html, "Show 1 more");

		await page.PressAsync("pick-more");
		await page.PressAsync("pick-row", "Door");

		CollectionAssert.AreEqual(new[] { "binary_sensor.door" }, page.Written!.ToArray());
	}

	[TestMethod]
	public async Task A_Saved_Entity_Outside_The_List_Still_Shows()
	{
		await using Page page = await Page.OpenAsync<EntityPicker>(new()
		{
			["Value"] = "switch.elsewhere",
			["Options"] = new[] { Television },
			["Lookup"] = new EntityLookup(_ => "Elsewhere", _ => true)
		});

		StringAssert.Contains(page.Html, "Elsewhere");
		Assert.IsFalse(page.Html.Contains("typo", StringComparison.Ordinal), "left out of the list is not unknown");
	}

	private static Dictionary<string, object?> List(IReadOnlyList<string> value) => new()
	{
		["Value"] = value,
		["Options"] = new[] { Television, Speaker, Holiday },
		["Others"] = new[] { Television, Speaker, Holiday, Door }
	};

#pragma warning disable BL0006 // The render tree is the only way to an event handler without a browser.
	/// <summary>One mounted component whose buttons can be pressed.</summary>
	private sealed class Page : IAsyncDisposable
	{
		private readonly ServiceProvider _provider = new ServiceCollection().BuildServiceProvider();
		private readonly PressableRenderer _renderer;
		private HtmlRootComponent _root;

		private Page() => _renderer = new PressableRenderer(_provider);

		public IReadOnlyList<string>? Written { get; private set; }

		public string Html { get; private set; } = "";

		public static Task<Page> OpenAsync(Dictionary<string, object?> parameters)
		{
			Page page = new();
			parameters["ValueChanged"] = EventCallback.Factory.Create<IReadOnlyList<string>>(new object(), value => page.Written = value);

			return page.MountAsync<EntityListPicker>(parameters);
		}

		public static Task<Page> OpenAsync<TComponent>(Dictionary<string, object?> parameters) where TComponent : IComponent =>
			new Page().MountAsync<TComponent>(parameters);

		public Task PressAsync(string cssClass, string? saying = null) =>
			ActAsync("onclick", cssClass, saying, new MouseEventArgs());

		public Task TypeAsync(string cssClass, string text) =>
			ActAsync("oninput", cssClass, null, new ChangeEventArgs { Value = text });

		public async ValueTask DisposeAsync()
		{
			await _renderer.DisposeAsync();
			await _provider.DisposeAsync();
		}

		private async Task<Page> MountAsync<TComponent>(Dictionary<string, object?> parameters) where TComponent : IComponent
		{
			await _renderer.Dispatcher.InvokeAsync(async () =>
			{
				_root = _renderer.BeginRenderingComponent(typeof(TComponent), ParameterView.FromDictionary(parameters));
				await _root.QuiescenceTask;
				Html = _root.ToHtmlString();
			});

			return this;
		}

		private Task ActAsync(string eventName, string cssClass, string? saying, EventArgs args) =>
			_renderer.Dispatcher.InvokeAsync(async () =>
			{
				ulong handler = _renderer.HandlerOf(eventName, cssClass, saying)
					?? throw new AssertFailedException($"nothing drawn as .{cssClass} {saying} answers {eventName}");

				await _renderer.DispatchEventAsync(handler, null, args);
				Html = _root.ToHtmlString();
			});
	}

	private sealed class PressableRenderer(IServiceProvider services) : StaticHtmlRenderer(services, NullLoggerFactory.Instance)
	{
		/// <summary>The handler of the first element with the class, and the words when any are given.</summary>
		public ulong? HandlerOf(string eventName, string cssClass, string? saying) => Find(0, eventName, cssClass, saying);

		private ulong? Find(int componentId, string eventName, string cssClass, string? saying)
		{
			ArrayRange<RenderTreeFrame> frames = GetCurrentRenderTreeFrames(componentId);

			for (int at = 0; at < frames.Count; at++)
			{
				RenderTreeFrame frame = frames.Array[at];

				if (frame.FrameType is RenderTreeFrameType.Component
					&& Find(frame.ComponentId, eventName, cssClass, saying) is { } nested)
					return nested;

				if (frame.FrameType is not RenderTreeFrameType.Element)
					continue;

				ulong handler = 0;
				bool styled = false;
				bool said = saying is null;

				for (int inner = at + 1; inner < at + frame.ElementSubtreeLength; inner++)
				{
					RenderTreeFrame part = frames.Array[inner];

					if (part.FrameType is RenderTreeFrameType.Attribute && inner == at + 1 + AttributesBefore(frames, at, inner))
					{
						if (part.AttributeName == "class")
							styled = (part.AttributeValue as string)?.Split(' ').Contains(cssClass, StringComparer.Ordinal) is true;
						else if (part.AttributeName == eventName)
							handler = part.AttributeEventHandlerId;
					}

					if (part.FrameType is RenderTreeFrameType.Text or RenderTreeFrameType.Markup)
						said |= (part.TextContent ?? "").Contains(saying ?? "", StringComparison.Ordinal);
				}

				if (styled && said && handler != 0)
					return handler;
			}

			return null;
		}

		// An element's own attributes follow it directly, so a child's are told apart by the first other frame.
		private static int AttributesBefore(ArrayRange<RenderTreeFrame> frames, int element, int upTo)
		{
			int count = 0;

			while (element + 1 + count < upTo && frames.Array[element + 1 + count].FrameType is RenderTreeFrameType.Attribute)
				count++;

			return count;
		}
	}
#pragma warning restore BL0006
}
