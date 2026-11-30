using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CloverPit.Ukrainian
{
    internal sealed class MenuShadow : IDisposable
    {
        private const string Underlay = "UNDERLAY_ON";
        private static readonly int Softness = Shader.PropertyToID("_UnderlaySoftness");
        private static readonly int FaceColor = Shader.PropertyToID("_FaceColor");
        private static readonly int OutlineColor = Shader.PropertyToID("_OutlineColor");

        private readonly TextMeshProUGUI label;
        private readonly Mesh layeredMesh = new Mesh();
        private readonly CombineInstance[] passes = new CombineInstance[2];
        private Material sourceMaterial;
        private Material shadowMaterial;
        private Material faceMaterial;
        private bool drawingLayers;

        public static MenuShadow Create(TMP_Text label, Material material)
        {
            var graphic = label as TextMeshProUGUI;
            return graphic && HasSoftShadow(material) ? new MenuShadow(graphic) : null;
        }

        private MenuShadow(TextMeshProUGUI label)
        {
            this.label = label;
            layeredMesh.MarkDynamic();
            CanvasUpdateRegistry.RegisterCanvasElementForGraphicRebuild(label);
            Canvas.willRenderCanvases += Draw;
        }

        private static bool HasSoftShadow(Material material)
        {
            return material && material.IsKeywordEnabled(Underlay) && material.HasProperty(Softness) &&
                material.GetFloat(Softness) > 0f;
        }

        private void Draw()
        {
            if (!label || !label.isActiveAndEnabled)
                return;

            CanvasRenderer renderer = label.canvasRenderer;
            if (renderer.cull || renderer.GetInheritedAlpha() <= 0f)
                return;
            Material material = label.materialForRendering;
            Mesh geometry = label.mesh;
            if (!HasSoftShadow(material) || !geometry || geometry.vertexCount == 0)
            {
                Restore(renderer, material);
                return;
            }

            passes[0].mesh = geometry;
            passes[1].mesh = geometry;
            layeredMesh.CombineMeshes(passes, false, false);
            renderer.SetMesh(layeredMesh);
            drawingLayers = true;
            if (sourceMaterial != material)
                SetMaterials(material);
            if (renderer.materialCount == 2 && renderer.GetMaterial(0) == shadowMaterial &&
                renderer.GetMaterial(1) == faceMaterial)
                return;

            renderer.materialCount = 2;
            renderer.SetMaterial(shadowMaterial, 0);
            renderer.SetMaterial(faceMaterial, 1);
        }

        private void SetMaterials(Material material)
        {
            Object.Destroy(shadowMaterial);
            Object.Destroy(faceMaterial);
            sourceMaterial = material;
            shadowMaterial = new Material(material);
            shadowMaterial.SetColor(FaceColor, Color.clear);
            shadowMaterial.SetColor(OutlineColor, Color.clear);
            shadowMaterial.DisableKeyword("GLOW_ON");
            faceMaterial = new Material(material);
            faceMaterial.DisableKeyword(Underlay);
        }

        private void Restore(CanvasRenderer renderer, Material material)
        {
            if (!drawingLayers)
                return;
            renderer.materialCount = 1;
            renderer.SetMaterial(material, 0);
            renderer.SetMesh(label.mesh);
            drawingLayers = false;
        }

        public void Dispose()
        {
            Canvas.willRenderCanvases -= Draw;
            if (label)
                Restore(label.canvasRenderer, label.materialForRendering);
            Object.Destroy(layeredMesh);
            Object.Destroy(shadowMaterial);
            Object.Destroy(faceMaterial);
        }
    }
}
