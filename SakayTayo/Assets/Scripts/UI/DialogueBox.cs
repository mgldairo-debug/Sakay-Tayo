using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DialogueBox : MonoBehaviour
{
    public static DialogueBox Instance { get; private set; }

    [SerializeField] GameObject root;
    [SerializeField] TMP_Text nameText, bodyText;
    [SerializeField] Image portrait;                  // optional
    [SerializeField] Button nextButton, tapArea;
    [SerializeField] float charsPerSecond = 40f;
    [SerializeField] bool pauseGame = true;

    struct Page { public string speaker; public Sprite portrait; public string text; }
    readonly List<Page> pages = new();
    int index;
    bool typing;
    Coroutine routine;
    Action onDone;
    float prevScale = 1f;

    public bool IsOpen => root != null && root.activeSelf;

    void Awake()
    {
        Instance = this;
        nextButton.onClick.AddListener(Next);
        tapArea.onClick.AddListener(OnTap);
        root.SetActive(false);
    }

    // Main entry point: plays the right conversation for a character
    public void Show(StoryCharacter character, DialogueMoment moment, Action finished = null, int chapter = -1)
    {
        if (chapter < 0) chapter = StoryProgress.Chapter;
        var convo = character != null ? character.Get(moment, chapter) : null;
        if (convo == null || convo.lines == null || convo.lines.Length == 0)
        {
            Debug.LogWarning($"No {moment} dialogue for {(character ? character.name : "null character")} at chapter {chapter}.");
            finished?.Invoke();
            return;
        }
        Show(character, convo.lines, finished);
    }

    public void Show(StoryCharacter character, DialogueLine[] lines, Action finished = null)
    {
        if (IsOpen) return;
        pages.Clear();
        foreach (var l in lines)
            pages.Add(new Page
            {
                speaker = string.IsNullOrEmpty(l.speakerOverride) ? (character ? character.displayName : "") : l.speakerOverride,
                portrait = character ? character.portrait : null,
                text = l.text
            });
        index = 0; onDone = finished;
        if (pauseGame) { prevScale = Time.timeScale; Time.timeScale = 0f; }
        root.SetActive(true);
        ShowPage();
    }

    void ShowPage()
    {
        var p = pages[index];
        if (nameText) nameText.text = p.speaker;
        if (portrait) { portrait.sprite = p.portrait; portrait.gameObject.SetActive(p.portrait != null); }
        bodyText.text = p.text;
        bodyText.maxVisibleCharacters = 0;
        nextButton.gameObject.SetActive(false);
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(Type());
    }

    IEnumerator Type()
    {
        typing = true;
        bodyText.ForceMeshUpdate();
        int total = bodyText.textInfo.characterCount;
        float t = 0f;
        while (bodyText.maxVisibleCharacters < total)
        {
            t += Time.unscaledDeltaTime * charsPerSecond;
            bodyText.maxVisibleCharacters = Mathf.Min(total, (int)t);
            yield return null;
        }
        FinishTyping();
    }

    void FinishTyping()
    {
        typing = false;
        bodyText.maxVisibleCharacters = int.MaxValue;
        nextButton.gameObject.SetActive(true);
    }

    void OnTap()
    {
        if (!typing) return;
        StopCoroutine(routine);
        FinishTyping();
    }

    void Next()
    {
        if (typing) return;
        index++;
        if (index < pages.Count) ShowPage(); else Close();
    }

    void Close()
    {
        root.SetActive(false);
        if (pauseGame) Time.timeScale = prevScale;
        var cb = onDone; onDone = null;
        cb?.Invoke();
    }
}