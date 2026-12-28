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
| 1 | Start the drill, scan and learn the Skinwalker and Surveyor counters. One power outage at 05:00 requires a trip to the power box. |
| 2 | The Eye patrols from the start at reduced chase speed and range. Rush and a power failure happen in separate windows. The Watcher guards the repair. One Skinwalker activates an hour after the outage (midnight or 02:00), waiting for repairs and any active Rush to finish. |
| 3 | The opening outage arms the meteor. The Skinwalker approaches from the start. Carry and deploy the drill at the impact. The Eye starts by 01:15 even if the sample is unfinished. Watch for Rush after 03:15. |
| 4 | The bunker radio flags north ridge motion. Press E at security to view CAM 04. At 01:00 the camera tilts up for the crossing. After six seconds, hold F for 1.25 seconds to route the track. If you miss the Walker, the motion strip replays its path at the console. |
| 5 | PA noise draws the Crawler at midnight. A Skinwalker approaches at 00:05. Use the bracket keys at the audio terminal to choose the sector and G to play the pulse. Rush can pass after 04:25. |
| 6 | The Skinwalker and Whisper start early. Repair the solar circuit after midnight. J reserves a roof light, K an extra speaker charge. Expect the Surveyor after repair and a possible Rush after 03:05. |
| 7 | Choose the ridge or trench with J or K and deploy the portable drill. A Skinwalker patrols the bunker. Jump the sand strike and return for the Surveyor. A Rush can pass after 03:05. |
| 8 | Two Yeller sites and a Skinwalker lead into the Lamplighter, Eye, Rush, Surveyor, Burrow and a late Crawler. Test the survey pulse from 01:00. |
| 9 | The Skinwalker, Whisper and Eye open the shift. Yellers precede the Walker and Lamplighter. Use the survey channel, listen for the Crawler, jump Burrow and survive a final Rush. The Eye returns before dawn. At 08:00 vote on the coin, then follow the checkpoint in silence. |

The difficulty target is easy for 1, relatively easy for 2, medium for 3–4, difficult for 5 and chaotic from 6 onward. Each shift from 2 onward opens with a live threat. On 5 the Crawler starts first. On 6 and later the Skinwalker starts closer to home. An additional Rush window can catch a crew staying inside. Burrow takes over from Whisper on 6 once the circuit is repaired. Whisper follows Burrow on 7.

After a completed survey on 3–8, the host checks the crew’s location after 25–50 seconds. The Eye can investigate the last outdoor position, while a sheltered crew can draw another Rush. This respects recent outages, active weather and cooldowns. The Surveyor also remains a radar threat at home. The final shift keeps its own scripted finish.

One crew member can save the north track for everyone. On 5 the audio terminal then starts on speaker 03 (west) or 05 (east) and has one additional free pulse on that channel from midnight. A missed recording leaves the original manual selection and normal pulse budget available. The bonus expires after 5.

Each night lasts ten minutes. A new campaign seed varies the storm type, time and location. Nights 3–5 have one weather window and a 25%, 35% and 80% chance respectively of a second. Nights 6–7 have two windows and 8–9 have three. From Night 3, the host also rolls PA interference at irregular intervals. Nights 3–4 allow one screech, 5 includes its midnight call in a cap of two, and 6–9 allow up to two. Solar flares can take a repair window first on nights 3–5 and 7–9 using the scene odds (21–23%). The midnight flare on 6 and the first outage opportunity on 9 retain their own windows. Otherwise power checks have a 40%, 55%, 60%, 70%, 75%, 85% and 100% chance respectively of being scheduled. Night 9 also has a 65% second check. Dust can trip power separately. The host skips expired windows, gives crews recovery time and holds random outages while carrying the drill. Rush needs a powered bunker with someone inside. In addition to the regular encounter and survey response, one optional Rush window rolls at 25%, 35%, 55% and 85% on 3, 4, 5 and 6–9 respectively. It shares the extra pass limit with the survey response. A solar repair blocks Rush.

Every completed rock search rolls once with a 25% chance. The host awards at most one distraction rock per player.

The clock owns the shared random seed, work state, survey site, speaker sector, choices, discovery and radio phase. Three incidental details are selected from seven. The radio shows an extra line of telemetry when no living teammate is outside. The clues progress from four custody tags to seven archived suit IDs, mismatched solar readings and an unexplained signal delay. The recorded choices travel with the session between consecutive nights. Custom Night remains a separate sandbox. The story coin vote occurs after every night, including 9 before the walk. A flip with no plasma leaves the inventory at zero. A majority must opt in and the skull loses the stake without killing a player.

## Ending spoilers

Four prisoners volunteered for a secret mission advertised as Mars. Every day of the survey was supposed to remove ten years from their sentences. The government had already decided they would never come home.

Follow the marker to a dusty copy of the hatch. E enters. The unlit shell duplicates the home structure. Look toward the room around the far corner. The discovery sound and red tint are local to each astronaut. Seven mutated suits and the writing are shared. E by the ladder returns to the surface. Allow everyone to experience the room before starting the receiver. One player holding E for three seconds near the home radio after the discovery starts the film for all peers.

After the three-second hold, the picture fades for 1.25 seconds. The walk has no time limit. During the 65-second preview the receiver pulls back to 7.8s, the home interior runs to 18.2s, the other crew to 27.3s, the hatch to 37.7s and the aerial pullback to 46.8s. Orbit and the two records take the remaining 18.2s. The end card holds for five more seconds. The moving shots cut at 12%, 28%, 42%, 58% and 72% of the recording. The last section shows the whole planet, the false Mars designation, a distance of five times the declared range, and the absence of a return authorization before launch. These title cards carry the reveal even in the silent preview. Review the timing and wording against the real recording. The recording duration determines the shot lengths. The crew returns to the menu after the end card.

## Regression entry points

- `DevMultiplayerChecks.Build` builds the enabled scenes into `Logs/DevMultiplayer/Build`. Start four development players using `-fullCrew` on all of them with `-devPartyTest host -storySweep 1`, `-devPartyTest client1 -storySweep 1` `-devPartyTest client2 -storySweep 1` and `-devPartyTest client3 -storySweep 1` on localhost. Use a different starting number for shorter checks. The fixture accelerates the night timers and moves the host to key interactions. It checks scene readiness, ownership, seed agreement, hunter approach and weather on 3 and 4, every dawn vote, discovery and broadcast phases. It does not measure survival difficulty.
- `DevMultiplayerChecks.BuildSurvey` targets `Logs/SurveyBuild`. Use `-surveyVisual` with a graphics device for the solo graphics test. Captures go to `Logs/SurveyVisual`.
- Before shipping, play the real routes with one through four people. Check legibility, speaker and air timing, the first-launch voice, radio on different audio devices, the final cut against the supplied audio and a full-length run under Relay latency.

- For the north crossing, run the development player with `-northVisual` for monitor captures under Logs/SurveyVisual. Use `-fullCrew -storySweep 4 -northCheck` with each of the four `-devPartyTest` roles for a focused transfer test from 4 to 5.
