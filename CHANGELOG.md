# Changelog

Every change to Friendslop Spleef, oldest first. New entries go at the bottom.
Commit hashes in brackets link each entry to git history.

## 2026-10-20

### Getting a round working
- Initial project: Unity 6, Netcode for GameObjects, Claude Code setup [9beb43d]
- SceneSetup compile fixes; every player gets a visible procedural shovel model [ebe8d18]
- A full round is playable end to end [7cbb3ae]
- First-person view with a shovel swing animation [4361312]
- Textured blocks; the texture set rotates each round [1b3a984]
- Full-size cube blocks, slimmer body, highlight on the block you're aiming at [5f0b863]

### Cats
- Support for a custom player model from Resources/PlayerModel [189962f]
- Cat player model with walk / idle leg animation [43f76e3]
- Older scenes upgrade to the first-person camera at runtime; DX11; diagnostics [68cf816]
- Over-the-shoulder third person by default; V toggles first person [e39d5d0]
- The cat carries its shovel in its mouth (seen in third person and by others) [787234b]

### Online and the arena
- Online play through Unity Relay join codes [100d021]
- 3-floor 20x20 arena, scores and names, box walls, power-ups, prefab ID fix [a9a9e60]
- 5 floors; blocks you walk on crumble; panorama walls; power-up orbs expire [e775a2f]
- One power-up orb per floor, slower decay, bigger scoreboard [ebc0f51]

### Polish and menus
- App icon, sounds, floor lighting, a real pause menu with settings, twice as many orbs [ea032d5]
- Pause menu Save Settings and Reset to Defaults with confirmation [6129616]
- Frame limit, FPS counter, shadows toggle; GPU-instanced blocks, less garbage [4de9512]
- Prank "crypto miner" death screen [f7913df]
- Per-player cat colors; orbs last 5 seconds [4c82ffa]
- Pausing pauses everyone; two-column pause menu; slower death screen [039a0ad]
- Roof light, lower input latency, desync fixes, fun-font nameplates [526f3dc]
- Menu background art behind the name / join screens [79e77d9]
- Pause menu Leave / Remake / Host New; name filter; pause time limit; Big Dig nerf; brighter cat colors [3a71141]
- Server-side dig rate limit; prank screen cleaned of real miner / antivirus names [a57dc7f]

### Coins and the shop
- Coins on blocks, catch-up bonus for early knockouts, between-round shop with Barkley the dog [2eba0f9]
- 3D cafe shop with a German Shepherd shopkeeper; pricier shop, fewer coins, richer upgrade visuals [0a30fec]
- Shopkeeper twice as big, standing behind the counter; size and spacing tunable [04cab56]
- Dig Radius breaks +1 block per stack in the facing direction; matches are 10 rounds and end on the prank screen [5f0379d]

## 2026-10-21

### Economy, decay and the shop
- Copy button and tan box for the lobby join code [0cb1c94]
- Every 10 blocks you dig pays 1 coin; decayed blocks pay nothing; decay 50% faster [0cb1c94]
- Stronger upgrades; shopkeeper doubled to 4.2m; lava under the bottom floor [0cb1c94]
- Shop art packs (cafe props, dog model) added to the repo [451e50e]
- Coins only come from mining and the catch-up bonus; Coin Magnet removed from the shop [b402816]
- Decay another 50% faster; shopkeeper speaks game-themed brain rot; shop room deep enough for his tail; "NEED X MORE" fits its button [6f0b076]
- Shopkeeper renamed Ollie; shop renamed Ollie's Shop, sign moved to the top of the screen [43421b8]

### Audio
- Juicier synthesized sounds (block crumble, Mario-style coin, weighted swing, brass fanfare, bark) [464672f]
- Procedural music: chiptune during rounds, calm loop in menus and the shop; round ambience [464672f]
- Footsteps, landing thuds and a falling-out whoop; music volume slider [464672f]

### Menus
- Main menu scene: wobbling title over an orbiting arena, Ollie in the corner, Play / Settings / Credits / Quit [d405f4a]
- One settings screen shared by the main menu and pause menu (volumes, resolution, fullscreen, quality, sensitivity) [d405f4a]
- Fade-to-black scene loading [d405f4a]

