using System;
using UnityEngine;

namespace DuskPatrol
{
    /// <summary>
    /// Fully procedural audio: no WAV assets required. Generates engine drone, missile launch,
    /// explosions, lock tones, warnings and UI clicks at startup, then plays them through a small pool.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        public static AudioDirector Instance { get; private set; }

        [SerializeField] private FlightController flight;
        [SerializeField] private AudioSource music;

        private AudioSource engine;
        private AudioSource lockSource;
        private readonly AudioSource[] pool = new AudioSource[8];
        private AudioClip launchClip;
        private AudioClip explosionClip;
        private AudioClip explosionFarClip;
        private AudioClip lockClip;
        private AudioClip lockConfirmClip;
        private AudioClip warningClip;
        private AudioClip hitClip;
        private AudioClip clickClip;
        private AudioClip victoryClip;
        private AudioClip defeatClip;
        private AudioClip engineClip;
        private AudioClip introClip;
        private float musicFade;
        private int poolCursor;
        private float nextLockBeep;
        private float baseMusicVolume = 0.22f;

        public float SfxVolume { get; set; } = 0.9f;
        public float MusicVolume
        {
            get { return music != null ? baseMusicVolume : 0.0f; }
            set
            {
                baseMusicVolume = value;
                if (music != null)
                    music.volume = value;
            }
        }

        public bool MusicMuted { get; set; }

        private void Awake()
        {
            Instance = this;
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
            if (music == null)
                music = GetComponent<AudioSource>();
            BuildClips();
            engine = CreateSource("Engine", true);
            engine.clip = engineClip;
            engine.loop = true;
            engine.volume = 0.0f;
            engine.spatialBlend = 0.0f;
            engine.Play();
            lockSource = CreateSource("Lock Tone", false);
            for (int i = 0; i < pool.Length; i++)
                pool[i] = CreateSource("Sfx " + i, false);
            if (music != null)
            {
                music.volume = baseMusicVolume;
                music.loop = true;
                music.spatialBlend = 0.0f;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private AudioSource CreateSource(string name, bool loop)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.SetParent(transform, false);
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0.0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 40.0f;
            source.maxDistance = 2400.0f;
            source.dopplerLevel = 0.2f;
            return source;
        }

        private void Update()
        {
            if (flight == null)
                return;
            bool paused = Time.timeScale <= 0.0f;
            if (paused)
            {
                if (engine != null && engine.volume > 0.001f)
                    engine.volume = Mathf.Lerp(engine.volume, 0.0f, Time.unscaledDeltaTime * 8.0f);
                return;
            }
            float speed01 = flight.Model.Speed01;
            float boost = flight.Model.BoostLevel;
            musicFade = Mathf.Min(1.0f, musicFade + Time.unscaledDeltaTime / 3.0f);
            float target = Mathf.Lerp(0.10f, 0.34f, speed01) + boost * 0.16f;
            engine.volume = Mathf.Lerp(engine.volume, target * SfxVolume, Time.deltaTime * 3.0f);
            engine.pitch = Mathf.Lerp(0.72f, 1.35f, speed01) + boost * 0.12f;
            if (music != null)
            {
                float duck = Mathf.Lerp(1.0f, 0.55f, boost);
                music.volume = baseMusicVolume * duck * musicFade * (MusicMuted ? 0.0f : 1.0f);
            }
        }

        /// <summary>Rising power-up sweep + systems-online chime used by the intro sequence.</summary>
        public void PlayIntro()
        {
            PlayAt(introClip, 1.0f, 0.0f);
        }

        public void PlayLaunch()
        {
            PlayAt(launchClip, 1.0f, 0.55f, unlock: true);
            if (flight != null)
                flight.Haptic(UnityEngine.XR.XRNode.RightHand, 0.3f, 0.08f);
        }

        public void PlayExplosion(Vector3 virtualPosition, float size = 1.0f)
        {
            if (flight == null)
            {
                PlayAt(explosionClip, 0.9f, 0.5f);
                return;
            }
            Vector3 relative = virtualPosition - flight.Model.Position;
            float distance = relative.magnitude;
            AudioSource source = NextSource();
            if (source == null)
                return;
            source.transform.position = relative;
            source.spatialBlend = 0.85f;
            source.clip = distance > 900.0f ? explosionFarClip : explosionClip;
            source.volume = Mathf.Clamp01(1.0f - distance / 2600.0f) * 1.25f * SfxVolume;
            source.pitch = UnityEngine.Random.Range(0.86f, 1.12f);
            source.Play();
        }

        public void PlayHit()
        {
            PlayAt(hitClip, 0.8f, 0.3f);
        }

        public void PlayWarning()
        {
            PlayAt(warningClip, 0.5f, 0.2f);
        }

        public void PlayClick()
        {
            PlayAt(clickClip, 0.5f, 0.05f);
        }

        public void PlayLockProgress()
        {
            if (Time.unscaledTime < nextLockBeep)
                return;
            nextLockBeep = Time.unscaledTime + 0.18f;
            PlayAt(lockClip, 0.45f, 0.1f);
        }

        public void PlayLockConfirm()
        {
            PlayAt(lockConfirmClip, 0.7f, 0.25f);
        }

        public void PlayVictory()
        {
            PlayAt(victoryClip, 0.9f, 1.0f);
        }

        public void PlayDefeat()
        {
            PlayAt(defeatClip, 0.9f, 1.0f);
        }

        private void PlayAt(AudioClip clip, float volume, float spatialBlend, bool unlock = false)
        {
            if (clip == null)
                return;
            AudioSource source = NextSource();
            if (source == null)
                return;
            source.transform.position = Vector3.zero;
            source.spatialBlend = spatialBlend;
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume * SfxVolume);
            source.pitch = 1.0f;
            source.Play();
        }

