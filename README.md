# Friendslop Spleef

A multiplayer spleef game where every player IS a different type of shovel. Break blocks under your friends, be the last shovel standing, and pick roguelike upgrades between rounds.

## Game Concept
- **Spleef**: Players stand on a grid of breakable blocks. Mine blocks under other players to make them fall!
- **Shovel Characters**: You ARE the shovel. Each shovel type has different stats (speed, dig rate, special abilities).
- **Roguelike Upgrades**: After each round, the winner picks from 3 random upgrades that stack across rounds.
- **Googly Eyes**: Every shovel has physics-based googly eyes. Non-negotiable.

## Shovel Types
1. **Flat Spade** - Balanced all-rounder
2. **Round Scoop** - Faster mining, slower movement
3. **Pointy Trowel** - Precise, single-block specialist
4. **Snow Plow** - Wide dig area, heavy and slow
5. **Spork** - The forbidden shovel. Chaotic energy.

## Upgrade Categories
- **Mining** (Gold): Sharper Edge, Wide Blade, Long Handle, Lucky Strike
- **Movement** (Blue): Greased Handle, Spring Loaded, Air Scoop, Dirt Dash
- **Chaos** (Purple): Trail Filler, Heavy Landing, Banana Peel, Growth Spurt, Shrink Ray
- **Sabotage** (Red): Corrosive, Shockwave Dig, Dirt Chucker

## Setup in Unity

### Requirements
- Unity 2022.3 LTS or newer (Unity 6 recommended)
- Netcode for GameObjects package (included in manifest)

### Steps
1. Open Unity Hub and create a new 3D project (or open an existing one)
2. Copy the contents of this `FriendslopGame` folder into your Unity project root
3. Unity will import the packages from `Packages/manifest.json`
4. Create a new scene or open the default one

### Scene Setup
1. Create an empty GameObject named "NetworkManager"
   - Add `NetworkManager` component
   - Add `UnityTransport` component
   - Add `NetworkSetup` script
   - Add `GameManager` script
   - Add `ArenaManager` script
   - Add `UpgradeSystem` script

2. Create a Player Prefab:
   - Create an empty GameObject
   - Add `NetworkObject` component
   - Add `ShovelController` script
   - Add `ShovelModelGenerator` script
   - Add `Rigidbody` (gravity on)
   - Add `CapsuleCollider`
   - Save as Prefab in Assets/Prefabs
   - Assign to NetworkManager's Player Prefab slot AND NetworkSetup's playerPrefab

3. Create a Camera:
   - Add `SpleefCamera` script to the Main Camera

4. Create UI:
   - Add a Canvas with `LobbyUI` script
   - Add a second Canvas (or panel) with `UpgradeSelectUI` script
   - Wire up buttons and text fields

### Testing Locally
1. Build the project
2. Run one instance as Host
3. Run another instance and click Join (address: 127.0.0.1)
4. Start the game from the host's lobby

## Architecture
```
Scripts/
  Player/
    ShovelType.cs          - ScriptableObject for shovel stats
    ShovelController.cs    - Movement, digging, network sync
    ShovelModelGenerator.cs - Procedural shovel models from primitives
    GooglyEyePhysics.cs    - Physics-based googly eyes
  Game/
    BreakableBlock.cs      - Individual arena block (network synced)
    BlockMining.cs         - Minecraft-style mining timer per block
    ArenaManager.cs        - Arena generation and management
    GameManager.cs         - Round flow, scoring, win conditions
    UpgradeSystem.cs       - Roguelike upgrade definitions and stacking
  Network/
    NetworkSetup.cs        - Host/join, transport config, player spawning
  Camera/
    SpleefCamera.cs        - Follow cam with spectator mode
  UI/
    LobbyUI.cs             - Connection and lobby interface
    UpgradeSelectUI.cs     - Post-round upgrade card selection
```
