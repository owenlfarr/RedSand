# RedSand local polish handoff

Base revision: 59f1cc8 on main. Saved locally on 2026-11-22. No remote push was made.

## Code changes

- The night clock formats time only when the displayed hour or minute changes. Re-enabling the HUD resets its cache, and the late-night color pulse still updates each frame.
- The lobby browser caches its browse button reference and rebuilds the host-status label only when visibility, crew count, or the warning changes.
- The lobby browser dispatches a due heartbeat ahead of a listing metadata update, avoiding simultaneous work against the advertisement's serialized service queue.
- Listing updates remember the display name actually sent, so a second edit during a service call is picked up on the next pass.
- Failed public-list queries retry after 10, 20, and then 40 seconds, with a 40-second cap. The browser shows the retry state. Successful queries restore the ordinary schedule.
- Manual Refresh now triggers a query when it is enabled. It stays disabled while querying, joining, or backing off after a failure.
- Closed or superseded browser views skip pending follow-up service work. Late join errors only update the original open view.
- The public lobby list uses alternating row shades and reserves the orange action accent for joinable lobbies.
- REDSAND_REPLAYABILITY_IDEAS.md contains eight replayability proposals and 20 monster concepts with player counters.

## Verification and remaining work

- The gameplay assembly compiled using Unity 6000.0.32f1 Roslyn and the project's cached references. The result is source-level validation. The log is in Logs/Polish/Compile.log.
- Git whitespace checks passed. The source changes cover two scripts. Serialized scenes, prefabs, network identities, and transport settings were untouched.
- Still to verify in play mode: clock rollover and re-enable, browser contrast at 1080p and 720p, manual Refresh and failed-query recovery, public host rename and crew count, and a real Relay host/client campaign start. No new frame-time or latency measurements were collected.

## Dedicated server follow-up

Added a separate server-only Relay process so crew sessions can run independently of any player's game. See REDSAND_DEDICATED_SERVER.md for setup, the changes, verification status, and the remaining live disconnect checks.
