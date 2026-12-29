using Harmonify.Connections;
using Harmonify.Messages;
using Harmonify.Rooms;
using Microsoft.Extensions.Time.Testing;

namespace Harmonify.Tests;

public class RoomSessionTests
{
  readonly RoomSession session = new(new Room("1234"), new FakeTimeProvider(), onClosed: () => { });

  static PlayerConnection NewConnection() => new(new StalledWebSocket());

  [Fact]
  public void Late_end_of_a_replaced_connection_changes_nothing()
  {
    var (first, second) = (NewConnection(), NewConnection());
    var player = session.Join(first, null)!;
    Assert.Same(player, session.Join(second, player.Token));

    session.Handle(player, first, new ChangeName("Stale"));
    session.Disconnect(player, first);

    Assert.NotEqual("Stale", player.Nickname);
    Assert.True(player.Connected);
    session.Disconnect(player, second);
    Assert.False(player.Connected);
  }

  [Fact]
  public void Closed_room_lets_nobody_in()
  {
    var connection = NewConnection();
    var host = session.Join(connection, session.HostToken)!;
    session.Handle(host, connection, new CloseRoom());

    Assert.Null(session.Join(NewConnection(), host.Token));
  }
}
