# SkateRace – agreed mechanics (v1, 2 Dec 2026)

A two-player **VR** skateboard race (Quest 3 target, Quest 2 supported). Endless-runner lanes plus
kart-racer power-ups. Players race **online** (anywhere in the world); each player has their own
Quest, Wii Balance Board and a PC running the SensorBridge. For the first test, both players share
**one Xbox One Kinect** in the same room.

## Lanes
- 6 lanes: lanes 1–3 belong to player A, lanes 4–6 to player B, with a divider between them.
- You can **never** move into your opponent's lanes.

## Stance (decided 2 Dec)
Ride **sideways like a skateboarder**: the Wii board lies along the track, feet along its long side
(regular = left foot in front, goofy = right foot in front). Facing forward still works too.
- **Lane change = toe/heel lean**: lean toward the side of the track you want to go to.
- **Stored speed = left-foot double tap** (front or back foot). This runs along the other axis of the board,
  so it can't be confused with a lane change.
- Calibration detects regular / goofy / forward automatically and sets "track forward" to where you look.
- The avatar stands sideways on the skateboard. Your opponent sees your stance.
- Kinect: put it where it can see the riders' chests (sideways riders face the side of the track).
  Two riders sharing one Kinect should ride the same stance (both regular or both goofy).

## Controls

| Action | How the player does it | Sensor | Code |
|---|---|---|---|
| Change lane | Lean toward the side you want (toes or heels when riding sideways) and hold (~0.25 s). Keep leaning to move again | Wii board | `GestureDetector` lane section |
| Dodge within the lane | Move your upper body sideways (feet stay on the board) | Headset | `GestureDetector.Dodge` |
| Duck | Crouch: head below 82 % of standing height | Headset | `GestureDetector.Ducking` |
| Jump | **Real hop on the board** (board goes weightless and your head rises) **or** raise both hands above your head | Board + headset / Kinect | `GestureDetector.JumpTriggered` |
| Speed type 1 (instant) | Collect it, and it fires immediately | – | `Skater.Collect` |
| Speed type 2 (stored) | Collect it to bank it (max 3). Fire it with a **double tap of the LEFT foot** on the board | Wii board | `StoredBoostTriggered` |
| Collect a power-up | Ride or lean through it, **or** grab it with your hand (close your fingers) when it's beside you | Headset hands, Kinect hand state | `Skater.CheckItems` |
| Open your power-ups | **Double-tap your (left) hip** | Kinect (best), headset hands | `HipDoubleTapTriggered` |
| Throw a power-up | Grab one from the waist-height arc, throw toward the other lanes, open your hand | Headset hands | `PowerUpWheel` |
| Step off the board | Your skateboard **brakes** to a stop; your avatar stays standing on the board | Wii board | `GestureDetector.OffBoard` |
| Leave the race | Menu button (or the left-hand palm-up pinch) → confirm. **Leaving = forfeit, the opponent wins** | Controller / hand | `GameFlow.HandleMenu` |

Power-ups never block the view: the arc sits at waist height (look down to see it) and closes by itself.

## Obstacles (placeholder art)
| Obstacle | Beat it by |
|---|---|
| Low barrier (red) | Jumping |
| High bar (yellow) | Ducking |
| Block (purple) | Changing lane |
| Side swing (cyan, half the lane at body height) | Leaning your body to the free side |

Hitting one = you keep 35 % of your speed and stumble for 0.8 s. Nobody is ever eliminated: it's a race.

## Throwables (placeholder names)
- **Goo**: the opponent drops to half speed for 2.5 s.
- **Zap**: the opponent stops for 1 s.
- Aim snaps to the opponent's current lane. If they change lane before it lands (0.9 s), it misses.

## Network rules
- Online quick race through Unity Multiplayer Services (Relay): no IPs, no port forwarding.
- LAN race for the same-room test: the headset on bridge slot **A** hosts, slot **B** joins automatically.
- The host decides hits and the winner. If a player disconnects, the race waits **20 s** for them to come back.
- Optional rule (off by default): `GameFlow.offBoardForfeitSeconds` > 0 auto-forfeits someone who stays off the board that long.

## Avatar
- **VRoid Studio** character exported as `.vrm` (decided). The test runs with a placeholder body until it's ready.
- Needs: humanoid rig, full finger bones, the "aa" mouth expression (VRoid exports have all three).
- Mouth movement is **optional**: it's driven by microphone loudness (no Quest has face tracking). If it causes
  trouble, untick `MouthDriver.useMicrophone`.

## Open decisions
- Power-up names and visuals (art team).
- Whether stepping off the board should forfeit after N seconds (currently: never).
- Voice chat (Vivox) – not built yet; the mouth movement already syncs.
- Mixed stances with one shared Kinect (one regular, one goofy): untested.
