using System;
using UnityEditor;

namespace FishPond.EditorTools
{
    /// <summary>
    /// 글꼴·음악 가져오기 설정.
    ///  · 주아체(Resources/FishPond/Fonts)에 없는 기호(· × ● 등)는 운영체제 글꼴로 대신 그리도록 대체 글꼴 지정
    ///  · 배경 음악(Resources/FishPond/Music)은 압축된 채로 메모리에 두고 백그라운드로 불러옴
    /// </summary>
    public class FishPondImport : AssetPostprocessor
    {
        const string FontPath = "Assets/FishPond/Resources/FishPond/Fonts/Jua-Regular.ttf";
        static readonly string[] FontNames = { "Jua", "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "Arial" };

        /// <summary>글꼴 가져오기 설정에 대체 글꼴이 없으면 한 번 넣고 다시 가져옴</summary>
        [InitializeOnLoadMethod]
        static void EnsureFontFallback()
        {
            EditorApplication.delayCall += () =>
            {
                var fi = AssetImporter.GetAtPath(FontPath) as TrueTypeFontImporter;
                if (fi == null || Array.IndexOf(fi.fontNames ?? new string[0], "Malgun Gothic") >= 0) return;
                fi.fontNames = FontNames;
                fi.SaveAndReimport();
            };
        }

        void OnPreprocessAsset()
        {
            if (!assetPath.Contains("/Resources/FishPond/Fonts/")) return;
            var fi = assetImporter as TrueTypeFontImporter;
            if (fi == null) return;
            fi.fontTextureCase = FontTextureCase.Dynamic;
            fi.includeFontData = true;
            fi.fontNames = FontNames;
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.Contains("/Resources/FishPond/Music/")) return;
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            s.loadType = UnityEngine.AudioClipLoadType.CompressedInMemory;
            s.compressionFormat = UnityEngine.AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            ai.defaultSampleSettings = s;
            ai.loadInBackground = false;
        }
    }
}