### Visual and audio fixes
- Seamless, smoother lava texture [fc0616e]
- Less static in sounds and music (soft clipping, gentler noise, no stacking 25 copies of one sound) [fc0616e]

### Shop cards
- Shop offers are collectible trading cards with a rendered picture of each upgrade, rarity and holo shine [d5c696d]
- Card price turns white when you can afford it [04f7436]

### Maps
- Map vote in the lobby and shop; new maps The Funnel (shrinking round layers with slopes) and Stone Garden (round layers with stone pillars) [9407ab0]
- Stone Garden pillars run through every layer from the pit to the roof, so there's nowhere safe to stand on them [81b977a]

### Controller
- Full gamepad support: Input System action asset, right-stick look, controller-navigable menus, button prompts that follow the device you're using [e278cc2]

### Map tweaks
- Changelog started (this file) [1c6f75d]
- Map vote off for now: every round is a random map, never the same one twice in a row [f8faf36]
- Stone Garden pillars are scattered randomly instead of mirrored [f8faf36]
- Funnel slopes are slippery: no grip, no jumping back up, you slide down to the next layer [f8faf36]

### More maps
- Hellfire Arena: fire jets along the walls (knockback, 3 hits sets you on fire), lava cracks that erupt and take out neighboring blocks, swinging spike balls; all faster on lower layers [3c9a323]
- Bridges: corner platforms joined by an X of narrow bridges; cut a bridge to strand a platform; each layer slightly offset [8ecfc3c]
- Swiss Cheese: full grid with 15% of blocks missing at random, different holes on every layer [8ecfc3c]
- Players spawn where the map has ground (corner platforms on Bridges) [8ecfc3c]

### Obstacle maps
- Spin Cycle (sweeper bars), Meteor Shower (warned meteors smash 3x3 craters), Pinball (bumpers launch you); Blind Toss now blacks out the screen [fac0cbe]

### Refactor (no gameplay changes)
- GameManager.Instance replaces scene searches; network singletons clear themselves on destroy [506f75c]
- UI singletons keep a static instance instead of searching the scene; all singletons clean up on destroy [1b97a29]
- Shared geometry/particle helpers moved to Scripts/Common/ProceduralPrimitives; one shared upgrade category color table [b8813c7]
- MaterialFactory: one way to copy material templates, cached plain colors; fixes materials leaking on every shovel, mud puddle and dirt clod [467d9fc]
- Controller hint style cached, pillar cells keyed by Vector2Int, lobby UI unsubscribes from game events [5c4e7a4]

### Lobby, looks and the shop
- Party-style lobby: 8 cards with live 3D cats, color picker, ready rules (no shared colors), host start; deep matte fur colors that only recolor the orange fur [f3a1c97]
- Tool-pack shovel with Minecraft-style blade tiers, bat swap, card art from the pack; map color themes; solid roof and hidden lights; battle music pack; new menu and lobby art [f3a1c97]
- Weapons for one round: Golf Club (huge launch) and Sword (2s stun); Stone Garden pillars anywhere with safe spawns; ~100 Ollie lines; tuning [f3a1c97]

### Friendslop features
- Dig credit and a kill feed: every fall names who's to blame [b245923]
- Meow button (tap meow, hold yowl); Swap orb; Hot Potato orb [2e2e6c0]
- Ghost cats: knocked-out players fly around and boo blocks to 70%; spectator follow-cam [c9c125d]
- Coyote time and jump buffer; host picks 5 / 10 / 15 / 20 rounds; dust puffs and rising-pitch break chains [e64cbc7]

