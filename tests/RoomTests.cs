using Harmonify.Messages;
using Harmonify.Rooms;

namespace Harmonify.Tests;

public class RoomTests
{
  readonly Room room = new("1234");

  static GameState Game(
    GamePhase phase = GamePhase.Playing,
    string gameId = "g1",
    int round = 1,
    TrackInfo? track = null
  ) => new(gameId, round, 10, phase, true, null, new("Rock, ?", 100), [], track);

  static readonly TrackInfo Track = new("Title", "Artist", null, null);

  void Ok(Player sender, ClientMessage message) => Assert.Null(room.Handle(sender, message));

  void Fails(ErrorCode code, Player sender, ClientMessage message)
  {
    var before = ServerMessage.Room(room.GetState());
    Assert.Equal(code, room.Handle(sender, message));
    Assert.Equal(before, ServerMessage.Room(room.GetState()));
  }

  Player Spectator() => room.Connect(null);

  Player PlayerInTeam(string teamName)
  {
    var player = Spectator();
    Ok(player, new CreateTeam(teamName));
    return player;
  }

  string TeamId(string name) => room.GetState().Teams.Single(t => t.Name == name).Id;

  // Entering

  [Fact]
  public void New_player_is_a_connected_spectator_with_a_unique_nickname()
  {
    var players = Enumerable.Range(0, 200).Select(_ => Spectator()).ToList();

    Assert.All(room.GetState().Players, p => Assert.True(p.Connected && p.TeamId is null));
    Assert.Equal(200, players.Select(p => p.Nickname).Distinct().Count());
    Assert.Equal(200, players.Select(p => p.Token).Distinct().Count());
  }

  [Fact]
  public void Host_is_not_among_the_players()
  {
    Assert.False(room.GetState().HostConnected);
    Assert.Same(room.Host, room.Connect(room.Host.Token));

    Assert.True(room.GetState().HostConnected);
    Assert.Empty(room.GetState().Players);
  }

  [Fact]
  public void Token_brings_the_same_player_back_with_the_team()
  {
    var player = PlayerInTeam("A");
    room.Disconnect(player);
    var away = Assert.Single(room.GetState().Players);
    Assert.False(away.Connected);
    Assert.Equal(TeamId("A"), away.TeamId);

    Assert.Same(player, room.Connect(player.Token));
    Assert.True(Assert.Single(room.GetState().Players).Connected);
  }

  [Theory]
  [InlineData("")]
  [InlineData("unknown")]
  public void Unknown_token_enters_as_a_new_spectator(string token)
  {
    var known = Spectator();
    Assert.NotSame(known, room.Connect(token));
    Assert.Equal(2, room.GetState().Players.Count());
  }

  [Fact]
  public void Id_and_token_of_another_room_do_not_bring_anyone_back()
  {
    var player = Spectator();
    var stranger = new Room("9999").Connect(null);

    Assert.False(room.Connect(room.Host.Id).IsHost);
    Assert.NotSame(player, room.Connect(player.Id));
    Assert.NotSame(stranger, room.Connect(stranger.Token));
  }

  // changeName

  [Theory]
  [InlineData(2)]
  [InlineData(50)]
  public void Nickname_of_allowed_length_is_set(int length)
  {
    var player = Spectator();
    Ok(player, new ChangeName(new string('ż', length)));
    Assert.Equal(new string('ż', length), player.Nickname);
  }

  [Theory]
  [InlineData("")]
  [InlineData("a")]
  [InlineData("  a  ")]
  [InlineData("123456789012345678901234567890123456789012345678901")]
  public void Nickname_of_wrong_length_is_invalid(string nickname) =>
    Fails(ErrorCode.InvalidMessage, Spectator(), new ChangeName(nickname));

  [Fact]
  public void Nickname_has_to_be_unique_but_ones_own_is_fine()
  {
    var ania = Spectator();
    Ok(ania, new ChangeName("Ania"));
    Ok(ania, new ChangeName(" Ania "));
    Fails(ErrorCode.NameTaken, Spectator(), new ChangeName("Ania"));
  }

  // createTeam

  [Fact]
  public void Player_enters_the_team_they_create_and_leaves_the_previous_one()
  {
    var player = PlayerInTeam("A");
    Assert.Equal(TeamId("A"), player.TeamId);
    Ok(player, new CreateTeam("B"));
    Assert.Equal(TeamId("B"), player.TeamId);
  }

