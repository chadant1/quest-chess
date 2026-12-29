# Quest Chess

A VR chess game for Meta Quest 3 and 3S, made with Unity and Blender. It follows standard chess rules, but when you capture a piece you drop to board level and destroy it yourself in first person.

**Status: first playable version.** The whole game has been tested automatically on a PC. It has not been tried in a headset yet, so comfort, hand angles and frame rate there still need checking.

![Choosing a weapon](Previews/game_choose.png)
![A bomb on the ocean floor](Previews/game_bomb.png)
![The cannon on the moon](Previews/game_cannon.png)

## What's in it

- Full chess rules, including castling, en passant, promotion and every kind of draw
- Offline computer opponent: Beginner, Casual, Strong or Master
- Play a friend on the same Wi-Fi, headset to headset or against a PC, with no accounts
- Get up from the table: walk around each world, or look at the board from any side or from above
- Four ways to finish a captured piece: war hammer, cannon, bomb, or grab and throw (or launch it like a rocket)
- Five worlds: Mount Everest, the ocean floor, a volcano, a moon by a ringed planet and an enchanted forest, with their own gravity, weather and sound

## Play it

**[How to play](HOW-TO-PLAY.md)** covers installing it on a Quest 3 or 3S, opening it in Unity, trying it on a PC, and the controls.

`QuestChess/Tools/run_tests.ps1` plays the Windows preview automatically and saves screenshots.

## Layout

| Folder | Contents |
| --- | --- |
| `QuestChess/Assets/Scripts/Core` | Chess rules and computer opponent (plain C#, no Unity needed) |
| `QuestChess/Assets/Scripts/Game` | Table, battles, worlds, menus, sound and effects |
| `QuestChess/Assets/Scripts/Testing` | The automated player (left out of Quest builds) |
| `QuestChess/Assets/Editor` | Project setup and builds |
| `QuestChess/Assets/Models` | Exported models (FBX) |
| `QuestChess/Tools/Blender` | Python scripts that generate every model |
| `QuestChess/Tools/CoreTests` | Command-line tests for the rules and opponent |
| `Previews` | Renders and screenshots |

Third-party assets are listed in [QuestChess/CREDITS.md](QuestChess/CREDITS.md).

## Licence

[MIT](LICENSE): you may use, change and share this project, including commercially, as long as you keep the copyright notice. Third-party assets, such as the Poly Haven textures and Unity's TextMesh Pro files, keep their own licences, listed in the credits above.
