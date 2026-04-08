# CLAUDE.md

## Project Overview

Harmonify API is the backend for Harmonify — a multiplayer "Name that tune" game. It manages game rooms, player connections via WebSockets, round logic, scoring, and track guessing. The frontend (Vue 3) connects to this server for real-time gameplay.

## Tech Stack

ASP.NET Core 8 (Minimal hosting, Controllers) + C# + WebSockets
Serialization: System.Text.Json with polymorphic type resolution
Docs: Swagger/OpenAPI (Swashbuckle)
Deployment: Docker (Alpine) + Fly.io
No database — in-memory singleton repositories

## Commands

```bash
dotnet run                      # Run dev server (with Swagger at /swagger)
dotnet build                    # Build the project
dotnet publish -c Release       # Publish release build

docker compose up               # Run via Docker Compose
```

## Architecture

The project follows a layered architecture with DI-registered singleton services and in-memory repositories.

```
Controllers/
├── GameController.cs           # HTTP + WebSocket endpoint for game interactions

Services/
├── GameService.cs              # Game lifecycle (create, join, settings)
├── RoundService.cs             # Round logic (start, guessing, results)
├── PlayerService.cs            # Player management (connect, disconnect, rename)
├── GameInterruptionService.cs  # Handling game interruptions (player disconnect mid-game)
├── WebSocketReceiverService.cs # Inbound WebSocket message routing
├── WebSocketSenderService.cs   # Outbound WebSocket message broadcasting

Data/
├── GameRepository.cs           # In-memory game state storage
├── ConnectionRepository.cs     # In-memory WebSocket connection tracking

Models/
├── Game.cs, Player.cs, Track.cs, DrawnTrack.cs  # Core domain models
├── GameState.cs, GameSettings.cs, GuessLevel.cs # Game configuration & state
├── RoundResult.cs              # Round scoring results
├── WebSocketConnection.cs      # WebSocket connection model
├── Messages/                   # WebSocket message DTOs (polymorphic via $type discriminator)

Helpers/
├── JsonHelper.cs               # JSON serialization config (camelCase, enum converter, polymorphic resolver)
├── PolymorphicTypeResolver.cs  # System.Text.Json polymorphic type resolution for messages
├── WebSocketHelper.cs          # WebSocket read/write utilities
├── GameHelper.cs               # Game-related helper functions
├── NameGenerator.cs            # Random player name generation

Handlers/
├── GlobalExceptionHandler.cs   # Centralized exception handling
```

## Key Conventions

- **Dependency Injection**: all services and repositories registered as singletons in `Program.cs`
- **Interface-first**: every service/repository has an `I*` interface — depend on abstractions
- **WebSocket messages**: polymorphic DTOs under `Models/Messages/`, discriminated by `$type` field using `PolymorphicTypeResolver`
- **JSON config**: camelCase naming, custom enum converter — centralized in `JsonHelper`
- **No database**: game state is entirely in-memory via singleton repositories (games are ephemeral)
- **Namespace**: root namespace is `harmonify_api`, but types use `Harmonify.*` namespace (e.g. `Harmonify.Services`, `Harmonify.Models`)
