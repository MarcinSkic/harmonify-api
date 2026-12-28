using System.Net.WebSockets;
using System.Threading.Channels;
using Harmonify.Messages;

namespace Harmonify.Connections;

/// <summary>
/// One WebSocket: a read loop and a bounded outgoing queue with a single writer, because sends must
/// not overlap. <see cref="Send"/> and <see cref="Close"/> never wait, so they are safe under a lock.
/// </summary>
public class PlayerConnection(WebSocket socket)
{
  public const int MaxMessageBytes = 16 * 1024;
  public const int QueueCapacity = 256;

  static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(3);

  readonly Channel<byte[]> outgoing = Channel.CreateBounded<byte[]>(QueueCapacity);

  // Not disposed: Close may still be called from another thread after the connection has ended.
  readonly CancellationTokenSource abort = new();
  CloseReason? closeReason;

  /// <summary>Queues a message. A client that does not keep up is disconnected.</summary>
  public void Send(byte[] message)
  {
    // Cancelled asynchronously, so that no continuation runs inside the caller's lock.
    if (!outgoing.Writer.TryWrite(message) && Volatile.Read(ref closeReason) is null)
      _ = abort.CancelAsync();
  }

  /// <summary>Closes after sending what is already queued. Only the first call counts.</summary>
  public void Close(CloseReason reason)
  {
    if (Interlocked.CompareExchange(ref closeReason, reason, null) is not null)
      return;

    outgoing.Writer.TryComplete();
    abort.CancelAfter(CloseGrace);
  }

  /// <summary>Runs until the connection ends, for whatever reason.</summary>
  /// <param name="onMessage">gets null for an unreadable message</param>
  public async Task RunAsync(Action<ClientMessage?> onMessage)
  {
    var writing = WriteAsync();
    try
    {
      await ReadAsync(onMessage);
    }
    finally
    {
      Close(CloseReason.Finished);
      await writing;
    }
  }

  async Task ReadAsync(Action<ClientMessage?> onMessage)
  {
    // One byte over the limit is enough to recognise a message that is too large.
    var buffer = new byte[MaxMessageBytes + 1];
    var length = 0;
    var tooLarge = false;

    try
    {
      while (true)
      {
        // The rest of a too large message is read over and over into the same buffer.
        if (length == buffer.Length)
        {
          tooLarge = true;
          length = 0;
        }

        var received = await socket.ReceiveAsync(buffer.AsMemory(length), abort.Token);
        if (received.MessageType is WebSocketMessageType.Close)
          return;

        length += received.Count;
        if (!received.EndOfMessage)
          continue;

        var isReadable =
          !tooLarge
          && length <= MaxMessageBytes
          && received.MessageType is WebSocketMessageType.Text;
        onMessage(isReadable ? ClientMessage.Parse(buffer.AsSpan(0, length)) : null);

        length = 0;
        tooLarge = false;
      }
    }
    catch (Exception e) when (IsConnectionLost(e)) { }
  }

  async Task WriteAsync()
  {
    try
    {
      await foreach (var message in outgoing.Reader.ReadAllAsync(abort.Token))
        await socket.SendAsync(message, WebSocketMessageType.Text, true, abort.Token);

      // The queue ends only through Close, so the reason is known here.
      if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        await socket.CloseOutputAsync(closeReason!.Status, closeReason.Description, abort.Token);
    }
    catch (Exception e) when (IsConnectionLost(e))
    {
      await abort.CancelAsync();
    }
  }

  static bool IsConnectionLost(Exception e) =>
    e is WebSocketException or OperationCanceledException;
}
