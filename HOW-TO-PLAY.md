# How to play Quest Chess

There are three ways in:

1. [Install it on a Quest 3 or 3S](#1-install-it-on-a-quest-3-or-3s)
2. [Open it in Unity](#2-open-it-in-unity)
3. [Try it on a Windows PC without a headset](#3-try-it-on-a-windows-pc-without-a-headset)

## 1. Install it on a Quest 3 or 3S

The game is not in the Meta store, so you install it yourself from its `QuestChess.apk` file. Meta only allows this in **Developer Mode**.

### Turn on Developer Mode (once)

You must be 18 or over, and the headset must already be paired with the Meta Horizon app on your phone.

1. Sign in at [developers.meta.com](https://developers.meta.com/horizon/) with the same Meta account as your headset and create an organization. Any name will do.
2. If Meta asks you to verify your account, add a mobile number or a payment method.
3. In the **Meta Horizon** phone app, tap the headset icon, choose your headset, then **Headset Settings > Developer Mode** and turn it on.
4. Restart the headset.

### Install the game

1. Download `QuestChess.apk` from this repository's **Releases** page, or [build it yourself](#build-the-quest-version).
2. On Windows, install Meta's [Oculus ADB driver](https://developers.meta.com/horizon/downloads/package/oculus-adb-drivers/): unzip it, right-click the `.inf` file and choose **Install**.
3. Connect the headset to the computer with a USB-C cable that carries data, not only power.
4. Put the headset on and accept **Allow USB debugging**. Tick **Always allow from this computer**.
5. Install it in either of these ways:
   - **Meta Quest Developer Hub** (easiest): install Meta's free Developer Hub program, open the page for your headset and drag `QuestChess.apk` onto it.
   - **Command line**: run `adb install -r QuestChess.apk`. `adb` comes with Android's platform tools. Unity installs a copy too, in `Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools` inside its own folder.

### Start it

In the headset, open your app **Library**, set the filter at the top to **Unknown Sources** and choose **Quest Chess**.

### If something goes wrong

| Problem | Try this |
| --- | --- |
| The computer does not see the headset | Use a different cable, and look inside the headset for the USB debugging question |
| No Developer Mode switch in the phone app | Finish creating the organization and verifying your account, then restart the app |
| Unknown Sources or the game is missing | Restart the headset, and check you are using the account that owns Developer Mode |
| "Signatures do not match" while installing | Remove the older copy of Quest Chess from the headset, then install again |
| The menu is not in front of you | Press B or Y to face the table |

## 2. Open it in Unity

### Get the project

- With Git: `git clone https://github.com/chadant1/quest-chess.git`
- Without Git: on the repository page choose **Code > Download ZIP** and unzip it.

### Open and play

1. Install [Unity Hub](https://unity.com/download), then Unity **6000.3.31f1**. For the Quest version, also tick **Android Build Support** with **OpenJDK** and **Android SDK & NDK Tools**.
2. In Unity Hub choose **Add > Add project from disk** and pick the `QuestChess` folder inside the download, not the folder above it.
3. Open it. The first time takes several minutes.
4. Open `Assets/Scenes/Main.unity` and press **Play**. You can play with a mouse and keyboard.

### Build the Quest version

1. In Unity's top menu choose **Quest Chess > Rebuild project**, then **Quest Chess > Build for Quest**.
2. The result is `QuestChess/Build/Quest/QuestChess.apk`. Install it as described above.

The first build is slow, and later ones are much quicker.

## 3. Try it on a Windows PC without a headset

In Unity choose **Quest Chess > Build Windows preview**, then run `QuestChess/Build/Windows/QuestChess.exe`.

## Playing a friend

Two people can play each other on the same Wi-Fi, for example one on a Quest 3 and one on a Quest 2. A PC can join in too. There are no accounts and nothing goes over the internet.

1. Install the **same version** of the game on both devices and connect both to the same Wi-Fi. A guest network often stops devices from seeing each other.
2. On one device, choose the world and side you want, then **Play a friend > Host a game**.
3. On the other, choose **Play a friend > Find a game**, then the game that appears.

You see each other's head and hands across the table, and the piece the other person is carrying. When you capture, you fight your battle while your friend thinks about their next move. After the game, **Play again** swaps sides. **Undo** is off against a friend.

If someone takes their headset off or loses Wi-Fi, the game waits and carries on when they return.

If you are in the same room, stand well apart. You cannot see each other's real bodies.

| Problem | Try this |
| --- | --- |
| The game does not appear | Check both devices are on the same Wi-Fi and not a guest network. Wait 15 seconds, or swap who hosts |
| "Has a different version of the game" | Install the same `QuestChess.apk` on both |
| A PC is hosting and is not found | If Windows asks, let Quest Chess through the firewall on **private** networks, or host on the headset instead |

### Which headsets work

| Headset | |
| --- | --- |
| Quest 3, Quest 3S | Designed for these |
| Quest 2, Quest Pro | Should work with up-to-date headset software, but graphics may be less smooth |
| Quest (first model) | Does not work: its software is too old |

## Controls

| | Quest | PC |
| --- | --- | --- |
| Move a piece | Reach out and hold grip, or point and hold grip | Drag it |
| Move by pointing | Trigger on the piece, then on the square | Click the piece, then the square |
| Press a button | Point and pull the trigger, or poke it | Click |
| Swing the hammer | Swing your arm | Click |
| Fire the cannon | Point, then trigger | Aim with the mouse, click |
| Bomb | Hold grip to light it, throw and let go | Hold and release the mouse button |
| Grab and throw | Point, hold grip, fling; trigger launches it | Hold, flick, release; Space launches it |
| Skip a battle | B or Y | Esc |
| Walk around the world | Left thumbstick | W A S D or arrow keys, Shift to run |
| Look around | Move your head | Hold the right mouse button and move the mouse |
| Go round the table | Right thumbstick left or right, while facing the table | Q and E |
| Turn on the spot | Right thumbstick left or right, away from the table | Look with the mouse |
| Look at the board from above | A or X | F |
| Zoom in | Lean closer | Mouse wheel |
| Back to your seat | B or Y | R |
| Raise or lower the board | Right thumbstick up or down | Page Up or Page Down |

The panel beside the board also has **Left**, **Above**, **Right** and **Back to my seat** buttons.

**Exploring.** You can leave the table at any time and walk across each world. Cliffs, deep water, lava and solid things stop you. In a headset the edges of the view darken while you walk, which helps against motion sickness.

**Picking a piece behind another.** A gold ring floats over the piece you are pointing at. If the piece in front cannot move, the game picks the one behind it. If it is still hard to reach, look from the side or from above.

Clear some space before a battle: swinging and throwing use your whole arm.
