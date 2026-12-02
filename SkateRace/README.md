# SkateRace – mechanics test build + handoff

A two-player online VR skateboard race for Meta Quest 3 (Quest 2 works too). You ride with your
body: a Wii Balance Board for steering, boosting and hopping, an Xbox One Kinect for full-body
gestures, and Quest hand tracking for grabbing and throwing.
The agreed rules are in **[docs/MECHANICS.md](docs/MECHANICS.md)**.

```
SkateRace/
  UnityProject/      Unity 6 project (the game)
  SensorBridge/      small Windows program: Kinect + Wii boards -> Quest over Wi-Fi
  docs/MECHANICS.md  the agreed mechanics
```

## How it fits together

```
 Wii board(s) --Bluetooth--+
                           +--> PC: SensorBridge --Wi-Fi UDP 47800--> Quest A  <--online race-->  Quest B
 Xbox One Kinect ---USB----+                                           (and Quest B in the same-room test)
```
Each Quest finds the PC by itself (it broadcasts a hello). No IP addresses to type.

---

## 1. One-time setup

### Unity (needs Unity 6 – the Unity versions currently on this PC are too old)
1. In **Unity Hub → Installs**, install **Unity 6 LTS (6000.0.x)** with **Android Build Support** (incl. OpenJDK + SDK/NDK).
2. **Unity Hub → Projects → Add → Add project from disk →** pick `SkateRace/UnityProject`, and choose Unity 6 when asked.
   The first open downloads the packages (Meta XR Core SDK 209, Netcode for GameObjects 2.14,
   Multiplayer Services 2.5, UniVRM 0.131.4 from GitHub – needs Git installed and internet).
   If it fails with **"Filename too long"**, either move the project to a short path (e.g. `C:\SkateRace`) or run
   `git config --global core.longpaths true` once and reopen.
3. **File → Build Profiles → Android → Switch Platform.**
4. **Meta → Tools → Project Setup Tool → Fix All** (sets up OpenXR/Quest settings), then **Apply All**.
5. **SkateRace → Build Test Scene** (menu at the top). This creates the scene, prefabs and network setup.
6. Select **QuestRig → OVRCameraRig** in the scene → OVR Manager → *Quest Features* →
   **Hand Tracking Support = Controllers And Hands**. Tick *Record Audio* / microphone if you want the mouth movement.
7. For **online** races only: **Edit → Project Settings → Services** → link to a Unity Cloud project
   (free). LAN and solo tests work without this.

### SensorBridge (the PC with the Kinect and boards)
1. Kinect for Windows **SDK 2.0** (already installed on this PC) + the Kinect adapter for Windows.
2. Pair each **Wii Balance Board**: Windows Settings → Bluetooth → Add device → press the red sync
   button inside the board's battery cover → pick *Nintendo RVL-WBC-01* → if asked for a PIN, skip/leave it empty.
3. Build: in `SensorBridge/`
   ```powershell
   dotnet build -c Release
   ```
   (A built copy with Kinect + Wii support is already in `bin\Release\net48`. `-p:WithWii=false` builds without the Wii part.)
4. Run `SensorBridge\bin\Release\net48\SensorBridge.exe` (add `--single` for one player).
   Keys in its window: **S** swap Kinect players, **B** swap boards, **T** zero the boards (nobody on them), **Q** quit.
   `--fake` sends moving test data without any hardware – handy for checking the Wi-Fi link.
5. Allow it through Windows Firewall when asked (private networks). PC and Quests must be on the **same Wi-Fi**.
   If your router blocks broadcasts, type the PC's IP (the bridge prints it) into **Sensors → BridgeClient → Bridge Address Override**.

---

## 2. Testing

### A. At the desk (no headset, no sensors) – press Play in Unity
| Key | Does |
|---|---|
| **1** | start a solo test race |
| A / D (hold) | lean left/right on the board → change lane |
| Q Q (quick) | left-foot double tap → stored speed |
| Space | hop → jump |
| U (hold) | both hands up → jump |
| C (hold) | duck |
| J / L (hold) | lean your body (dodge the cyan side swings) |
| T T (quick) | double-tap hip → open power-ups; then **1/2/3** throws one |
| G (hold) + arrows | close hand + move right hand (grab power-ups beside you) |
| X | step off / on the board → brake |
| K | calibrate · Tab = bridge slot · Esc = leave menu (Y / N) |

Two players at a desk: run a second Unity instance (Window → Multiplayer Play Mode), press **Tab** so
one is slot B, then **2** (LAN) on A first, then on B.

### B. Same room, two Quests, one Kinect, two boards
1. PC: start `SensorBridge.exe`. Stand side by side **≥ 2 m apart**, both facing the Kinect, 1.5–4 m from it.
   The player on the **left** (as you face the Kinect) gets slot A. Press **S** if it's the wrong way round.
2. Build to each Quest (**File → Build And Run**). On the second Quest press **X** (left controller) to switch it to slot **B**.
3. Each player: place the board **along the track** and stand on it sideways like a skateboard. Press **Y**
   (left controller) to **calibrate**:
   - Stand tall and **look down the track** (this sets which way is forward).
   - Lean toward the **right side of the track** (toes or heels, whichever side points right).
   - Put your weight on your **left foot**.
   It shows the stance it detected (regular / goofy). If it's the wrong one, tick **GameFlow → Flip Stance Detection**.
   Put the Kinect where it sees your chest, i.e. at the side of the track you face.
4. Player A presses **B** (LAN race), then player B presses **B**. Countdown starts when both are in.
5. Put the controllers down: hand tracking takes over. Menu button / left-hand palm-up pinch = leave (forfeit).

