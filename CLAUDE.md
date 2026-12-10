# The Last Expedition — project handoff for Claude

This is a first-person jungle survival game made in Unity 6.6 (6000.6.0f1) with URP. The PC renderer is **Forward+**.

- **Branch:** `dev-Ravindu`. Teammate branches are `dev-Udula` and `dev-Nandun`, and the main branch is `main`.
- **Project root:** `G:\G_Mora\The Last Expedition`. The Unity project sits at the top level here; on dev-Udula it is nested.
- **Scenes in the build:**
  - `MainMenu` (build index 0)
  - `MAP_Udula`, the real game map. The terrain spans x/z 0–1000.
  - `prototype player`
  - `MAP`
- Other scenes are used for testing assets: `creatures`, `facility`, `temple`, `Water scene` and `final` (Nandun's scene).
- Almost all gameplay code is in `Assets/script/`. Editor tools are in `Assets/Editor/` and `Assets/script/Editor/`.
- Every custom editor menu is under **Tools > The Last Expedition > …**.
- A lot of recent work is **uncommitted** on dev-Ravindu. Run `git status` first, and never discard changes you didn't make.

---

## 1. Working rules (important)

- **Only commit or push when the user asks.** Before any branch switch, close Unity and any IDE that has Library files open.
- **Pulling from a teammate branch:** don't do a plain merge, because the branches have different folder layouts. Bring over only the paths you need (`git checkout origin/<branch> -- <new paths>`). Cut objects out of their scenes into prefabs rather than taking their scene files.
- **Driving Unity without the UI.** UnityMCP usually fails with ECONNREFUSED.
  - `Assets/script/Editor/Performance/TLEScenePerformanceTool.cs` polls `Temp/Perf/cmd.txt`. Create the `Temp/Perf` folder if it's missing.
  - The `console` command dumps Console errors to `Temp/Perf/console.txt`.
  - The `menu <menu path>` command runs an editor menu with dialogs suppressed.
  - `measure <label>` runs a Play-mode performance measurement.
  - Status lines are written to `Temp/Perf/status.txt`.
- **Recompiling:** Unity only compiles after it gets focus. Click its title bar, then press Ctrl+R, or send `menu Assets/Refresh`. Unity Hub likes to steal focus. Never recompile while in Play mode.
- **Play-mode tests:**
  - Write a temporary `[InitializeOnLoad]` editor script in `Assets/script/Editor/Temp*.cs`. It runs its steps on a timer after `EnteredPlayMode` (started by a menu item plus a SessionState flag) and writes results to `Temp/*.txt`.
  - Delete the temp script afterwards.
  - Enter Play Mode Options are on (no domain reload), so reset static fields with `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`.
- **Synthetic clicks:** they don't move `Mouse.current.position`, so UI button clicks made through computer use are unreliable. Keys do work.
- **Dirty scene on open:** MAP_Udula always opens marked dirty, because `[ExecuteAlways]` temple builders rebuild meshes. Saving it is OK. Check the file's timestamp to confirm a save.
- **Re-running setup menus:** many "Place …" and "Add …" menus rebuild their scene root and **wipe the user's manual edits** (treasure piles, station lights and so on). Don't rerun them casually.
- **Occlusion:** if objects vanish in Play mode but show in the Scene view, the baked occlusion data is stale. It was cleared, so don't rebake until the layout is final.
- **Blender:** Blender 5.3 runs headless from `C:/Program Files/Blender Foundation/Blender 5.3/blender.exe`. Model build scripts are in `Blender/`.
- **Python:** system Python has PIL. Run it with `-I`.
- **Game ideas:** build original content only. Don't copy existing games.

---

## 2. Player and core gameplay

| System | Where | Notes |
|---|---|---|
| Player controller | `script/Cube_Player_Movement.cs` | Movement, interact (F), `LookTarget()`, `PreferredInteractable`. It auto-adds the fall damage, oxygen, water use and interact highlight components. |
| Camera | `script/THird-person camera.cs` (ThirdPerson_Camera) | The first-person camera is not parented to the player. `ExtraOffset` carries the swim sway. |
| First-person arms / view model | `FirstPersonViewModel`, `FirstPersonArmIK`, `HandHeldItem` | Holds tools in hand. |
| Input | `GameInput.cs` | Uses the new Input System. |
| Interact outline | `InteractHighlighter.cs` | White outline. Shaders are in `Resources/Highlight`, and the mask camera is on layer 31. |
| Swimming | `PlayerSwimming.cs` plus procedural swim animations | Menu: Add Swim Animation. Rerun it after Setup Player Animations. |
| Character model | `Assets/3d-mesh/Talking (1).fbx` | Mixamo character. Import scale is about 88.7. Menu: Setup Player Character. |

### Survival (`script/Survival/`)
- **SurvivalStats** tracks health, hunger, water and stamina.
  - Status effects: Poison, Burn and Shock timers drain health. Food sickness comes from `MakeSick`/`CureSickness`.
  - Cold and tiredness only lower the stamina cap, never health (user rule): cold caps it at 60%, and tiredness caps it at 50% after 30 real minutes awake.
  - `Damage()` sets `IsDead` and fires `onDied`.
  - **Balance spec** (the user's "Complete Balance & Mechanics Specification" PDF) is applied: hunger -2.8/min (sprint x1.43), water -4/min (sprint x1.5), regen +0.5 HP/min above 75 hunger and water, starving -2 HP/min, thirst -3.5 HP/min, sprint -8 SP/s, light attack -10, Fire Axe swing -22, regen +12/s after 1.2 s, 2.5 s lockout at 0. Poison tiers via `Poison(seconds, stack, hpPerMin, waterPerMin)` and food `sicknessHealthPerMinute/WaterPerMinute`. Shock = 22-30 burst and -40 SP. Oxygen 45 s.
  - `Balance.cs` holds the +/-12% variance (weapon and animal damage, food restore) and the +/-7% animal health roll. Thrown hits deal x1.5.
  - Menu **Balance > Apply Balance Spec** writes animal health and damage, spear and fire axe Attack Power and durability, battery times and recipe durability onto prefabs and the open scene's animals (the Animal Brush gives painted animals their own health). Safe to rerun.
  - Not applied (user chose numbers only): Energy and Coldness meters, bleed, painkillers, medikits, micro-sleeps, hallucinations, headshots, torch burn time (there is no way to refuel a torch yet).
- **PlayerHUDBridge** feeds Nandun's HUD (`Resources/UI/PlayerHUD.prefab`): status icons, the held tool, "+N item" pick-up pop-ups and the oxygen pop-up.
- **Water:** `WaterSource` is the helper. Fresh water is a clean WaterBody, swamp is a dirty one (poisonous), and sea is OceanSurface.
  - Drinking and filling need `WaterSource.OpenWater()`, so you can't drink by looking at land inside a water box.
  - The Canteen fills at fresh water and becomes an Empty Canteen when drunk.
- **PlayerOxygen** handles drowning and the vignette. **PlayerFallDamage** handles fall damage. **RainExposure** affects stamina only.
- **SaveSystem** saves per scene: `HasSave(scene)`, `LoadScene(scene)` and `Load()`. It saves the hand slot and bag tools with their durability, plus radio/walkie quest keys (repaired radio parts are put back), area quest keys, facility found, voice lines heard and autosave milestones. Temple keys in slots and world items are not saved.
- **GameProgress.ResetForNewGame()** clears the story statics (they outlive scene loads). GameLoader.NewGame, the death-screen restart and loading a save call it.
- **StoryAutoSave** saves once each at: new game (after the wake-up intro), facility found, swamp, temple, after the 2nd walkie call. It waits until the player is grounded, out of menus and not in a call.

### Inventory and crafting
- Systems:
  - `PlayerInventory`
  - `InventoryItemCounter`
  - `InventoryUI` (`AnyOpen`, `OtherMenuOpen` blocks player input)
  - `script/Inventory/*`: the backpack bridge and the crafting journal
- **Backpack:** Tab opens it, but only after you pick up the backpack. It uses `UI/Inventory/Inventory_Canvas.prefab`.
  - Pockets: Bag 4x3, Food 3x2, Story 2x2, Hand 4x1.
  - B opens the journal.
- **Items** are `InventoryItemData` assets in `Resources/Items`. Icons come from the ItemIconsSetup map, which uses Blender renders plus a sketch filter.
- **Medicine:** only **Antibiotics** (crafted: 1 Herb + 4 Fiber) and **Painkillers** (found: 9 placed beside the Medical Supplies, root "Painkillers (loot)") cure poison and food sickness (`curesSickness` now cures both). Herb, Medical Supplies and Bandage only heal (Bandage +10, made from 4 Banana Leaf + 2 Fiber). Menu: Crafting > Setup Medicine + Recipes (it also sets the Axe and Spear recipes; rerunning replaces only its own painkillers).
- **Recipe "or" ingredients:** a `BuildRecipe.Requirement` can have `orItemName`/`orAmount` (Axe: 3 Stone + 5 Stick or 1 Wood; Spear: 3 Stone + 10 Stick or 5 Wood). `Pick()` chooses the way the player can pay.
- **Recipes** are `BuildRecipe` assets in `Resources/Building/Recipes` (Bandage, Rope, Meat Stick, Fish Stick and others). The building system is `BuildingPlacer`, ghost slots and snap points, and `ShelterObject` (sleep).
- **Tool durability** is on LiftableObject (`attackPower`, `maxDurability`). Helpers are `ItemDurability` and `WeaponAim`.
  - Trees and animal carcasses can only be chopped with a stone axe, fire axe or machete.
- **Item & Object Editor:** Tools > The Last Expedition > Item & Object Editor edits every item and prefab.

### World objects (`script/WorldObjects/`)
- **Resources:** TreeObject falls on a kinematic hinge and drops logs and sticks. BushObject and BushSettings give fiber and herbs, and bushes vanish when picked clean. Rocks, fruit trees, bamboo and banana, coconut, and the StickStoneSpawner.
- **Tools and weapons:** stone axe, fire axe, machete, spear, torch, flare gun and video camera (needs a 9V battery).
- **Fire:** FireStarter (matches, lighter). Campfires start cold and are lit with a lighter or match.
- **Cooking:** hold a Meat or Fish Stick near a lit fire with right mouse. It goes Raw → Cooked → Burnt.
- **Story:** notes, story items, StoryItemInspector, memory chip, crafting book.
- **Hits:** `WorldObject.damagedBy` sets which hit types (swing/stab/thrown) can damage an object.

### Creatures (`script/Creatures/`)
- Animals: Snake (wanders and rests), Serpent boss (venom), Leopard, Alligator, Ostrich, prey (deer, capybara), perched birds and fish.
- Fish use FishAI with a mesh flip-book swim, and FishArea respawns them. Menu: Fish.
- Dead animals get `AnimalCarcass`. Most are butchered by chopping; crab and frog use F. They give Raw Meat, and fish give "Fresh Fish".
- **Animal Brush** paints animals into the scene.

### Hazards and traps
- **LiveWire:** sparks only after the generator starts, and touching it shocks the player. Menu: Hazards > Make Selected Wires Live.
- **Traps:** TrapDamage (Fire, Electric or Poison), TrapMotion and the temple traps (arrow, fire, hidden). Their setup menus are in `Assets/Editor/Temple*`.
- **PlayerVignette** is the one shared screen effect. Its styles are in `Resources/PlayerVignetteSettings.asset` (Electric, Damage, Drowning). Use `PlayerVignette.Play("Style")` instead of making new effects.

---

## 3. Quests and story

### Radio questline (`script/Quest/`)
- Quest 1 has 7 stages at the research facility: inspect radio, wiring, fuse, generator, battery, antenna and tuning dial.
- The tracker panel is top-left, and J toggles it.
- Steps that need a hand tool use **left-click with that tool in hand**. Tools are never consumed; parts are.
- Starting the generator turns on the facility and station lights (`FacilityPower`, `GeneratorPowered`) and the live wires.
- Quest 2, "Answer the call", has 3 stages:
  - Take the walkie-talkie. It is locked until the radio is tuned.
  - Answer the call at signal points 1 (375, 25, 326) and 2 (414, 15, 839), with the walkie in hand.
- Quest 3, "Return to the beach", starts when the 2nd call's dialogue ends: one stage, reach the GameEnding pick-up point (637, 19, 115), which starts the ending.
- Menus: Radio Quest (import models, add interactions, loot, lights, quest area) and Walkie Talkie.

### Temple questline
- Scripts: `TempleQuest.cs` and `TempleQuestArea.cs`. The panel looks the same as the radio one and hides the radio panel while it shows.
- Stages:
  1. Explore the temple.
  2. Open the sealed door: find the 4 Temple Keys and place them in the key hall slots.
  3. Go through the tunnel.
  4. Loot the treasure: the Gold Coins piles in the chamber at about (299.8, 19, 313.6).
- The "The Lost Temple" explore pop-up is **switched off** (`showExplorePopup = false`, user request).
- Menu: Treasure > Add Temple Quest. The other treasure menus are Set Up Treasure Assets and Place Treasure In Chamber. Place Treasure wipes the user's 17 hand-placed piles.
- **Temple Darkness** darkens the interior while the camera is inside.

### Story items and messages (`script/Story/`)
- **StoryItemZone** shows "nearby" and "collected" pop-ups.
- **StoryMessageUI** is the shared on-screen message box. Styles are `StoryMessageStyle` assets: `Resources/StoryMessageStyles/Default`, plus `Assets/Story/Styles` (Radio, Journal, Warning, Subtitles).
- Tool: Story Items > Story Item Placer, which uses templates.

---

## 4. Menus and UI (`script/Menus/`)
- **Main menu:** the `MainMenu` scene. `MainMenu.cs` loads Nandun's design from `Resources/UI/MainMenuCanvas.prefab`.
  - Its buttons are found by name (Resume/NewGame/Settings/Quit), so keep those names.
  - Resume continues the last save and is dimmed when there is no save.
  - If the prefab is missing, it falls back to the menu built in code.
- **Pause menu:** Esc. It is auto-added to any scene with a player.
- **Settings panel:** Graphics, Display, Audio and Controls tabs. Presets come from `GameSettings`. Settings edit the URP asset at runtime and restore it on quit.
- **Death window:** `PlayerDeathScreen` is auto-added. Two seconds after death it shows `Resources/UI/DeathScreen.prefab` (Nandun's design).
  - LOAD GAME loads the last save, or restarts the map if there is none.
  - MAIN MENU goes back to the menu.
- **F3** shows the FPS overlay. `MenuHud` hides the crosshair and hotbar behind menus.
- Nandun's UI art and scripts are in `Assets/UI/MainMenu/{Graphics,Scripts}`, `Assets/UI/DeathScreen` and `Assets/UI/HUD`.

---

## 5. Environment and audio
- **Weather and sky:** the Sky & Weather object uses WeatherController and DynamicSkyController and writes the distance fog. In MAP_Udula the DayNightManager is on (10 min day + 5 min night) and a WeatherDirector sits on Sky & Weather (daily storms, rain, fog). Menu: Sky > Enable Day-Night Cycle + Weather.
- **Fog areas:** `FogArea` boxes blend fog and add mist particles. Menu: Fog.
- **Grass:** low-poly wind grass uses the `TLE/Grass Wind` shader and the `GrassWind` script. Menus: Grass > Add Low-Poly Grass / Grass Colors and Shading.
- **Nature scans:** Poly Haven trees and rocks become LOD prefabs. Menu: Nature > Set Up Nature Scans. They aren't painted into the map yet.
- **Placement Brush:** Tools > Tree Placement Brush paints prefabs with filters and does performance setup. Other painters: Terrain Slope Brush and Object Painter.
- **Sound Painter:** Sound > Sound Painter paints `SoundArea`s for ambient sound, music and voice with subtitles. None are placed yet.
- **Research station and facility props:** source files are in `Blender/ResearchBuilding/`. The Research Station menus rebuild them. Station lights stay off until the generator starts.
- **Temple:** Udula's procedural temple builders. Many menus are under Tools > Temple and in `Assets/Editor/Temple*`.

---

## 6. Known gaps and to-dos
- There are no drink, splash or gasp sounds; their AudioClip fields are empty.
- No Sound Areas, Fog Areas or Nature Scans are placed in MAP_Udula yet.
- `MAP.unity` still has old item names ("Meat"/"Fried Meat").
- Nandun's `final.unity` and his TMP font-asset edits were deliberately **not** brought over.
- Death-screen button text is gold because the BAHNSCHRIFT 1 SDF material's Face Color is gold. That material is shared with the inventory UI, so use a duplicate material to change the colour.
