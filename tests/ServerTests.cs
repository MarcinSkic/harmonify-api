using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Harmonify.Connections;

namespace Harmonify.Tests;

public sealed class ServerTests : IDisposable
{
  readonly TestServer server = new();

  public void Dispose() => server.Dispose();

  static object Game(
    string phase,
    int round = 1,
    object? track = null,
    bool acceptsAnswers = true
  ) =>
    new
    {
      gameId = "g1",
      roundNumber = round,
      maxRounds = 10,
      phase,
      acceptsAnswers,
      currentTeamId = (string?)null,
      combination = new { name = "Rock, ?", points = 100 },
      standings = Array.Empty<object>(),
      track
    };

  static object Answer(string text, int round = 1) =>
    new
    {
      gameId = "g1",
      roundNumber = round,
      text
    };

  static JsonArray Players(JsonNode room) => room["players"]!.AsArray();

  static JsonNode? Player(JsonNode room, TestClient client) =>
    Players(room).SingleOrDefault(p => (string)p!["id"]! == client.PlayerId);

  static string TeamOf(JsonNode room, TestClient client) =>
    (string)Player(room, client)!["teamId"]!;

  /// <summary>Host and two players, each in a team of their own.</summary>
  async Task<(TestClient Host, TestClient A, TestClient B, JsonNode Room)> TwoTeamsAsync()
  {
    var host = await server.CreateRoomAsync();
    var a = await server.JoinAsync(host.RoomId);
    var b = await server.JoinAsync(host.RoomId);
    await a.SendAsync("createTeam", new { name = "Żółwie" });
    await b.SendAsync("createTeam", new { name = "Łosie" });
    var room = await host.UntilAsync("room", r => r["teams"]!.AsArray().Count == 2);
    return (host, a, b, room);
  }

  [Fact]
  public async Task Health_answers_200()
  {
    using var http = server.CreateClient();
    Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/health")).StatusCode);
    Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/create")).StatusCode);
  }

  [Fact]
  public async Task Connection_from_any_origin_is_accepted()
  {
    using var host = await TestClient.OpenAsync(server.Address("/create"), "https://example.com");
    await host.UntilAsync("joined");
  }

  [Fact]
  public async Task Host_and_two_teams_play_a_round()
  {
    var (host, a, b, room) = await TwoTeamsAsync();
    Assert.True((bool)host.Joined["isHost"]!);
    Assert.False((bool)a.Joined["isHost"]!);
    Assert.Equal(2, Players(room).Count);

    await host.SendAsync("publishGame", Game("playing"));
    await a.UntilAsync("room", r => r["game"] is not null);
    await b.UntilAsync("room", r => r["game"] is not null);

    await b.SendAsync("answer", Answer("Małgośka"));
    await a.UntilAsync("room", r => r["answeredTeamIds"]!.AsArray().Count == 1);
    await a.SendAsync("answer", Answer("Hej sokoły"));
    room = await b.UntilAsync("room", r => r["answeredTeamIds"]!.AsArray().Count == 2);
    Assert.Equal(
      [TeamOf(room, b), TeamOf(room, a)],
      room["answeredTeamIds"]!.AsArray().Select(id => (string)id!)
    );

    await b.SendAsync("answer", Answer("second"));
    await b.ExpectErrorAsync("alreadyAnswered");

    var answers = await host.UntilAsync("answers", list => list.AsArray().Count == 2);
    Assert.Equal(
      [(b.PlayerId, "Małgośka"), (a.PlayerId, "Hej sokoły")],
      answers.AsArray().Select(x => ((string)x!["playerId"]!, (string)x["text"]!))
    );
    Assert.Equal((string)Player(room, b)!["nickname"]!, (string)answers[0]!["nickname"]!);
    Assert.Equal(TeamOf(room, b), (string)answers[0]!["teamId"]!);

    await host.SendAsync("publishGame", Game("playing", round: 2));
    Assert.Empty((await host.UntilAsync("answers")).AsArray());
    await a.UntilAsync("room", r => r["answeredTeamIds"]!.AsArray().Count == 0);
    await a.SendAsync("answer", Answer("x", round: 2));
    await host.UntilAsync("answers", list => list.AsArray().Count == 1);

    await host.SendAsync("clearAnswers");
    Assert.Empty((await host.UntilAsync("answers")).AsArray());
  }

