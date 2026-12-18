using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace DoA.Tests
{
    public class OptionsLiftTests
    {
        static Texture2D ReadPng(string path)
        {
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(path)), path);
            return texture;
        }

        [Test]
        public void Layers_AreSpritesTheSizeOfTheArt_ImportedLikeIt()
        {
            TextureImporter art = (TextureImporter)AssetImporter.GetAtPath(OptionsLiftSetup.ART);
            Texture2D artTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(OptionsLiftSetup.ART);
            foreach (string layer in OptionsLiftSetup.LAYERS)
            {
                string path = OptionsLiftSetup.FOLDER + layer + ".png";
                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.IsNotNull(texture, path);
                Assert.AreEqual(artTexture.width, texture.width, path);
                Assert.AreEqual(artTexture.height, texture.height, path);
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Sprite>(path), path + " is not a sprite");

                TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.AreEqual(art.textureType, importer.textureType, path);
                Assert.AreEqual(art.spriteImportMode, importer.spriteImportMode, path);
                Assert.AreEqual(art.mipmapEnabled, importer.mipmapEnabled, path);
                Assert.AreEqual(art.maxTextureSize, importer.maxTextureSize, path);
                Assert.AreEqual(art.alphaIsTransparency, importer.alphaIsTransparency, path);
            }
        }

        [Test]
        public void Layers_StackedAtRest_AreThePicture()
        {
            Texture2D art = ReadPng(OptionsLiftSetup.ART);
            Color32[] want = art.GetPixels32();
            int count = want.Length;
            float[] r = new float[count], g = new float[count], b = new float[count];
            for (int i = 0; i < count; i++)
                r[i] = g[i] = b[i] = 255f; // over white, as the diffs below are seen
            foreach (string layer in OptionsLiftSetup.LAYERS)
            {
                Texture2D texture = ReadPng(OptionsLiftSetup.FOLDER + layer + ".png");
                Color32[] px = texture.GetPixels32();
                Assert.AreEqual(count, px.Length, layer);
                for (int i = 0; i < count; i++)
                {
                    float a = px[i].a / 255f;
                    r[i] += (px[i].r - r[i]) * a;
                    g[i] += (px[i].g - g[i]) * a;
                    b[i] += (px[i].b - b[i]) * a;
                }
                Object.DestroyImmediate(texture);
            }

            double total = 0;
            int far = 0;
            for (int i = 0; i < count; i++)
            {
                float a = want[i].a / 255f;
                float wr = 255f + (want[i].r - 255f) * a, wg = 255f + (want[i].g - 255f) * a, wb = 255f + (want[i].b - 255f) * a;
                float d = Mathf.Max(Mathf.Abs(wr - r[i]), Mathf.Max(Mathf.Abs(wg - g[i]), Mathf.Abs(wb - b[i])));
                total += d;
                if (d > 48f)
                    far++;
            }
            Object.DestroyImmediate(art);
            // Only soft edges where a layer was cut differ, by a hair: a few hundred pixels of two million
            Assert.Less(total / count, 0.5, "mean difference");
            Assert.Less(far, count / 2000, "pixels far off");
        }

        [Test]
        public void Show_StacksSevenLayers_AndHidesTheFlatPicture()
        {
            GameObject go = new GameObject("Selector Ghost Image", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            try
            {
                ((RectTransform)go.transform).sizeDelta = new Vector2(2048f, 1152f);
                Image flat = go.GetComponent<Image>();
                OptionsLiftShow show = go.AddComponent<OptionsLiftShow>();
                Assert.IsTrue(OptionsLiftSetup.Assign(show));
                Assert.IsTrue(show.Build());
                Assert.IsTrue(show.Build(), "a second build changes nothing");

                Image[] layers = go.GetComponentsInChildren<Image>(true);
                Assert.AreEqual(8, layers.Length, "the flat picture and seven layers");
                Assert.IsFalse(flat.enabled);
                for (int i = 1; i < layers.Length; i++)
                {
                    Assert.IsNotNull(layers[i].sprite, layers[i].name);
                    Assert.IsFalse(layers[i].raycastTarget, layers[i].name);
                }
                show.Apply(OptionsLiftRules.At(1.3f));
                show.Apply(OptionsLiftRules.Rest);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Show_WithoutItsSprites_LeavesThePictureAlone()
        {
            GameObject go = new GameObject("Picture", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            try
            {
                OptionsLiftShow show = go.AddComponent<OptionsLiftShow>();
                Assert.IsFalse(show.Build());
                Assert.IsTrue(go.GetComponent<Image>().enabled);
                Assert.AreEqual(0, go.transform.childCount);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Ghosts_NeverMoveWhereNothingIsPaintedBehindThem()
        {
            for (float t = 0f; t < 40f; t += 0.01f)
            {
                OptionsLiftRules.Pose pose = OptionsLiftRules.At(t);
                Assert.GreaterOrEqual(pose.yellowUp, 0f, "the yellow ghost only rises: t=" + t);
                Assert.LessOrEqual(pose.yellowUp, OptionsLiftRules.HEAVE_PX + 0.001f);
                Assert.LessOrEqual(pose.greenDegrees, 0f, "the green ghost only tips in behind the leg: t=" + t);
                Assert.Less(OptionsLiftRules.MostRightPx(pose), 1.5f, "t=" + t);
                Assert.Less(OptionsLiftRules.MostRightPx(pose), OptionsLiftRules.GREEN_HIDDEN_PX);
                Assert.That(pose.eyesOpen, Is.InRange(1f - OptionsLiftRules.BLINK_CLOSE - 0.001f, 1f));
            }
        }

        [Test]
        public void Ghosts_DoTheirThings()
        {
            float wrench = 0f, peek = 0f, blink = 1f;
            for (float t = 0f; t < 12f; t += 0.01f)
            {
                OptionsLiftRules.Pose pose = OptionsLiftRules.At(t);
                wrench = Mathf.Min(wrench, pose.wrenchDegrees);
                peek = Mathf.Min(peek, pose.greenX);
                blink = Mathf.Min(blink, pose.eyesOpen);
            }
            Assert.Less(wrench, -OptionsLiftRules.WRENCH_DEGREES + 0.5f, "the wrench turns");
            Assert.Less(peek, -OptionsLiftRules.PEEK_PX + 0.5f, "the green ghost ducks behind the leg");
            Assert.Less(blink, 0.2f, "the green ghost blinks");
        }

        [Test]
        public void Rest_IsThePictureAsDrawn()
        {
            OptionsLiftRules.Pose rest = OptionsLiftRules.Rest;
            Assert.AreEqual(0f, rest.wrenchDegrees);
            Assert.AreEqual(0f, rest.yellowUp);
            Assert.AreEqual(0f, rest.greenX);
            Assert.AreEqual(0f, rest.greenUp);
            Assert.AreEqual(0f, rest.greenDegrees);
            Assert.AreEqual(1f, rest.eyesOpen);
        }
    }
}
