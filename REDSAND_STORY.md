# Red Sand / campaign handoff

## Recordings

Drop the two final recordings into the project at the following paths. Use one clip per resource name. The names are case sensitive. Unity imports the audio on refresh. Make a new build after adding them.

| Path | Behavior |
|---|---|
| `Assets/Resources/SentenceOffer.wav` | One second of black, then the offer over black. Escape skips. Playback completion or skipping sets the local key `RedSand.SentenceOffer.v1`. An absent clip opens the menu immediately and leaves that key unset. |
| `Assets/Resources/FinalBroadcast.wav` | Starts when the crew activates the radio after finding the other bunker. The host sends a shared start time and clip length. An absent clip uses 65 seconds of camera footage with no spoken track. |

Both resources use extensionless lookups. If importing Ogg instead, keep the same base names. Keep the same assets on every machine in a party. For another opening test clear only the offer key in a test profile. The broadcast can be replayed by launching Dev Play on Night 9. The clips have not been recorded as part of this change.

## Hosting and Dev Play

For solo Dev Play select a night in the developer launcher. For a multiplayer test create the lobby, let everyone join, then select a night on the host. Nights 1–9 are in the dropdown. The existing ESC menu retains per-player tools. On Night 9 the host or solo developer can select **Skip to checkpoint walk**. Close the tools to resume controls. In-progress lobby joins remain subject to the existing game restrictions.

The normal campaign clock is 22:00–08:00 with 60 real seconds per game hour. The nine shifts take 90 minutes before transitions, wagers and the epilogue. Survival determines progression. Field orders give the crew a shared task and route through each shift. Missing a survey entry does not lock a surviving party in a scene. Normal clears unlock later starting nights. Cleared dawns bring back eliminated crew. A party wipe still returns to the lobby. Starting a new campaign from a chapter rolls a fresh setup.

| Shift | Work and hazards |
|---|---|
| 1 | Start the drill, scan and learn the Skinwalker and Surveyor counters. |
| 2 | Rush and a power failure happen in separate windows. The Watcher guards the repair. |
| 3 | The opening outage arms the meteor. Carry and operate the drill at the impact. Watch the Eye on return. |
| 4 | Observe the Horizon Walker to the north at 01:00. Use J or K to record the direction. The bearing is repeated after the crossing. |
| 5 | PA noise draws the Crawler at midnight. At the audio terminal use the bracket keys to choose the indicated sector, then G to play the survey pulse. |
| 6 | Repair the solar circuit while facing Whisper. J reserves a roof light, K an extra speaker charge. |
| 7 | Choose the ridge or trench with J or K, then deploy the portable drill. Jump the sand strike. |
| 8 | Two active Yeller sites and a Skinwalker precede the Lamplighter. Test the survey pulse from 01:00. |
| 9 | Use the stored survey channel under the Walker and Lamplighter, then survive the final Rush. At 08:00 the field clock stops and the walk begins. |

The clock owns the shared random seed, work state, survey site, speaker sector, choices, discovery and radio phase. Three incidental details are selected from seven. The radio shows an extra line of telemetry when no living teammate is outside. The clues progress from four custody tags to seven archived suit IDs, mismatched solar readings and an unexplained signal delay. The recorded choices travel with the session between consecutive nights. Custom Night remains a separate sandbox. The story coin vote occurs after 3, 6 and 8. A majority must opt in and the skull loses the stake without killing a player.

## Ending spoilers

Four prisoners volunteered for a secret mission advertised as Mars. Every day of the survey was supposed to remove ten years from their sentences. The government had already decided they would never come home.

Follow the marker to a dusty copy of the hatch. E enters. The unlit shell duplicates the home structure. Look toward the room around the far corner. The discovery sound and red tint are local to each astronaut. Seven mutated suits and the writing are shared. E by the ladder returns to the surface. Allow everyone to experience the room before starting the receiver. One player holding E for three seconds near the home radio after the discovery starts the film for all peers.

After the three-second hold, the picture fades for 1.25 seconds. The walk has no time limit. During the 65-second preview the receiver pulls back to 7.8s, the home interior runs to 18.2s, the other crew to 27.3s, the hatch to 37.7s and the aerial pullback to 46.8s. Orbit and the two records take the remaining 18.2s. The end card holds for five more seconds. The moving shots cut at 12%, 28%, 42%, 58% and 72% of the recording. The last section shows the whole planet, the false Mars designation, a distance of five times the declared range, and the absence of a return authorization before launch. These title cards carry the reveal even in the silent preview. Review the timing and wording against the real recording. The recording duration determines the shot lengths. The crew returns to the menu after the end card.

## Regression entry points

- `DevMultiplayerChecks.Build` builds the enabled scenes into `Logs/DevMultiplayer/Build`. Start three development players with `-devPartyTest host -storySweep 1`, `-devPartyTest client1 -storySweep 1` and `-devPartyTest client2 -storySweep 1` on localhost. Use a different starting number for shorter checks. The fixture accelerates the night timers and moves the host to key interactions. It checks scene readiness, ownership, seed agreement, discovery and broadcast phases. It does not measure survival difficulty.
- `DevMultiplayerChecks.BuildSurvey` targets `Logs/SurveyBuild`. Use `-surveyVisual` with a graphics device for the solo graphics test. Captures go to `Logs/SurveyVisual`.
- Before shipping, play the real routes with one through four people. Check legibility, speaker and air timing, the first-launch voice, radio on different audio devices, the final cut against the supplied audio and a full-length run under Relay latency.
