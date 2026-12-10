using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Plays one or more video clips full-screen on a UI canvas (letterboxed, with sound), in order.
/// Hold Space / Enter / left mouse to skip (a small bar fills while held). Used by the main menu for the New Game intro cutscene.
/// Usage: yield return CutscenePlayer.Play(canvasTransform, clips);
/// </summary>
public static class CutscenePlayer
{
    /// <summary>Set by Play while a cutscene is running.</summary>
    public static bool IsPlaying { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => IsPlaying = false;

    /// <param name="readyToStart">Optional: the first clip waits (after it is loaded) until this returns true, e.g. until the map has loaded.
    /// Until then the cutscene stays invisible, so the caller's loading screen shows through.</param>
    /// <param name="onStarted">Optional: called the moment the first clip starts playing.</param>
    public static IEnumerator Play(Transform canvas, VideoClip[] clips, bool skippable = true, float volume = 1f, float holdSeconds = 1.5f,
        System.Func<bool> readyToStart = null, System.Action onStarted = null)
    {
        if (clips == null || clips.Length == 0) yield break;
        IsPlaying = true;

        // Black full-screen backdrop + picture (keeps the video's aspect ratio).
        var root = MenuUI.Image("Cutscene", canvas, Color.clear, true);   // turns black once the video starts
        MenuUI.Stretch(root.rectTransform);
        root.transform.SetAsLastSibling();
        var picture = MenuUI.Rect("Picture", root.transform).gameObject.AddComponent<RawImage>();
        picture.raycastTarget = false;
        MenuUI.Stretch(picture.rectTransform);
        picture.color = new Color(1, 1, 1, 0);
        var fit = picture.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

        // "HOLD SPACE TO SKIP" + a thin white bar under it that fills while the key is held.
        TextMeshProUGUI hint = null;
        Image holdTrack = null, holdFill = null;
        const float barWidth = 220f;
        if (skippable)
        {
            hint = MenuUI.Text(root.transform, "HOLD SPACE TO SKIP", 18, Color.white, TextAlignmentOptions.BottomRight);
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = hint.rectTransform.pivot = new Vector2(1, 0);
            hint.rectTransform.anchoredPosition = new Vector2(-60, 58);
            hint.rectTransform.sizeDelta = new Vector2(500, 30);
            hint.characterSpacing = 8;
            hint.alpha = 0f;
            holdTrack = MenuUI.Image("Hold Track", root.transform, new Color(1, 1, 1, 0f));
            holdTrack.rectTransform.anchorMin = holdTrack.rectTransform.anchorMax = holdTrack.rectTransform.pivot = new Vector2(1, 0);
            holdTrack.rectTransform.anchoredPosition = new Vector2(-60, 48);
            holdTrack.rectTransform.sizeDelta = new Vector2(barWidth, 2);
            holdFill = MenuUI.Image("Hold Fill", holdTrack.transform, new Color(1, 1, 1, 0f));
            holdFill.rectTransform.anchorMin = holdFill.rectTransform.anchorMax = holdFill.rectTransform.pivot = new Vector2(1, 0.5f);
            holdFill.rectTransform.anchoredPosition = Vector2.zero;
            holdFill.rectTransform.sizeDelta = new Vector2(0, 2);
        }

        // Video player renders into a RenderTexture; sound goes through an AudioSource so master volume applies.
        var host = new GameObject("Cutscene Video");
        host.transform.SetParent(root.transform, false);
        var vp = host.AddComponent<VideoPlayer>();
        var audio = host.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.ignoreListenerPause = true;
        audio.priority = 0;   // never dropped: with the map's many sounds the default priority made it a silent "virtual" voice
        // A video's sound is NOT let through AudioListener.pause (ignoreListenerPause doesn't help it): the cutscene was
        // silent in builds. So while the video plays the listener runs and the game's own sounds are paused one by one.
        var muted = new System.Collections.Generic.List<AudioSource>();
        bool listenerWasPaused = AudioListener.pause;
        audio.volume = volume;
        vp.playOnAwake = false;
        vp.isLooping = false;
        vp.skipOnDrop = true;
        vp.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;   // plays even with Time.timeScale = 0 (not DSPTime: that clock froze the video at frame 0 while the game is paused)
        vp.waitForFirstFrame = true;
        vp.renderMode = VideoRenderMode.RenderTexture;
        vp.audioOutputMode = VideoAudioOutputMode.AudioSource;

        // The paused map behind the black screen doesn't need drawing: stop the cameras from rendering the world while
        // the video plays (it competed with decoding the 1440p video, which made the sound stutter). Restored at the end.
        var hidden = new System.Collections.Generic.List<(Camera cam, int mask)>();
        int dropped = 0;
        VideoPlayer.EventHandler onDrop = _ => dropped++;
        vp.frameDropped += onDrop;

        RenderTexture rt = null;
        float hintTimer = 4f;   // hint shows for the first few seconds, and again on any key
        float held = 0f;
        bool started0 = false;  // first clip has started (cutscene now visible)        // seconds the skip key has been held

        foreach (var clip in clips)
        {
            if (clip == null) continue;

            if (rt == null || rt.width != (int)clip.width || rt.height != (int)clip.height)
            {
                if (rt != null) rt.Release();
                rt = new RenderTexture(Mathf.Max(16, (int)clip.width), Mathf.Max(16, (int)clip.height), 0);
                rt.Create();
            }
            vp.targetTexture = rt;
            picture.texture = rt;
            fit.aspectRatio = clip.height > 0 ? (float)clip.width / clip.height : 16f / 9f;

            vp.clip = clip;
            // The sound: its own file (Resources/VideoAudio/<video name>) played next to the picture when there is one -
            // Unity's VideoPlayer often didn't deliver the sound of these big videos at all (silent in builds).
            AudioClip sound = Resources.Load<AudioClip>("VideoAudio/" + clip.name);
            audio.Stop();
            audio.clip = sound;
            bool videoSound = sound == null && clip.audioTrackCount > 0;
            vp.audioOutputMode = videoSound ? VideoAudioOutputMode.AudioSource : VideoAudioOutputMode.None;
            vp.controlledAudioTrackCount = videoSound ? (ushort)1 : (ushort)0;
            if (videoSound)
            {
                vp.EnableAudioTrack(0, true);
                vp.SetTargetAudioSource(0, audio);
            }

            vp.Prepare();
            float wait = 0f;
            while (!vp.isPrepared && wait < 15f) { wait += Time.unscaledDeltaTime; yield return null; }
            if (!vp.isPrepared) { Debug.LogWarning("Cutscene: could not prepare '" + clip.name + "', skipping it."); continue; }
            if (!started0)
            {
                while (readyToStart != null && !readyToStart()) yield return null;   // e.g. map still loading
                started0 = true;
                root.color = Color.black;
                foreach (var c in Camera.allCameras) { hidden.Add((c, c.cullingMask)); c.cullingMask = 0; }   // video now covers the screen
                onStarted?.Invoke();
            }

            bool reachedEnd = false;
            VideoPlayer.EventHandler onEnd = _ => reachedEnd = true;
            vp.loopPointReached += onEnd;
            // The cutscene's sound must not depend on getting through AudioListener.pause (the video's own sound never
            // did): the listener runs and the game's sounds are paused one by one instead (given back at the end).
            if (AudioListener.pause) AudioListener.pause = false;
            HoldGameSounds(audio, muted);
            vp.Play();
            bool soundStarted = false;
            bool skipped = false;
            float stalled = 0f;
            float started = 0f;
            // Wait for the clip to finish (frame reaches the end, or the player stops on its own).
            while (true)
            {
                started += Time.unscaledDeltaTime;
                HoldGameSounds(audio, muted);   // anything the paused game starts meanwhile
                if (sound != null && vp.isPlaying && vp.frame >= 0)
                {
                    // Start with the first picture, then keep the sound on the picture's clock (re-sync if they drift).
                    if (!soundStarted) { soundStarted = true; audio.time = Mathf.Clamp((float)vp.time, 0f, sound.length - 0.01f); audio.Play(); }
                    else if (audio.isPlaying && Mathf.Abs(audio.time - (float)vp.time) > 0.2f && vp.time < sound.length - 0.5)
                        audio.time = (float)vp.time;
                }
                picture.color = new Color(1, 1, 1, Mathf.MoveTowards(picture.color.a, 1f, Time.unscaledDeltaTime * 2f));

                if (skippable)
                {
                    float dt = Time.unscaledDeltaTime;
                    bool holding = started > 0.3f && SkipHeld();
                    if (holding || AnyKeyDown()) hintTimer = 2.5f;
                    hintTimer -= dt;
                    held = holding ? held + dt : Mathf.MoveTowards(held, 0f, dt * 3f);   // let go = bar drains
                    float show = Mathf.MoveTowards(hint.alpha, hintTimer > 0f ? 0.85f : 0f, dt * 3f);
                    hint.alpha = show;
                    holdTrack.color = new Color(1, 1, 1, show * 0.3f);
                    holdFill.color = new Color(1, 1, 1, show);
                    holdFill.rectTransform.sizeDelta = new Vector2(barWidth * Mathf.Clamp01(held / holdSeconds), 2);
                    if (held >= holdSeconds) { skipped = true; break; }
                }

                // End: Unity says the clip finished, or the time is at the end. A player that has stopped on its own
                // for several seconds (broken file) also ends it; short hiccups while decoding don't.
                stalled = vp.isPlaying ? 0f : stalled + Time.unscaledDeltaTime;
                if (reachedEnd || (clip.length > 0 && vp.time >= clip.length - 0.05) || (started > 2f && stalled > 3f)) break;
                yield return null;
            }
            vp.loopPointReached -= onEnd;
            Debug.Log($"Cutscene: '{clip.name}' played {vp.time:0.0}/{clip.length:0.0} s ({(skipped ? "skipped" : "to the end")}), dropped frames: {dropped}");
            vp.Stop();
            if (skipped) break;   // a separate sound fades out with the picture below
            audio.Stop();   // skip jumps past every remaining clip
        }

        // Fade the picture out to black.
        for (float a = picture.color.a; a > 0f; a -= Time.unscaledDeltaTime * 2.5f)
        {
            picture.color = new Color(1, 1, 1, a);
            if (hint != null)
            {
                hint.alpha = Mathf.Min(hint.alpha, a);
                holdTrack.color = new Color(1, 1, 1, Mathf.Min(holdTrack.color.a, a * 0.3f));
                holdFill.color = new Color(1, 1, 1, Mathf.Min(holdFill.color.a, a));
            }
            audio.volume = volume * a;
            yield return null;
        }

        // Give the game its sounds back as they were: still held by the listener pause if the caller had it paused.
        AudioListener.pause = listenerWasPaused;
        foreach (var src in muted) if (src != null) src.UnPause();

        vp.frameDropped -= onDrop;
        foreach (var (cam, mask) in hidden) if (cam != null) cam.cullingMask = mask;
        vp.targetTexture = null;
        if (rt != null) { rt.Release(); Object.Destroy(rt); }
        Object.Destroy(host);
        Object.Destroy(root.gameObject);   // caller's (black) screen underneath takes over
        if (!started0) onStarted?.Invoke();   // no clip could play: still let the caller continue
        IsPlaying = false;
    }

    /// <summary>Pauses every playing game sound except the video's own (and sounds made to play through the pause).</summary>
    static void HoldGameSounds(AudioSource video, System.Collections.Generic.List<AudioSource> muted)
    {
        foreach (var a in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            if (a != video && a.isPlaying && !a.ignoreListenerPause) { a.Pause(); if (!muted.Contains(a)) muted.Add(a); }
    }

    static bool SkipHeld() =>
        GameInput.GetKey(KeyCode.Space) || GameInput.GetKey(KeyCode.Return) || GameInput.GetMouseButton(0);

    static bool AnyKeyDown() =>
        GameInput.GetKeyDown(KeyCode.Space) || GameInput.GetKeyDown(KeyCode.Return) || GameInput.GetKeyDown(KeyCode.Escape) ||
        GameInput.GetKeyDown(KeyCode.Tab) || GameInput.GetMouseButtonDown(0) || GameInput.GetMouseButtonDown(1);
}
