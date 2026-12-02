using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Assets/Fonts altindaki TrueType dosyalarini piksel yazi tipi icin ayarlar:
    /// Rendering Mode = Hinted Raster, Character = Dynamic (ASCII disindaki glifler gerekirse calisma aninda uretilir),
    /// verisi yapiya dahil (WebGL'de dinamik uretim icin). Ayar .meta dosyasina yazilir ve depoya girer.
    /// </summary>
    public sealed class FontImportSettings : AssetPostprocessor
    {
        private void OnPreprocessAsset()
        {
            if (!assetPath.StartsWith("Assets/Fonts/") || !assetPath.EndsWith(".ttf")) return;
            var importer = assetImporter as TrueTypeFontImporter;
            if (importer == null) return;
            importer.fontRenderingMode = FontRenderingMode.HintedRaster;
            importer.fontTextureCase = FontTextureCase.Dynamic;
            importer.includeFontData = true;
            importer.characterSpacing = 0;
            importer.characterPadding = 1;
        }
    }
}
