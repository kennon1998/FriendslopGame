# Friendslop Spleef

A multiplayer spleef game where every player IS a different type of shovel. Break blocks under your friends, be the last shovel standing, and pick roguelike upgrades between rounds.

## Game Concept
- **Spleef**: Players stand on a grid of breakable blocks. Mine blocks under other players to make them fall!
- **Shovel Characters**: You ARE the shovel. Each shovel type has different stats (speed, dig rate, special abilities).
- **Roguelike Upgrades**: Collect coins during the round, then spend them in the shop between rounds. Upgrades stack for the rest of the match.
- **Googly Eyes**: Every shovel has physics-based googly eyes. Non-negotiable.

## Shovel Types
1. **Flat Spade** - Balanced all-rounder
2. **Round Scoop** - Faster mining, slower movement
3. **Pointy Trowel** - Precise, single-block specialist
4. **Snow Plow** - Wide dig area, heavy and slow
5. **Spork** - The forbidden shovel. Chaotic energy.

## Coins and the Shop (catch-up mechanic)
- **Coins** sit on blocks on every floor each round: 15 on the top floor down to 5 on the bottom, so the riskier floors pay more. Walk over one to grab it. If its block breaks, the coin falls and is lost.
- **Catch-up bonus**: getting knocked out pays bonus coins. The first one out gets 10, sliding down to 2 for the last one out before the winner. The winner gets no bonus.
- **Wallet cap**: you can hold at most 25 unspent coins, so spend them.
- **Shop**: after every round except the final one, everyone shops at Barkley's Dig Depot. Barkley is the dog shopkeeper; he's just for flavor. Each player gets 3 or 4 random offers. The next round starts 3 seconds after everyone presses Done, or when the 15 second timer runs out.
- Upgrades reset when a new match starts.

## Shop Upgrades (UpgradeSystem.PopulateDefaultUpgrades)
Cost in coins, then the stack limit.
- **Movement** (Blue): Jump Height +15% (4, max 5), Move Speed +10% (4, max 5), Feather Fall: gentle fall, no landing bump (3, one-time)
- **Mining** (Gold): Dig Speed +20% (5, max 5), Dig Radius +1 block (5, max 3)
- **Utility** (Green): Block Decay Immunity: blocks you step on crumble 50% slower (5, max 3), Coin Magnet: 3 block reach (6, one-time), Ghost Step [G]: blocks you walk on don't start crumbling for 5s, once per round (8, one-time)
- **Sabotage** (Red): one tool at a time (buying another replaces it), each usable once per round. Earthquake [Q]: every block on your floor cracks to 50% (10). Blind Toss [E]: dirt in the nearest cat's eyes, 3s blur (8). Ice Patch [R]: the 3x3 blocks under you turn to ice for 5s and everyone else slides (9)

You can tell upgrades apart at a glance: Dig Radius makes the blade wider, Move Speed adds motion lines, Jump Height adds spring legs, and a sabotage tool shows as a badge over your head.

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
    UpgradeSystem.cs       - Coins, shop offers and purchases, upgrade stacks (server-authoritative)
    UpgradeSystem.Abilities.cs - Ghost Step and sabotage keys (Q/E/R/G), checked on the server
    ArenaManager.Coins.cs  - Coins on blocks: spawning, pickup claims, falling with broken blocks
  Network/
    NetworkSetup.cs        - Host/join, transport config, player spawning
  Camera/
    SpleefCamera.cs        - Follow cam with spectator mode
  UI/
    LobbyUI.cs             - Connection and lobby interface
    ShopUI.cs              - Between-rounds shop with Barkley the dog
    CoinHud.cs             - Coin counter and ability keys during a round
    UpgradeSelectUI.cs     - Retired stub (kept so old scenes don't show a missing script)
```
