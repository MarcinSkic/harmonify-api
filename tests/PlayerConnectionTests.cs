using Harmonify.Connections;

namespace Harmonify.Tests;

public class PlayerConnectionTests
{
  [Fact]
  public async Task Client_that_does_not_keep_up_is_disconnected()
  {
    var connection = new PlayerConnection(new StalledWebSocket());
    var running = connection.RunAsync(_ => { });

    // One more may be in the hands of the writer.
    for (var i = 0; i < PlayerConnection.QueueCapacity + 2; i++)
      connection.Send([1]);

    await running.WaitAsync(TimeSpan.FromSeconds(20));
  }
}
