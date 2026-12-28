using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Harmonify.Tests;

/// <summary>A real WebSocket client. Waits only for messages, never for time.</summary>
public sealed class TestClient : IDisposable
{
  static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

  readonly ClientWebSocket socket = new();
  readonly List<JsonNode> received = [];

  public JsonNode Joined { get; private set; } = null!;
  public string RoomId => (string)Joined["roomId"]!;
  public string PlayerId => (string)Joined["playerId"]!;
  public string Token => (string)Joined["token"]!;

  /// <summary>Everything received so far, the oldest first.</summary>
  public IReadOnlyList<JsonNode> Received => received;
  public IEnumerable<string> ReceivedTypes => received.Select(m => (string)m["type"]!);

  /// <summary>Connects without reading anything.</summary>
  public static async Task<TestClient> OpenAsync(Uri address, string? origin = null)
  {
    var client = new TestClient();
    if (origin is not null)
      client.socket.Options.SetRequestHeader("Origin", origin);
    using var timeout = new CancellationTokenSource(Timeout);
    await client.socket.ConnectAsync(address, timeout.Token);
    return client;
  }

  public static async Task<TestClient> ConnectAsync(Uri address)
  {
    var client = await OpenAsync(address);
    var first = await client.NextAsync();
    Assert.Equal("joined", (string)first["type"]!);
    client.Joined = first["data"]!;
    return client;
  }

  public Task SendAsync(string type, object? data = null) =>
    SendRawAsync(JsonSerializer.Serialize(new { type, data }));

  public Task SendRawAsync(string text) => SendRawAsync(Encoding.UTF8.GetBytes(text));

  public async Task SendRawAsync(
    byte[] bytes,
    int? fragmentSize = null,
    WebSocketMessageType type = WebSocketMessageType.Text
  )
  {
    using var timeout = new CancellationTokenSource(Timeout);
    var size = fragmentSize ?? bytes.Length;
    for (var start = 0; start < bytes.Length; start += size)
    {
      var end = Math.Min(start + size, bytes.Length);
      await socket.SendAsync(bytes.AsMemory(start..end), type, end == bytes.Length, timeout.Token);
    }
  }

  public async Task<JsonNode> NextAsync() =>
    await ReadAsync() ?? throw new InvalidOperationException($"Closed: {socket.CloseStatus}");

  /// <summary>Reads until a message of this type, and returns its data.</summary>
  public async Task<JsonNode> UntilAsync(string type, Func<JsonNode, bool>? condition = null)
  {
    while (true)
    {
      var message = await NextAsync();
      if ((string)message["type"]! == type && condition?.Invoke(message["data"]!) != false)
        return message["data"]!;
    }
  }

  /// <summary>The next message has to be this error.</summary>
  public async Task ExpectErrorAsync(string code)
  {
    var message = await NextAsync();
    Assert.Equal("error", (string)message["type"]!);
    Assert.Equal(code, (string)message["data"]!["code"]!);
    Assert.NotEmpty((string)message["data"]!["message"]!);
  }

  /// <summary>
  /// Everything the server queued for this client before now is in <see cref="Received"/> afterwards,
  /// because the answer to the marker comes last.
  /// </summary>
  public async Task CatchUpAsync()
  {
    await SendRawAsync("marker");
    await UntilAsync("error", e => (string)e["code"]! == "invalidMessage");
  }

  /// <summary>Reads until the server closes the connection.</summary>
  public async Task<int> UntilClosedAsync()
  {
    while (await ReadAsync() is not null) { }
    return (int)socket.CloseStatus!.Value;
  }

  public async Task CloseAsync()
  {
    using var timeout = new CancellationTokenSource(Timeout);
    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
  }

  /// <summary>Breaks the connection without a goodbye, like a phone that lost its network.</summary>
  public void Abort() => socket.Abort();

  public void Dispose() => socket.Dispose();

  async Task<JsonNode?> ReadAsync()
  {
    using var timeout = new CancellationTokenSource(Timeout);
    using var bytes = new MemoryStream();
    var buffer = new byte[4096];
    while (true)
    {
      var result = await socket.ReceiveAsync(buffer, timeout.Token);
      if (result.MessageType is WebSocketMessageType.Close)
      {
        if (socket.State is WebSocketState.CloseReceived)
          await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
        return null;
      }

      bytes.Write(buffer, 0, result.Count);
      if (!result.EndOfMessage)
        continue;

      var message = JsonNode.Parse(bytes.ToArray())!;
      received.Add(message);
      return message;
    }
  }
}
