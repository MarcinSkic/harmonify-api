using Harmonify.Connections;
using Harmonify.Rooms;

var builder = WebApplication.CreateBuilder(args);

// Request logging prints the query string, which carries the player's secret token.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RoomRegistry>();

var app = builder.Build();

// The pings keep proxies from dropping quiet connections; a missing pong reveals a phone that went to sleep.
app.UseWebSockets(
  new WebSocketOptions
  {
    KeepAliveInterval = TimeSpan.FromSeconds(20),
    KeepAliveTimeout = TimeSpan.FromSeconds(20)
  }
);

app.MapGet("/health", () => Results.Ok());
app.MapRoomEndpoints();

app.Run();