### C. Online (different places)
Each player has their own PC + bridge (`--single`) + Kinect + board. Both press **right-stick click** (Online race).
The first one creates the race, the second joins it.

### What to watch during the test
- Lane changes feel responsive but don't trigger by accident → tune `Gestures → Lane Hold Time / Lane Threshold`.
- Left-foot double tap never moves you a lane → `Foot Tap Max Duration` must stay **below** `Lane Hold Time`.
- Hops register; stepping off brakes → `Max Jump Air Time`, `Head Rise Speed`.
- Hip double-tap reliability with and without the Kinect → `Hip Tap Radius`.
- Grab from the side; throw speed → `PowerUpWheel → Throw Speed`.
- All thresholds are in the Inspector on the **Gestures** object (they can be changed while playing).

**Safety:** you can't see the real board in VR. The thin white rectangle under the virtual skateboard
marks where the real Wii board is. Keep players ≥ 2 m apart and have someone watching for the first sessions.

---

## 3. Avatars
**In use now:** the VRoid characters `Assets/SkateRace/Avatars/SkaterA.vrm` (player A) and `SkaterB.vrm` (player B).
Their editable VRoid projects (`.vroid`) are in *Documents\SkateRace Avatars* on this PC.

Backup: two generated **test skaters** (`Assets/SkateRace/TestAvatars`: teal hoodie + red beanie, orange top + blue cap),
real Unity Humanoids with fingers. **SkateRace → Rebuild Test Avatars** remakes them.

**To change a VRoid avatar** (VRoid Studio 2.17 is installed on this PC):
1. Make the character in **VRoid Studio** → *Export → VRM* (VRM 1.0, polygon reduction on; aim for ≤ 20k triangles and ≤ 2 materials for Quest).
2. Drag the `.vrm` into `Assets/SkateRace/Avatars/`.
3. Select it and use **SkateRace → Use Selected Avatar (player A)** or **(player B)**.
4. If the hands look twisted, adjust **Skater prefab → SkaterAvatar → Left/Right Hand Euler**.

**Body tracking.** The Quest drives your head and hands. The Kinect *fills in* what the headset can't see:
- hip height (so a squat looks different from bending at the waist)
- which way the knees and elbows point
- torso twist
- a hand's position whenever Quest hand tracking loses that hand

If the Kinect loses you, the avatar fades back to headset-only posing. Strength: **SkaterAvatar → Kinect Weight**.
Calibrating (Y) while the Kinect sees you also corrects a tilted Kinect.

**Solo mirror.** In a solo run (A), a mirror floats ahead-left of you, so you can watch your own avatar
follow your body. Turn it off with **SkaterAvatar → Mirror In Solo**.

## 4. For the graphics teammate – what to replace
| Placeholder | Where |
|---|---|
| Obstacles, power-up spheres, ground, lane lines, divider, finish | `TrackSpawner.MakeVisual` / `BuildStaticScenery` (swap primitives for prefabs) |
| Skateboard | `Skater` prefab → `Skateboard` child |
| Avatar | `Skater` prefab → `SkaterAvatar.avatarPrefab` |
| Thrown power-up | `ProjectileVisual` |
| HUD / lobby text | `Hud`, `GameFlow.UpdateTexts` |
Gameplay never reads the visuals, so they can be swapped freely.

## 5. Code map
| Area | Files |
|---|---|
| Sensor link (shared wire format) | `Scripts/Core/SensorProtocol.cs` ⇄ `SensorBridge/Protocol.cs` |
| Bridge client / keyboard fake | `Scripts/Core/SensorSource.cs`, `KeyboardSensorSimulator.cs` |
| Calibration, lanes | `Scripts/Core/Calibration.cs` |
| Headset / desk rigs | `Scripts/Input/MetaXRRig.cs`, `SimulatedRig.cs` |
| **All gesture rules + thresholds** | `Scripts/Input/GestureDetector.cs` |
| Movement, collisions, pick-ups, throws | `Scripts/Network/Skater.cs` |
| Race rules (countdown, winner, forfeit, reconnect) | `Scripts/Network/RaceManager.cs` |
| Lobby, menu, HUD, solo/LAN/online start | `Scripts/Network/GameFlow.cs`, `OnlineSession.cs`, `Scripts/UI/Hud.cs` |
| Avatar posing, mouth | `Scripts/Avatar/*` |
| Scene/prefab generator | `Editor/SceneBuilder.cs` |

## 6. What was and wasn't verified
- ✅ SensorBridge builds with the Kinect SDK **and WiimoteLib 1.7.0** on this PC. With `--fake` data, two simulated headsets
  each received correct frames (size, slot, board weight, skeleton, peer IP). In real mode with nothing plugged in it
  reports "no Wii boards found" / "waiting for Kinect" and keeps running.
- ✅ All Unity scripts compile against UnityEngine (with stand-ins for the packages), with all optional
  packages on and off, for both input systems and for Android.
- ✅ Real hardware on this PC: a Wii board paired (`SensorBridge.exe --pair`) and reported body weight; the Kinect tracked a body.
- ✅ Unity 6 (6000.0.85f2): the project imports all packages (incl. UniVRM, Meta XR, Netcode, Multiplayer Services),
  compiles without errors, and **SkateRace → Build Test Scene** ran (scene + prefabs are in `Assets/SkateRace`).
- ❌ Not yet run on a Quest.
- ⚠️ Stance detection (regular vs goofy) depends on the board's orientation. If calibration names the wrong stance, tick **GameFlow → Flip Stance Detection**.
- ⚠️ Assumptions to check on first run: Multiplayer Services auto-starts Netcode (host/client) for the
  session; `OVRHand` hand-type field name in `SceneBuilder.AddHand` (set it in the Inspector if a warning appears);
  hand rotation offsets on the VRoid avatar.
