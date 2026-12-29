using System.Text;
using Harmonify.Messages;

namespace Harmonify.Tests;

public class ClientMessageTests
{
  const string Game = """
    {"gameId":"g1","roundNumber":2,"maxRounds":null,"phase":"pickingCategory","acceptsAnswers":true,"currentTeamId":"t",
     "combination":{"name":"?","points":12.5},"standings":[{"teamId":"t","score":1,"roundPoints":0}],
     "track":null}
    """;

  static ClientMessage? Parse(string json) => ClientMessage.Parse(Encoding.UTF8.GetBytes(json));

  public static TheoryData<string, ClientMessage> Valid =>
    new()
    {
      { """{"type":"changeName","data":{"nickname":"Żaneta"}}""", new ChangeName("Żaneta") },
      { """{"type":"createTeam","data":{"name":"A"}}""", new CreateTeam("A") },
      { """{"type":"joinTeam","data":{"teamId":"t"}}""", new JoinTeam("t") },
      { """{"type":"leaveTeam"}""", new LeaveTeam() },
      { """{"type":"removeTeam","data":{"teamId":"t"}}""", new RemoveTeam("t") },
      {
        """{"data":{"gameId":"g","roundNumber":1,"text":"x"},"type":"answer"}""",
        new SubmitAnswer("g", 1, "x")
      },
      { """{"type":"publishGame","data":null}""", new PublishGame(null) },
      { """{"type":"clearAnswers","data":null}""", new ClearAnswers() },
      { """{"type":"leave","data":{}}""", new Leave() },
      { """{"type":"closeRoom"}""", new CloseRoom() }
    };

  [Theory]
  [MemberData(nameof(Valid), DisableDiscoveryEnumeration = true)]
  public void Reads_every_message(string json, ClientMessage expected) =>
    Assert.Equal(expected, Parse(json));

  [Fact]
  public void Reads_the_whole_game_state()
  {
    var game = ((PublishGame)Parse($$"""{"type":"publishGame","data":{{Game}}}""")!).Game!;

    Assert.Equal(("g1", 2, null), (game.GameId, game.RoundNumber, game.MaxRounds));
    Assert.Equal(GamePhase.PickingCategory, game.Phase);
    Assert.Equal(new Combination("?", 12.5), game.Combination);
    Assert.Equal([new Standing("t", 1, 0)], game.Standings!);
  }

  [Theory]
  [InlineData("")]
  [InlineData("nonsense")]
  [InlineData("null")]
  [InlineData("[]")]
  [InlineData("{}")]
  [InlineData("""{"type":null}""")]
  [InlineData("""{"type":5}""")]
  [InlineData("""{"type":"dance"}""")]
  [InlineData("""{"type":"changeName"}""")]
  [InlineData("""{"type":"changeName","data":null}""")]
  [InlineData("""{"type":"changeName","data":{}}""")]
  [InlineData("""{"type":"changeName","data":{"nickname":null}}""")]
  [InlineData("""{"type":"changeName","data":{"nickname":"\ud800"}}""")]
  [InlineData("""{"type":"answer","data":{"gameId":"g","roundNumber":"1","text":"x"}}""")]
  [InlineData("""{"type":"publishGame"}""")]
  [InlineData("""{"type":"publishGame","data":{}}""")]
  public void Malformed_message_is_null(string json) => Assert.Null(Parse(json));

  [Theory]
  [InlineData("\"pickingCategory\"", "\"dancing\"")]
  [InlineData("\"pickingCategory\"", "1")]
  [InlineData("\"track\":null", "\"other\":null")]
  [InlineData("\"acceptsAnswers\":true,", "")]
  [InlineData("\"acceptsAnswers\":true", "\"acceptsAnswers\":null")]
  [InlineData("\"gameId\":\"g1\"", "\"gameId\":null")]
  [InlineData("\"name\":\"?\"", "\"name\":null")]
  public void Game_state_of_wrong_shape_is_null(string valid, string invalid) =>
    Assert.Null(Parse($$"""{"type":"publishGame","data":{{Game.Replace(valid, invalid)}}}"""));
}
