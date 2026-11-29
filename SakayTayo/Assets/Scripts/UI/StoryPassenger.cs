using System;
using UnityEngine;

/// <summary>
/// [Story] A scripted story character standing idle at their usual spot, waiting for Del.
/// Place ONE per character in the scene (drag the StoryCharacter asset in). It stays hidden until
/// the StoryRideDirector gives it a ride for today, and hides again the moment the character boards.
///
/// It does not walk and does not need a collider or a Passenger component: the director finds it
/// by distance to the tricycle. Make the prefab from scratch (SpriteRenderer + this script, plus an
/// optional "HailIndicator" child), not from the random Passenger prefab.
/// </summary>
[DisallowMultipleComponent]
public class StoryPassenger : MonoBehaviour
{
    public StoryCharacter character;       // assigned in the scene, or by the director when it spawns one

    [Header("Look")]
    [Tooltip("Optional child shown above the head while waiting. If empty, a child named 'HailIndicator' or 'StoryIndicator' is used.")]
    [SerializeField] private Transform indicator;
    [SerializeField] private float indicatorBobHeight = 0.25f;
    [SerializeField] private float indicatorBobSpeed = 3f;
    [Tooltip("Extra rotation if the sprite does not face up. Up = 0, Left = 90, Down = 180, Right = 270.")]
    public float spriteFacingOffset;
    [Tooltip("Turn to face the tricycle when it comes close (4 directions, like the hail passengers).")]
    public bool faceTricycleWhenNear = true;
    [Min(0f)] public float faceRange = 25f;

    private Renderer[] renderers;
    private Collider2D[] colliders;
    private Vector3 indicatorBaseLocal;
    private bool cached;
    private bool claimed;
    private Transform tricycle;

    /// <summary>Where this NPC was placed in the scene: the character's usual waiting spot.</summary>
    public Vector3 HomePosition { get; private set; }
    public bool IsVisible { get; private set; } = true;
    public string DisplayName => character != null ? character.displayName : name;

    private void Awake()
    {
        Cache();
        // Nobody has given this character a ride yet (or this is Free Roam): stay out of sight.
        if (!claimed) SetVisible(false);
    }

    /// <summary>Called by the StoryRideDirector once, before it shows or hides this NPC.</summary>
    public void Claim(Transform tricycleTransform)
    {
        Cache();
        claimed = true;
        tricycle = tricycleTransform;
    }

    /// <summary>Stand at this position, visible and idle, waiting for the tricycle.</summary>
    public void ShowWaiting(Vector3 position)
    {
        Cache();
        transform.position = new Vector3(position.x, position.y, transform.position.z);
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        SetVisible(true);
    }

    public void Hide()
    {
        Cache();
        SetVisible(false);
    }

    /// <summary>Used when the director spawns this NPC for a character that has its own world sprite.</summary>
    public void ApplyWorldSprite(Sprite sprite)
    {
        if (sprite == null) return;
        SpriteRenderer body = GetComponent<SpriteRenderer>();
        if (body != null) body.sprite = sprite;
    }

    private void Update()
    {
        if (!IsVisible) return;

        if (faceTricycleWhenNear && tricycle != null)
        {
            Vector2 toTricycle = tricycle.position - transform.position;
            if (toTricycle.sqrMagnitude <= faceRange * faceRange) FaceDirection(toTricycle);
        }

        if (indicator != null && indicator.gameObject.activeSelf)
        {
            float bob = Mathf.Sin(Time.unscaledTime * indicatorBobSpeed) * indicatorBobHeight;
            indicator.localPosition = indicatorBaseLocal + new Vector3(0f, bob, 0f);
        }
    }

    private void LateUpdate()
    {
        // The body turns to face the tricycle; keep the indicator upright above the head.
        if (indicator != null && indicator.gameObject.activeSelf)
            indicator.rotation = Quaternion.identity;
    }

    /// <summary>Same 4-way facing as Passenger and RoamingNpc.</summary>
    private void FaceDirection(Vector2 direction)
    {
        if (direction.sqrMagnitude < 0.000001f) return;

        float angle;
        if (Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
            angle = direction.x > 0f ? -90f : 90f;   // right : left
        else
            angle = direction.y > 0f ? 0f : 180f;    // up : down

        transform.rotation = Quaternion.Euler(0f, 0f, angle + spriteFacingOffset);
    }

    private void Cache()
    {
        if (cached) return;
        cached = true;

        HomePosition = transform.position;
        if (indicator == null)
        {
            indicator = transform.Find("HailIndicator");
            if (indicator == null) indicator = transform.Find("StoryIndicator");
        }
        if (indicator != null) indicatorBaseLocal = indicator.localPosition;

        renderers = GetComponentsInChildren<Renderer>(true);
        colliders = GetComponentsInChildren<Collider2D>(true);
    }

    private void SetVisible(bool visible)
    {
        IsVisible = visible;
        if (renderers != null)
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = visible;
        if (colliders != null)
            for (int i = 0; i < colliders.Length; i++)
                if (colliders[i] != null) colliders[i].enabled = visible;
        if (indicator != null && indicator.gameObject.activeSelf != visible)
            indicator.gameObject.SetActive(visible);
    }

    // ---------------------------------------------------------------- Old helpers (kept so nothing breaks)

    public void OnPickedUp(Action afterDialogue = null) =>
        DialogueBox.Instance.Show(character, DialogueMoment.Pickup, afterDialogue);

    public void OnDroppedOff(Action afterDialogue = null) =>
        DialogueBox.Instance.Show(character, DialogueMoment.Dropoff, afterDialogue);
}
