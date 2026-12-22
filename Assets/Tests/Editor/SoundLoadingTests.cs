using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// Sounds are loaded with the game, not the first time they play: that froze a match for up to a second, most of all
    /// when the music changed (docs/performance.md)
    /// </summary>
    public class SoundLoadingTests
    {
        const float LONG = 30f;

        static AudioClip[] Clips()
        {
            return AssetDatabase.FindAssets("t:AudioObject").Select(guid => AssetDatabase.LoadAssetAtPath<AudioObject>(AssetDatabase.GUIDToAssetPath(guid)).clip)
                .Where(clip => clip != null).Distinct().ToArray();
        }

        static AudioImporter Importer(AudioClip clip)
        {
            return AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as AudioImporter;
        }

        [Test]
        public void EverySound_IsLoadedBeforeItPlays()
        {
            AudioClip[] clips = Clips();
            Assert.Greater(clips.Length, 20);
            CollectionAssert.IsEmpty(clips.Where(clip => !clip.preloadAudioData).Select(clip => clip.name));
        }

        [Test]
        public void Music_StaysPacked_InsteadOfUnpackingWhole()
        {
            CollectionAssert.IsEmpty(Clips().Where(clip => clip.length > LONG && Importer(clip).defaultSampleSettings.loadType == AudioClipLoadType.DecompressOnLoad)
                .Select(clip => clip.name + " " + clip.length));
        }
    }
}
