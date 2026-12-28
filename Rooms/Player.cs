using System.Security.Cryptography;

namespace Harmonify.Rooms;

public class Player(string nickname, bool isHost = false)
{
  public string Id { get; } = Guid.NewGuid().ToString("N");

  /// <summary>Lets its owner come back as this player. Never sent to anyone else and never logged.</summary>
  public string Token { get; } = RandomNumberGenerator.GetHexString(32, lowercase: true);

  public bool IsHost { get; } = isHost;
  public string Nickname { get; set; } = nickname;
  public bool Connected { get; set; }
  public string? TeamId { get; set; }
}
