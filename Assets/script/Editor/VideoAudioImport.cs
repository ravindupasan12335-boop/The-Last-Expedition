using UnityEditor;
using UnityEngine;

/// <summary>
/// Resources/VideoAudio/&lt;video name&gt;.wav = a video's own sound track, taken out of the video (Blender:
/// Blender/extract_video_audio.py). Unity's VideoPlayer often failed to deliver the sound of the big cutscene videos
/// (silent in builds), so CutscenePlayer and the video camera play these instead, in sync with the picture.
/// Imported as compressed, streamed music (no load hitch, little memory).
/// </summary>
class VideoAudioImport : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/VideoAudio/")) return;
        var imp = (AudioImporter)assetImporter;
        var s = imp.defaultSampleSettings;
        s.loadType = AudioClipLoadType.Streaming;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.quality = 0.7f;
        s.preloadAudioData = true;
        imp.defaultSampleSettings = s;
        imp.loadInBackground = false;
    }
}
