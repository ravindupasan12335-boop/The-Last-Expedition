using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for every sound under Assets/Resources/Audio, applied automatically when a file is added:
///   Ambience (long loops)      streamed from disk, stereo, compressed: no memory spike, no hitch.
///   Short one-shots            decompressed on load (play instantly), and mono so they sit right in 3D.
///   Weather                    rain and sand gust streamed like ambience; thunder stereo, compressed in memory.
///   Music                      background music (BiomeMusic) streamed like ambience.
/// Right-click a folder > Reimport to apply again after changing these rules.
/// </summary>
public class AudioImportRules : AssetPostprocessor
{
    const string Root = "Assets/Resources/Audio/";

    void OnPreprocessAudio()
    {
        if (!assetPath.Replace('\\', '/').StartsWith(Root)) return;
        var importer = (AudioImporter)assetImporter;
        bool ambience = assetPath.Contains("/Ambience/") || assetPath.Contains("/Weather/Rain/") || assetPath.Contains("/Weather/SandGust/")
                        || assetPath.Contains("/Resources/Audio/Music/");   // background music: streamed, stereo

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
            importer.forceToMono = !assetPath.Contains("/Underwater/") && !assetPath.Contains("/Bubbles/") && !assetPath.Contains("/Weather/");
            if (assetPath.Contains("/Weather/Thunder/")) s.loadType = AudioClipLoadType.CompressedInMemory;   // long stereo claps: keep them small
            // story voice lines and the walkie static loop are long: compressed in memory, loaded in the background
            if (assetPath.Contains("/Voice/") || assetPath.Contains("/Walkie/Loss/Loop/"))
            { s.loadType = AudioClipLoadType.CompressedInMemory; importer.loadInBackground = true; }
            importer.loadInBackground = false;
        }
        importer.defaultSampleSettings = s;
    }
}
