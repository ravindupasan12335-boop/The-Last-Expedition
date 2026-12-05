# Standalone Survival HUD

This folder is self-contained. It does not use or modify the other HUD work in the
project, so both can live in the scene while you compare them.

## Build it

1. In Unity, open **Tools > Survival HUD (Standalone) > Build Prefab**.
2. The prefab is created at:
   `Assets/SurvivalHUD_Fork/Prefabs/SurvivalStatusHUD.prefab`
3. Drag that prefab into your gameplay scene (or use
   **Tools > Survival HUD (Standalone) > Build and Place in Open Scene**).

The first build also generates placeholder PNGs in
`Assets/SurvivalHUD_Fork/Art/Placeholders/`. They match the target layout, but
they are only placeholders.

## Insert your PNGs

Open the prefab and select the Image components. Replace each **Sprite** field.

| GameObject | Image slot | Your PNG |
|---|---|---|
| `Vitals/Hunger_Badge/Ring` | Ring | Orange hunger ring |
| `Vitals/Hunger_Badge/Backing` | Backing | Optional dark disc behind the ring (disable if your ring has its own) |
| `Vitals/Hunger_Badge/Icon` | Icon | Fork and knife glyph |
| `Vitals/Hydration_Badge/Ring` | Ring | Blue hydration ring |
| `Vitals/Hydration_Badge/Backing` | Backing | Optional dark disc (disable if not needed) |
| `Vitals/Hydration_Badge/Icon` | Icon | Water drop glyph |
| `Vitals/Health_Bar` | Track | Dark health bar background / frame |
| `Vitals/Health_Bar/Fill` | Fill | Red health fill |
| `Vitals/Health_Icon/Icon` | Icon | Plus glyph |
| `Vitals/Stamina_Bar` | Track | Dark stamina bar background / frame |
| `Vitals/Stamina_Bar/Fill` | Fill | White stamina fill |
| `Vitals/Stamina_Icon/Icon` | Icon | Lightning glyph |

Notes:

- The `Fill` images are set to **Image Type: Filled**, **Fill Method: Horizontal**,
  **Fill Origin: Left**. Keep those settings when swapping sprites. `fillAmount`
  is driven by the script.
- If your badge art is one pre-composited PNG (ring + dark center + glyph),
  assign it to `Ring` and disable the `Backing` and `Icon` children.
- The bar fills are inset 3 px inside the track. If your fill PNG has a different
  border, adjust the `Fill` RectTransform offsets.
- The layout is authored for a 1920x1080 reference canvas and scales with screen
  size. The `Vitals` position is `(82, 58)` from the bottom-left.
- The low-status warning pulses the hydration/hunger badges below 25%. Turn off
  `Pulse Low Status Icons` on the root component if you want static icons.

## Drive the values

The root object `SurvivalStatusHUD` has the `ExpeditionStatusHUD` component:

```csharp
[SerializeField] private ExpeditionStatusHUD hud;

void Update()
{
    hud.SetHealth(currentHealth, maxHealth);
    hud.SetStamina(currentStamina, maxStamina);
    hud.SetHydration(currentHydration, maxHydration);
    hud.SetHunger(currentHunger, maxHunger);
}
```

Normalized setters are also available:
`SetHealthNormalized`, `SetStaminaNormalized`, `SetHydrationNormalized`,
`SetHungerNormalized`.

## Rebuilding

Running the builder again regenerates the placeholder PNGs and overwrites the
prefab at the path above. Assign your final PNGs only after you are done
rebuilding, or move your PNGs into the prefab after the last build.
