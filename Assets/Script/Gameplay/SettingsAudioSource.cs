using UnityEngine;

namespace MathRun.Gameplay
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class SettingsAudioSource : MonoBehaviour
    {
        public enum Channel { Music, Effects }
        [SerializeField] private Channel channel;
        private AudioSource _source;
        private void Awake() { _source = GetComponent<AudioSource>(); }
        private void OnEnable() { GameSettings.Changed += Apply; Apply(); }
        private void OnDisable() { GameSettings.Changed -= Apply; }
        private void Apply()
        {
            _source.volume = channel == Channel.Music ? GameSettings.MusicVolume : GameSettings.EffectsVolume;
            _source.mute = channel == Channel.Music && GameSettings.MusicMuted;
        }
    }
}