  [Theory]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData("123456789012345678901234567890123456789012345678901")]
  public void Team_name_of_wrong_length_is_invalid(string name) =>
    Fails(ErrorCode.InvalidMessage, Spectator(), new CreateTeam(name));

  [Fact]
  public void Team_name_has_to_be_unique()
  {
    Ok(room.Host, new CreateTeam("A"));
    Fails(ErrorCode.NameTaken, room.Host, new CreateTeam("A"));
    Fails(ErrorCode.NameTaken, Spectator(), new CreateTeam(" A "));
  }

  [Fact]
  public void Only_the_host_creates_teams_during_the_game()
  {
    var player = Spectator();
    Ok(room.Host, new PublishGame(Game()));

    Fails(ErrorCode.TeamLocked, player, new CreateTeam("A"));
    Ok(room.Host, new CreateTeam("A"));

    Ok(room.Host, new PublishGame(Game(GamePhase.Finished)));
    Ok(player, new CreateTeam("B"));
  }

  // joinTeam, leaveTeam, removeTeam

  [Fact]
  public void Players_change_teams_freely_in_the_lobby()
  {
    var player = PlayerInTeam("A");
    Ok(room.Host, new CreateTeam("B"));

    Ok(player, new JoinTeam(TeamId("B")));
    Assert.Equal(TeamId("B"), player.TeamId);
    Ok(player, new LeaveTeam());
    Assert.Null(player.TeamId);
    Ok(player, new LeaveTeam());
  }

  [Fact]
  public void Teams_are_locked_during_the_game_except_for_spectators_joining()
  {
    var player = PlayerInTeam("A");
    var spectator = Spectator();
    Ok(room.Host, new CreateTeam("B"));
    Ok(room.Host, new PublishGame(Game()));

    Fails(ErrorCode.TeamLocked, player, new JoinTeam(TeamId("B")));
    Fails(ErrorCode.TeamLocked, player, new LeaveTeam());
    Fails(ErrorCode.TeamLocked, room.Host, new RemoveTeam(TeamId("A")));
    Ok(spectator, new JoinTeam(TeamId("B")));
    Fails(ErrorCode.TeamLocked, spectator, new JoinTeam(TeamId("A")));

    Ok(room.Host, new PublishGame(null));
    Ok(player, new JoinTeam(TeamId("B")));
  }

  [Fact]
  public void Missing_team_is_reported()
  {
    Fails(ErrorCode.TeamNotFound, Spectator(), new JoinTeam("nope"));
    Fails(ErrorCode.TeamNotFound, room.Host, new RemoveTeam("nope"));
  }

  [Fact]
  public void Members_of_a_removed_team_become_spectators()
  {
    var player = PlayerInTeam("A");
    var other = PlayerInTeam("B");
    Ok(room.Host, new RemoveTeam(TeamId("A")));

    Assert.Null(player.TeamId);
    Assert.Equal(TeamId("B"), other.TeamId);
    Assert.Single(room.GetState().Teams);
  }

  // answer

  [Fact]
  public void First_answer_of_each_team_stays_in_the_order_of_arrival()
  {
    var a = PlayerInTeam("A");
    var b = PlayerInTeam("B");
    var mateOfB = Spectator();
    Ok(mateOfB, new JoinTeam(TeamId("B")));
    Ok(room.Host, new PublishGame(Game()));

    Ok(b, new SubmitAnswer("g1", 1, " Żółw "));
    Fails(ErrorCode.AlreadyAnswered, mateOfB, new SubmitAnswer("g1", 1, "x"));
    Fails(ErrorCode.AlreadyAnswered, b, new SubmitAnswer("g1", 1, "x"));
    Ok(a, new SubmitAnswer("g1", 1, "y"));

    Assert.Equal(
      [new(TeamId("B"), b.Id, b.Nickname, "Żółw"), new(TeamId("A"), a.Id, a.Nickname, "y")],
      room.Answers
    );
    Assert.Equal([TeamId("B"), TeamId("A")], room.GetState().AnsweredTeamIds);
  }

  [Fact]
  public void Answer_has_1_to_200_characters()
  {
    var player = PlayerInTeam("A");
    Ok(room.Host, new PublishGame(Game()));

    Fails(ErrorCode.InvalidMessage, player, new SubmitAnswer("g1", 1, " "));
    Fails(ErrorCode.InvalidMessage, player, new SubmitAnswer("g1", 1, new string('x', 201)));
    Ok(player, new SubmitAnswer("g1", 1, new string('x', 200)));
  }

  [Theory]
  [InlineData(GamePhase.PickingCategory)]
  [InlineData(GamePhase.Scoring)]
  [InlineData(GamePhase.Leaderboard)]
  [InlineData(GamePhase.Finished)]
  public void Answers_are_closed_outside_the_playing_phase(GamePhase phase)
  {
    var player = PlayerInTeam("A");
    Ok(room.Host, new PublishGame(Game(phase)));
    Fails(ErrorCode.AnswerClosed, player, new SubmitAnswer("g1", 1, "x"));
  }

  [Fact]
  public void Answers_are_closed_without_a_game_and_for_another_game_or_round()
  {
    var player = PlayerInTeam("A");
    Fails(ErrorCode.AnswerClosed, player, new SubmitAnswer("g1", 1, "x"));
    Ok(room.Host, new PublishGame(Game()));
    Fails(ErrorCode.AnswerClosed, player, new SubmitAnswer("g2", 1, "x"));
    Fails(ErrorCode.AnswerClosed, player, new SubmitAnswer("g1", 2, "x"));
  }

  [Fact]
  public void Answers_are_closed_in_a_game_that_does_not_accept_them()
  {
    var player = PlayerInTeam("A");
    Ok(room.Host, new PublishGame(Game() with { AcceptsAnswers = false }));
    Fails(ErrorCode.AnswerClosed, player, new SubmitAnswer("g1", 1, "x"));

    Ok(room.Host, new PublishGame(Game()));
    Ok(player, new SubmitAnswer("g1", 1, "x"));
  }

  [Fact]
  public void Spectator_cannot_answer()
  {
    var player = Spectator();
    Ok(room.Host, new PublishGame(Game()));
    Fails(ErrorCode.Forbidden, player, new SubmitAnswer("g1", 1, "x"));
  }

  // publishGame, clearAnswers

  Player AnsweredRound()
  {
    var player = PlayerInTeam("A");
    Ok(room.Host, new PublishGame(Game()));
    Ok(player, new SubmitAnswer("g1", 1, "x"));
    return player;
  }

  [Fact]
  public void Another_phase_of_the_same_round_keeps_the_answers()
  {
    AnsweredRound();
    Ok(room.Host, new PublishGame(Game(GamePhase.Scoring)));
    Ok(room.Host, new PublishGame(Game()));
    Assert.Single(room.Answers);
  }

  [Theory]
  [InlineData("g1", 2)]
  [InlineData("g2", 1)]
  public void New_round_or_game_clears_the_answers(string gameId, int round)
  {
    var player = AnsweredRound();
    Ok(room.Host, new PublishGame(Game(gameId: gameId, round: round)));
    Assert.Empty(room.Answers);
    Assert.Empty(room.GetState().AnsweredTeamIds);
    Ok(player, new SubmitAnswer(gameId, round, "again"));
  }

  [Fact]
  public void Null_game_goes_back_to_the_lobby()
  {
    AnsweredRound();
    Ok(room.Host, new PublishGame(null));
    Assert.Null(room.GetState().Game);
    Assert.Empty(room.Answers);
  }

  [Fact]
  public void Clearing_answers_lets_teams_answer_again_in_the_same_round()
  {
    var player = AnsweredRound();
    Ok(room.Host, new ClearAnswers());
    Assert.Empty(room.GetState().AnsweredTeamIds);
    Ok(player, new SubmitAnswer("g1", 1, "again"));
  }

  [Theory]
  [InlineData(GamePhase.PickingCategory, false)]
  [InlineData(GamePhase.Playing, false)]
  [InlineData(GamePhase.Scoring, true)]
  [InlineData(GamePhase.Leaderboard, true)]
  [InlineData(GamePhase.Finished, true)]
  public void Track_is_shown_only_from_scoring_on(GamePhase phase, bool shown)
  {
    Ok(room.Host, new PublishGame(Game(phase, track: Track)));
    Assert.Equal(shown ? Track : null, room.GetState().Game!.Track);
  }

  public static TheoryData<GameState> InvalidGames =>
    [
      Game(gameId: ""),
      Game(gameId: new string('x', 101)),
      Game(round: -1),
      Game() with
      {
        MaxRounds = 0
      },
      Game() with
      {
        CurrentTeamId = ""
      },
      Game() with
      {
        Combination = new(new string('x', 501), 1)
      },
      Game() with
      {
        Combination = new("x", double.PositiveInfinity)
      },
      Game() with
      {
        Standings = [null!]
      },
      Game() with
      {
        Standings = [new("", 1, 1)]
      },
      Game() with
      {
        Standings = [new("a", double.PositiveInfinity, 1)]
      },
      Game(GamePhase.Scoring, track: Track with { Title = new string('x', 501) }),
      Game(GamePhase.Scoring, track: Track with { CoverUrl = new string('x', 2001) })
    ];

  [Theory]
  [MemberData(nameof(InvalidGames), DisableDiscoveryEnumeration = true)]
  public void Invalid_game_is_rejected_and_the_previous_one_stays(GameState invalid)
  {
    Ok(room.Host, new PublishGame(Game()));
    Fails(ErrorCode.InvalidMessage, room.Host, new PublishGame(invalid));
  }

  // leave and permissions

  [Fact]
  public void Player_who_left_is_gone_and_the_token_no_longer_works()
  {
    var player = Spectator();
    Ok(player, new Leave());
    Assert.Empty(room.GetState().Players);
    Assert.NotSame(player, room.Connect(player.Token));
  }

  public static TheoryData<ClientMessage> HostMessages =>
    [new RemoveTeam("x"), new PublishGame(null), new ClearAnswers(), new CloseRoom()];

  [Theory]
  [MemberData(nameof(HostMessages), DisableDiscoveryEnumeration = true)]
  public void Players_cannot_send_host_messages(ClientMessage message) =>
    Fails(ErrorCode.Forbidden, Spectator(), message);

  public static TheoryData<ClientMessage> PlayerMessages =>
    [
      new ChangeName("Ania"),
      new JoinTeam("x"),
      new LeaveTeam(),
      new SubmitAnswer("g1", 1, "x"),
      new Leave()
    ];

  [Theory]
  [MemberData(nameof(PlayerMessages), DisableDiscoveryEnumeration = true)]
  public void Host_cannot_send_player_messages(ClientMessage message) =>
    Fails(ErrorCode.Forbidden, room.Host, message);
}