### Bots
- Host can add cat bots in the lobby (Easy / Normal / Hard); they never dig the block under themselves, steer around holes, lead and box in their target, and dodge when someone digs at them [b59471d]
- Boss bots: the host's arrows on each lobby slot pick Player / Bot / Gorilla; the Gorilla is a big blocky ape with a double jump and a 5x5 crater [8668b75]
- Gorilla in natural colors (black fur, silverback, dark skin, brown eyes); player color is now a wristband [88edf88]
- Smarter gorilla: digs a block past you so its 5x5 crater never takes its own floor, stays in reach, plays one difficulty up, always watches for holes; a bit faster (6.5) [cf17424]
- Gorilla double-jumps to safety when its floor is dug out; its crater is now 3x3 [3df5440]
- Cheetah boss: no shovel, 12 m/s, blocks it steps on crumble 4x faster; laps you to crumble a ring around you [2b77ec6]
- Gorilla boss uses the Hugo model (Friendslop > Setup Boss Models), repainted in natural colors; bots avoid crumbling blocks [2b77ec6]
- Sound: at most 6 sounds start in the same instant, so a pile-up (shop entry glitch) can't jam into one loud burst [5ed9d1e]
- Main menu: HOST GAME goes straight to a lobby, JOIN GAME asks for the join code [1ac7d56]
- Boss sounds: gorilla grunts, chest-beat roar and heavy steps; cheetah chirps, snarl and light paws [1ac7d56]
- Removed the 7777 port box; the old join screen no longer flashes up when hosting or joining from the main menu [378e035]
- First screen is now name + HOST GAME + JOIN GAME; Join asks for a join code or IP, then takes you to that lobby [ff5c93f]
- Fix: the Hugo gorilla showed up as just a floating shovel (model sized 100x too small) [924d583]
- Gorilla and Cheetah make no sound until the round starts; cat bots meow every 12-25s [d18363c]
- Cheetah stays on the ground (no dodge or gap hops) and its paws crumble a slightly wider trail (0.4m reach) [f84c6c8]
- Gorilla jumps further: 1.45x speed in the air and a slightly stronger jump [439a9db]
- Gorilla: always faster with a triple jump; every 10s a stun slam that cracks the floor under you and powers him up for 4s [5d66268]
- Cheetah: 14 m/s and a pounce that stuns on contact (6s cooldown), then laps you while you're frozen [5d66268]
- Bosses hunt one cat at a time, skip the shop, and step off crumbling blocks (Hard bots too) [5d66268]
- New shop item Extra Life (20 coins): fall out once and you're dropped back onto the top floor [2757a0a]
- Cat bots buy everything they can afford, like players; bosses never shop [2757a0a]
- Cheetah trail waits 0.5s before crumbling and shakes 0.3s before each block drops, so it no longer falls into its own trail [c9f04dc]
- Gorilla is back to the blocky box model (Hugo is still one setting away) [3a88a66]
- Funnel slopes are slippier and nobody can jump off them, so bosses no longer get stuck under the floor above [1f479cc]
- Power-up orbs show their name and what they do above them, are bigger, easier to touch and last 8s [1f479cc]
- Host picks 2-7 floors in the lobby; the Funnel shrinks evenly whatever the count [1f479cc]
- Kills: +2 coins each, a big "YOU DUG OUT ...!" message, and a KILLS column on the scoreboard [8c89906]
- Power-up timers are cards with a draining bar and big seconds, red when done to you, blinking near the end [8c89906]
- Bigger, nicer coin counter at the top middle (spinning coin, counts up) [8c89906]
- New voices for the cat meow and yowl, gorilla grunt and chest-beat roar, cheetah chirps and snarl [9ab7cdc]
- Meow is on T by default (was M) [9ab7cdc]
- Bottom-left CONTROLS panel: every action you have right now with its key [9ab7cdc]
- Bosses stop killing themselves: the Gorilla's slam no longer cracks the floor under the Gorilla, and bots only dig down after a cat below when there's a block to land on [202e5ab]
- Bosses go after real players a bit more than cat bots, and fight other bosses too [202e5ab]
- Gorilla has 3 air jumps (4 jumps in all, 5 while powered up) [2f10dd4]
- Bosses save themselves from any fall, not just a dug-out floor: short hops, knockbacks, floor gone mid-jump. They spend air jumps one at a time on the way down, steer for the nearest floor that isn't crumbling, and don't fight a drop they dug on purpose [2f10dd4]
- Bosses leave each other alone: they never target another boss, and a boss's stun can't hit another boss [fc3b7fe]
- A round ends once every cat is out, even if bosses are still standing ("The bosses win!", nobody scores) [f3ff5c7]

### Refactor: big files split by responsibility (no gameplay changes)
- ShovelController split into partial files: Movement, Dig, Effects, Combat, Ghost, Meow, Visuals [af1cc3c]
- ArenaManager block decay, scenery building and power-up orbs moved to their own partial files [8c5fde1]
- ShopUI trading cards and pixel-art assets moved to their own partial files [6b0c8d0]
- Power-up orbs are 3D figures you can tell apart at a glance (bomb, snail, gold shovel, shaking screen, arrows, ice, lightning, bat, spring, long shovel, swapping cats, potato) on a glowing disc in their color [4057923]

