using System.Net.WebSockets;
using Harmonify.Rooms;

namespace Harmonify.Connections;

public static class RoomEndpoint
{
  public static void MapRoomEndpoints(this WebApplication app)
  {
    var rooms = app.Services.GetRequiredService<RoomRegistry>();
    var stopping = app.Lifetime.ApplicationStopping;

    app.Map(
      "/create",
      async (HttpContext context) =>
      {
        if (await AcceptAsync(context) is not { } socket)
          return;

        var session = rooms.Create();
        await ServeAsync(
          socket,
          session,
          session?.HostToken,
          refusal: CloseReason.NoFreeRoom,
          stopping
        );
      }
    );

    app.Map(
      "/game/{roomId}",
      async (HttpContext context, string roomId, string? token) =>
      {
        if (await AcceptAsync(context) is not { } socket)
          return;

        await ServeAsync(
          socket,
          rooms.Find(roomId),
          token,
          refusal: CloseReason.RoomNotFound,
          stopping
        );
      }
    );
  }

  static async Task<WebSocket?> AcceptAsync(HttpContext context)
  {
    if (context.WebSockets.IsWebSocketRequest)
      return await context.WebSockets.AcceptWebSocketAsync();

    context.Response.StatusCode = StatusCodes.Status400BadRequest;
    await context.Response.WriteAsync("This address accepts only WebSocket connections");
    return null;
  }

  static async Task ServeAsync(
    WebSocket socket,
    RoomSession? session,
    string? token,
    CloseReason refusal,
    CancellationToken stopping
  )
  {
    var connection = new PlayerConnection(socket);
    using var _ = stopping.Register(() => connection.Close(CloseReason.ServerStopping));

    if (session?.Join(connection, token) is not { } player)
    {
      connection.Close(refusal);
      await connection.RunAsync(_ => { });
      return;
    }

    try
    {
      await connection.RunAsync(message => session.Handle(player, connection, message));
    }
    finally
    {
      session.Disconnect(player, connection);
    }
  }
}
