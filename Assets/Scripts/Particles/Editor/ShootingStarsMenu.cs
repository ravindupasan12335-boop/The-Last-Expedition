using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Shooting Star Now / Fireball Now (in the sky in front of you, any time and weather: best seen
/// at night, Tools > Weather > Set Time > Night), Toggle Meteor Shower (a shooting star every few seconds on clear
/// nights), Shooting Stars Status.
/// </summary>
public static class ShootingStarsMenu
{
    [MenuItem("Tools/Particles/Shooting Star Now (Play mode)", false, 140)]
    static void Star() { ShootingStars.Launch(false); Debug.Log("Shooting star launched in the sky in front of you (look up)."); }

    [MenuItem("Tools/Particles/Fireball Now (Play mode)", false, 141)]
    static void Fireball() { ShootingStars.Launch(true); Debug.Log("Fireball launched in the sky in front of you (look up)."); }

    [MenuItem("Tools/Particles/Toggle Meteor Shower (Play mode)", false, 142)]
    static void Shower()
    {
        ShootingStars.Ensure();
        ShootingStars.ShowerPreview = !ShootingStars.ShowerPreview;
        Debug.Log("Meteor shower " + (ShootingStars.ShowerPreview ? "ON: a shooting star every few seconds, on clear dark nights (Set Time > Night)." : "OFF: back to the odd one (and a real shower about one night in five)."));
    }

    [MenuItem("Tools/Particles/Shooting Stars Status (Play mode)", false, 143)]
    static void Status() => Debug.Log("Shooting stars: " + ShootingStars.Status());

    [MenuItem("Tools/Particles/Shooting Star Now (Play mode)", true)]
    [MenuItem("Tools/Particles/Fireball Now (Play mode)", true)]
    [MenuItem("Tools/Particles/Toggle Meteor Shower (Play mode)", true)]
    [MenuItem("Tools/Particles/Shooting Stars Status (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
