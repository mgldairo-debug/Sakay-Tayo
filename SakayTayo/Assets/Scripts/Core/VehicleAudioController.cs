using UnityEngine;

namespace SakayTayo.Vehicle
{
    [RequireComponent(typeof(TricycleController), typeof(TricycleInput))]
    public class VehicleAudioController : MonoBehaviour
    {
        [Header("Audio Sources")]
        [Tooltip("Dedicated audio source for the continuous engine loop.")]
        [SerializeField] private AudioSource engineLoopSource;
        [Tooltip("Dedicated audio source for accelerating and decelerating sound clips.")]
        [SerializeField] private AudioSource actionAudioSource;

        [Header("Audio Clips")]
        [SerializeField] private AudioClip engineLoopClip;
        [SerializeField] private AudioClip acceleratingClip;
        [SerializeField] private AudioClip decelerateClip;

        [Header("Settings")]
        [Range(0f, 1f)][SerializeField] private float maxVolume = 1f;
        [Tooltip("How fast the engine pitch scales with vehicle speed.")]
        [SerializeField] private float minPitch = 0.8f;
        [SerializeField] private float maxPitch = 1.3f;

        private TricycleController controller;
        private TricycleInput input;

        private void Awake()
        {
            controller = GetComponent<TricycleController>();
            input = GetComponent<TricycleInput>();

            SetupAudioSource(engineLoopSource, true, engineLoopClip);
            SetupAudioSource(actionAudioSource, false, null);
        }

        private void SetupAudioSource(AudioSource source, bool loop, AudioClip clip)
        {
            if (source == null) return;
            source.loop = loop;
            source.clip = clip;
            source.spatialBlend = 0f; // Set to 0f if your game is strictly 2D UI/audio
            if (clip != null && loop && !source.isPlaying)
            {
                source.Play();
            }
        }

        private void Update()
        {
            if (controller == null || input == null) return;

            float speed01 = controller.Speed01;

            // 1. Engine loop: scales with speed, capped by maxVolume
            if (engineLoopSource != null)
            {
                engineLoopSource.pitch = Mathf.Lerp(minPitch, maxPitch, speed01);
                float minLoopVolume = Mathf.Min(0.4f, maxVolume); // keeps the lerp valid if maxVolume < 0.4
                engineLoopSource.volume = Mathf.Lerp(minLoopVolume, maxVolume, speed01);
            }

            // The accelerate/decelerate clips follow the same slider
            if (actionAudioSource != null)
            {
                actionAudioSource.volume = maxVolume;
            }

            // 2. Handle Accelerating vs Decelerating transient sounds
            bool isAccelerating = input.Throttle > 0.1f && speed01 < 0.95f;
            bool isBrakingOrCoasting = input.Throttle <= 0.1f && controller.ForwardSpeed > 1f;

            if (isAccelerating)
            {
                PlayActionClip(acceleratingClip);
            }
            else if (isBrakingOrCoasting && controller.IsBraking)
            {
                PlayActionClip(decelerateClip);
            }
            else
            {
                if (actionAudioSource != null && actionAudioSource.isPlaying && actionAudioSource.clip == acceleratingClip)
                {
                    actionAudioSource.Stop();
                }
            }
        }

        private void PlayActionClip(AudioClip clip)
        {
            if (actionAudioSource == null || clip == null) return;

            if (actionAudioSource.clip != clip || !actionAudioSource.isPlaying)
            {
                actionAudioSource.clip = clip;
                actionAudioSource.loop = (clip == acceleratingClip); // Loop acceleration, play once for deceleration cues
                actionAudioSource.Play();
            }
        }
    }
}