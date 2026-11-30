using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CloverPit.Ukrainian
{
    internal sealed class FanArt
    {
        private const string Archive = "CloverPit-UA-fan-art.zip";
        private const string BottleTexture = "Texture_Decor_Bottle";
        private const string NewspaperTexture = "Texture_Decor_Newspaper";
        private const long BottleAtlasOffset = 46119968;
        private const int BottleAtlasSize = 64;

        private readonly Dictionary<MeshRenderer, Material[]> originalMaterials = new Dictionary<MeshRenderer, Material[]>();
        private readonly Dictionary<Transform, Quaternion> originalRotations = new Dictionary<Transform, Quaternion>();
        private readonly List<GameObject> decals = new List<GameObject>();
        private readonly List<Object> sceneAssets = new List<Object>();
        private readonly Texture2D label;
        private readonly Texture2D newspaper;
        private readonly Texture2D chaos;
        private readonly Texture2D sign;
        private int sceneHandle = -1;

        private FanArt(Texture2D label, Texture2D newspaper, Texture2D chaos, Texture2D sign)
        {
            this.label = label;
            this.newspaper = newspaper;
            this.chaos = chaos;
            this.sign = sign;
        }

        internal static FanArt Load()
        {
            string path = Path.Combine(Application.dataPath, Archive);
            if (!File.Exists(path))
                return null;

            var textures = new List<Texture2D>();
            try
            {
                using (FileStream input = File.OpenRead(path))
                using (var pack = new ZipArchive(input, ZipArchiveMode.Read))
                {
                    textures.Add(ReadTexture(pack, "vidchai.png", 128, 128));
                    textures.Add(ReadTexture(pack, "vechirnii-borh.png", 128, 128));
                    textures.Add(ReadTexture(pack, "chaos.png", 64, 51));
                    textures.Add(ReadTexture(pack, "khreshchatyk.png", 64, 32));
                }
                return new FanArt(textures[0], textures[1], textures[2], textures[3]);
            }
            catch (Exception error)
            {
                foreach (Texture2D texture in textures)
                    Object.Destroy(texture);
                Debug.LogWarning("[CloverPit Ukrainian] Fan art could not be loaded: " + error.Message);
                return null;
            }
        }

        private static Texture2D ReadTexture(ZipArchive pack, string name, int width, int height)
        {
            ZipArchiveEntry entry = pack.GetEntry(name);
            if (entry == null || entry.Length < 24 || entry.Length > 256 * 1024)
                throw new InvalidDataException("Invalid fan artwork " + name);

            byte[] data;
            using (Stream entryStream = entry.Open())
            using (var input = new BinaryReader(entryStream))
                data = input.ReadBytes((int)entry.Length);

            if (data.Length != entry.Length || data[0] != 137 || data[1] != 80 || data[2] != 78 || data[3] != 71 ||
                data[16] != 0 || data[17] != 0 || data[18] != 0 || data[19] != width ||
                data[20] != 0 || data[21] != 0 || data[22] != 0 || data[23] != height)
                throw new InvalidDataException("Unexpected fan artwork dimensions for " + name);

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true);
            try
            {
                if (!ImageConversion.LoadImage(texture, data))
                    throw new InvalidDataException("Could not decode fan artwork " + name);
                texture.name = "CloverPit UA " + Path.GetFileNameWithoutExtension(name);
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
                return texture;
            }
            catch
            {
                Object.Destroy(texture);
                throw;
            }
        }

        internal void Apply()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (sceneHandle == scene.handle)
                return;
            Restore();
            if (scene.buildIndex != 2)
                return;

            sceneHandle = scene.handle;
            try
            {
                GameObject room = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "Room");
                if (!room)
                    return;
                MeshRenderer[] props = room.GetComponentsInChildren<MeshRenderer>(true);
                Texture2D bottleAtlas = CreateBottleAtlas();
                sceneAssets.Add(bottleAtlas);
                Texture2D newspaperAtlas = CreateNewspaperAtlas();
                sceneAssets.Add(newspaperAtlas);
                var replacements = new Dictionary<Material, Material>();
                foreach (MeshRenderer prop in props)
                {
                    Material original = prop.sharedMaterial;
                    if (!original || !original.mainTexture)
                        continue;
                    string textureName = original.mainTexture.name;
                    if (textureName == BottleTexture)
                    {
                        Swap(prop, Replacement(original, bottleAtlas, replacements));
                        FaceRoom(prop.transform, room.transform.position);
                    }
                    else if (textureName == NewspaperTexture)
                        Swap(prop, Replacement(original, newspaperAtlas, replacements));
                }

                MeshRenderer raccoin = props.FirstOrDefault(prop => prop.name == "Mesh__RaccoinQuad");
                if (raccoin && raccoin.sharedMaterial && raccoin.sharedMaterial.mainTexture &&
                    raccoin.sharedMaterial.mainTexture.name == "Texture_Raccoin")
                {
                    AddDecal("Chaos sticker", room.transform, raccoin, chaos,
                             new Vector3(1.98f, 5.03f, 6.947f), Quaternion.identity, .74f);
                    MeshRenderer exitFrame = props.FirstOrDefault(prop => prop.name == "Mesh_DoorCerniera");
                    if (exitFrame)
                    {
                        Bounds frame = exitFrame.bounds;
                        var bottom = new Vector3(exitFrame.transform.position.x + .032f,
                                                 frame.max.y + .17f, frame.center.z);
                        AddDecal("Khreshchatyk sign", room.transform, raccoin, sign,
                                 room.transform.InverseTransformPoint(bottom), Quaternion.Euler(0f, -90f, 0f), 1.44f);
                    }
                }
            }
            catch (Exception error)
            {
                Restore();
                sceneHandle = scene.handle;
                Debug.LogWarning("[CloverPit Ukrainian] Fan art could not be applied: " + error.Message);
            }
        }

        private Material Replacement(Material source, Texture2D artwork, Dictionary<Material, Material> replacements)
        {
            Material material;
            if (!replacements.TryGetValue(source, out material))
            {
                material = new Material(source) { mainTexture = artwork, name = artwork.name };
                replacements.Add(source, material);
                sceneAssets.Add(material);
            }
            return material;
        }

        private void Swap(MeshRenderer prop, Material material)
        {
            Material[] originals = prop.sharedMaterials;
            originalMaterials.Add(prop, originals);
            Material[] replacement = (Material[])originals.Clone();
            replacement[0] = material;
            prop.sharedMaterials = replacement;
        }

        private void FaceRoom(Transform bottle, Vector3 center)
        {
            Vector3 labelNormal = Vector3.ProjectOnPlane(bottle.TransformDirection(Vector3.down), Vector3.up);
            Vector3 towardCenter = Vector3.ProjectOnPlane(center - bottle.position, Vector3.up);
            originalRotations.Add(bottle, bottle.localRotation);
            float turn = Vector3.SignedAngle(labelNormal, towardCenter, Vector3.up);
            bottle.rotation = Quaternion.AngleAxis(turn, Vector3.up) * bottle.rotation;
        }

        private Texture2D CreateBottleAtlas()
        {
            byte[] source;
            using (FileStream stream = File.OpenRead(Path.Combine(Application.dataPath, "sharedassets2.assets.resS")))
            using (var reader = new BinaryReader(stream))
            {
                stream.Position = BottleAtlasOffset;
                source = reader.ReadBytes(BottleAtlasSize * BottleAtlasSize * 4);
            }
            if (source.Length != BottleAtlasSize * BottleAtlasSize * 4)
                throw new EndOfStreamException("Bottle atlas is incomplete");

            const int size = 512;
            const int scale = size / BottleAtlasSize;
            const int labelTop = 37 * scale;
            const int labelBottom = 51 * scale;
            const int frontLeft = 128;
            const int frontRight = 205;
            var pixels = new Color32[size * size];
            Color32[] print = label.GetPixels32();
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = (y / scale * BottleAtlasSize + x / scale) * 4;
                    Color32 color = new Color32(source[i], source[i + 1], source[i + 2], source[i + 3]);
                    int topY = size - y - 1;
                    if (topY >= labelTop && topY < labelBottom && x >= 5 * scale && x < 48 * scale)
                    {
                        int row = (labelBottom - topY - 1) * label.height / (labelBottom - labelTop);
                        int col = x >= frontLeft && x < frontRight
                            ? (x - frontLeft) * label.width / (frontRight - frontLeft) : 1 + x / scale % 3;
                        color = print[row * label.width + col];
                    }
                    pixels[y * size + x] = color;
                }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "CloverPit UA Vidchai bottle atlas",
                filterMode = FilterMode.Point
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private Texture2D CreateNewspaperAtlas()
        {
            const int size = 256;
            const int left = 40, right = 216, bottom = 56, top = 200;
            var pixels = new Color32[size * size];
            Color32[] print = newspaper.GetPixels32();
            for (int y = bottom - 1; y <= top; y++)
                for (int x = left - 1; x <= right; x++)
                {
                    int col = Mathf.Clamp((x - left) * newspaper.width / (right - left), 0, newspaper.width - 1);
                    int row = Mathf.Clamp((y - bottom) * newspaper.height / (top - bottom), 0, newspaper.height - 1);
                    pixels[y * size + x] = print[row * newspaper.width + col];
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = newspaper.name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private void AddDecal(string name, Transform room, MeshRenderer reference, Texture2D artwork,
                              Vector3 bottom, Quaternion rotation, float width)
        {
            var instance = new GameObject(name);
            decals.Add(instance);
            instance.layer = reference.gameObject.layer;
            instance.transform.SetParent(room, false);
            instance.transform.localPosition = bottom;
            instance.transform.localRotation = rotation;

            float height = width * artwork.height / artwork.width;
            float half = width / 2f;
            var mesh = new Mesh { name = name };
            sceneAssets.Add(mesh);
            mesh.vertices = new[] { new Vector3(-half, 0, 0), new Vector3(half, 0, 0),
                                    new Vector3(half, height, 0), new Vector3(-half, height, 0) };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.colors32 = Enumerable.Repeat(new Color32(255, 255, 255, 255), 4).ToArray();
            mesh.RecalculateNormals();
            instance.AddComponent<MeshFilter>().sharedMesh = mesh;

            var material = new Material(reference.sharedMaterial) { mainTexture = artwork, name = name };
            sceneAssets.Add(material);
            material.mainTextureScale = Vector2.one;
            material.mainTextureOffset = Vector2.zero;
            MeshRenderer renderer = instance.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        internal void Restore()
        {
            foreach (var item in originalMaterials)
                if (item.Key)
                    item.Key.sharedMaterials = item.Value;
            originalMaterials.Clear();
            foreach (var item in originalRotations)
                if (item.Key)
                    item.Key.localRotation = item.Value;
            originalRotations.Clear();
            foreach (GameObject decal in decals)
                if (decal)
                {
                    decal.SetActive(false);
                    Object.Destroy(decal);
                }
            decals.Clear();
            foreach (Object asset in sceneAssets)
                if (asset)
                    Object.Destroy(asset);
            sceneAssets.Clear();
            sceneHandle = -1;
        }

        internal void Release()
        {
            Restore();
            foreach (Texture2D artwork in new[] { label, newspaper, chaos, sign })
                Object.Destroy(artwork);
        }
    }
}
