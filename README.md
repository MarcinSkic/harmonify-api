# Harmonify API

![License](https://img.shields.io/github/license/kaczkadevteam/harmonify-api.svg)
![Release](https://img.shields.io/github/release/kaczkadevteam/harmonify-api.svg)

## Description

Room server for the multiplayer mode of [Harmonify](https://github.com/MarcinSkic/harmonify), the "Name that tune" game. The host opens a room, players join it from their phones with a 4-digit code.

**The host runs the game, the server runs the room.** The server knows the players, the teams and their answers. The state of the game comes from the host's browser and is passed on to everyone; the server reads only its `gameId`, `roundNumber`, `phase` and `acceptsAnswers`. Rounds, categories, scoring and music all live in the frontend. Rooms are kept in memory only, so they do not survive a restart and the server has to run as a single instance.

## Running locally

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet run    # http://localhost:5191
dotnet test
```

Or in Docker, on http://localhost:8080: `docker compose up --build`.

`GET /health` answers 200 when the server is up.

## Protocol

A summary of the contract, which lives in the frontend repository: `.claude/.plans/Harmonify v6 — krok 5.1.md` in [MarcinSkic/harmonify](https://github.com/MarcinSkic/harmonify). Change them together.

### Connecting

| WebSocket address | Meaning |
|---|---|
| `/create` | opens a new room, the caller is its host |
| `/game/{code}` | enters the room as a new spectator |
| `/game/{code}?token={token}` | comes back as the same player or host; an unknown token enters as a new spectator |

The token is a secret of its owner. A player who disconnects stays in the room, with their team, until they send `leave`. The room disappears after `closeRoom` or 30 minutes after the host disconnects.

| Close code | Reason |
|---|---|
| 1000 | the player left |
| 1001 | the server is stopping |
| 1013 | all room codes are taken |
| 4000 | the host closed the room, or it expired |
| 4001 | the same player connected from another place |
| 4004 | there is no such room |

### Messages

Every message is JSON text: `{ "type": "...", "data": { ... } }`, at most 16 KB from a client. An unreadable message is answered with `invalidMessage` and the connection stays open.

Server to client:

| `type` | To | `data` |
|---|---|---|
| `joined` | the newcomer, first message | `{ roomId, playerId, token, isHost }` |
| `room` | everyone, after every change | `{ id, hostConnected, players, teams, game, answeredTeamIds }` |
| `answers` | the host, after every change and on connecting | `{ teamId, playerId, nickname, text }[]` of the current round, in the order of arrival |
| `error` | the sender | `{ code, message }` |

- `players`: `{ id, nickname, connected, teamId }[]`, without the host; `teams`: `{ id, name }[]`
- `game`: `null` in the lobby, otherwise `{ gameId, roundNumber, maxRounds, phase, acceptsAnswers, currentTeamId, combination, standings, track }`
    - `phase`: `pickingCategory`, `playing`, `scoring`, `leaderboard` or `finished`
    - `acceptsAnswers`: `false` when teams answer out loud; `answer` is then refused with `answerClosed`
    - `combination`: `{ name, points }` or `null`; `standings`: `{ teamId, score, roundPoints }[]` or `null`
    - `track`: `{ title, artist, album, coverUrl }` or `null`; always `null` in `pickingCategory` and `playing`, even if the host sends it
- `code`: `forbidden`, `invalidMessage`, `nameTaken`, `teamNotFound`, `teamLocked`, `answerClosed` or `alreadyAnswered`

Client to server ("lobby" means that `game` is `null` or its phase is `finished`):

| `type` | From | `data` | Rules |
|---|---|---|---|
| `changeName` | player | `{ nickname }` | 2–50 characters, unique in the room |
| `createTeam` | player, host | `{ name }` | 1–50 characters, unique; a player enters the team at once and only in the lobby, the host may create teams at any time |
| `joinTeam` | player | `{ teamId }` | freely in the lobby; during the game only players without a team |
| `leaveTeam` | player | – | only in the lobby |
| `removeTeam` | host | `{ teamId }` | only in the lobby; its members become spectators |
| `answer` | player with a team | `{ gameId, roundNumber, text }` | 1–200 characters, only while this round is `playing` and the game has `acceptsAnswers`; the first answer of a team counts |
| `publishGame` | host | the `game` object or `null` | all fields are required; a new `gameId` or `roundNumber` clears the answers, `null` goes back to the lobby |
| `clearAnswers` | host | – | for another track in the same round |
| `leave` | player | – | removes the player from the room |
| `closeRoom` | host | – | closes the room |

---

### Used technologies

[<img align="left" width="26" height="26" alt=".NET" src="https://api.iconify.design/logos:dotnet.svg" style="padding: 0 20px 16px 0"/>](https://learn.microsoft.com/en-us/dotnet/ ".NET")
[<img align="left" width="26" height="26" alt="C#" src="https://api.iconify.design/devicon:csharp.svg" style="padding: 0 20px 16px 0"/>](https://learn.microsoft.com/pl-pl/dotnet/csharp/ "C#")
[<img width="26" height="26" alt="Docker" src="https://api.iconify.design/logos:docker-icon.svg" style="padding: 0 20px 16px 0"/>](https://www.docker.com "Docker")

