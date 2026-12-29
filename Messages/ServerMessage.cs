using System.Text.Json;

namespace Harmonify.Messages;

public static class ServerMessage
{
  public static byte[] Joined(string roomId, string playerId, string token, bool isHost) =>
    Write(
      "joined",
      new
      {
        roomId,
        playerId,
        token,
        isHost
      }
    );

  public static byte[] Room(RoomState room) => Write("room", room);

  public static byte[] Answers(IReadOnlyList<Answer> answers) => Write("answers", answers);

  public static byte[] Error(ErrorCode code) =>
    Write("error", new { code, message = Describe(code) });

  static byte[] Write(string type, object data) =>
    JsonSerializer.SerializeToUtf8Bytes(new { type, data }, Json.Options);

  static string Describe(ErrorCode code) =>
    code switch
    {
      ErrorCode.Forbidden => "You are not allowed to do this",
      ErrorCode.InvalidMessage => "The message is malformed or has invalid values",
      ErrorCode.NameTaken => "This name is already taken",
      ErrorCode.TeamNotFound => "There is no such team",
      ErrorCode.TeamLocked => "Teams cannot be changed during the game",
      ErrorCode.AnswerClosed => "Answers are not accepted right now",
      ErrorCode.AlreadyAnswered => "Your team has already answered",
      _ => throw new ArgumentOutOfRangeException(nameof(code))
    };
}

public enum ErrorCode
{
  Forbidden,
  InvalidMessage,
  NameTaken,
  TeamNotFound,
  TeamLocked,
  AnswerClosed,
  AlreadyAnswered
}

public record RoomState(
  string Id,
  bool HostConnected,
  IEnumerable<PlayerState> Players,
  IEnumerable<Team> Teams,
  GameState? Game,
  IEnumerable<string> AnsweredTeamIds
);

public record PlayerState(string Id, string Nickname, bool Connected, string? TeamId);

public record Team(string Id, string Name);

public record Answer(string TeamId, string PlayerId, string Nickname, string Text);
