using System.Net.WebSockets;

namespace Harmonify.Tests;

/// <summary>Accepts nothing and says nothing until it is cancelled.</summary>
sealed class StalledWebSocket : WebSocket
{
  public override WebSocketCloseStatus? CloseStatus => null;
  public override string? CloseStatusDescription => null;
  public override WebSocketState State => WebSocketState.Open;
  public override string? SubProtocol => null;

  public override Task SendAsync(
    ArraySegment<byte> buffer,
    WebSocketMessageType messageType,
    bool endOfMessage,
    CancellationToken cancellationToken
  ) => Task.Delay(Timeout.Infinite, cancellationToken);

  public override async Task<WebSocketReceiveResult> ReceiveAsync(
    ArraySegment<byte> buffer,
    CancellationToken cancellationToken
  )
  {
    await Task.Delay(Timeout.Infinite, cancellationToken);
    throw new InvalidOperationException();
  }

  public override Task CloseAsync(
    WebSocketCloseStatus closeStatus,
    string? statusDescription,
    CancellationToken cancellationToken
  ) => throw new NotSupportedException();

  public override Task CloseOutputAsync(
    WebSocketCloseStatus closeStatus,
    string? statusDescription,
    CancellationToken cancellationToken
  ) => throw new NotSupportedException();

  public override void Abort() { }

  public override void Dispose() { }
}
