# Friendslop Spleef

A multiplayer spleef game where every player IS a different type of shovel. Break blocks under your friends, be the last shovel standing, and pick roguelike upgrades between rounds.

## Game Concept
- **Spleef**: Players stand on a grid of breakable blocks. Mine blocks under other players to make them fall!
- **Matches**: always 10 rounds; the most round wins takes it (ties share it). The match ends with a fake bitcoin-miner "takeover" screen (just a joke, nothing runs) before the winner is shown.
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
- **Coins** sit on blocks on every floor each round: 8 on the top floor down to 3 on the bottom, so the riskier floors pay more. Walk over one to grab it. If its block breaks, the coin falls and is lost.
- **Catch-up bonus**: getting knocked out pays bonus coins. The first one out gets 6, sliding down to 1 for the last one out before the winner. The winner gets no bonus.
- **No coin cap**: save up as many as you like.
- **Shop**: after every round except the final one, everyone shops at Barkley's Dig Depot, a 3D cafe built from the Mnostva interior pack, with Barkley (the RSG German Shepherd) behind the counter. He's just for flavor. If the art packs are missing, a 2D pixel-art shop is used instead. Each player gets 3 or 4 random offers. The next round starts 3 seconds after everyone presses Done, or when the 20 second timer runs out.
- Upgrades reset when a new match starts.

## Shop Upgrades (UpgradeSystem.PopulateDefaultUpgrades)
Base cost in coins (each stack you already own adds +2, or +3 for Dig Radius), then the stack limit.
- **Movement** (Blue): Jump Height +15% (6, max 5), Move Speed +10% (6, max 5), Feather Fall: gentle fall, no landing bump (5, one-time)
- **Mining** (Gold): Dig Speed +20% (7, max 5), Dig Radius: each stack breaks 1 more block in the direction you face, so 2 blocks per dig after one (9, max 3)
- **Utility** (Green): Block Decay Immunity: blocks you step on crumble 50% slower (7, max 3), Coin Magnet: 3 block reach (9, one-time), Ghost Step [G]: blocks you walk on don't start crumbling for 5s, once per round (11, one-time), Extra Life: fall out once and you're dropped back onto a safe block on the top floor; used up when it saves you, buy another later (20, hold one at a time)
- **Sabotage** (Red): one tool at a time (buying another replaces it), each usable once per round. Earthquake [Q]: every block on your floor cracks to 50% (15). Blind Toss [E]: dirt in the nearest cat's eyes, 3s blur (12). Ice Patch [R]: the 3x3 blocks under you turn to ice for 5s and everyone else slides (13)

You can tell upgrades apart at a glance: Dig Radius widens the blade and gives it a glowing gold edge (it digs 1 extra block per stack), Dig Speed throws embers off the shovel, Move Speed leaves glowing foot trails, Jump Height adds metal coil-spring legs, Feather Fall adds feather wings that flap when you fall, Coin Magnet puts a magnet in orbit around your head, Decay Immunity shows a blue shield ring under your feet, and a sabotage tool floats over your head as a lit badge.

The 3D shop points at the downloaded packs through `Resources/ShopAssets.asset`. It's created automatically when the editor loads; to recreate it, use **Friendslop > Rebuild Shop Assets**.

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
