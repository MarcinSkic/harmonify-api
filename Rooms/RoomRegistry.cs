using Harmonify.Connections;

namespace Harmonify.Rooms;

/// <summary>Open rooms by their 4-digit codes.</summary>
public class RoomRegistry(TimeProvider time)
{
  const int CodeCount = 10_000;

  readonly Lock gate = new();
  readonly Dictionary<string, RoomSession> sessions = [];

  /// <returns>null when every code is taken</returns>
  public RoomSession? Create()
  {
    lock (gate)
    {
      if (sessions.Count == CodeCount)
        return null;

      string id;
      do id = Random.Shared.Next(CodeCount).ToString("D4");
      while (sessions.ContainsKey(id));

      var session = new RoomSession(new Room(id), time, onClosed: () => Remove(id));
      sessions.Add(id, session);
      return session;
    }
  }

  public RoomSession? Find(string id)
  {
    lock (gate)
      return sessions.GetValueOrDefault(id);
  }

  void Remove(string id)
  {
    lock (gate)
      sessions.Remove(id);
  }
}