  [Fact]
  public async Task Players_get_neither_answers_nor_tokens_nor_an_early_track()
  {
    var (host, a, b, _) = await TwoTeamsAsync();
    var track = new
    {
      title = "Secret",
      artist = (string?)null,
      album = (string?)null,
      coverUrl = (string?)null
    };

    await host.SendAsync("publishGame", Game("pickingCategory", track: track));
    await host.SendAsync("publishGame", Game("playing", track: track));
    await a.UntilAsync("room", r => (string?)r["game"]?["phase"] == "playing");
    await a.SendAsync("answer", Answer("Private"));
    await host.UntilAsync("answers", list => list.AsArray().Count == 1);
    await host.CatchUpAsync();
    foreach (var player in new[] { a, b })
    {
      await player.CatchUpAsync();
      Assert.DoesNotContain("answers", player.ReceivedTypes);
      var all = string.Join('\n', player.Received.Select(m => m.ToJsonString()));
      Assert.DoesNotContain("Secret", all);
      Assert.DoesNotContain("Private", all);
      Assert.DoesNotContain(host.Token, all);
      Assert.DoesNotContain(player == a ? b.Token : a.Token, all);
    }
    Assert.DoesNotContain(a.Token, string.Join('\n', host.Received.Select(m => m.ToJsonString())));

    await host.SendAsync("publishGame", Game("scoring", track: track));
    var room = await a.UntilAsync("room");
    Assert.Equal("Secret", (string)room["game"]!["track"]!["title"]!);
  }

  [Fact]
  public async Task Player_and_host_come_back_to_the_same_state()
  {
    var (host, a, b, _) = await TwoTeamsAsync();
    await host.SendAsync("publishGame", Game("playing"));
    await a.UntilAsync("room", r => r["game"] is not null);
    await a.SendAsync("answer", Answer("x"));
    await host.UntilAsync("answers", list => list.AsArray().Count == 1);
    var before = await b.UntilAsync("room", r => r["answeredTeamIds"]!.AsArray().Count == 1);

    a.Abort();
    var away = await b.UntilAsync("room");
    Assert.False((bool)Player(away, a)!["connected"]!);
    Assert.Equal(TeamOf(before, a), TeamOf(away, a));
    var returned = await server.JoinAsync(host.RoomId, a.Token);
    Assert.Equal(a.PlayerId, returned.PlayerId);
    Assert.Equal(a.Token, returned.Token);
    Assert.True(JsonNode.DeepEquals(before, await returned.UntilAsync("room")));
    Assert.True(JsonNode.DeepEquals(before, await b.UntilAsync("room")));

    await host.CloseAsync();
    Assert.False((bool)(await b.UntilAsync("room"))["hostConnected"]!);
    var returnedHost = await server.JoinAsync(host.RoomId, host.Token);
    Assert.True((bool)returnedHost.Joined["isHost"]!);
    Assert.True(JsonNode.DeepEquals(before, await returnedHost.UntilAsync("room")));
    Assert.Single((await returnedHost.UntilAsync("answers")).AsArray());

    await returnedHost.SendAsync("clearAnswers");
    await b.UntilAsync("room", r => r["answeredTeamIds"]!.AsArray().Count == 0);
  }

  [Fact]
  public async Task Second_connection_with_the_same_token_replaces_the_first()
  {
    var host = await server.CreateRoomAsync();
    var first = await server.JoinAsync(host.RoomId);
    var second = await server.JoinAsync(host.RoomId, first.Token);

    Assert.Equal(4001, await first.UntilClosedAsync());

    await second.SendAsync("changeName", new { nickname = "Ania" });
    var room = await host.UntilAsync(
      "room",
      r => Players(r) is [var p] && (string)p!["nickname"]! == "Ania"
    );
    Assert.True((bool)Player(room, second)!["connected"]!);
  }

  [Fact]
  public async Task Room_is_sent_only_when_something_changed()
  {
    var host = await server.CreateRoomAsync();
    var player = await server.JoinAsync(host.RoomId);
    await host.SendAsync("publishGame", Game("playing"));
    await player.UntilAsync("room", r => r["game"] is not null);
    await host.CatchUpAsync();
    var (hostCount, playerCount) = (host.Received.Count, player.Received.Count);

    await host.SendAsync("publishGame", Game("playing"));
    await host.SendAsync("clearAnswers");
    await host.CatchUpAsync();
    await player.CatchUpAsync();

    // Only the error that CatchUpAsync asks for.
    Assert.Equal(hostCount + 1, host.Received.Count);
    Assert.Equal(playerCount + 1, player.Received.Count);
  }