## 2026-10-22

### Bot difficulties
- All bot difficulties put not falling first: they watch for holes and step off crumbling floor ~90% of the time (Hard always), and dodge diggers more [b454787]
- Easy bots mostly wander and only dig at you now and then; Normal bots hunt the nearest cat and dig at them almost every chance; Hard bots lock onto one cat, ignore far-off orbs, and almost always dig down after a cat that dropped a floor [b454787]
- Removed the fake "crypto miner" prank screen at match end; it could pass for real malware on Steam. The match goes straight to the winner banner [b128bbd]

### Steam version (steam branch)
- Steam starts with the game (test App ID 480, Facepunch.Steamworks 2.5.2); without Steam running it carries on with join codes [176017a]
- The name box starts as your Steam name until you pick one [176017a]
- Friendslop > Build Steam builds to Builds/Steam/ [176017a]
- With Steam running, Host opens a friends-only Steam lobby over the Steam relay (no join code): the INVITE button opens Steam's invite window, and friends can also Join Game from your Steam profile, even with the game closed. Without Steam it falls back to join codes [c1696c4]
- Third-party licenses (Facepunch.Steamworks, Facepunch Transport) ship next to the exe as ThirdPartyNotices.txt [c1696c4]
- Less lag for joiners over the Steam relay: messages go out immediately instead of waiting on Steam's send buffering, the receive side takes up to 256 messages a frame instead of 32, and Netcode gets the real Steam ping [4015700]
- Known limit while on test App ID 480: accepting an invite with the game closed launches Spacewar, not this game. Start the game first, then accept. Fixed by getting our own App ID
### Jump fix
- Jumps no longer get eaten when your cat's middle hangs over a hole or a block edge: the ground check is a sphere nearly as wide as the body instead of one ray from its center [ef2f263]
- A jump press that never turns into a jump writes "[Friendslop] Jump press missed" with the reason to Player.log, for tracking down "my jump didn't work" [ef2f263]

### Smoother play
- Other cats move smoothly instead of freezing and jumping: positions go out ~30 times a second without guaranteed delivery (a lost one is skipped, not waited for) and each cat is shown 0.1s in the past, gliding between real positions. Other people's cats no longer use physics interpolation, which fought that placement. The host's dig, boo and coin checks use the newest position [7e3f4a7]
- Show FPS also shows CPU time per frame, draw calls and garbage per frame [bc00c78]
- Measuring: `FriendslopSpleef.exe -perftest 60` hosts a game with 7 bots, measures 60s of play and writes perftest.txt next to Player.log; Friendslop > Build Perf Test makes a development build that also times each part of the frame [bc00c78]

