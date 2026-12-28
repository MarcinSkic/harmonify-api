using Harmonify.Messages;
using Harmonify.Rooms;

namespace Harmonify.Connections;

/// <summary>
/// A room together with its connections. Serializes all access to the room, sends its state after
/// every change and closes it when the host stays away for too long.
/// </summary>
public class RoomSession
{
  public static readonly TimeSpan HostAbsenceLimit = TimeSpan.FromMinutes(30);

  readonly Lock gate = new();
  readonly Room room;
  readonly TimeProvider time;
  readonly Action onClosed;
  readonly Dictionary<Player, PlayerConnection> connections = [];

  byte[] lastRoom = [];
  byte[] lastAnswers = [];
  ITimer? expiry;
  int hostAbsences;
  bool closed;

  public RoomSession(Room room, TimeProvider time, Action onClosed)
  {
    this.room = room;
    this.time = time;
    this.onClosed = onClosed;
    // Counts from the start, in case the host's connection breaks before it gets here.
    StartExpiry();
  }

  public string RoomId => room.Id;
  public string HostToken => room.Host.Token;

  /// <returns>null when the room has been closed in the meantime</returns>
  public Player? Join(PlayerConnection connection, string? token)
  {
    lock (gate)
    {
      if (closed)
        return null;

      var player = room.Connect(token);
      if (connections.TryGetValue(player, out var previous))
        previous.Close(CloseReason.Replaced);
      connections[player] = connection;
      if (player.IsHost)
        expiry?.Dispose();

      connection.Send(ServerMessage.Joined(room.Id, player.Id, player.Token, player.IsHost));
      Broadcast(newcomer: player);
      return player;
    }
  }

  public void Handle(Player sender, PlayerConnection connection, ClientMessage? message)
  {
    lock (gate)
    {
      // The connection may have been replaced or closed while the message was on its way.
      if (!IsCurrent(sender, connection))
        return;

      var error = message is null ? ErrorCode.InvalidMessage : room.Handle(sender, message);
      if (error is not null)
      {
        connection.Send(ServerMessage.Error(error.Value));
        return;
      }

      if (message is CloseRoom)
      {
        Close();
        return;
      }

      if (message is Leave)
      {
        connections.Remove(sender);
        connection.Close(CloseReason.Finished);
      }

      Broadcast();
    }
  }

  public void Disconnect(Player player, PlayerConnection connection)
  {
    lock (gate)
    {
      // A replaced connection ends late, when its player is already back on the new one.
      if (!IsCurrent(player, connection))
        return;

      connections.Remove(player);
      room.Disconnect(player);
      if (player.IsHost)
        StartExpiry();
      Broadcast();
    }
  }

  bool IsCurrent(Player player, PlayerConnection connection) =>
    connections.GetValueOrDefault(player) == connection;

  /// <summary>Sends what differs from the last broadcast; a newcomer gets everything regardless.</summary>
  void Broadcast(Player? newcomer = null)
  {
    var state = ServerMessage.Room(room.GetState());
    var stateChanged = !state.AsSpan().SequenceEqual(lastRoom);
    lastRoom = state;
    foreach (var (player, connection) in connections)
      if (stateChanged || player == newcomer)
        connection.Send(state);

    var answers = ServerMessage.Answers(room.Answers);
    var answersChanged = !answers.AsSpan().SequenceEqual(lastAnswers);
    lastAnswers = answers;
    if (
      (answersChanged || newcomer == room.Host)
      && connections.TryGetValue(room.Host, out var hostConnection)
    )
      hostConnection.Send(answers);
  }

  void StartExpiry()
  {
    var absence = ++hostAbsences;
    expiry = time.CreateTimer(
      _ => Expire(absence),
      null,
      HostAbsenceLimit,
      Timeout.InfiniteTimeSpan
    );
  }

  void Expire(int absence)
  {
    lock (gate)
    {
      // The host may have come back just as the timer fired.
      if (!closed && !room.Host.Connected && absence == hostAbsences)
        Close();
    }
  }

  void Close()
  {
    closed = true;
    expiry?.Dispose();
    foreach (var connection in connections.Values)
      connection.Close(CloseReason.RoomClosed);
    connections.Clear();
    onClosed();
  }
}
