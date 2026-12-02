# SkateRace – handoff (2 Dec 2026)

A two-player **VR skateboard race** for Meta Quest 3 (Quest 2 works too), built in **Unity 6 (6000.0.85f2)**.
You ride with your body: a **Wii Balance Board** for steering, boosting and hopping, an **Xbox One Kinect**
for the body, and **Quest hand tracking** for grabbing and throwing. It's an endless-runner race with lanes
and kart-style power-ups, played **online** (anywhere in the world) or on the same Wi-Fi.

- Full rules: [docs/MECHANICS.md](docs/MECHANICS.md)
- Setup and testing: [README.md](README.md)

---

## 1. What we built (all done in code)

### Controls (mechanics)
| What you do | What happens | Sensor |
|---|---|---|
| Stand **sideways on the board like a skater** and lean on your toes or heels toward a side | Change lane to that side (3 lanes each, you can never enter the other player's lanes) | Wii board |
| **Double-tap the left foot** | Fire a stored speed boost (you can bank up to 3) | Wii board |
| Ride through a speed power-up | Instant speed boost | – |
| **Real hop** on the board, or **raise both hands** | Jump | Board + headset / Kinect |
| Crouch | Duck | Headset |
| Lean your upper body | Dodge within the lane | Headset |
| Ride through a power-up, or **grab it** (close your fingers) | Collect it | Hands / Kinect |
| **Double-tap your hip** | Power-ups appear at waist height (never in your view); grab one and throw it at the opponent | Kinect + hands |
| Step off the board | Your skateboard brakes; your avatar stays standing on it | Wii board |
| Menu button → confirm | Leave the race = forfeit, the opponent wins | Controller / hand pinch |

Obstacles: low barrier (jump), high bar (duck), block (change lane), side swing (lean). Throwables: **Goo** slows
the opponent, **Zap** stops them for a moment. The names are placeholders.

### Body and avatars
- **Avatars:** two VRoid characters, `SkaterA.vrm` (player A) and `SkaterB.vrm` (player B), made in VRoid Studio.
  Their editable projects are in `Avatars-source/`. Backup: two generated "test skaters".
- **Body tracking:** the Quest drives head and hands. The Kinect **fills in** what the headset can't see:
  - hip height (a squat looks different from bending at the waist)
  - knee and elbow direction
  - torso twist
  - a hand's position if Quest hand tracking loses it

  If the Kinect loses you, the avatar fades back to headset-only posing.
- **Fingers** fold when you grab. The mouth moves when you talk (driven by the microphone; optional).
- **Solo mirror:** in a solo run a mirror floats ahead-left so you can watch your own avatar.

### Game modes
- **Solo run** (A button): every mechanic works, with no opponent. Good for testing alone.
- **LAN race** (B): both players on the same Wi-Fi.
- **Online race** (right-stick click): Unity Multiplayer Services / Relay. Needs a free Unity Cloud project linked.

### Hardware link
**SensorBridge** is a small Windows program on the PC. It reads the Kinect and one or two Wii boards and sends
them to the Quests over Wi-Fi; each Quest finds the PC by itself. Two players can share one Kinect, each with
their own board and Quest. It also pairs Wii boards (`SensorBridge.exe --pair`), because Windows' own PIN dialog doesn't work for them.

---

## 2. What has been checked
- ✅ SensorBridge works with the **real hardware**: a Wii board reported body weight, and the Kinect tracked a body.
- ✅ The Unity project opens in Unity 6, all packages install, and **everything compiles with no errors**.
- ✅ The test scene, prefabs and both VRoid avatars import and build.
- ✅ The Quest settings are applied: Oculus VR runtime, hand tracking, ARM64/IL2CPP, Android 12L+.
- ⏳ The **Quest APK build** is in progress. See section 5 for the result.
- ❌ **Not yet played on a Quest.** The first headset test will need threshold tuning (lean strength, hop
  detection, hip-tap distance). All the thresholds are on the **Gestures** object in the Inspector.

---

## 3. For the graphics teammate – what you can change

**The game logic never looks at the art.** You can restyle everything (worlds, meteors, crystals, clouds),
as long as these rules hold:

| Fixed (gameplay depends on it) | Free (change as you like) |
|---|---|
| Track is **straight and flat**, ~1200 m, runs along +Z | What the ground/track/sky look like |
| **Lane width 1.4 m**, 3 lanes per player, divider between the halves | What lanes and the divider look like |
| 4 obstacle **types** (low = jump, high = duck, block = change lane, side swing = lean) | What each obstacle looks like (a meteor can be any type; it can fly in, as long as it ends up in its spot) |
| Rough size of each obstacle's hit zone | Models, materials, effects, sounds, UI style |

**Where to put the art:**
| Placeholder | Where |
|---|---|
| Obstacles, power-ups, ground, lane lines, divider, finish | `Scripts/Gameplay/TrackSpawner.cs` → `MakeVisual` / `BuildStaticScenery` (swap the basic shapes for prefabs) |
| Skateboard | `Skater` prefab → `Skateboard` child |
| Avatars | `Skater` prefab → `SkaterAvatar` → Avatar Prefab (A) / Avatar Prefab B, or **SkateRace → Use Selected Avatar (player A/B)** |
| Thrown power-up | `Scripts/Gameplay/ProjectileVisual.cs` |
| HUD / lobby text | `Scripts/UI/Hud.cs`, `GameFlow.UpdateTexts` |

**Please don't:**
- Run **SkateRace → Build Test Scene** after you've edited the scene or the Skater / RaceManager prefabs.
  It rebuilds them from scratch and your edits would be lost.
- Edit `Scripts/Network`, `Scripts/Input` or `Scripts/Core` (multiplayer, sensors, gestures). Ask first: a small change there
  can break online play.
- Make curves or hills, or add a new kind of obstacle. Those are mechanics changes, so ask first.

Tip for ChatGPT: paste this section in, so it knows what it may and may not change.

---

## 4. Open decisions / next steps
- **Turns** (turning from one street to another): not built yet. The plan is a track path that lanes and art bend
  along, done carefully to avoid VR motion sickness. We'll decide once the vision is clear.
- Power-up names and art (graphics teammate).
- Whether staying off the board should forfeit after N seconds (currently never).
- Voice chat (not built; the mouth already moves from the microphone).
- Two riders sharing one Kinect with **different** stances (one regular, one goofy) is untested.

---

## 5. Build log
| Date | What | Result |
|---|---|---|
| 2 Dec | Quest APK, first attempt | Failed near the end: a temporary file was locked ("Permission denied"), probably by antivirus. Not a code error. |
| 2 Dec | Quest APK, retry | *in progress* |

---

## 6. How to open the project (for the teammate)
1. Install **Unity Hub** + **Unity 6000.0.85f2** with **Android Build Support** (OpenJDK, SDK, NDK) and **Git**.
2. Clone this repo, then in Unity Hub → **Add project from disk** → `SkateRace/UnityProject`.
   - If the package import fails with **"Filename too long"**, run `git config --global core.longpaths true` once,
     or put the repo in a short path like `C:\VR`.
3. Open `Assets/SkateRace/Scenes/SkateRaceTest.unity` and press **Play**. It runs at the desk with the keyboard
   (keys listed in README §2A), with no headset or sensors needed.
4. To build to a Quest: **SkateRace → Quest: Build APK**. The APK appears in `SkateRace/Builds/`.
