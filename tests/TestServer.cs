using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Harmonify.Tests;

/// <summary>The whole server on Kestrel and a random port, with a fake clock and captured logs.</summary>
public sealed class TestServer : WebApplicationFactory<Program>
{
  readonly ConcurrentBag<TestClient> clients = [];

  public FakeTimeProvider Time { get; } = new();
  public CapturedLogs Logs { get; } = new();

  public TestServer()
  {
    // Not UseKestrel(0): it sets the port after the build, racing with the start of the application.
    UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
    StartServer();
  }

  public Task<TestClient> CreateRoomAsync() => ConnectAsync("/create");

  public Task<TestClient> JoinAsync(string roomId, string? token = null) =>
    ConnectAsync($"/game/{roomId}" + (token is null ? "" : $"?token={token}"));

  async Task<TestClient> ConnectAsync(string path)
  {
    var client = await TestClient.ConnectAsync(Address(path));
    clients.Add(client);
    return client;
  }

  public Uri Address(string path) =>
    new(new UriBuilder(ClientOptions.BaseAddress) { Scheme = "ws" }.Uri, path);

  public void StopApplication() =>
    Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

  protected override void Dispose(bool disposing)
  {
    // Otherwise the stopping server waits for clients that nobody reads any more.
    foreach (var client in clients)
      client.Dispose();
    base.Dispose(disposing);
  }

  protected override void ConfigureWebHost(IWebHostBuilder builder)
  {
    builder.UseSetting("Logging:LogLevel:Default", "Trace");
    builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Trace");
    builder.ConfigureLogging(logging => logging.ClearProviders().AddProvider(Logs));
    builder.ConfigureServices(services =>
      services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Time))
    );
  }
}

public sealed class CapturedLogs : ILoggerProvider, ILogger
{
  readonly List<string> lines = [];

  public string Text
  {
    get
    {
      lock (lines)
        return string.Join('\n', lines);
    }
  }

  public ILogger CreateLogger(string categoryName) => this;

  public IDisposable? BeginScope<TState>(TState state)
    where TState : notnull => null;

  public bool IsEnabled(LogLevel logLevel) => true;

  public void Log<TState>(
    LogLevel logLevel,
    EventId eventId,
    TState state,
    Exception? exception,
    Func<TState, Exception?, string> formatter
  )
  {
    lock (lines)
      lines.Add(formatter(state, exception) + exception);
  }

  public void Dispose() { }
}
