# Quest Chess

A VR chess game for Meta Quest 3, made with Unity and Blender. It follows standard chess rules, but when you capture a piece you drop to board level and destroy it yourself in first person.

**Status: in progress, not playable yet.** The chess rules, computer opponent and 3D models are done. The Unity scenes, VR controls and captures are still to be built.

![The board](Previews/board.png)
![The pieces](Previews/lineup.png)

## Done

- Full chess rules: castling, en passant, promotion, checkmate, stalemate, repetition, fifty-move and dead-position draws
- Offline computer opponent with four levels
- Six ornate pieces, each with lighter distance versions and pre-cut shards
- Board, pedestal, war hammer, cannon and bomb
- Five worlds: Everest, ocean floor, volcano, ringed-planet moon and enchanted forest

## Planned

- Picking up and moving pieces by hand
- First-person captures with a choice of hammer, cannon, bomb or grab-and-throw
- World selection menu, sound and effects
- Quest 3 build

## Layout

| Folder | Contents |
| --- | --- |
| `QuestChess/Assets/Scripts/Core` | Chess rules and computer opponent (plain C#, no Unity needed) |
| `QuestChess/Assets/Models` | Exported models (FBX) |
| `QuestChess/Assets/Textures` | CC0 textures from Poly Haven |
| `QuestChess/Tools/Blender` | Python scripts that generate every model |
| `QuestChess/Tools/CoreTests` | Command-line tests for the rules and opponent |
| `Previews` | Blender preview renders |

Third-party assets are listed in [QuestChess/CREDITS.md](QuestChess/CREDITS.md).
