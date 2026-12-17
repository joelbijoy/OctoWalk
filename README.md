# OctoWalk

A multiplayer movement game built in Unity. Players join a shared world, walk, collect coins and complete a team step challenge together.

**Demo video:** I have shared in the WhatsApp.
**Downloads:** [Mac and Windows builds](https://github.com/joelbijoy/OctoWalk/releases/latest)

## Features
- Up to 8 players in one session, with live movement
- Online and offline status, and rejoin with progress restored
- Live step tracking, leaderboard and team goal
- Coins to collect, and a live leaderboard after leaving

## Play (two or more clients)
1. Unzip the build. Use one computer, or several on the same Wi-Fi.
2. **Host:** enter a name and click **Host a game**.
3. **Others:** enter a different name, type the address shown at the bottom of the host's screen, and click **Join a game**.

On one computer, keep the address `127.0.0.1`. On Mac, open a second copy with `open -n OctoWalk.app`.  
If blocked: on Mac, allow the app in System Settings > Privacy & Security. On Windows, click More info > Run anyway. Allow network access if asked.

## Controls
| Action | Control |
|---|---|
| Move | WASD or arrow keys |
| Add 10 simulated steps | Space or the Walk button |
| Watch the leaderboard | Leave game |
| Close the session (host) | Leave game, then End session |

## Run from source
1. Clone this repository and open the folder in Unity **2023.2.22f1**.
2. Open `Assets/Scenes/SampleScene` and press **Play**. The UI is created by script.

## Architecture
- **Server (inside the host app), authoritative:** positions, speed, map limits, steps, coins, points, team goal and online status.
- **Clients:** send name, movement direction and simulated steps, then draw the server's state.
- **Sync:** TCP on port 7777, one text message per line. The server sends a full snapshot 20 times a second, and clients smooth movement.
- **Disconnect:** a closed connection or 5 seconds of silence marks a player offline. Clients retry every 2 seconds.
- **Rejoin:** the same name restores position, steps and points.

| File | Purpose |
|---|---|
| `Assets/OctoWalk/Net.cs` | Server, client and game rules (no Unity code) |
| `Assets/OctoWalk/GameView.cs` | Menu, world, HUD and input |
| `Assets/OctoWalk/Draw.cs` | UI helpers |

## Scoring
A coin gives 10 points. When the team reaches 2,000 steps, each online player gets 100 points. One step is counted per 20 units walked. **All steps are simulated.**

## Testing
- Played on Mac and Windows together on the same Wi-Fi.
- `Tests/NetworkTest.cs` covers joining, sync, duplicate names, disconnect, rejoin and reconnect. With Mono installed:

```bash
mcs -out:test.exe Assets/OctoWalk/Net.cs Tests/NetworkTest.cs && mono test.exe
```

## Limitations
- Names identify players. There are no passwords.
- No encryption; intended for a trusted local network.
- Progress is lost when the session ends.
- No client-side prediction, so high latency would feel slow.
- No real phone step sensor.