        private AudioSource NextSource()
        {
            for (int i = 0; i < pool.Length; i++)
            {
                int index = (poolCursor + i) % pool.Length;
                if (!pool[index].isPlaying)
                {
                    poolCursor = (index + 1) % pool.Length;
                    return pool[index];
                }
            }
            return null;
        }

        private void BuildClips()
        {
            launchClip = Synth("Missile Launch", 0.55f, (t, sampleRate) =>
            {
                float noise = (float)Rng.NextDouble() * 2.0f - 1.0f;
                float env = Mathf.Exp(-t * 6.0f) * Mathf.Clamp01(t * 25.0f);
                float sweep = Mathf.Sin(2.0f * Mathf.PI * (180.0f * t + 900.0f * t * t) * t);
                return (noise * 0.55f + sweep * 0.35f) * env;
            });

            explosionClip = Synth("Explosion", 1.35f, (t, sampleRate) =>
            {
                float noise = (float)Rng.NextDouble() * 2.0f - 1.0f;
                float thump = Mathf.Sin(2.0f * Mathf.PI * (70.0f - 45.0f * t) * t);
                float env = Mathf.Exp(-t * 3.4f);
                float crackle = Mathf.Exp(-t * 12.0f) * ((float)Rng.NextDouble() * 2.0f - 1.0f);
                return (noise * 0.55f * env + thump * 0.45f * env + crackle * 0.3f);
            });

            explosionFarClip = Synth("Explosion Far", 1.6f, (t, sampleRate) =>
            {
                float noise = (float)Rng.NextDouble() * 2.0f - 1.0f;
                float env = Mathf.Exp(-t * 2.2f);
                float thump = Mathf.Sin(2.0f * Mathf.PI * (52.0f - 30.0f * t) * t);
                return (noise * 0.25f * env + thump * 0.5f * env) * 0.85f;
            });

            lockClip = Synth("Lock Beep", 0.09f, (t, sampleRate) =>
            {
                float env = Mathf.Clamp01(t * 400.0f) * Mathf.Clamp01((0.09f - t) / 0.03f);
                return Mathf.Sin(2.0f * Mathf.PI * 1380.0f * t) * env * 0.5f;
            });

            lockConfirmClip = Synth("Lock Confirm", 0.28f, (t, sampleRate) =>
            {
                float f = t < 0.12f ? 1040.0f : 1560.0f;
                float env = Mathf.Clamp01(t * 300.0f) * Mathf.Clamp01((0.28f - t) / 0.08f);
                return Mathf.Sin(2.0f * Mathf.PI * f * t) * env * 0.55f;
            });

            warningClip = Synth("Warning", 0.16f, (t, sampleRate) =>
            {
                float env = Mathf.Clamp01(t * 200.0f) * Mathf.Clamp01((0.16f - t) / 0.05f);
                return Mathf.Sign(Mathf.Sin(2.0f * Mathf.PI * 760.0f * t)) * env * 0.32f;
            });

            hitClip = Synth("Hull Hit", 0.3f, (t, sampleRate) =>
            {
                float noise = (float)Rng.NextDouble() * 2.0f - 1.0f;
                float env = Mathf.Exp(-t * 9.0f);
                float metal = Mathf.Sin(2.0f * Mathf.PI * 320.0f * t) * Mathf.Exp(-t * 16.0f);
                return noise * env * 0.6f + metal * 0.4f;
            });

            clickClip = Synth("Ui Click", 0.05f, (t, sampleRate) =>
            {
                float env = Mathf.Clamp01((0.05f - t) / 0.05f);
                return Mathf.Sin(2.0f * Mathf.PI * 2200.0f * t) * env * 0.5f;
            });

            victoryClip = Synth("Victory", 1.5f, (t, sampleRate) =>
            {
                float[] notes = { 392.0f, 523.25f, 659.25f, 783.99f };
                int index = Mathf.Min(notes.Length - 1, Mathf.FloorToInt(t / 0.28f));
                float local = t - index * 0.28f;
                float env = Mathf.Exp(-local * 2.6f) * Mathf.Clamp01(local * 60.0f);
                float tone = Mathf.Sin(2.0f * Mathf.PI * notes[index] * t) + 0.3f * Mathf.Sin(2.0f * Mathf.PI * notes[index] * 2.0f * t);
                return tone * env * 0.28f;
            });

            defeatClip = Synth("Defeat", 1.8f, (t, sampleRate) =>
            {
                float f = Mathf.Lerp(330.0f, 110.0f, Mathf.Clamp01(t / 1.5f));
                float env = Mathf.Exp(-t * 1.4f);
                return Mathf.Sin(2.0f * Mathf.PI * f * t) * env * 0.35f;
            });

            engineClip = Synth("Engine Loop", 2.0f, (t, sampleRate) =>
            {
                float low = Mathf.Sin(2.0f * Mathf.PI * 48.0f * t) * 0.5f;
                float mid = Mathf.Sin(2.0f * Mathf.PI * 96.0f * t + 0.4f) * 0.22f;
                float high = Mathf.Sin(2.0f * Mathf.PI * 192.0f * t + 1.1f) * 0.08f;
                float noise = (float)Rng.NextDouble() * 2.0f - 1.0f;
                float flutter = 0.9f + 0.1f * Mathf.Sin(2.0f * Mathf.PI * 7.0f * t);
                return (low + mid + high + noise * 0.12f) * flutter * 0.55f;
            }, loop: true);

            introClip = Synth("Systems Online", 1.9f, (t, sampleRate) =>
            {
                // Rising turbine sweep.
                float sweepFreq = Mathf.Lerp(90.0f, 520.0f, Mathf.Clamp01(t / 1.3f));
                float sweep = Mathf.Sin(2.0f * Mathf.PI * sweepFreq * t) * Mathf.Exp(-t * 1.1f) * 0.35f;
                float air = (float)Rng.NextDouble() * 2.0f - 1.0f;
                air *= Mathf.Exp(-t * 2.0f) * 0.12f;
                // Two-tone "systems online" chime at the end of the sweep.
                float chime = 0.0f;
                if (t > 1.05f)
                {
                    float local = t - 1.05f;
                    float f = local < 0.22f ? 880.0f : 1320.0f;
                    chime = Mathf.Sin(2.0f * Mathf.PI * f * local) * Mathf.Exp(-local * 3.0f) * 0.4f;
                }
                return sweep + air + chime;
            });
        }

        private System.Random Rng = new System.Random(20261219);

        private AudioClip Synth(string name, float seconds, Func<float, int, float> generator, bool loop = false)
        {
            const int sampleRate = 22050;
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(seconds * sampleRate));
            var data = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float value = generator(t, sampleRate);
                data[i] = Mathf.Clamp(value, -1.0f, 1.0f);
            }
            var clip = AudioClip.Create(name, sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
