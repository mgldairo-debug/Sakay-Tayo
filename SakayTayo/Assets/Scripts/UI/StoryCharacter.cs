using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Sakay Tayo/Story Character", fileName = "SC_NewCharacter")]
public class StoryCharacter : ScriptableObject
{
    public string displayName = "Name";
    public Sprite portrait;                           // optional
    [Tooltip("[Story] Optional top-down sprite. Only used when the StoryRideDirector has to create this " +
             "character's NPC itself (no StoryPassenger for them is placed in the scene).")]
    public Sprite worldSprite;
    public List<Conversation> conversations = new();

    // Picks the best match: same moment, highest fromChapter that is <= the current chapter
    public Conversation Get(DialogueMoment moment, int chapter = 0)
    {
        Conversation best = null;
        foreach (var c in conversations)
        {
            if (c.moment != moment || c.fromChapter > chapter) continue;
            if (best == null || c.fromChapter >= best.fromChapter) best = c;
        }
        return best;
    }

    /// <summary>[Story] The conversation with this label (case and surrounding spaces ignored), or null.</summary>
    public Conversation GetByLabel(string label)
    {
        if (string.IsNullOrWhiteSpace(label) || conversations == null) return null;
        string wanted = label.Trim();
        foreach (var c in conversations)
            if (c != null && c.label != null && string.Equals(c.label.Trim(), wanted, System.StringComparison.OrdinalIgnoreCase))
                return c;
        return null;
    }

    /// <summary>
    /// [Story] The n-th (0-based) conversation for this moment whose From Chapter is exactly this
    /// chapter, in list order. Lets a character who rides twice in one chapter (Mang Berto in
    /// Ch.2 Day 1 and Day 3) say different lines without typing labels: list them in story order.
    /// </summary>
    public Conversation GetNthForChapter(DialogueMoment moment, int chapter, int n)
    {
        if (conversations == null || n < 0) return null;
        int seen = 0;
        foreach (var c in conversations)
        {
            if (c == null || c.moment != moment || c.fromChapter != chapter) continue;
            if (seen == n) return c;
            seen++;
        }
        return null;
    }
}
