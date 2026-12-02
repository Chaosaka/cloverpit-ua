using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CloverPit.Ukrainian
{
    internal sealed class TextLayout
    {
        private MobileCaption mobile;
        private AtmHeader atm;

        public void Update()
        {
            MainMenuScript menu = MainMenuScript.instance;
            if (menu && menu.adMobileRect && menu.adMobileText &&
                menu.adMobileText.rectTransform.parent == menu.adMobileRect)
            {
                if (mobile == null || mobile.Menu != menu)
                {
                    if (mobile != null)
                        mobile.Restore();
                    mobile = new MobileCaption(menu);
                }
            }

            ATMScript terminal = ATMScript.instance;
            if (terminal && terminal.textRoundsLeft)
            {
                if (atm == null || atm.Label != terminal.textRoundsLeft)
                {
                    if (atm != null)
                        atm.Restore();
                    atm = new AtmHeader(terminal.textRoundsLeft);
                }
                atm.Update();
            }
        }

        public void Restore()
        {
            if (mobile != null)
                mobile.Restore();
            if (atm != null)
                atm.Restore();
            mobile = null;
            atm = null;
        }

        private sealed class MobileCaption
        {
            public readonly MainMenuScript Menu;
            private readonly TMP_Text label;
            private readonly RectTransform icon;
            private readonly Vector2 originalPosition;
            private readonly TextWrappingModes wrapping;

            public MobileCaption(MainMenuScript menu)
            {
                Menu = menu;
                label = menu.adMobileText;
                originalPosition = label.rectTransform.anchoredPosition;
                wrapping = label.textWrappingMode;
                label.textWrappingMode = TextWrappingModes.NoWrap;

                var image = menu.adMobileRect.GetComponentInChildren<RawImage>(true);
                icon = image ? image.rectTransform : null;
                if (icon)
                    Canvas.willRenderCanvases += Align;
            }

            private void Align()
            {
                if (!icon || !label || !label.isActiveAndEnabled)
                    return;

                if (label.havePropertiesChanged)
                    label.ForceMeshUpdate();

                TMP_TextInfo text = label.textInfo;
                float bottom = float.PositiveInfinity;
                float top = float.NegativeInfinity;
                for (int i = 0; i < text.characterCount; i++)
                {
                    TMP_CharacterInfo glyph = text.characterInfo[i];
                    if (!glyph.isVisible || glyph.elementType != TMP_TextElementType.Character)
                        continue;
                    bottom = Mathf.Min(bottom, glyph.bottomLeft.y);
                    top = Mathf.Max(top, glyph.topRight.y);
                }
                if (bottom > top)
                    return;

                RectTransform holder = Menu.adMobileRect;
                RectTransform caption = label.rectTransform;
                Vector3 textCenter = caption.TransformPoint(0f, (bottom + top) * .5f, 0f);
                Vector3 iconCenter = icon.TransformPoint(icon.rect.center);
                Canvas canvas = label.canvas;
                if (canvas)
                    canvas = canvas.rootCanvas;
                Camera camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? (canvas.worldCamera ? canvas.worldCamera : Camera.main) : null;
                float offset = VerticalOffset(holder, camera, textCenter, iconCenter);
                if (Mathf.Abs(offset) > .00001f)
                    caption.anchoredPosition += Vector2.up * offset;
            }

            private static float VerticalOffset(RectTransform holder, Camera camera, Vector3 textCenter, Vector3 iconCenter)
            {
                if (!camera)
                    return holder.InverseTransformVector(iconCenter - textCenter).y;

                Vector3 view = camera.WorldToViewportPoint(iconCenter);
                float near = camera.nearClipPlane;
                if (view.z <= near || camera.WorldToViewportPoint(textCenter).z <= near)
                    return 0f;

                var horizontal = new Plane(
                    camera.ViewportToWorldPoint(new Vector3(0f, view.y, near)),
                    camera.ViewportToWorldPoint(new Vector3(1f, view.y, near)),
                    camera.ViewportToWorldPoint(new Vector3(0f, view.y, near + 1f)));
                float direction = Vector3.Dot(horizontal.normal, holder.TransformVector(Vector3.up));
                return Mathf.Abs(direction) > .0001f ? -horizontal.GetDistanceToPoint(textCenter) / direction : 0f;
            }

            public void Restore()
            {
                Canvas.willRenderCanvases -= Align;
                if (!label)
                    return;
                label.textWrappingMode = wrapping;
                label.rectTransform.anchoredPosition = originalPosition;
            }
        }

        private sealed class AtmHeader
        {
            private const string Skull = "<sprite name=\"SkullSymbolOrange32\">";
            public readonly TMP_Text Label;
            private readonly float widthAdjustment;
            private readonly float fontSize;
            private readonly float maximumSize;
            private readonly bool autoSize;
            private readonly Vector4 margin;
            private string originalText;
            private string localizedText;

            public AtmHeader(TMP_Text label)
            {
                Label = label;
                widthAdjustment = label.characterWidthAdjustment;
                fontSize = label.fontSize;
                autoSize = label.enableAutoSizing;
                maximumSize = autoSize ? label.fontSizeMax : fontSize;
                margin = label.margin;
                label.characterWidthAdjustment = 0f;
                label.margin = margin + new Vector4(0.04f, 0f, 0.04f, 0f);
            }

            public void Update()
            {
                string text = Label.text;
                if (text == localizedText || String.IsNullOrEmpty(text) || !text.StartsWith(Skull + " ", StringComparison.Ordinal))
                    return;
                int start = Skull.Length + 1;
                int end = text.IndexOf(':', start);
                if (end < 0)
                    return;
                originalText = text;
                localizedText = "<size=88%>" + text.Substring(start, end - start + 1) + "</size>" + text.Substring(end + 1);
                Label.enableAutoSizing = false;
                Label.fontSize = maximumSize;
                float width = Label.rectTransform.rect.width;
                float preferredWidth = Label.GetPreferredValues(localizedText).x;
                if (width > 0f && preferredWidth > width)
                    Label.fontSize *= width / preferredWidth;
                Label.text = localizedText;
            }

            public void Restore()
            {
                if (!Label)
                    return;
                Label.characterWidthAdjustment = widthAdjustment;
                Label.margin = margin;
                Label.fontSize = fontSize;
                Label.enableAutoSizing = autoSize;
                if (localizedText != null && Label.text == localizedText)
                    Label.text = originalText;
            }
        }
    }
}
