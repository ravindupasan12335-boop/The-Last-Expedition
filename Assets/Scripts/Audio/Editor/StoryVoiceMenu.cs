using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Audio > Story Voice (Play mode): status line, the conversations and single lines on demand (even if already
/// heard), the walkie noises and a flashlight flicker blink.
/// </summary>
public static class StoryVoiceMenu
{
    const string R = "Tools/Audio/Story Voice/";

    static bool Playing() { if (Application.isPlaying) return true; Debug.Log("Enter Play mode first."); return false; }
    static void T(string id) { if (Playing()) StoryVoice.Test(id); }

    [MenuItem(R + "Status")] static void Status() { if (Playing()) Debug.Log(StoryVoice.Status()); }

    [MenuItem(R + "Conversations/Scene 6 - Radio Call At The Facility")] static void C6() => T("S06");
    [MenuItem(R + "Conversations/Scene 7 - Walkie Taken, Signal Lost")] static void C7() => T("S07");
    [MenuItem(R + "Conversations/Scene 9 - Walkie Call 1")] static void C9() => T("S09");
    [MenuItem(R + "Conversations/Scene 11 - Walkie Call 2")] static void C11() => T("S11");

    [MenuItem(R + "Ethan/Scene 2 - Axe")] static void S2a() => T("S02_C1");
    [MenuItem(R + "Ethan/Scene 2 - Flashlight")] static void S2b() => T("S02_C2");
    [MenuItem(R + "Ethan/Scene 2 - Medical")] static void S2c() => T("S02_C3");
    [MenuItem(R + "Ethan/Scene 2 - Random Pick-up")] static void S2d() => T("S02_C4");
    [MenuItem(R + "Ethan/Scene 3 - First Note")] static void S3a() => T("S03_C1");
    [MenuItem(R + "Ethan/Scene 3 - Second Note")] static void S3b() => T("S03_C2");
    [MenuItem(R + "Ethan/Scene 4 - Jungle 1")] static void S4a() => T("S04_C1");
    [MenuItem(R + "Ethan/Scene 4 - Jungle 2")] static void S4b() => T("S04_C2");
    [MenuItem(R + "Ethan/Scene 4 - Jungle 3")] static void S4c() => T("S04_C3");
    [MenuItem(R + "Ethan/Scene 4 - Jungle 4")] static void S4d() => T("S04_C4");
    [MenuItem(R + "Ethan/Scene 5 - Facility")] static void S5a() => T("S05_C1");
    [MenuItem(R + "Ethan/Scene 5 - Inside Building")] static void S5b() => T("S05_C2");
    [MenuItem(R + "Ethan/Scene 5 - Radio Station")] static void S5c() => T("S05_C3");
    [MenuItem(R + "Ethan/Scene 5 - After Radio Station")] static void S5d() => T("S05_C4");
    [MenuItem(R + "Ethan/Scene 5 - Examine Radio")] static void S5e() => T("S05_C5");
    [MenuItem(R + "Ethan/Scene 8 - Equipment")] static void S8a() => T("S08_C1");
    [MenuItem(R + "Ethan/Scene 8 - Expedition Camp")] static void S8b() => T("S08_C2");
    [MenuItem(R + "Ethan/Scene 8 - Next Journal")] static void S8c() => T("S08_C3");
    [MenuItem(R + "Ethan/Scene 8 - After Journal")] static void S8d() => T("S08_C4");
    [MenuItem(R + "Ethan/Scene 8 - Other Backpack")] static void S8e() => T("S08_C5");
    [MenuItem(R + "Ethan/Scene 8 - Another Note")] static void S8f() => T("S08_C6");
    [MenuItem(R + "Ethan/Scene 8 - After That Note")] static void S8g() => T("S08_C7");
    [MenuItem(R + "Ethan/Scene 9 - Swamp")] static void S9a() => T("S09_C1");
    [MenuItem(R + "Ethan/Scene 9 - Came Up From Water")] static void S9b() => T("S09_C2");
    [MenuItem(R + "Ethan/Scene 9 - Bridges")] static void S9c() => T("S09_C3");
    [MenuItem(R + "Ethan/Scene 9 - Crossing Bridge")] static void S9d() => T("S09_C4");
    [MenuItem(R + "Ethan/Scene 10 - Temple")] static void S10a() => T("S10_C1");
    [MenuItem(R + "Ethan/Scene 10 - Trap")] static void S10b() => T("S10_C2");
    [MenuItem(R + "Ethan/Scene 10 - Treasure Chamber")] static void S10c() => T("S10_C3");
    [MenuItem(R + "Ethan/Scene 10 - Key Double Door")] static void S10d() => T("S10_C4");

    [MenuItem(R + "Reactions/Leopard 1")] static void X1() => T("X_Leopard_1");
    [MenuItem(R + "Reactions/Leopard 2")] static void X2() => T("X_Leopard_2");
    [MenuItem(R + "Reactions/Leopard 3")] static void X3() => T("X_Leopard_3");
    [MenuItem(R + "Reactions/Leopard - This Place")] static void X4() => T("X_Leopard_Place");
    [MenuItem(R + "Reactions/Snakes")] static void X5() => T("X_Snakes");
    [MenuItem(R + "Reactions/Swamp Bridge")] static void X6() => T("X_SwampBridge");
    [MenuItem(R + "Reactions/Creepy Sound")] static void X7() => T("X_Creepy_1");
    [MenuItem(R + "Reactions/Creepy Scream Again")] static void X8() => T("X_Creepy_2");

    [MenuItem(R + "Walkie Noise/Short Spike")] static void W1() { if (Playing()) Sfx.Play2D("Walkie/Loss/Short", 0.6f); }
    [MenuItem(R + "Walkie Noise/Long Burst")] static void W2() { if (Playing()) Sfx.Play2D("Walkie/Loss/Long", 0.6f); }
    [MenuItem(R + "Walkie Noise/Signal Loss Loop (5 s)")] static void W3() { if (Playing()) { var a = Sfx.Play2D("Walkie/Loss/Loop", 0.5f); if (a != null) Sfx.StopAfter(a, 5f, 1f); } }
    [MenuItem(R + "Flashlight Flicker Blink")] static void F1() { if (Playing() && Camera.main != null) ToolAudio.FlickerBlink(Camera.main); }
}
