using UnityEngine;

public class DialogueTester : MonoBehaviour
{
    public StoryCharacter character;
    public int chapter = 1;
    public bool playPickupOnStart;

    void Start() { if (playPickupOnStart) Play(DialogueMoment.Pickup); }

    [ContextMenu("Play Pickup")] void PlayPickup() => Play(DialogueMoment.Pickup);
    [ContextMenu("Play Mid Ride")] void PlayMid() => Play(DialogueMoment.MidRide);
    [ContextMenu("Play Dropoff")] void PlayDropoff() => Play(DialogueMoment.Dropoff);

    void Play(DialogueMoment m) =>
        DialogueBox.Instance.Show(character, m, () => Debug.Log($"Dialogue finished ({m})"), chapter);
}