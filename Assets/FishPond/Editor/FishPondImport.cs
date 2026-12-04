using System;
using UnityEditor;

namespace FishPond.EditorTools
{
    /// <summary>
    /// 글꼴·음악 가져오기 설정.
    ///  · 주아체(Resources/FishPond/Fonts)는 글꼴 이름 목록을 "Jua" 하나만 둠.
    ///    목록에 맑은 고딕 같은 설치된 글꼴을 넣으면 Unity가 그 글꼴로 모든 글자를 그려 버립니다.
    ///    주아체에 없는 기호(· × ●)는 코드에서 비슷한 글자로 바꿔 씁니다 (Art.SafeText).
    ///  · 배경 음악(Resources/FishPond/Music)은 압축된 채로 메모리에 두고 백그라운드로 불러옴
    /// </summary>
    public class FishPondImport : AssetPostprocessor
    {
        const string FontPath = "Assets/FishPond/Resources/FishPond/Fonts/Jua-Regular.ttf";
        static readonly string[] FontNames = { "Jua" };

        /// <summary>예전에 넣었던 대체 글꼴 목록이 남아 있으면 "Jua" 하나로 되돌리고 다시 가져옴</summary>
        [InitializeOnLoadMethod]
        static void EnsureFontFallback()
        {
            EditorApplication.delayCall += () =>
            {
                var fi = AssetImporter.GetAtPath(FontPath) as TrueTypeFontImporter;
                if (fi == null) return;
                var cur = fi.fontNames ?? new string[0];
                if (cur.Length == 1 && cur[0] == "Jua") return;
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
