# OctoWalk

A small shared world: players walk, collect coins and push a team step goal together.

## Setup (Unity 2023.2.22f1)
1. Create a new "2D (Built-In Render Pipeline)" project.
2. Copy `Assets/OctoWalk` into the project's `Assets` folder. No scene setup is needed.
3. Install the Input System package (Window > Package Manager) and restart when asked.
4. Project Settings > Player: Run In Background = on, Fullscreen Mode = Windowed.

## Run two clients
1. File > Build Settings > Add Open Scenes > Build (macOS or Windows).
2. Open the build, type a name, click **Host a game**.
3. Press Play in the editor (or open the build again), type a different name, click **Join game**.
4. For a second computer on the same network, enter the host's IPv4 address. Allow the app through the firewall.

## Controls
WASD / arrows: move. Space: add 10 simulated steps. Leave game: go offline and watch the live leaderboard, then rejoin or exit. If the host exits to the menu (End session), the session ends.

## Architecture
- **Server (inside the host app), authoritative:** positions, speed, map limits, steps, coins, points, team goal, online status.
- **Clients:** send their name, pressed direction and the simulated step key; draw the server's state.
- **Sync:** TCP, one text message per line. The server sends a full snapshot 20 times a second; clients smooth the movement.
- **Disconnect:** a closed socket or 5 seconds of silence marks the player offline. Clients retry every 2 seconds.
- **Rejoin:** the same name restores position, steps and points.
- **Files:** `Net.cs` (networking and rules, no Unity code), `GameView.cs` (menu, world, input), `Draw.cs` (UI helpers).

## Scoring
Coin: 10 points. Team reaches 2,000 steps: 100 points to each online player.
Steps come from walking in the world (one per 20 units) or the Space key. **All steps are simulated.**

## Testing
`Tests/NetworkTest.cs` checks join, sync, duplicate names, disconnect, rejoin and reconnect. From this folder, with Mono:
`mcs -out:test.exe Assets/OctoWalk/Net.cs Tests/NetworkTest.cs && mono test.exe`

## Limitations
- Names identify players. There are no passwords, so anyone can take an offline player's name.
- No encryption; meant for a trusted local network, not the public internet.
- Progress lasts only while the host is running. If the host closes, the session resets.
- Full snapshots suit up to 8 players. No client-side prediction, so high latency would feel slow.
- No real phone step sensor.


Tested: Mac and Windows together on the same Wi-Fi.


## Tested
Mac and Windows together on the same Wi-Fi.
