using System.Text.Json;

namespace Harmonify.Messages;

public abstract record ClientMessage
{
  /// <returns>null when the message is malformed or its type is unknown</returns>
  public static ClientMessage? Parse(ReadOnlySpan<byte> utf8)
  {
    try
    {
      var envelope = JsonSerializer.Deserialize<Envelope>(utf8, Json.Options);
      return envelope?.Type switch
      {
        "changeName" => Read<ChangeName>(envelope.Data),
        "createTeam" => Read<CreateTeam>(envelope.Data),
        "joinTeam" => Read<JoinTeam>(envelope.Data),
        "leaveTeam" => new LeaveTeam(),
        "removeTeam" => Read<RemoveTeam>(envelope.Data),
        "answer" => Read<SubmitAnswer>(envelope.Data),
        // An explicit null means "back to the lobby", a missing `data` is a mistake.
        "publishGame" when envelope.Data.ValueKind is not JsonValueKind.Undefined
          => new PublishGame(Read<GameState>(envelope.Data)),
        "clearAnswers" => new ClearAnswers(),
        "leave" => new Leave(),
        "closeRoom" => new CloseRoom(),
        _ => null
      };
    }
    catch (JsonException)
    {
      return null;
    }
  }

  static T? Read<T>(JsonElement data)
    where T : class =>
    data.ValueKind is JsonValueKind.Undefined ? null : data.Deserialize<T>(Json.Options);

  record Envelope(string Type, JsonElement Data = default);
}

public record ChangeName(string Nickname) : ClientMessage;

public record CreateTeam(string Name) : ClientMessage;

public record JoinTeam(string TeamId) : ClientMessage;

public record LeaveTeam : ClientMessage;

public record RemoveTeam(string TeamId) : ClientMessage;

public record SubmitAnswer(string GameId, int RoundNumber, string Text) : ClientMessage;

public record PublishGame(GameState? Game) : ClientMessage;

public record ClearAnswers : ClientMessage;

public record Leave : ClientMessage;

public record CloseRoom : ClientMessage;
