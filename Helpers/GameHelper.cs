using Harmonify.Models;

namespace Harmonify.Helpers;

public static class GameHelper
{
    public static bool HasEveryPlayerFinished(Game game, IList<string> disconnectedPlayersIds)
    {
        return !game.Players.Exists((p) =>
            !disconnectedPlayersIds.Contains(p.Guid) && p.RoundResults.Count != game.CurrentRound
        );
    }

    public static List<DrawnTrack> DrawTracksRandomly(List<Track> tracks, int count, int trackDuration)
    {
        List<DrawnTrack> drawnTracks = [];
        var leftTracks = tracks[..];

        for (var i = 0; i < count; i++)
        {
            if (leftTracks.Count == 0)
            {
                leftTracks = tracks[..];
            }

            var drawnIndex = Random.Shared.Next(leftTracks.Count);
            drawnTracks.Add(new DrawnTrack
            {
                Track = leftTracks[drawnIndex],
                TrackStartMs = Random.Shared.Next(0,
                    Math.Max(0, leftTracks[drawnIndex].Duration_ms - trackDuration * 1000))
            });
            leftTracks.RemoveAt(drawnIndex);
        }

        return drawnTracks;
    }

    public static void AssertPlayerHasAllRoundResults(Player player, int currentRound)
    {
        while (player.RoundResults.Count < currentRound)
        {
            player.RoundResults.Add(
                new RoundResult
                {
                    Guess = "",
                    Score = 0,
                    GuessLevel = player.Connected ? GuessLevel.None : GuessLevel.Disconnected
                }
            );
        }
    }

    public static RoundResult GetRoundResult(long guessTime, string userGuess, string correctGuess)
    {
        // See file "punctation_function.png" for visual representation
        int score = (int)
            MathF.Floor(
                guessTime switch
                {
                    < 3 => -5 * (guessTime - 3) + 150,
                    >= 3 => (100 / MathF.Pow(guessTime - 2, 0.05f)) + 50
                }
            );

        (score, var guessLeel) = userGuess switch
        {
            var g when g == correctGuess => (score, GuessLevel.Full),
            // Guessed album
            var g
                when g.Split(" - ").ElementAtOrDefault(2) == correctGuess.Split(" - ").ElementAtOrDefault(2)
                => (score / 4, GuessLevel.Album),
            // Guessed artist
            var g
                when g.Split(" - ").ElementAtOrDefault(1) == correctGuess.Split(" - ").ElementAtOrDefault(1)
                => (score / 5, GuessLevel.Artist),
            _ => (0, GuessLevel.None)
        };

        return new RoundResult
        {
            Guess = userGuess,
            Score = score,
            GuessLevel = guessLeel
        };
    }
}