  [Fact]
  public async Task Errors_go_to_the_sender_and_the_connection_stays()
  {
    var (host, a, b, room) = await TwoTeamsAsync();
    await a.CatchUpAsync();

    await a.SendAsync("clearAnswers");
    await a.ExpectErrorAsync("forbidden");
    await a.SendAsync("dance");
    await a.ExpectErrorAsync("invalidMessage");
    await a.SendAsync("createTeam", new { name = "Łosie" });
    await a.ExpectErrorAsync("nameTaken");
    await a.SendAsync("joinTeam", new { teamId = "nope" });
    await a.ExpectErrorAsync("teamNotFound");
    await a.SendAsync("answer", Answer("x"));
    await a.ExpectErrorAsync("answerClosed");

    await host.SendAsync("publishGame", Game("playing"));
    await a.UntilAsync("room", r => r["game"] is not null);
    await a.SendAsync("joinTeam", new { teamId = TeamOf(room, b) });
    await a.ExpectErrorAsync("teamLocked");

    await b.UntilAsync("room", r => r["game"] is not null);
    Assert.DoesNotContain("error", b.ReceivedTypes);
  }

  [Fact]
  public async Task Accepting_answers_is_required_and_passed_on()
  {
    var host = await server.CreateRoomAsync();
    var player = await server.JoinAsync(host.RoomId);
    await host.CatchUpAsync();

    var incomplete = JsonSerializer.SerializeToNode(Game("playing"))!.AsObject();
    incomplete.Remove("acceptsAnswers");
    await host.SendAsync("publishGame", incomplete);
    await host.ExpectErrorAsync("invalidMessage");

    await host.SendAsync("publishGame", Game("playing", acceptsAnswers: false));
    var room = await player.UntilAsync("room", r => r["game"] is not null);
    Assert.False((bool)room["game"]!["acceptsAnswers"]!);
  }

  [Theory]
  [InlineData(1)]
  [InlineData(7)]
  public async Task Polish_characters_survive_fragmentation(int fragmentSize)
  {
    var host = await server.CreateRoomAsync();
    var player = await server.JoinAsync(host.RoomId);
    // Raw UTF-8: the serializer would escape the characters.
    var message = """{"type":"changeName","data":{"nickname":"Zażółć gęślą jaźń 🎵"}}""";

    await player.SendRawAsync(Encoding.UTF8.GetBytes(message), fragmentSize);

    await host.UntilAsync(
      "room",
      r => Players(r) is [var p] && (string)p!["nickname"]! == "Zażółć gęślą jaźń 🎵"
    );
  }

  [Fact]
  public async Task Too_large_and_binary_messages_are_invalid_but_the_connection_stays()
  {
    var host = await server.CreateRoomAsync();
    await host.CatchUpAsync();
    var message = """{"type":"createTeam","data":{"name":"A"}}""";
    var limit = PlayerConnection.MaxMessageBytes;

    await host.SendRawAsync(message.PadRight(limit + 1));
    await host.ExpectErrorAsync("invalidMessage");
    await host.SendRawAsync(Encoding.UTF8.GetBytes(message.PadRight(5_000_000)), 100_000);
    await host.ExpectErrorAsync("invalidMessage");
    await host.SendRawAsync(Encoding.UTF8.GetBytes(message), type: WebSocketMessageType.Binary);
    await host.ExpectErrorAsync("invalidMessage");

    await host.SendRawAsync(message.PadRight(limit));
    var room = await host.UntilAsync("room");
    Assert.Single(room["teams"]!.AsArray());
  }

