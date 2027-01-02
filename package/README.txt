Fracture Point fan MOD set 1.14.0
=====================================

Game : Steam build 27559293 (Update 27) / Mod loader: MelonLoader 0.7.3
Co-op : the mods turn themselves off in co-op (restart the game to use them in solo again)
Japanese: README_JA.txt

  Install.bat                         installs all mods at once
  Uninstall.bat                       removes all mods (keeps MelonLoader)
  Uninstall (also MelonLoader).bat    removes all mods and MelonLoader (fully vanilla)
  Mods\ UserData\                     the mods and their models (used by Install.bat)
  Docs\Weapon_Stats.xlsx              stats of every weapon and rarity (the new weapon mod's guns are not listed)
  Source\                             source code of the mods


0. How it works
---------------
  1. "Install.bat" puts ALL mods into the game once (you cannot pick mods at install time)
  2. When you start the game, every mod is ON
  3. In the title screen, open Settings > MOD and turn off the mods you don't want. Play the way you like
     - ON/OFF is applied after you restart the game
     - The rarity mod can also switch its features one by one: rarity, weapon mastery, boss floors
     - Every mod works on its own (e.g. only the survival mode, or only the optimization)
     - Turning a mod off keeps its data (weapon rarities, mastery, attachments, survival record).
       Turn it on again and everything is back


1. The mods (overview)
----------------------
  [Rarity mod] (FPRarity)
    - Every weapon you find gets a rarity (Common to Legendary) and its own stats (damage, fire rate,
      control, ergonomics). Deeper floors drop higher rarities more often
      Every weapon type is equally likely to drop, on every floor
      Control +1 = recoil about -3%, ergonomics +1 = aiming speed +2%
      Ergonomics and control are shown from the real aiming speed and recoil (same number = same performance)
    - Weapon mastery (Lv1-100): kills level it up; every 10 levels gives an upgrade point (free respec)
    - Endless mode floors sometimes become a boss room (stronger every 10 floors)
    - The Eagle .50 landed far less than its shown damage because its bullet is so fast. It now lands about as much of it as other handguns
    - Stash weapons are sorted by name, then rarity (lowest first), then the order you stored them
    - Weapons you order in the shop always come in their default rarity with average stats
      (in the game's default sort)
    - Stats are shown on the game's own stat cards and tooltips. Stat table: Docs\Weapon_Stats.xlsx

  [Survival mode mod] (FPSurvival)
    - Endgame content: fight endless enemy waves on the rooftop
    - Start it from the endless-mode terminal in your room: pick "SURVIVAL MODE" on the home screen. Escape through the emergency
      exit during a break to keep the money, the crate weapons, and the Broken Weapon Parts and Armory Keycards you found.
      You never lose what you brought in (if you go down, that run's pickups and money are lost)
    - With the rarity mod ON, crate weapons get a rarity based on the wave you reached
    - The lighter your loadout, the better the crate rewards tend to be
    - Hard mode: pick it on the terminal before you start. Enemies start at wave 40 strength and the crate
      rewards get better sooner. Hard mode keeps its own best record
    - Breaks last 60 seconds. Press the red button next to the vending machine to start the next wave in 5 seconds
    - Enemies keep coming until 10 are on the roof, about a third of them fighting from mid range. Their bullets get stronger with every wave (up to 2x)
    - The security captain has 800 health and fires long bursts
    - Bot match: pick "BOT MATCH" on the terminal home screen for a team deathmatch (CoD style) against bots
      on the rooftop. Choose enemy and ally strength (easy / normal / hard / expert), 1-5 enemies, 0-4 allies,
      50 / 75 / 100 points to win and a 5-20 minute time limit. 1 kill = 1 point; you respawn on your side at once
      Bring one big and one small weapon of your own. In the match you get 5 magazines + 200 rounds,
      legendary armor and 2 grenades (every respawn). Your items are put back afterwards
      A win pays dollars: more for more and stronger enemies, fewer and weaker allies
      (up to $5,000 / $7,500 / $10,000 for 50 / 75 / 100 points). With the rarity mod ON, kills count for weapon mastery
      Bots use the player weapons, take cover and peek, aim down sights at range, hip fire up close and slide
      The bot match has its own switch in the MOD tab ("Bot match mod"), separate from survival

  [Weapon customization mod] (FPCustom)
    - Add and remove attachments on the "CUSTOMIZE" page of the stash
      Rifles / SMGs / shotguns: 32 attachments (muzzle 8, grip 8, sight 6, laser 3, stock 5, magazine 2)
        Stocks fit weapons that come with a stock
      The Update 23 weapons take only the parts that would fit the real gun
      Handguns: 18 attachments (muzzle 7, stock 5, sight 1, laser 3, magazine 2)
      The MP-9C takes grips too: its own foregrip comes off and a rail is added under the handguard
    - Unlocking needs "Broken Weapon Parts" (per weapon type)
    - The shown control is always the real recoil, also with very low control
    - Each attachment changes stats such as recoil, ergonomics and reload
    - Weapons whose sight can be removed get ergonomics +6 with no sight
    - Reloading with rounds left in the magazine skips the final chambering (slide / bolt), so it ends sooner (35 weapons)
    - Slide changes
        All weapons : while sliding, 70% of enemy bullets miss you
        Main weapons: no aiming while sliding (hip fire works)
        Handguns    : slide about 5m and keep running with no stiffness; aim and fire while sliding or sprinting; move speed +5%
      An angled foregrip gives a main weapon the handgun movement; an M93R or VP70 stock gives a handgun the main-weapon movement
    - A handgun with a stock is held against the shoulder when aiming, like a main weapon
      The iron sights line up in that hold too
    - While aiming, handgun bullets go where the sights point
    - In rapid fire, handgun sights follow the recoil and stay on the aim point (recoil strength is unchanged)
    - Aiming right after a reload lines up with the sights at once
    - With the rarity mod ON, you can switch between the mastery page and the customize page

  [New weapon mod] (FPNewWeapon)
    - Adds thirteen main weapons, each with its own magazine and its own tuned gunshot
        UNP45  : .45 ACP submachine gun (25 rounds). Slow at about 600 rpm, but each shot hits hard with very little recoil. Slow to aim
        Vityag : 9mm submachine gun (30 rounds). Very low recoil and quick to aim: easy to use. Lighter hits
        AR75   : 5.7mm with a big 50-round magazine lying on top of the gun. About 800 rpm, rifle-like bullet speed, strong recoil
        SG 552 : short 5.56mm assault rifle (30 rounds). Hard-hitting, with strong recoil
        FAMS   : 5.56mm bullpup assault rifle (30 rounds). Very fast at about 1200 rpm. Lighter hits and slow to aim
        PM40   : old-school 9mm submachine gun with a folding wire stock (30 rounds). Only about 450 rpm, but each shot hits very hard.
                 The recoil climbs up and to the right, and it is fairly quick to aim
        G63    : 5.56mm assault rifle (30 rounds). About 750 rpm with fairly low recoil: easy to handle
        SKAR-H : 7.62mm assault rifle (25 rounds). Slow at about 500 rpm, with heavy hits and strong recoil
        STN    : 9mm carbine (30 rounds), semi-auto only. Almost no recoil, very quick to aim and to reload.
                 With the Flash Cone muzzle it fires full auto at 500 rpm
        G4     : 7.62mm battle rifle (20 rounds). About 550 rpm with very heavy hits. The strongest recoil of the thirteen, kicking up and to the left
        SR-3V  : short and light 9x39mm assault rifle (30 rounds). Fast at about 900 rpm and quick to aim
        RFV    : 7.62mm bullpup rifle (20 rounds), semi-auto only. Very heavy hits and strong recoil.
                 With the Flash Cone muzzle it fires full auto at 500 rpm
        GROSA  : short 7.62x39mm bullpup rifle (30 rounds). About 750 rpm, hard-hitting and the quickest to aim of the heavy hitters.
                 The recoil kicks almost straight up
    - Base rarity: Vityag, SKAR-H and STN are Rare, the others are Elite (with the rarity mod ON, other rarities drop too)
    - Buy them in the shop, or find them on endless floors, in weapon crates, boss rooms, survival crates and the mall armory
    - You can sell them at any rarity, and buying one back keeps its stats
    - They take muzzle, grip, sight, laser, magazine and stock attachments (customization mod)
      Exceptions: no stock on the FAMS, RFV and GROSA, no grip or stock on the PM40, no scope or bipod on the SR-3V
    - New weapons are not written into the game's save but into UserData\FPNewWeapon. While the mod is off or removed they
      disappear from your hands and stash, your save stays fine, and they come back when the mod is back
    - NOTE: deleting UserData\FPNewWeapon deletes the new weapons you own. Move this folder too when you change PCs

  [Endless tuning mod] (FPEndless)
    - Pick "TUNED" on the endless-mode terminal and set enemy damage (x1-4), enemy count (x1-2)
      and enemy health (x1-2). "NORMAL" plays the game as usual
    - Harder settings raise your luck (up to x4): weapons and loot items get higher rarities.
      Ammo, healing items, armor, magazines and money drop as usual
    - In tuned runs, the lucky cat and the vase add to the luck (lucky cat x1.25, vase x1.5)
    - The entry fee rises with the difficulty (up to $50,000)
    - In tuned runs you can choose which maps appear. Boss rooms always stay in the draw

  [Extra maps mod] (FPExtraMaps, formerly FPMall)
    - Adds a new map to endless mode: a closed shopping mall under renovation. Floors are sometimes (about 1 in 4) this map
    - Turn it on/off in Settings > MOD
    - An atrium, mall corridors, shops (pharmacy, electronics, outdoor, apparel, grocery, food court, bank),
      construction areas and back-of-house rooms combine into a different layout each time.
      Enemies and loot work the same way as on normal floors
    - Not on boss floors, in survival or in co-op. Change the chance with "chance" (0-1) in UserData\FPExtraMaps\config.json
    - All store names on the signs are fictional
    - Armory: a shuttered room on the mall's second floor holds Legendary weapons (3 primary, 3 secondary).
      Open it with an "Armory Keycard". Keycards are rarely found when searching defeated enemies,
      are used up on opening and are lost if you die. They are not written into the game's save
    - NOTE: the first endless run after starting the game builds the map, so its start loading takes about a minute longer
      (depends on your PC) and may look frozen. It is not stuck; please wait. It does not stop during the run (elevators),
      and later runs in the same session start normally

  [Range dummy mod] (FPRange)
    Mannequins of the game's enemies stand in the three lanes on the right of the shooting range at your base (from the right: special forces, gallery security, office security). They have the same hit areas, damage multipliers and armor as the real enemies. Shoot it and the damage appears next to where you hit: yellow = head, white = body, blue = arms and hands. A shield means the armor was hit (0 = stopped, slashed shield = went through). The buttons of each lane move its mannequin closer or farther.

  [Hit marker mod] (FPHitMarker)
    - Shows a marker in the middle of the screen when you hit an enemy (double for the head, red for a kill, a shield for armor)
    - Off at first. Turn it on in Settings > MOD

  [Optimization mod] (FPOptimize)
    - Cuts wasted CPU work without changing visuals or controls: fewer stutters and less FPS drop with many enemies
    - Fewer hitches in firefights: when enemies die, when loot drops and when enemy voices play for the first time

  [MOD settings] (FPModOption)
    - Shared parts used by every mod, and the "MOD" tab in the settings. Always on
    - While the mods are installed, nothing is sent to the leaderboard (online rankings are not affected)


2. Install
----------
  1. Quit the game from the menu
  2. Extract the whole zip and double-click "Install.bat". It will
     - find the game folder in your Steam libraries. If it is not found, it asks for it:
       enter the folder that has "Fracture Point Release.exe"
     - back up your save (LocalLow folder + registry) and the mod data to Documents\FPMods_backup\<date>
     - install MelonLoader 0.7.3 from the official GitHub release if needed (SHA256 checked, needs an internet connection)
     - install all mods
  3. Start the game from Steam (the first start with MelonLoader takes a few minutes)
  4. Turn off the mods you don't want in Settings > MOD, then restart the game

  If "Windows protected your PC" appears, click "More info" > "Run anyway".
  You can install over an older version (also when FPRarity / FPSurvival / FPOptimize were installed separately).
  Your mod data and the switches in Settings > MOD are kept.
  A first install (also after removing the mods with Uninstall.bat) starts with all mods ON.


3. Uninstall
------------
  To stop using only some mods
    Turn them off in Settings > MOD and restart the game (no files need to be deleted)

  Uninstall.bat
    Removes all mods. Keeps the mod data and MelonLoader. "Install.bat" brings everything back
    The switches in Settings > MOD are reset, so installing again starts with all mods ON

  Uninstall (also MelonLoader).bat
    Also removes MelonLoader = fully vanilla game.
    MelonLoader is kept (so other mods keep working) when:
      - other mods or plugins are still in the Mods or Plugins folder
      - MelonLoader was there before these mods (it was not installed by Install.bat)
    MelonLoader lives only in this game's folder, so other games are never affected

  Neither batch changes your game save. The mod data (in UserData) is kept too, so installing again
  with "Install.bat" brings back your rarities, mastery, attachments and so on.

  While the mods are removed
    - Weapons with a rarity can still be used, with vanilla stats and rarity shown
      (the rarity is kept in the mod data and comes back when you install again)
    - Extended magazines go back to their normal size; the extra rounds can't be used while removed
    - Attachments are not shown and do nothing (they come back when you install again)
    - Broken Weapon Parts are a normal game item, so you keep them
  If you quit during a survival run and your stored items are not returned yet, the batch stops.
  Start the game with the survival mode ON, enter your room to get your items back, then uninstall.

  Manual removal
    Delete FPModOption.dll, FPRarity.dll, FPSurvival.dll, FPCustom.dll, FPOptimize.dll, FPEndless.dll, FPExtraMaps.dll, FPNewWeapon.dll, FPRange.dll and FPHitMarker.dll (and FPMall.dll, its old name) from <game folder>\Mods\.
    (Optional) also delete the FPModOption, FPRarity, FPSurvival, FPCustom, FPOptimize, FPEndless, FPExtraMaps, FPNewWeapon and FPMall folders in <game folder>\UserData\.
    This also deletes the mod data (rarities, mastery, attachments, survival record, new weapons you own, settings)


4. When the game is updated
---------------------------
  - The mods check the game build at every start
    - Untested build: the mods run, and "MOD: running on an untested game version" is shown in your room
    - Some features no longer fit: only those features stop, with a notice in your room
    - A critical part (e.g. blocking leaderboard submission) no longer fits: ALL mods stop automatically and
      the game runs as vanilla ("MOD: turned off - not compatible with this game update"). The mod data is kept
  - When the game build changes, the mod data files are backed up automatically
  - If the game does not start or crashes right away
    1. Run "Uninstall (also MelonLoader).bat" (the mod data is kept)
    2. If it still fails, use Steam's "Verify integrity of game files"
    3. When a mod version for the new game build is out, install it with its "Install.bat" (your data comes back)
  - Right after a game update, it is safest to play without the mods or wait for an updated version


5. Notes
--------
  - Quit the game before installing, uninstalling, or after switching mods ON/OFF (applied on restart)
  - Always quit the game from the menu
  - Do not report bugs to the game developer while the mods are installed.
    Remove the mods and check that the bug still happens first
  - Weapons obtained while the rarity mod was OFF keep the game's own stats when you turn it on again
    (weapons that were only moved between stash and inventory get their rarity back)
  - Turning the customization mod OFF removes the attachment visuals and effects and the slide changes
    (unlocks and loadouts are kept). Extra rounds from extended mags are deleted
  - Turning the survival mode mod OFF keeps the items stored by an unfinished run. Turn it on and enter your room to get them back


6. Troubleshooting
------------------
  - Save backups: Documents\FPMods_backup\<date>. Restore the LocalLow folder AND PlayerPrefs.reg together
  - Log: <game folder>\UserData\FPModOption\fpmod.log (optimization mod: UserData\FPOptimize\fpoptimize.log)
  - Steam's "Verify integrity of game files" restores the game files


7. Credits
----------
  - MOD: fan project (made with the help of an AI, Claude)
  - 3D models (free Sketchfab models, CC BY 4.0, modified). Authors and links:
      UserData\FPRarity\models\CREDITS.txt (sight rails and mounts)
      UserData\FPCustom\models\CREDITS.txt (handguards, muzzles, grips, bipod)
  - The guns of the new weapon mod, main-weapon stocks and more: edited from "Low Poly Modular Weapon Bundle - Pack Alpha" and "Pack Delta"
    by KK Models (Unity Asset Store, standard EULA; built into the mods, not shipped as model files)
  - Some models are edited versions of the game's own models
  - All other sights, attachments and weapons use the game's own assets
