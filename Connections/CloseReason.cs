using System.Net.WebSockets;

namespace Harmonify.Connections;

/// <summary>
/// Why the server closes a connection. The browser cannot see the HTTP status of a failed WebSocket,
/// so even a refusal is an accepted connection closed with a telling code.
/// </summary>
public record CloseReason(WebSocketCloseStatus Status, string Description)
{
  public static readonly CloseReason RoomClosed = new((WebSocketCloseStatus)4000, "Room closed");
  public static readonly CloseReason Replaced =
    new((WebSocketCloseStatus)4001, "Connected from another place");
  public static readonly CloseReason RoomNotFound =
    new((WebSocketCloseStatus)4004, "Room not found");
  public static readonly CloseReason Finished = new(WebSocketCloseStatus.NormalClosure, "Bye");
  public static readonly CloseReason ServerStopping =
    new(WebSocketCloseStatus.EndpointUnavailable, "Server is stopping");
  public static readonly CloseReason NoFreeRoom =
    new((WebSocketCloseStatus)1013, "No free room codes, try again later");
}
