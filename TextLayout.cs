using System;
using System.Reflection;
using TMPro;
using UnityEngine;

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
                mobile.Update();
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
            private static readonly FieldInfo BannerRestPosition = typeof(MainMenuScript).GetField(
                "adMobileStartPos", BindingFlags.Instance | BindingFlags.NonPublic);

            public readonly MainMenuScript Menu;
            private readonly TMP_Text label;
            private readonly RectTransform banner;
            private readonly Vector2 originalPosition;
            private readonly Vector2 restPosition;
            private readonly TextWrappingModes wrapping;

            public MobileCaption(MainMenuScript menu)
            {
                Menu = menu;
                label = menu.adMobileText;
                banner = menu.adMobileRect;
                originalPosition = label.rectTransform.anchoredPosition;
                restPosition = (Vector3)BannerRestPosition.GetValue(menu);
                if (restPosition == Vector2.zero)
                    restPosition = banner.anchoredPosition;
                wrapping = label.textWrappingMode;
                label.textWrappingMode = TextWrappingModes.NoWrap;
            }

            public void Update()
            {
                Vector3 bannerMotion = banner.parent.TransformVector(banner.anchoredPosition - restPosition);
                Vector2 offset = banner.InverseTransformVector(bannerMotion);
                Vector2 position = originalPosition - Vector2.up * 0.07f - offset;
                if (label.rectTransform.anchoredPosition != position)
                    label.rectTransform.anchoredPosition = position;
            }

            public void Restore()
            {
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
