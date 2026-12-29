using Harmonify.Connections;
using Harmonify.Rooms;
using Microsoft.Extensions.Time.Testing;

namespace Harmonify.Tests;

public class RoomRegistryTests
{
  readonly FakeTimeProvider time = new();
  readonly RoomRegistry rooms;

  public RoomRegistryTests() => rooms = new RoomRegistry(time);

  [Fact]
  public void Room_the_host_never_entered_expires()
  {
    var id = rooms.Create()!.RoomId;

    time.Advance(RoomSession.HostAbsenceLimit - TimeSpan.FromSeconds(1));
    Assert.NotNull(rooms.Find(id));
    time.Advance(TimeSpan.FromSeconds(1));
    Assert.Null(rooms.Find(id));
  }

  [Fact]
  public void Codes_are_four_digits_and_unique_until_they_run_out()
  {
    var ids = Enumerable.Range(0, 10_000).Select(_ => rooms.Create()!.RoomId).ToHashSet();

    Assert.Equal(10_000, ids.Count);
    Assert.All(ids, id => Assert.Matches("^[0-9]{4}$", id));
    Assert.Null(rooms.Create());

    time.Advance(RoomSession.HostAbsenceLimit);
    Assert.NotNull(rooms.Create());
  }
}