### Crowns and cosmetics
- Winning a match outright against at least one other person earns a crown, saved on your PC; ties and bots-only wins don't count. The winner's game-over screen says "+1 CROWN!" [4ccf5a9]
- STORE on the main menu: buy and wear cosmetics with crowns, with a live preview of your cat: Crown hat (15), Golden metallic fur (10), Red Cape that swings as you move (5) [4ccf5a9]
- STYLE button on your lobby card: pick which owned hat, fur and cape to wear; everyone sees it in the lobby and in the arena [4ccf5a9]
- Steam build: crowns and cosmetics are saved per Steam account [b0c134a]
- Steam build: no name box; with Steam running your name is your Steam name (cut to 10 characters), shown as "PLAYING AS" on the main menu. Without Steam the name box comes back [c4f2c31]
- Big stutter fix: the controls panel (bottom left) worked out every key name ("Space", "LMB") from scratch on every UI event, making ~1.9 MB of garbage a frame. Key names are now cached and the coin HUD draws once a frame. Perf test on a Ryzen 5800X / RTX 4070: average 129 -> 188 FPS, slowest 1% of frames 39 -> 70 FPS, garbage 1.9 MB -> 13 KB a frame [a5cdea2]
- The perf test now also switches each kind of script off in turn and reports what it costs; the open editor builds on request from Builds/build-request.txt (BuildRequestWatcher) [866a439]
- Rendering ~4x faster: the main camera uses deferred rendering, which handles the arena's ~2000 blocks and ~50 lamps far better than forward rendering. Perf test, same conditions (uncapped, profiler on): average 108 -> 436 FPS, slowest 1% of frames 51 -> 152 FPS, 3D drawing ~6 ms -> 1.3 ms a frame. Deferred has no MSAA, so edges can look a touch sharper [8f4dbc3]
- The perf test runs uncapped, flips each change off/on every second to cancel the round's natural drift, and has a lighting/rendering-only mode (-perfrender) [10039e3]
- V-Sync is off by default (players who turned it on keep it) [6447be0]
- Main menu: STORE and SETTINGS are full-width buttons again, one per row (the buttons are slightly shorter so all six fit) [6447be0]
- Steam build: the main menu shows your Steam name as big gold text under PLAYING AS instead of a box that looked like it wanted typing, and the arena join screen's old name box is hidden [1d183bc]
- Pressing Play with the arena scene open now starts at the main menu like the real game, instead of the arena's old Host / Join screen [e7c111d]
- Our own cat: same body and animations, but a bigger head and ears, big paws, our own fur painted in code (white muzzle, chest bib and socks, a dark saddle, ringed tail with a white tip, forehead stripe) and a cartoon face built from shapes that blinks and goes wide-eyed when falling. Player colors and Golden recolor it [f33d8b9]
- The crown sits on the skull and the cape lies along the back (the cat is on all fours), both placed from the measured mesh instead of guessed offsets [f33d8b9]
- Dev tool: `-catshot` renders the cat from several angles to PNGs next to Player.log [ededa9d]
- Steam build: INVITE opens an in-game list of your online Steam friends (friends already in the game first), each with an INVITE button that sends a normal Steam invite. Steam's overlay window often can't attach to a Unity game (never in the editor, and not when the exe is started outside Steam); a STEAM OVERLAY button still tries it [7adca3b]
- Ollie the shopkeeper is now white with black spots, black ears and a black patch around one eye, painted in code over the dog pack's German Shepherd (only its fur grain, eyes, tongue, nose and paw pads are kept). The -catshot tool photographs him too [1090a14]
- Cats get a dark cartoon outline, dark-rimmed eyes, whiskers and a bigger open mouth (tongue and two fangs) so the white muzzle reads [4bde82a]
- Our own cartoon shovel replaces the downloaded one: wooden handle with a wrap in the shovel's color, a D grip, a dark socket, and a chunky blade shaped per shovel type that still changes with tool tier [4bde82a]
- Ollie: no more brown flecks, a rounder bigger head with a shorter snout and bigger ears, and the same outline as the cats [4bde82a]
- The shop is now Ollie's Shovels: the cafe furniture repainted (red counter, mustard table, navy shelves, pale blue walls with navy trim), an OLLIE'S SHOVELS sign on the counter, a DIG DEALS chalkboard, a WIPE YOUR PAWS mat, a rack of our shovels, crates of arena blocks and a dirt pile with a shovel in it instead of the coffee machine [4bde82a]
- Ollie is the regular German Shepherd again (the pack's own coat and face, no outline); the spotted coat and face reshape are gone [ed6185d]
- Cat mouth redone: a short line down from the nose into a curvy ":3" lip, with a smaller ink-rimmed open mouth, pink tongue and two fangs under it [e8ee011]
- Shovel about 15% longer (blade further out, grip end further back; the cat still holds it at the same spot) [e8ee011]
- Cat face fixed: the nose and mouth sit up on the front of the face instead of at the snout tip (the mouth used to hang below the chin), the mouth is bigger, and the big white patch under the eyes is now two white cheek pads around the mouth plus the chin [06adfe2]
- Friendslop > Cat Portrait (or "portrait" in Builds/build-request.txt) renders close-ups of a cat to Builds/portrait-*.png [06adfe2]
- Cat mouth is now 3D and actually holds the shovel: two puffy white ":3" lip pads over the handle, a round chin under it, two fangs biting down and a dark slot of mouth around it, placed where the handle crosses the face and tilted along it [594a680]
- 3D cat mouth reverted: back to the flat ":3" mouth from the face fix [d2e7b5d]
- Leaving a game (pause menu LEAVE / END GAME, or the host dropping) goes back to the main menu with the Store, instead of the old join screen; the reason shows there [f9b0cf5]
- Meteor Shower: three times the meteors (3 drop together each time, same warning rings) [d201951]
- The Funnel is much steeper: each floor is only 3 blocks narrower than the one above (30, 27, 24, 21, 18 for 5 floors) instead of shrinking to a 6-block bottom, so the slopes are ~70 degrees and you slide straight down [d201951]
- Holding the meow button (T / gamepad Y) yowls again: the meow from the start of the hold was tripping the server cooldown and silently blocking every yowl [ffd9ec5]
- The Gorilla chases harder: it no longer jukes away when someone digs at it, charges right in when its slam is ready instead of hovering at digging distance, and when its cat is on another floor it stalks right above / below them instead of wandering off (the Cheetah stalks too) [5795091]
- Steam lobbies now have a 6-letter join code too (shown in the lobby and copied to the clipboard when hosting); typing it on the Join page finds the lobby through Steam's lobby search, then falls back to Relay codes. The lobby is public so the search can see it. In the invite list, SENT turns back into INVITE after 3 seconds so you can invite the same friend again [c51aa77]
- Cat face back to the first custom one: big round eyes, pink nose at the snout tip and a little "w" mouth, white muzzle and chin, no whiskers or open mouth, and no dark cartoon outline. The longer shovel stays [9d95316]
- The cat has a black cartoon outline again, around the body only; the current face (round eyes, pink nose, "w" mouth) is unchanged [a9d270b]
- Floors now collapse on a clock: 25 seconds into a round the whole top floor cracks, rattles for 3 seconds and crumbles away, then each floor below goes 10 seconds after the one above (35s, 45s, 55s...), and the bottom floor lasts until 90 seconds. The clock stops while paused; times are tunable on ArenaManager under Floor Collapse [6983973]
- After the last round a podium shows the top three cats on gold, silver and bronze steps (the winner hops), with the winner banner, each one's round wins and cats dug out, everyone else listed below, and the crown line for the winner. After 12 seconds everyone goes back to the lobby automatically (scores and upgrades wiped, same join code) instead of the old Play Again screen [bfe7ba8]
- Pauses are unlimited: no 20-second limit and no cooldown; the game stays paused until everyone who paused resumes (or leaves) [bfe7ba8]
- Default volumes lowered: music 70% -> 40%, effects 80% -> 50% (only for players who haven't moved the sliders, or after Reset to defaults) [bfe7ba8]
- Podium: the winner wears a crown (whatever hat they had on) with "+1 CROWN" over their name. Pressing meow (T / gamepad Y) on the podium makes the winner roar like a movie-studio lion (two growls, then a huge roar) while everyone else lets out a tiny kitten mew; the cat puffs up while it sounds off [e581a1e]
- Shop cards redesigned: dark name banner with the price in a coin chip, a type ribbon over the picture, the ability and description on a cream panel. Every piece of text (name, price, type, description, footer, button) now shrinks until it fits its box, so nothing gets cut off [e581a1e]
- The crown wallet can be saved and restored as one line of text (for the Steam build's cloud copy) [1e27e21]
- Steam: crowns, owned cosmetics and your outfit are saved to Steam Cloud, so they follow your Steam account to any PC. On launch the cloud copy is loaded (owned items are combined with the PC's, never lost); the first time, the PC's wallet is uploaded. If Steam Cloud is off, the PC's save works as before [b600b7c]
- Names can be up to 32 characters (Steam's own limit, was 10), so a full Steam name always shows. The name is stored with room for any language; on the lobby cards, the Tab scoreboard and the podium a long name shrinks to fit its box, and nameplates over the cats get a bit smaller for long names. The shrink-to-fit text helper the shop cards use is now shared (UI/TextFit) [6d2c5e2]
- The podium is a proper stage now: metal gold / silver / bronze steps with 1ST / 2ND / 3RD plates, a round stage with a gold rim and a red carpet, a pleated red curtain backdrop, an arch of chasing marquee bulbs, bunting, two pillars, spotlights on each step, confetti falling the whole time and gold sparkles around the winner, whose crown is shown twice the size. Names sit on dark plates so they read over it all [81d223a, c78e882]
- Friendslop > Podium Portrait (or "podium" in Builds/build-request.txt) renders the podium with three sample cats to Builds/podium.png [81d223a]
