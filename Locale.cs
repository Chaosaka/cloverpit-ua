using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using I2.Loc;
using Panik;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace CloverPit.Ukrainian
{
    [DefaultExecutionOrder(20000)]
    public sealed class Locale : MonoBehaviour
    {
        private const string LanguageName = "Ukrainian";
        private const string LanguageCode = "uk";
        private const string DlcBanner = "RU_Unholy_Fusion_DLC_Available_now";
        private const int NativeFontSize = 32;
        private const int NativeGradientScale = 17;
        private const int UkrainianFontSize = 72;
        private const int UkrainianFontPadding =
            (NativeGradientScale * UkrainianFontSize + NativeFontSize / 2) / NativeFontSize - 1;
        private const Translation.Language Ukrainian = Translation.Language.Ukraine;
        private static readonly FieldInfo LanguageOrder = typeof(Translation).GetField(
            "_languagesInOrder", BindingFlags.NonPublic | BindingFlags.Static);

        private readonly Dictionary<string, TextureEdit> textureEdits = new Dictionary<string, TextureEdit>();
        private readonly Dictionary<Texture2D, Texture2D> localizedTextures = new Dictionary<Texture2D, Texture2D>();
        private readonly List<MaterialBinding> materialBindings = new List<MaterialBinding>();
        private readonly Dictionary<RawImage, Texture> imageBindings = new Dictionary<RawImage, Texture>();
        private readonly Dictionary<TMP_Text, TextStyle> originalFonts = new Dictionary<TMP_Text, TextStyle>();
        private readonly Dictionary<RectTransform, Vector2> phoneWidths = new Dictionary<RectTransform, Vector2>();
        private readonly List<MatTextureSwitcher_Localizer> localizedMaterials = new List<MatTextureSwitcher_Localizer>();
        private readonly List<TMP_FontAsset> extendedFonts = new List<TMP_FontAsset>();
        private readonly TextLayout textLayout = new TextLayout();
        private FanArt fanArt;
        private TMP_FontAsset selectedFont;
        private TMP_FontAsset fallbackFont;
        private bool originalStyle;
        private bool refresh = true;
        private bool localized;
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Initialize()
        {
            var translations = new Dictionary<string, string>();
            var textures = new List<TextureEdit>();
            try
            {
                ReadPayload(translations, textures);
                RegisterLanguage(translations);
                var host = new GameObject("CloverPit Ukrainian");
                DontDestroyOnLoad(host);
                Locale locale = host.AddComponent<Locale>();
                foreach (TextureEdit texture in textures)
                    locale.textureEdits.Add(texture.Name, texture);
                locale.LoadFonts();
                locale.fanArt = FanArt.Load();
            }
            catch (Exception error)
            {
                Debug.LogError("[CloverPit Ukrainian] " + error);
            }
        }

        private static void RegisterLanguage(Dictionary<string, string> translations)
        {
            LocalizationManager.UpdateSources();
            LanguageSourceData source = LocalizationManager.Sources.Single(item =>
                item.GetTermData("MENU_OPTION_SKIP", false) != null);
            foreach (string key in translations.Keys)
                if (source.GetTermData(key, false) == null)
                    throw new InvalidDataException("Unknown translation key " + key);
            source.AddLanguage(LanguageName, LanguageCode);
            int index = source.GetLanguageIndexFromCode(LanguageCode, true, false);
            if (index < 0)
                throw new InvalidDataException("The Ukrainian locale could not be registered");
            foreach (var translation in translations)
                source.GetTermData(translation.Key, false).SetTranslation(index, translation.Value, null);
            Translation.languagesI2Names[(int)Ukrainian] = LanguageName;
            Translation.languageNamesTranslated[(int)Ukrainian] = "Українська";
            Debug.Log("[CloverPit Ukrainian] Registered " + translations.Count + " terms");
        }

        private static void ReadPayload(Dictionary<string, string> translations, List<TextureEdit> textures)
        {
            using (Stream input = typeof(Locale).Assembly.GetManifestResourceStream("locale.gz"))
            using (var compressed = new GZipStream(input, CompressionMode.Decompress))
            using (var reader = new BinaryReader(compressed, Encoding.UTF8))
            {
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "UK02")
                    throw new InvalidDataException("Invalid locale payload");
                int terms = reader.ReadInt32();
                for (int i = 0; i < terms; i++)
                    translations.Add(reader.ReadString(), reader.ReadString());
                int count = reader.ReadInt32();
                for (int i = 0; i < count; i++)
                    textures.Add(new TextureEdit(reader));
                if (reader.BaseStream.ReadByte() != -1)
                    throw new InvalidDataException("Unexpected data after the locale payload");
            }
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += SceneLoaded;
            Translation.OnLanguageChanged += MarkForRefresh;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            Translation.OnLanguageChanged -= MarkForRefresh;
            RestorePresentation();
        }

        private void OnDestroy()
        {
            if (fanArt != null)
                fanArt.Release();
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Master.instance && !Master.instance.ENGLISH_ONLY_BUILD)
            {
                Translation.Language[] order = Translation.LanguagesInOrder;
                if (!order.Contains(Ukrainian))
                {
                    order = order.Take(1).Concat(new[] { Ukrainian }).Concat(order.Skip(1)).ToArray();
                    LanguageOrder.SetValue(null, order);
                }
                IntroScript intro = IntroScript.instance;
                if (intro && intro.gameObject.scene == scene)
                    ExpandLanguageButtons(intro, order.Length);
            }
            MarkForRefresh();
        }

        private static void ExpandLanguageButtons(IntroScript intro, int languageCount)
        {
            var buttons = intro.languagesButtons;
            int originalCount = buttons.Length;
            if (originalCount >= languageCount)
                return;

            var template = buttons[originalCount - 1];
            Vector2 position = template.rectTransform.anchoredPosition;
            Vector2 step = position - buttons[originalCount - 2].rectTransform.anchoredPosition;
            Array.Resize(ref buttons, languageCount);
            for (int index = originalCount; index < buttons.Length; index++)
            {
                position += step;
                var button = Instantiate(template, template.transform.parent, false);
                button.rectTransform.anchoredPosition = position;
                buttons[index] = button;
            }
            intro.languagesButtons = buttons;
        }

        private void MarkForRefresh()
        {
            refresh = true;
        }

        private void LateUpdate()
        {
            bool ukrainian = LocalizationManager.CurrentLanguageCode == LanguageCode;
            if (!ukrainian)
            {
                if (localized)
                    RestorePresentation();
                localized = false;
                refresh = true;
                return;
            }
            LocalizeMenuBanner();
            if (refresh || Time.unscaledTime >= nextScan)
            {
                refresh = false;
                localized = true;
                nextScan = Time.unscaledTime + 0.75f;
                ApplyPresentation();
                if (fanArt != null)
                    fanArt.Apply();
            }
            textLayout.Update();
        }

        private void LoadFonts()
        {
            string config = Path.Combine(Path.GetDirectoryName(Application.dataPath), "CloverPit-UA-font.txt");
            originalStyle = File.Exists(config) &&
                String.Equals(File.ReadAllText(config).Trim(), "original", StringComparison.OrdinalIgnoreCase);
            if (!originalStyle)
            {
                selectedFont = LoadSystemFont("bahnschrift.ttf", 10 << 16, UkrainianFontSize, UkrainianFontPadding, 2048);
                if (selectedFont && selectedFont.faceInfo.styleName != "Bold SemiCondensed")
                {
                    Destroy(selectedFont);
                    selectedFont = null;
                }
                if (selectedFont)
                    Debug.Log("[CloverPit Ukrainian] Font " + selectedFont.faceInfo.familyName + " " + selectedFont.faceInfo.styleName);
            }
            if (!selectedFont)
                fallbackFont = LoadSystemFont("arial.ttf", 0, 48);
        }

        private static TMP_FontAsset LoadSystemFont(string filename, int face, int size, int padding = 6, int atlasSize = 1024)
        {
            string directory = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            string path = Path.Combine(directory, filename);
            return File.Exists(path)
                ? TMP_FontAsset.CreateFontAsset(path, face, size, padding, GlyphRenderMode.SDFAA, atlasSize, atlasSize)
                : null;
        }

        private void LocalizeMenuBanner()
        {
            MainMenuScript menu = MainMenuScript.instance;
            if (!menu || !menu.adDLC_RawImage || menu.adDlcTextures == null)
                return;
            Texture source = menu.adDlcTextures.FirstOrDefault(texture => texture && texture.name == DlcBanner);
            LocalizeImage(menu.adDLC_RawImage, GetLocalizedTexture(source));
        }

        private void LocalizeImage(RawImage image, Texture2D variant)
        {
            if (!variant || image.texture == variant)
                return;
            imageBindings[image] = image.texture;
            image.texture = variant;
        }

        private void ApplyPresentation()
        {
            foreach (TMP_Text label in originalFonts.Keys.Where(label => !label).ToArray())
            {
                originalFonts[label].Release();
                originalFonts.Remove(label);
            }
            foreach (RectTransform rect in phoneWidths.Keys.Where(rect => !rect).ToArray())
                phoneWidths.Remove(rect);
            localizedMaterials.RemoveAll(switcher => !switcher);
            materialBindings.RemoveAll(binding => !binding.Material);
            foreach (MatTextureSwitcher_Localizer switcher in Resources.FindObjectsOfTypeAll<MatTextureSwitcher_Localizer>())
            {
                if (!switcher.sharedMat)
                    continue;
                Texture2D variant = GetLocalizedTexture(switcher.textureRussian);
                if (!variant)
                    continue;
                if (!localizedMaterials.Contains(switcher))
                    localizedMaterials.Add(switcher);
                switcher.sharedMat.mainTexture = variant;
            }
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                foreach (int property in material.GetTexturePropertyNameIDs())
                {
                    Texture original = material.GetTexture(property);
                    Texture2D variant = GetLocalizedTexture(original);
                    if (!variant)
                        continue;
                    materialBindings.Add(new MaterialBinding(material, property, original, variant));
                    material.SetTexture(property, variant);
                }
            }
            foreach (RawImage image in Resources.FindObjectsOfTypeAll<RawImage>())
                LocalizeImage(image, GetLocalizedTexture(image.texture));
            var batteryLabels = new HashSet<TMP_Text>(Resources.FindObjectsOfTypeAll<PowerupScript>()
                .Where(powerup => powerup.redButtonUiText)
                .Select(powerup => (TMP_Text)powerup.redButtonUiText));
            foreach (TMP_Text label in Resources.FindObjectsOfTypeAll<TMP_Text>())
                if (!batteryLabels.Contains(label))
                    LocalizeLabel(label);
        }

        private Texture2D GetLocalizedTexture(Texture texture)
        {
            var original = texture as Texture2D;
            TextureEdit edit;
            if (!original || !textureEdits.TryGetValue(original.name, out edit))
                return null;
            Texture2D variant;
            if (localizedTextures.TryGetValue(original, out variant))
                return variant;
            variant = edit.CreateVariant(original);
            localizedTextures.Add(original, variant);
            return variant;
        }

        private void LocalizeLabel(TMP_Text label)
        {
            if (!label.gameObject.scene.IsValid())
                return;
            TMP_FontAsset font = label.font;
            if (font && (font.name == "FontMain" || font.name == "FontMain Cyrillic"))
            {
                if (selectedFont)
                {
                    TextStyle previous;
                    if (originalFonts.TryGetValue(label, out previous))
                    {
                        previous.RestoreSpacing(label);
                        previous.Release();
                    }
                    originalFonts[label] = new TextStyle(label, selectedFont);
                }
                else if (fallbackFont && !extendedFonts.Contains(font))
                {
                    if (font.fallbackFontAssetTable == null)
                        font.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    font.fallbackFontAssetTable.Add(fallbackFont);
                    extendedFonts.Add(font);
                }
            }
            RectTransform rect = label.rectTransform;
            if (!selectedFont && label.name == "Descr Text" && rect.anchoredPosition == new Vector2(16, -72) &&
                rect.sizeDelta == new Vector2(-32, 116))
            {
                phoneWidths[rect] = rect.sizeDelta;
                rect.anchoredPosition = new Vector2(12, -72);
                rect.sizeDelta = new Vector2(-24, 116);
            }
        }

        private void RestorePresentation()
        {
            textLayout.Restore();
            if (fanArt != null)
                fanArt.Restore();
            for (int i = materialBindings.Count - 1; i >= 0; i--)
            {
                MaterialBinding binding = materialBindings[i];
                if (binding.Material && binding.Material.HasProperty(binding.Property) &&
                    binding.Material.GetTexture(binding.Property) == binding.Ukrainian)
                    binding.Material.SetTexture(binding.Property, binding.Original);
            }
            materialBindings.Clear();
            foreach (var item in imageBindings)
                if (item.Key && item.Key.texture is Texture2D && localizedTextures.ContainsValue((Texture2D)item.Key.texture))
                    item.Key.texture = item.Value;
            imageBindings.Clear();
            foreach (MatTextureSwitcher_Localizer switcher in localizedMaterials)
                if (switcher && LocalizationManager.CurrentLanguageCode != LanguageCode)
                    switcher.Refresh();
            localizedMaterials.Clear();
            foreach (Texture2D texture in localizedTextures.Values)
                if (texture)
                    Destroy(texture);
            localizedTextures.Clear();
            foreach (var item in originalFonts)
            {
                if (item.Key)
                {
                    item.Value.RestoreSpacing(item.Key);
                    if (item.Key.font == selectedFont)
                        item.Value.RestoreFont(item.Key);
                }
                item.Value.Release();
            }
            originalFonts.Clear();
            foreach (TMP_FontAsset font in extendedFonts)
                if (font)
                    font.fallbackFontAssetTable.Remove(fallbackFont);
            extendedFonts.Clear();
            foreach (var item in phoneWidths)
            {
                if (!item.Key || item.Key.sizeDelta != new Vector2(-24, 116))
                    continue;
                item.Key.anchoredPosition = new Vector2(16, -72);
                item.Key.sizeDelta = item.Value;
            }
            phoneWidths.Clear();
        }

        private sealed class TextStyle
        {
            private readonly TMP_FontAsset font;
            private readonly Material material;
            private readonly float characterSpacing;
            private readonly float localizedSpacing;
            private readonly Material localizedMaterial;
            private readonly MenuShadow menuShadow;

            public TextStyle(TMP_Text label, TMP_FontAsset ukrainian)
            {
                font = label.font;
                material = label.fontSharedMaterial;
                characterSpacing = label.characterSpacing;
                label.font = ukrainian;
                bool capitals = (label.fontStyle & FontStyles.UpperCase) != 0;
                localizedSpacing = Mathf.Max(characterSpacing, capitals ? 6.5f : 2.8f);
                label.characterSpacing = localizedSpacing;
                if (material && ukrainian.material)
                {
                    localizedMaterial = TMP_MaterialManager.GetFallbackMaterial(material, ukrainian.material);
                    TMP_MaterialManager.AddFallbackMaterialReference(localizedMaterial);
                    label.fontSharedMaterial = localizedMaterial;
                    menuShadow = MenuShadow.Create(label, localizedMaterial);
                }
            }

            public void RestoreSpacing(TMP_Text label)
            {
                if (label.characterSpacing == localizedSpacing)
                    label.characterSpacing = characterSpacing;
            }

            public void RestoreFont(TMP_Text label)
            {
                label.font = font;
                if (material)
                    label.fontSharedMaterial = material;
            }

            public void Release()
            {
                if (menuShadow != null)
                    menuShadow.Dispose();
                if (localizedMaterial)
                    TMP_MaterialManager.RemoveFallbackMaterialReference(localizedMaterial);
            }
        }

        private sealed class MaterialBinding
        {
            public readonly Material Material;
            public readonly int Property;
            public readonly Texture Original;
            public readonly Texture2D Ukrainian;

            public MaterialBinding(Material material, int property, Texture original, Texture2D ukrainian)
            {
                Material = material;
                Property = property;
                Original = original;
                Ukrainian = ukrainian;
            }
        }

        private sealed class TextureEdit
        {
            private readonly int width;
            private readonly int height;
            private readonly int format;
            private readonly int mips;
            private readonly int length;
            private readonly string streamName;
            private readonly long streamOffset;
            private readonly byte[] hash;
            private readonly KeyValuePair<int, byte[]>[] edits;
            private bool reported;

            public string Name { get; private set; }

            public TextureEdit(BinaryReader reader)
            {
                Name = reader.ReadString();
                width = reader.ReadInt32();
                height = reader.ReadInt32();
                format = reader.ReadInt32();
                mips = reader.ReadInt32();
                length = reader.ReadInt32();
                streamName = reader.ReadString();
                streamOffset = reader.ReadInt64();
                hash = reader.ReadBytes(32);
                edits = new KeyValuePair<int, byte[]>[reader.ReadInt32()];
                for (int i = 0; i < edits.Length; i++)
                {
                    int offset = reader.ReadInt32();
                    int size = reader.ReadInt32();
                    byte[] pixels = reader.ReadBytes(size);
                    if (offset < 0 || offset > length - size || pixels.Length != size)
                        throw new InvalidDataException("Invalid texture edit for " + Name);
                    edits[i] = new KeyValuePair<int, byte[]>(offset, pixels);
                }
            }

            public Texture2D CreateVariant(Texture2D original)
            {
                if (original.width != width || original.height != height || (int)original.format != format ||
                    original.mipmapCount != mips)
                    return null;
                byte[] pixels;
                try
                {
                    using (var stream = File.OpenRead(Path.Combine(Application.dataPath, streamName)))
                    using (var reader = new BinaryReader(stream))
                    {
                        stream.Position = streamOffset;
                        pixels = reader.ReadBytes(length);
                    }
                }
                catch (IOException error)
                {
                    Report(error.Message);
                    return null;
                }
                using (var sha = SHA256.Create())
                {
                    if (pixels.Length != length || !sha.ComputeHash(pixels).SequenceEqual(hash))
                    {
                        Report("original pixels did not match");
                        return null;
                    }
                }
                foreach (var edit in edits)
                    Buffer.BlockCopy(edit.Value, 0, pixels, edit.Key, edit.Value.Length);
                var variant = new Texture2D(width, height, (TextureFormat)format, mips, !original.isDataSRGB)
                {
                    name = Name + " [uk]",
                    filterMode = original.filterMode,
                    anisoLevel = original.anisoLevel,
                    mipMapBias = original.mipMapBias,
                    wrapModeU = original.wrapModeU,
                    wrapModeV = original.wrapModeV,
                };
                variant.LoadRawTextureData(pixels);
                variant.Apply(false, false);
                return variant;
            }

            private void Report(string message)
            {
                if (reported)
                    return;
                reported = true;
                Debug.LogWarning("[CloverPit Ukrainian] " + Name + " " + message);
            }
        }
    }
}
