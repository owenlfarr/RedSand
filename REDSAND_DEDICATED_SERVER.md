# RedSand dedicated Relay sessions

A separate RedSand process can run the authoritative match without taking a crew slot. Crew members use the regular Join Lobby field. The dedicated process can run on a separate Windows machine so closing a player's game or turning off their computer leaves the server running.

## Start a private session

Build the current project as a Windows player and run this on the server machine from the build folder:

```powershell
& '.\Red Sand.exe' -batchmode -nographics -redSandServer 2 -logFile 'DedicatedServer.log'
```

Replace 2 with the expected number of players, from 1 to 4. Read the join code from the server log and share it with the crew. The game starts automatically after the selected number of players connect and remain connected for two seconds. A crew wipe returns connected players to the same lobby. Fill any empty seats before the next automatic start. Launch a new process for a new session after a completed campaign or after everyone disconnects.

This mode uses a separate local authentication profile and an invite code. Existing player-hosted lobbies still use the normal Create Lobby flow. Stopping the dedicated process or losing its network connection ends the session, and existing player-hosted matches still depend on their host.

## Change log

- Added opt-in, server-only NGO startup through Unity Relay, a private invite code, configurable crew size, and automatic match start.
- Reused the existing connection approval, player spawn, night loading, and campaign progression paths. The dedicated process takes no player slot and does not join voice.
- Updated the scene transition so a server without a local avatar waits for its navigation and clock readiness, plus the crew's arrival acknowledgments, then releases gameplay on the same schedule.
- An empty in-progress session closes automatically. The normal player-hosted menu remains available.

## Verification checklist

1. Start a dedicated session for two players and join using the printed code in two independent game clients.
2. Check that there are two crew avatars and both clients see the night title finish and the clock advance.
3. Leave on the first client. Confirm that the remaining client stays in the same night and its clock keeps advancing.
4. Repeat with an abrupt first-client process exit. Allow for the transport disconnect timeout.
5. Verify the night can advance with the remaining crew and that ending the dedicated process returns clients to the menu.

## Verification status

The final gameplay sources compiled with Unity 6000.0.32f1 Roslyn and cached project references. Git whitespace checks passed. Both standalone build attempts stalled at Unity's asset-database rebuild, including the retry outside OneDrive. The editor refresh attempt timed out. A fresh player build and a live two-client Relay disconnect test are still pending. Compiler and build-attempt logs are in Logs/Polish.
