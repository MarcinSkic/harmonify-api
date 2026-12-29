using Harmonify.Helpers;
using Harmonify.Messages;

namespace Harmonify.Rooms;

/// <summary>
/// State and rules of one room. Knows nothing about sockets or time and is not thread-safe:
/// <see cref="Connections.RoomSession"/> serializes the access.
/// </summary>
public class Room(string id)
{
  readonly List<Player> players = [];
  readonly List<Team> teams = [];
  readonly List<Answer> answers = [];
  GameState? game;

  public string Id { get; } = id;
  public Player Host { get; } = new("", isHost: true);

  /// <summary>Answers of the current round in the order of arrival.</summary>
  public IReadOnlyList<Answer> Answers => answers;

  bool IsLobby => game is null or { Phase: GamePhase.Finished };

  public RoomState GetState() =>
    new(
      Id,
      Host.Connected,
      players.Select(p => new PlayerState(p.Id, p.Nickname, p.Connected, p.TeamId)).ToArray(),
      teams.ToArray(),
      game,
      answers.Select(a => a.TeamId).ToArray()
    );

  /// <summary>The owner of the token comes back; anyone else enters as a new spectator.</summary>
  public Player Connect(string? token)
  {
    var player = players.Prepend(Host).FirstOrDefault(p => p.Token == token);
    if (player is null)
    {
      player = new Player(GetFreeNickname());
      players.Add(player);
    }

    player.Connected = true;
    return player;
  }

  public void Disconnect(Player player) => player.Connected = false;

  /// <returns>null when the message was accepted</returns>
  public ErrorCode? Handle(Player sender, ClientMessage message) =>
    message switch
    {
      ChangeName m when !sender.IsHost => ChangeNickname(sender, m.Nickname.Trim()),
      CreateTeam m => AddTeam(sender, m.Name.Trim()),
      JoinTeam m when !sender.IsHost => EnterTeam(sender, m.TeamId),
      LeaveTeam when !sender.IsHost => ExitTeam(sender),
      RemoveTeam m when sender.IsHost => DeleteTeam(m.TeamId),
      SubmitAnswer m when !sender.IsHost => AddAnswer(sender, m),
      PublishGame m when sender.IsHost => SetGame(m.Game),
      ClearAnswers when sender.IsHost => DropAnswers(),
      Leave when !sender.IsHost => RemovePlayer(sender),
      CloseRoom when sender.IsHost => null, // the session closes the connections
      _ => ErrorCode.Forbidden
    };

  ErrorCode? ChangeNickname(Player player, string nickname)
  {
    if (nickname.Length is < 2 or > 50)
      return ErrorCode.InvalidMessage;
    if (players.Any(p => p != player && p.Nickname == nickname))
      return ErrorCode.NameTaken;

    player.Nickname = nickname;
    return null;
  }

  ErrorCode? AddTeam(Player creator, string name)
  {
    if (!creator.IsHost && !IsLobby)
      return ErrorCode.TeamLocked;
    if (name.Length is < 1 or > 50)
      return ErrorCode.InvalidMessage;
    if (teams.Any(t => t.Name == name))
      return ErrorCode.NameTaken;

    var team = new Team(Guid.NewGuid().ToString("N"), name);
    teams.Add(team);
    if (!creator.IsHost)
      creator.TeamId = team.Id;
    return null;
  }

  ErrorCode? EnterTeam(Player player, string teamId)
  {
    if (!IsLobby && player.TeamId is not null)
      return ErrorCode.TeamLocked;
    if (teams.All(t => t.Id != teamId))
      return ErrorCode.TeamNotFound;

    player.TeamId = teamId;
    return null;
  }

  ErrorCode? ExitTeam(Player player)
  {
    if (!IsLobby)
      return ErrorCode.TeamLocked;

    player.TeamId = null;
    return null;
  }

  ErrorCode? DeleteTeam(string teamId)
  {
    if (!IsLobby)
      return ErrorCode.TeamLocked;
    if (teams.RemoveAll(t => t.Id == teamId) == 0)
      return ErrorCode.TeamNotFound;

    foreach (var player in players.Where(p => p.TeamId == teamId))
      player.TeamId = null;
    return null;
  }

  ErrorCode? AddAnswer(Player player, SubmitAnswer answer)
  {
    var text = answer.Text.Trim();
    if (text.Length is < 1 or > 200)
      return ErrorCode.InvalidMessage;
    if (player.TeamId is null)
      return ErrorCode.Forbidden;
    if (
      game is not { Phase: GamePhase.Playing, AcceptsAnswers: true }
      || game.GameId != answer.GameId
      || game.RoundNumber != answer.RoundNumber
    )
      return ErrorCode.AnswerClosed;
    if (answers.Any(a => a.TeamId == player.TeamId))
      return ErrorCode.AlreadyAnswered;

    answers.Add(new Answer(player.TeamId, player.Id, player.Nickname, text));
    return null;
  }

  ErrorCode? SetGame(GameState? next)
  {
    if (next is not null && !next.IsValid())
      return ErrorCode.InvalidMessage;

    if (next?.GameId != game?.GameId || next?.RoundNumber != game?.RoundNumber)
      answers.Clear();

    // Nobody may learn the track early, even if the host sends it by mistake.
    game = next is { Phase: GamePhase.PickingCategory or GamePhase.Playing }
      ? next with
      {
        Track = null
      }
      : next;
    return null;
  }

  ErrorCode? DropAnswers()
  {
    answers.Clear();
    return null;
  }

  ErrorCode? RemovePlayer(Player player)
  {
    players.Remove(player);
    return null;
  }

  string GetFreeNickname()
  {
    string nickname;
    do nickname = NameGenerator.GetName();
    while (players.Any(p => p.Nickname == nickname));
    return nickname;
  }
}
