using UnityEngine;

namespace FishPond
{
    /// <summary>
    /// 배경 음악. Resources/FishPond/Music/&lt;이름&gt; (ogg·mp3·wav) 을 반복 재생합니다.
    /// 이름: Launcher, FishPond, SharkRescue, OceanCleanup, TurtleNest
    /// 다른 음악을 쓰려면 같은 이름의 파일로 바꿔 넣으면 됩니다.
    /// 음악 크기·켜기는 런처와 F1 패널이 함께 쓰는 값(PlayerPrefs)입니다.
    /// </summary>
    public class Music
    {
        const string VolumeKey = "FishPond.MusicVolume";
        const string EnabledKey = "FishPond.MusicEnabled";

        public static float Volume
        {
            get { return PlayerPrefs.GetFloat(VolumeKey, 0.55f); }
            set { PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value)); }
        }

        public static bool Enabled
        {
            get { return PlayerPrefs.GetInt(EnabledKey, 1) == 1; }
            set { PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0); }
        }

        readonly AudioSource src;
        float fade;

        /// <summary>곡이 없으면 조용히 아무것도 하지 않습니다.</summary>
        public Music(GameObject host, string key)
        {
            var clip = Resources.Load<AudioClip>("FishPond/Music/" + key);
            if (clip == null) { Debug.Log("[FishPond] 배경 음악이 없습니다: Resources/FishPond/Music/" + key); return; }
            src = host.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;
            src.priority = 0;
            src.Play();
        }

        /// <summary>매 프레임. level = 0~1 (결과 화면 등에서 살짝 줄일 때)</summary>
        public void Update(float dt, float level = 1f)
        {
            if (src == null) return;
            fade = Mathf.MoveTowards(fade, 1f, dt / 1.5f);   // 1.5초에 걸쳐 커짐
            float target = Enabled ? Volume * level * fade : 0f;
            src.volume = Mathf.MoveTowards(src.volume, target, dt * 1.2f);
        }
    }
}
