using System.Collections.Generic;
using UnityEngine;

namespace Rostok.Runtime
{
    /// <summary>Музыка с плавной сменой треков и короткие звуки. Клипы лежат в Resources/Audio.</summary>
    public sealed class AudioService : MonoBehaviour
    {
        AudioSource _musicA, _musicB, _sfx, _loop;
        bool _aActive = true;
        float _musicVolume = 0.6f, _sfxVolume = 0.8f;
        string _currentMusic;
        readonly Dictionary<string, AudioClip> _cache = new Dictionary<string, AudioClip>();
        float _fade = 1f, _roomGain = 1f, _roomGainTarget = 1f;
        public void SetRoomCalm(bool calm) => _roomGainTarget = calm ? .72f : 1f;
        const float FadeSeconds = 1.2f;

        void Awake()
        {
            _musicA = Make("MusicA", true);
            _musicB = Make("MusicB", true);
            _sfx = Make("Sfx", false);
            _loop = Make("Loop", true);
        }

        AudioSource Make(string n, bool loop)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f;
            return s;
        }

        public void Apply(Rostok.Core.AudioSettings a)
        {
            _musicVolume = a.Music; _sfxVolume = a.Effects;
            _sfx.volume = _sfxVolume;
            UpdateMusicVolumes();
        }

        AudioClip Clip(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (!_cache.TryGetValue(path, out var c))
            {
                c = Resources.Load<AudioClip>("Audio/" + path);
                if (c == null) Debug.LogWarning($"[Rostok] Нет звука Resources/Audio/{path}");
                _cache[path] = c;
            }
            return c;
        }

        /// <summary>Сменить фоновую музыку (Music/имя без расширения).</summary>
        public void PlayMusic(string name)
        {
            if (_currentMusic == name) return;
            _currentMusic = name;
            var clip = Clip("Music/" + name);
            var next = _aActive ? _musicB : _musicA;
            next.clip = clip;
            next.volume = 0f;
            if (clip != null) next.Play();
            _aActive = !_aActive;
            _fade = 0f;
        }

        public void Play(string sfx, float volume = 1f, float pitch = 1f)
        {
            var c = Clip("SFX/" + sfx);
            if (c == null) return;
            _sfx.pitch = pitch;
            _sfx.PlayOneShot(c, volume * _sfxVolume);
        }

        /// <summary>Непрерывный звук (тяга робота). volume 0 — тишина.</summary>
        public void SetLoop(string sfx, float volume, float pitch = 1f)
        {
            if (volume <= 0.001f) { if (_loop.isPlaying) _loop.Stop(); return; }
            var c = Clip("SFX/" + sfx);
            if (c == null) return;
            if (_loop.clip != c) { _loop.clip = c; }
            if (!_loop.isPlaying) _loop.Play();
            _loop.volume = volume * _sfxVolume;
            _loop.pitch = pitch;
        }

        void Update()
        {
            if (_fade < 1f)
            {
                _fade = Mathf.Min(1f, _fade + Time.unscaledDeltaTime / FadeSeconds);
                if (_fade >= 1f) (_aActive ? _musicB : _musicA).Stop();
            }
            _roomGain = Mathf.MoveTowards(_roomGain, _roomGainTarget, Time.unscaledDeltaTime * .4f);
            UpdateMusicVolumes();
        }

        void UpdateMusicVolumes()
        {
            var cur = _aActive ? _musicA : _musicB;
            var old = _aActive ? _musicB : _musicA;
            cur.volume = _musicVolume * _roomGain * _fade;
            old.volume = _musicVolume * _roomGain * (1f - _fade);
        }
    }
}
