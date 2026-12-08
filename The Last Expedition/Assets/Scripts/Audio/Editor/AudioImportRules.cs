using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for every sound under Assets/Resources/Audio, applied automatically when a file is added:
///   Ambience (long loops)      streamed from disk, stereo, compressed: no memory spike, no hitch.
///   Short one-shots            decompressed on load (play instantly), and mono so they sit right in 3D.
/// Right-click a folder > Reimport to apply again after changing these rules.
/// </summary>
public class AudioImportRules : AssetPostprocessor
{
    const string Root = "Assets/Resources/Audio/";

    void OnPreprocessAudio()
    {
        if (!assetPath.Replace('\\', '/').StartsWith(Root)) return;
        var importer = (AudioImporter)assetImporter;
        bool ambience = assetPath.Contains("/Ambience/");

        var s = importer.defaultSampleSettings;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
        if (ambience)
        {
            s.loadType = AudioClipLoadType.Streaming;
            s.quality = 0.6f;
            importer.forceToMono = false;
            importer.loadInBackground = true;
        }
        else
        {
            s.loadType = AudioClipLoadType.DecompressOnLoad;
            s.quality = 0.7f;
            // Drops, splashes, steps and waves are placed in the world; under-water and bubbles stay stereo (heard in your head)
            importer.forceToMono = !assetPath.Contains("/Underwater/") && !assetPath.Contains("/Bubbles/");
            importer.loadInBackground = false;
        }
        importer.defaultSampleSettings = s;
    }
}
