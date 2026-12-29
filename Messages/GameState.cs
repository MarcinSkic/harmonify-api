namespace Harmonify.Messages;

public enum GamePhase
{
  PickingCategory,
  Playing,
  Scoring,
  Leaderboard,
  Finished
}

/// <summary>
/// The game as the host announces it. The server passes it on and reads only the game id,
/// round number, phase and whether answers are accepted.
/// </summary>
public record GameState(
  string GameId,
  int RoundNumber,
  int? MaxRounds,
  GamePhase Phase,
  bool AcceptsAnswers,
  string? CurrentTeamId,
  Combination? Combination,
  IReadOnlyList<Standing>? Standings,
  TrackInfo? Track
)
{
  const int MaxIdLength = 100;
  const int MaxTextLength = 500;
  const int MaxUrlLength = 2000;

  public bool IsValid() =>
    IsId(GameId)
    && RoundNumber >= 0
    && MaxRounds is null or > 0
    && (CurrentTeamId is null || IsId(CurrentTeamId))
    && (Combination is null || (Fits(Combination.Name) && IsNumber(Combination.Points)))
    // Nullable annotations are not enforced on list elements, hence the null check.
    && (
      Standings is null
      || Standings.All(s =>
        s is not null && IsId(s.TeamId) && IsNumber(s.Score) && IsNumber(s.RoundPoints)
      )
    )
    && (
      Track is null
      || (
        Fits(Track.Title)
        && Fits(Track.Artist)
        && Fits(Track.Album)
        && Fits(Track.CoverUrl, MaxUrlLength)
      )
    );

  static bool IsId(string id) => id.Length is > 0 and <= MaxIdLength;

  static bool Fits(string? text, int maxLength = MaxTextLength) =>
    text is null || text.Length <= maxLength;

  // "1e999" is read as infinity, which cannot be written back as JSON.
  static bool IsNumber(double? value) => value is null || double.IsFinite(value.Value);
}

public record Combination(string Name, double? Points);

public record Standing(string TeamId, double Score, double RoundPoints);

public record TrackInfo(string Title, string? Artist, string? Album, string? CoverUrl);
