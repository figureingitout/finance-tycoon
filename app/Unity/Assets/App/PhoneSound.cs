using System.Collections.Generic;
using Tycoon.Screens;
using UnityEngine;

namespace Tycoon.App
{
    /// <summary>
    /// Plays what the screens ask for. As with most games on the iPhone, the silent switch turns all of it off, and music
    /// from another app goes on underneath.
    /// </summary>
    internal sealed class PhoneSound
    {
        private const float SecondsToFade = 1.2f, SecondsToEnd = 0.6f, SecondsToHush = 0.15f, PianoAfterBell = 1.9f, CityLoudness = 0.55f;
        private readonly AudioSource _once, _music, _table, _day, _night;
        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private Ambience _around;
        private bool _ends, _hushes;

        public PhoneSound(GameObject owner)
        {
            if (Object.FindFirstObjectByType<AudioListener>() == null) owner.AddComponent<AudioListener>();
            _once = NewSource(owner);
            _music = NewSource(owner);
            _table = NewSource(owner);
            _day = NewSource(owner);
            _night = NewSource(owner);
            _day.loop = _night.loop = true;
            _day.volume = _night.volume = 0;
            Clip("order"); // It has to follow the tap at once.
        }

        private static AudioSource NewSource(GameObject owner)
        {
            var source = owner.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            return source;
        }

        /// <summary>Call with every new frame of the app.</summary>
        public void Show(AppFrame frame, bool isOn)
        {
            _around = isOn ? frame.Around : Ambience.None;
            if (frame.Moment == null || !isOn) _ends = true;
            if (!isOn || frame.Cue == Cue.None) return;
            switch (frame.Cue)
            {
                case Cue.OpeningBell: Play("opening"); break;
                case Cue.ClosingBell: Play("closing"); break;
                case Cue.Order: Play("order"); break;
                case Cue.Deed: Play("deed"); break;
                case Cue.PriceAlert: Play("alert"); break;
                case Cue.Moment: Music(0); break;
                case Cue.MomentWithBell:
                    Play("opening");
                    Music(PianoAfterBell);
                    break;
            }
        }

        /// <summary>A sound of a casino table. Only one wheel or set of reels can be heard at a time.</summary>
        public void Table(Cue cue, bool isOn)
        {
            if (!isOn) cue = Cue.Hush;
            switch (cue)
            {
                case Cue.Hush: _hushes = true; break;
                case Cue.Card: Play("card"); break;
                case Cue.ReelStop: Play("reel_stop"); break;
                case Cue.Winnings: Play("winnings"); break;
                case Cue.Wheel: Roll("wheel"); break;
                case Cue.Reels: Roll("reels"); break;
            }
        }

        private void Roll(string name)
        {
            _hushes = false;
            _table.clip = Clip(name);
            _table.volume = 1;
            _table.Play();
        }

        /// <summary>Call every frame. Nothing starts or stops with a jump.</summary>
        public void Update()
        {
            float seconds = Mathf.Min(0.1f, Time.unscaledDeltaTime);
            Fade(_day, "city_day", _around == Ambience.CityDay, seconds);
            Fade(_night, "city_night", _around == Ambience.CityNight, seconds);
            if (_hushes && _table.isPlaying)
            {
                _table.volume -= seconds / SecondsToHush;
                if (_table.volume <= 0) _table.Stop();
            }
            if (!_ends || !_music.isPlaying) return;
            _music.volume -= seconds / SecondsToEnd;
            if (_music.volume <= 0) _music.Stop();
        }

        private void Fade(AudioSource source, string name, bool isHeard, float seconds)
        {
            if (!isHeard && !source.isPlaying) return;
            if (!source.isPlaying)
            {
                source.clip = Clip(name);
                source.Play();
            }
            source.volume = Mathf.MoveTowards(source.volume, isHeard ? CityLoudness : 0, CityLoudness * seconds / SecondsToFade);
            if (!isHeard && source.volume <= 0) source.Pause();
        }

        private void Music(float after)
        {
            _ends = false;
            _music.Stop();
            _music.clip = Clip("moment");
            _music.volume = 1;
            _music.PlayDelayed(after);
        }

        private void Play(string name) => _once.PlayOneShot(Clip(name));

        private AudioClip Clip(string name)
        {
            if (!_clips.TryGetValue(name, out AudioClip clip)) _clips[name] = clip = Resources.Load<AudioClip>("Sound/" + name);
            return clip;
        }
    }
}
