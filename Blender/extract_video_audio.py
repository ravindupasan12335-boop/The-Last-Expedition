# Takes the sound track out of the cutscene videos into Assets/Resources/VideoAudio/<video name>.wav
# (see Assets/script/Editor/VideoAudioImport.cs). Run: blender.exe -b --factory-startup --python Blender/extract_video_audio.py
import aud, numpy as np, sys, os, wave, glob
root = "G:/G_Mora/The Last Expedition/Assets/"
out = root + "Resources/VideoAudio/"
os.makedirs(out, exist_ok=True)
vids = [root + "cutseance/1208 1.mp4", root + "cutseance/1208 (1).mp4"]   # New Game intro, ending
for v in vids:
    name = os.path.splitext(os.path.basename(v))[0]
    try:
        d = aud.Sound(v).data()
    except Exception as e:
        print("NO AUDIO", name, e); continue
    if d is None or d.size == 0: print("EMPTY", name); continue
    rms = float(np.sqrt(np.mean(d**2)))
    pcm = (np.clip(d, -1, 1) * 32767).astype("<i2")
    with wave.open(out + name + ".wav", "wb") as w:
        w.setnchannels(d.shape[1]); w.setsampwidth(2); w.setframerate(44100); w.writeframes(pcm.tobytes())
    print(f"OK {name}: {d.shape[0]/44100:.1f}s {d.shape[1]}ch rms {20*np.log10(max(rms,1e-9)):.1f} dB")
