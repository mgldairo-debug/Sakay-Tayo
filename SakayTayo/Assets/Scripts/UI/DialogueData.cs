using System;
using UnityEngine;

public enum DialogueMoment { Pickup, MidRide, Dropoff, Other }

[Serializable]
public class DialogueLine
{
    [Tooltip("Leave empty to use the character's name. Type e.g. 'Del' for the driver's replies.")]
    public string speakerOverride;
    [TextArea(2, 4)] public string text;
}

[Serializable]
public class Conversation
{
    public string label;                              // your own note, e.g. "Ch.2 pickup"
    public DialogueMoment moment = DialogueMoment.Pickup;
    [Tooltip("0 = any chapter. Otherwise used from this chapter onward.")]
    public int fromChapter = 0;
    public DialogueLine[] lines;
}

// Set this from your chapter system, e.g. StoryProgress.Chapter = 3;
public static class StoryProgress { public static int Chapter = 1; }