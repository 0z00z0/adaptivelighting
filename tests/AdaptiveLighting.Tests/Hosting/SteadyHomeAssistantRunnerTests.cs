using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

using Adaptive.Settings;

using AdaptiveLighting.NetDaemon;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using NetDaemon.AppModel;
using NetDaemon.Client;
using NetDaemon.Client.Exceptions;
using NetDaemon.Client.HomeAssistant.Model;
using NetDaemon.Client.Internal.HomeAssistant.Commands;
using NetDaemon.HassModel;
using NetDaemon.Runtime;

namespace AdaptiveLighting.Tests.Hosting;

/// <summary>The connection runner, driven through NetDaemon's real runtime: what a house sees while Home Assistant restarts.</summary>
[TestClass]
public sealed class SteadyHomeAssistantRunnerTests
{
	private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(200);
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private string _root = "";

	[TestInitialize]
	public void Setup() =>
		_root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"al-runner-{Guid.NewGuid():N}")).FullName;

	[TestCleanup]
	public void Cleanup()
	{
		if (Directory.Exists(_root))
			Directory.Delete(_root, recursive: true);
	}

	[TestMethod]
	public async Task A_House_App_Gets_The_Runner_Without_A_Line_Of_Its_Own()
	{
		WebApplicationBuilder builder = Builder();

		await using ServiceProvider provider = builder.Services.BuildServiceProvider();

		Assert.IsInstanceOfType<SteadyHomeAssistantRunner>(provider.GetRequiredService<IHomeAssistantRunner>(),
			"UseNetDaemonRuntime then AddAdaptiveLighting, as every house writes it, has to end on this runner");
	}

	// Measures NetDaemon's own runtime: it reads the house and constructs the apps once per OnConnect.
	[TestMethod]
	public async Task A_Restart_Starts_The_Lighting_App_Once_More_And_Tries_Every_Interval()
	{
		ScriptedClient client = new();
		CountingCache cache = new();
		Connections connections = new();
		RecordingProvider log = new();
		WebApplicationBuilder builder = Builder();
		builder.Logging.AddProvider(log);
		builder.Services.RemoveAll<IHomeAssistantClient>();
		builder.Services.AddSingleton<IHomeAssistantClient>(client);
		builder.Services.RemoveAll<ICacheManager>();
		builder.Services.AddSingleton<ICacheManager>(cache);
		builder.Services.RemoveAll<IHomeAssistantRunner>();
		builder.Services.AddSingleton<IHomeAssistantRunner>(services => new SteadyHomeAssistantRunner(
			client, services.GetRequiredService<LightingEngineHost>(), NullLogger<SteadyHomeAssistantRunner>.Instance,
			Interval, TimeSpan.FromSeconds(5)));
		builder.Services.AddSingleton(connections);
		builder.Services.AddNetDaemonApp<CountingApp>();

		await using ServiceProvider provider = builder.Services.BuildServiceProvider();
		List<bool> starting = [];
		LightingEngineHost engine = provider.GetRequiredService<LightingEngineHost>();
		engine.HomeAssistantChanged += () => starting.Add(engine.HomeAssistantIsStarting);

		using CancellationTokenSource stop = new();
		IHostedService runtime = provider.GetServices<IHostedService>().Single(service => service.GetType().Name == "RuntimeService");

		FakeConnection first = new();
		client.Enqueue(_ => Task.FromResult<IHomeAssistantConnection>(first));
		await runtime.StartAsync(stop.Token);
		await Until(() => connections.Started == 1);

		client.Enqueue(_ => throw new InvalidOperationException("connection refused"));
		client.Enqueue(_ => throw new HomeAssistantConnectionException(DisconnectReason.NotReady));
		client.Enqueue(_ => throw new InvalidOperationException("connection refused"));
		client.Enqueue(_ => throw new InvalidOperationException("connection refused"));
		client.Enqueue(_ => Task.FromResult<IHomeAssistantConnection>(new FakeConnection()));

		int logged = log.Count;
		first.Close();
		await Until(() => connections.Started == 2);
		string[] outage = log.Since(logged);

		Assert.AreEqual(1, connections.Stopped, "the dropped connection takes the app down once");
		Assert.AreEqual(2, cache.Reads, "the house is read once per connection, before the app starts");
		CollectionAssert.AreEqual(new[] { true, false }, starting, "a NotReady answer is Home Assistant starting, and nothing else is");

		TimeSpan[] gaps = client.GapsAfterFirst();
		Assert.AreEqual(4, gaps.Length, "three refusals, one not-ready and the connection: five attempts after the drop");
		// Doubling reaches 8x by the fourth gap; 5x leaves room for a loaded machine.
		Assert.IsTrue(gaps.All(gap => gap >= Interval * 0.9 && gap < Interval * 5),
			$"every attempt one interval after the last, never growing: {string.Join(", ", gaps.Select(gap => gap.TotalMilliseconds))} ms");
		Assert.AreEqual(5, outage.Count(line => line.Contains("disconnected", StringComparison.OrdinalIgnoreCase)),
			"NetDaemon's one line for the close and for each failed attempt:" + Environment.NewLine + string.Join(Environment.NewLine, outage));
		Assert.AreEqual(0, outage.Count(line => line.Contains("retrying", StringComparison.OrdinalIgnoreCase)),
			"no retry line of NetDaemon's own runner:" + Environment.NewLine + string.Join(Environment.NewLine, outage));

		await stop.CancelAsync();
		await runtime.StopAsync(CancellationToken.None);
	}

	// NetDaemon's runtime disposes only an app context already assigned, and skips loading apps on a connect while
	// one is held. Apps loaded after the close are taken down by the next failed attempt.
	[TestMethod]
	public async Task An_App_Built_While_The_Connection_Closed_Is_Built_Again_On_The_Next_Connection()
	{
		ScriptedClient client = new();
		Connections connections = new();
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CountingCache cache = new() { Hold = hold };
		WebApplicationBuilder builder = Builder();
		builder.Services.RemoveAll<IHomeAssistantClient>();
		builder.Services.AddSingleton<IHomeAssistantClient>(client);
		builder.Services.RemoveAll<ICacheManager>();
		builder.Services.AddSingleton<ICacheManager>(cache);
		builder.Services.RemoveAll<IHomeAssistantRunner>();
		builder.Services.AddSingleton<IHomeAssistantRunner>(services => new SteadyHomeAssistantRunner(
			client, services.GetRequiredService<LightingEngineHost>(), NullLogger<SteadyHomeAssistantRunner>.Instance,
			Interval, TimeSpan.FromSeconds(5)));
		builder.Services.AddSingleton(connections);
		builder.Services.AddNetDaemonApp<CountingApp>();

		await using ServiceProvider provider = builder.Services.BuildServiceProvider();
		using CancellationTokenSource stop = new();
		IHostedService runtime = provider.GetServices<IHostedService>().Single(service => service.GetType().Name == "RuntimeService");

		FakeConnection first = new();
		client.Enqueue(_ => Task.FromResult<IHomeAssistantConnection>(first));
		client.Enqueue(_ => throw new InvalidOperationException("connection refused"));
		client.Enqueue(_ => throw new InvalidOperationException("connection refused"));
		client.Enqueue(_ => Task.FromResult<IHomeAssistantConnection>(new FakeConnection()));

		await runtime.StartAsync(stop.Token);
		await Until(() => cache.Reads == 1);

		first.Close();
		await Task.Delay(Interval / 2);
		hold.SetResult();

		await Until(() => connections.Started == 2, "the second connection never built the app again");
		Assert.AreEqual(1, connections.Stopped, "the app built on the closed connection is taken down");

		await stop.CancelAsync();
		await runtime.StopAsync(CancellationToken.None);
	}

	[TestMethod]
	public async Task An_Attempt_That_Hangs_Is_Given_Up_At_The_Cap()
	{
		ScriptedClient client = new();
		client.Enqueue(async token =>
		{
			await Task.Delay(Timeout.Infinite, token);
			throw new UnreachableException();
		});
		client.Enqueue(_ => Task.FromResult<IHomeAssistantConnection>(new FakeConnection()));

		using LightingEngineHost engine = new(
			new LightingConfigStore(Path.Combine(_root, "house.yaml"), NullLogger<LightingConfigStore>.Instance), NullLoggerFactory.Instance);
		await using SteadyHomeAssistantRunner runner = new(
			client, engine, NullLogger<SteadyHomeAssistantRunner>.Instance, Interval, TimeSpan.FromMilliseconds(300));
		TaskCompletionSource connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using IDisposable subscription = runner.OnConnect.Subscribe(_ => connected.TrySetResult());
		using CancellationTokenSource stop = new();

		_ = runner.RunAsync("localhost", 8123, false, "", TimeSpan.FromSeconds(5), stop.Token);

		await connected.Task.WaitAsync(Patience);
		await stop.CancelAsync();
	}

	private WebApplicationBuilder Builder()
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
		builder.Configuration["AdaptiveLighting:ConfigPath"] = Path.Combine(_root, "house.yaml");
		builder.Host.UseNetDaemonRuntime();
		builder.AddAdaptiveLighting(new AdaptiveLightingHouseOptions(Port: 0));

		return builder;
	}

	private static async Task Until(Func<bool> condition, string failure = "waited too long")
	{
		Stopwatch waited = Stopwatch.StartNew();

		while (!condition())
		{
			if (waited.Elapsed > Patience)
				Assert.Fail(failure);

			await Task.Delay(10);
		}
	}

	private sealed class Connections
	{
		public int Started;
		public int Stopped;
	}

	[NetDaemonApp(Id = "counting_app")]
	private sealed class CountingApp : IAsyncDisposable
	{
		private readonly Connections _connections;

		public CountingApp(Connections connections)
		{
			_connections = connections;
			Interlocked.Increment(ref _connections.Started);
		}

		public ValueTask DisposeAsync()
		{
			Interlocked.Increment(ref _connections.Stopped);
			return ValueTask.CompletedTask;
		}
	}

	private sealed class CountingCache : ICacheManager
	{
		public int Reads;

		// Holds the first read open, so the apps load after whatever happens meanwhile.
		public TaskCompletionSource? Hold { get; init; }

		public Task InitializeAsync(CancellationToken cancellationToken)
		{
			Interlocked.Increment(ref Reads);
			return Hold?.Task ?? Task.CompletedTask;
		}
	}

	private sealed class ScriptedClient : IHomeAssistantClient
	{
		private readonly ConcurrentQueue<Func<CancellationToken, Task<IHomeAssistantConnection>>> _script = new();
		private readonly List<long> _attempts = [];

		public void Enqueue(Func<CancellationToken, Task<IHomeAssistantConnection>> step) => _script.Enqueue(step);

		public TimeSpan[] GapsAfterFirst()
		{
			lock (_attempts)
				return [.. _attempts.Skip(1).Zip(_attempts.Skip(2), (before, after) => Stopwatch.GetElapsedTime(before, after))];
		}

		public Task<IHomeAssistantConnection> ConnectAsync(string host, int port, bool ssl, string token, CancellationToken cancelToken) =>
			ConnectAsync(host, port, ssl, token, "api/websocket", cancelToken);

		public async Task<IHomeAssistantConnection> ConnectAsync(
			string host, int port, bool ssl, string token, string websocketPath, CancellationToken cancelToken)
		{
			lock (_attempts)
				_attempts.Add(Stopwatch.GetTimestamp());

			if (_script.TryDequeue(out Func<CancellationToken, Task<IHomeAssistantConnection>>? step))
				return await step(cancelToken);

			await Task.Delay(Timeout.Infinite, cancelToken);
			throw new UnreachableException();
		}
	}

	private sealed class FakeConnection : IHomeAssistantConnection
	{
		private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public void Close() => _closed.TrySetCanceled();

		public Task WaitForConnectionToCloseAsync(CancellationToken cancelToken) => _closed.Task.WaitAsync(cancelToken);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		public Task<IObservable<HassEvent>> SubscribeToHomeAssistantEventsAsync(string? eventType, CancellationToken cancelToken) =>
			throw new NotSupportedException();

		public Task SendCommandAsync<T>(T command, CancellationToken cancelToken) where T : CommandMessage =>
			throw new NotSupportedException();

		public Task<TResult?> SendCommandAndReturnResponseAsync<T, TResult>(T command, CancellationToken cancelToken) where T : CommandMessage =>
			throw new NotSupportedException();

		public Task<JsonElement?> SendCommandAndReturnResponseRawAsync<T>(T command, CancellationToken cancelToken) where T : CommandMessage =>
			throw new NotSupportedException();

		public Task<HassMessage?> SendCommandAndReturnHassMessageResponseAsync<T>(T command, CancellationToken cancelToken) where T : CommandMessage =>
			throw new NotSupportedException();

		public Task<T?> GetApiCallAsync<T>(string apiPath, CancellationToken cancelToken) => throw new NotSupportedException();

		public Task<T?> PostApiCallAsync<T>(string apiPath, CancellationToken cancelToken, object? data = null) =>
			throw new NotSupportedException();
	}

	/// <summary>Every line at Information or above, from every category, NetDaemon's own included.</summary>
	private sealed class RecordingProvider : ILoggerProvider, ILogger
	{
		private readonly List<string> _lines = [];

		public int Count
		{
			get
			{
				lock (_lines)
					return _lines.Count;
			}
		}

		public string[] Since(int index)
		{
			lock (_lines)
				return [.. _lines.Skip(index)];
		}

		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (!IsEnabled(logLevel))
				return;

			lock (_lines)
				_lines.Add(formatter(state, exception));
		}

		public void Dispose()
		{
		}
	}
}
