using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// What drawing the parts needs, in a Resources folder so that builds include it: the panel to copy and the fonts
    /// bundled with the application (stream parts detailed design 5).
    /// </summary>
    internal sealed class PartAssets : ScriptableObject
    {
        public const string ResourcePath = "StreamParts/PartAssets";

        // Making one reads the font file, and a font drawn before has its characters ready; kept for the session.
        private static readonly Dictionary<Font, FontAsset> s_fonts = new Dictionary<Font, FontAsset>();

        [SerializeField]
        private PanelSettings _panel;

        [SerializeField]
        private Font _sans;

        [SerializeField]
        private Font _sansBold;

        [SerializeField]
        private Font _mono;

        public PanelSettings Panel => _panel;

        /// <summary>The font of a text. The monospace one has no Japanese, which comes from the other.</summary>
        public FontAsset FontFor(PartFont font, bool bold)
        {
            FontAsset sans = Asset(bold ? _sansBold : _sans);
            if (font != PartFont.Mono)
            {
                return sans;
            }

            FontAsset mono = Asset(_mono);
            if (mono.fallbackFontAssetTable == null || mono.fallbackFontAssetTable.Count == 0)
            {
                mono.fallbackFontAssetTable = new List<FontAsset> { sans };
            }

            return mono;
        }

        private static FontAsset Asset(Font font)
        {
            // A destroyed entry (null by Unity's rules) happens only across Play Mode sessions in the Editor.
            if (s_fonts.TryGetValue(font, out FontAsset cached) && cached != null)
            {
                return cached;
            }

            FontAsset created = FontAsset.CreateFontAsset(font);
            created.name = font.name + " (stream parts)";
            s_fonts[font] = created;
            return created;
        }
    }
}