  [Fact]
  public async Task Many_clients_sending_at_once_end_up_with_the_same_state()
  {
    const int messagesEach = 15;
    var host = await server.CreateRoomAsync();
    var clients = await Task.WhenAll(
      Enumerable.Range(0, 12).Select(_ => server.JoinAsync(host.RoomId))
    );

    var sending = clients.Select(
      async (client, i) =>
      {
        for (var n = 1; n <= messagesEach; n++)
          await client.SendAsync("changeName", new { nickname = $"player {i} name {n}" });
      }
    );
    var reading = clients
      .Append(host)
      .Select(client =>
        client.UntilAsync(
          "room",
          r =>
            Players(r).Count == clients.Length
            && Players(r).All(p => ((string)p!["nickname"]!).EndsWith($" name {messagesEach}"))
        )
      )
      .ToArray();
    await Task.WhenAll(sending);
    var rooms = await Task.WhenAll(reading);

    Assert.All(rooms, room => Assert.True(JsonNode.DeepEquals(rooms[0], room)));
    Assert.DoesNotContain("error", clients.SelectMany(c => c.ReceivedTypes));
  }

  [Fact]
  public async Task Player_who_leaves_disappears()
  {
    var host = await server.CreateRoomAsync();
    var player = await server.JoinAsync(host.RoomId);
    await host.UntilAsync("room", r => Players(r).Count == 1);

    await player.SendAsync("leave");

    Assert.Equal(1000, await player.UntilClosedAsync());
    await host.UntilAsync("room", r => Players(r).Count == 0);
  }

  [Fact]
  public async Task Closed_room_disconnects_everybody_and_stops_existing()
  {
    var host = await server.CreateRoomAsync();
    var player = await server.JoinAsync(host.RoomId);

    await host.SendAsync("closeRoom");

    Assert.Equal(4000, await host.UntilClosedAsync());
    Assert.Equal(4000, await player.UntilClosedAsync());
    using var late = await TestClient.OpenAsync(server.Address($"/game/{host.RoomId}"));
    Assert.Equal(4004, await late.UntilClosedAsync());
    Assert.Empty(late.Received);
  }

  [Fact]
  public async Task Room_expires_30_minutes_after_the_host_disconnects()
  {
    var host = await server.CreateRoomAsync();
    var player = await server.JoinAsync(host.RoomId);

    host.Abort();
    await player.UntilAsync("room", r => !(bool)r["hostConnected"]!);
    server.Time.Advance(TimeSpan.FromMinutes(29));
    await player.CatchUpAsync();
    server.Time.Advance(TimeSpan.FromMinutes(1));

    Assert.Equal(4000, await player.UntilClosedAsync());
    using var late = await TestClient.OpenAsync(
      server.Address($"/game/{host.RoomId}?token={host.Token}")
    );
    Assert.Equal(4004, await late.UntilClosedAsync());
  }

  [Fact]
  public async Task Return_of_the_host_cancels_the_expiry()
  {
    var host = await server.CreateRoomAsync();
    var player = await server.JoinAsync(host.RoomId);

    host.Abort();
    await player.UntilAsync("room", r => !(bool)r["hostConnected"]!);
    server.Time.Advance(TimeSpan.FromMinutes(29));
    var returned = await server.JoinAsync(host.RoomId, host.Token);
    server.Time.Advance(TimeSpan.FromHours(5));
    await player.CatchUpAsync();

    // The next absence counts from zero.
    returned.Abort();
    await player.UntilAsync("room", r => !(bool)r["hostConnected"]!);
    server.Time.Advance(TimeSpan.FromMinutes(29));
    await player.CatchUpAsync();
    server.Time.Advance(TimeSpan.FromMinutes(1));
    Assert.Equal(4000, await player.UntilClosedAsync());
  }

  [Fact]
  public async Task Stopping_server_closes_connections()
  {
    var host = await server.CreateRoomAsync();
    server.StopApplication();
    Assert.Equal(1001, await host.UntilClosedAsync());
  }

  [Fact]
  public async Task Token_is_never_logged()
  {
    var host = await server.CreateRoomAsync();
    var player = await server.JoinAsync(host.RoomId);
    var returned = await server.JoinAsync(host.RoomId, player.Token);
    await player.UntilClosedAsync();
    returned.Abort();
    await host.UntilAsync("room", r => Players(r) is [var p] && !(bool)p!["connected"]!);

    var logs = server.Logs.Text;
    Assert.Contains($"/game/{host.RoomId}", logs);
    Assert.DoesNotContain(player.Token, logs);
    Assert.DoesNotContain(host.Token, logs);
  }
}
