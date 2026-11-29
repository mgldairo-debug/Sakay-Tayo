using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using SakayTayo.Save;

namespace SakayTayo.UI
{
    /// <summary>
    /// In-game ADMIN panel for the Talaan database (SOFTENG / IAS demo).
    ///
    /// The game never touches the database directly. Every time it saves, `python sakay_db.py serve`
    /// (running on the same computer) verifies the save's HMAC-SHA256 signature and imports it into
    /// SQLite. This panel talks to that tool over http://127.0.0.1 only:
    ///   - admin login (salted PBKDF2 hash check, lockout after 5 failed tries, role admin/viewer)
    ///   - the database reports (progress, upgrades, stat bonuses, purchases, tamper check, history,
    ///     audit log [admins only], story rides)
    ///   - "Game vs Database": the live game values next to the latest imported snapshot, field by field
    ///   - "Save & sync now": saves the game; the tool imports it within a second
    ///
    /// Open with the small "DB" button at the top or F3. The game pauses while the panel is open.
    /// Put ONE on any always-active object (e.g. the GameMode object).
    /// </summary>
    [DisallowMultipleComponent]
    public class TalaanAdminPanel : MonoBehaviour
    {
        [SerializeField] private string serverUrl = "http://127.0.0.1:8765";
        [SerializeField] private string defaultUsername = "admin";
        [Tooltip("Small 'DB' button next to the DEV button. F3 always works on a keyboard.")]
        [SerializeField] private bool showOpenButton = true;
        [Tooltip("Horizontal offset of the DB button from the screen centre (the DEV button sits at the centre).")]
        [SerializeField] private float buttonOffsetX = 64f;
        [Range(0.6f, 2.5f)] [SerializeField] private float size = 1f;
        [Range(0.1f, 1f)] [SerializeField] private float buttonOpacity = 0.45f;

        // ------------------------------------------------------------------ JSON shapes (JsonUtility)
        [Serializable] private class StatusDto { public bool online; public string watching; public string lastEvent; public string lastEventTime; public string lastStatus; public int snapshots; }
        [Serializable] private class LoginBody { public string username; public string password; }
        [Serializable] private class LoginDto { public string token; public string role; public int expiresInSeconds; public string error; }
        [Serializable] private class ErrorDto { public string error; }
        [Serializable] private class RowDto { public string[] cells; }
        [Serializable] private class ReportDto { public string title; public string[] columns; public RowDto[] rows; public string error; }
        [Serializable] private class LatestDto { public bool found; public int snapshotId; public string savedAtUtc; public int money; public int chapterIndex; public int dayIndex; public int earnedToday; public int passengersToday; public int pangako; public int upgrades; public int storyRides; }

        private static readonly string[] ReportNames = { "Progress", "Upgrades", "Stat bonus", "Purchases", "Tamper chk", "History", "Audit log", "Story rides" };
        private const int CompareView = 0; // view 0 = Game vs Database, 1..8 = reports

        private bool open;
        private float previousTimeScale = 1f;
        private string username;
        private string password = "";
        private string token = "";
        private string role = "";
        private string loginMessage = "";
        private int view = CompareView;
        private ReportDto report;
        private LatestDto latest;
        private string viewMessage = "";
        private StatusDto status;
        private string serverProblem = "";
        private bool busy;
        private Vector2 scroll;
        private Coroutine statusLoop;
        private GameSaveController saveController;
        private GUIStyle wrap;
        private GUIStyle cell;
        private GUIStyle header;

        private void Awake()
        {
            username = defaultUsername;
        }

        private void Start()
        {
            saveController = FindFirstObjectByType<GameSaveController>();
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f3Key.wasPressedThisFrame) SetOpen(!open);
#else
            if (Input.GetKeyDown(KeyCode.F3)) SetOpen(!open);
#endif
        }

        private void OnDisable()
        {
            if (open) SetOpen(false);
        }

        private void SetOpen(bool value)
        {
            if (open == value) return;
            open = value;
            if (open)
            {
                // Pause: typing the password must not drive the tricycle, and E must not pick anyone up.
                previousTimeScale = Time.timeScale;
                Time.timeScale = 0f;
                statusLoop = StartCoroutine(StatusLoop());
                if (!string.IsNullOrEmpty(token)) Refresh();
            }
            else
            {
                Time.timeScale = previousTimeScale;
                if (statusLoop != null) StopCoroutine(statusLoop);
                statusLoop = null;
            }
        }

        // ------------------------------------------------------------------ Drawing

        private void OnGUI()
        {
            float scale = Mathf.Max(0.5f, Screen.height / 720f) * size;
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            EnsureStyles();

            Rect safe = UiShow.SafeAreaGui(scale);
            if (showOpenButton)
            {
                Color old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, open ? 1f : buttonOpacity);
                if (GUI.Button(new Rect(safe.center.x + buttonOffsetX - 26f, safe.y + 6f, 52f, 24f), open ? "DB x" : "DB"))
                    SetOpen(!open);
                GUI.color = old;
            }

            if (open) DrawPanel(safe);
            GUI.matrix = previous;
        }

        private void EnsureStyles()
        {
            if (wrap != null) return;
            wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            cell = new GUIStyle(GUI.skin.label) { wordWrap = false, clipping = TextClipping.Clip };
            header = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, clipping = TextClipping.Clip };
        }

        private void DrawPanel(Rect safe)
        {
            float width = Mathf.Min(760f, safe.width - 20f);
            float height = Mathf.Min(560f, safe.height - 50f);
            Rect box = new Rect(safe.center.x - width * 0.5f, safe.y + 38f, width, height);
            GUI.Box(box, "Talaan Admin: database (game paused)");

            float x = box.x + 12f, w = width - 24f, y = box.y + 24f;
            GUI.Label(new Rect(x, y, w, 40f), ServerLine(), wrap);
            y += 40f;

            if (string.IsNullOrEmpty(token)) DrawLogin(x, y, w);
            else DrawLoggedIn(x, y, w, box.yMax - y - 10f);
        }

        private string ServerLine()
        {
            if (!string.IsNullOrEmpty(serverProblem)) return serverProblem;
            if (status == null) return "Connecting to the database tool...";
            string file = string.IsNullOrEmpty(status.watching) ? "(no save file yet)" : System.IO.Path.GetFileName(status.watching);
            string line = $"Live sync ON, watching {file}, {status.snapshots} snapshots. Last: [{status.lastEventTime}] {status.lastEvent}";
            if (saveController != null && !string.IsNullOrEmpty(status.watching) &&
                !SamePath(status.watching, saveController.SaveLocation))
                line = "WARNING: the tool watches a different file than this game writes. Restart it with:  " +
                       $"python sakay_db.py serve --save \"{saveController.SaveLocation}\"";
            return line;
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(System.IO.Path.GetFullPath(a).TrimEnd('/', '\\'),
                                 System.IO.Path.GetFullPath(b).TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase);
        }

        private void DrawLogin(float x, float y, float w)
        {
            GUI.Label(new Rect(x, y, 90f, 24f), "Username");
            username = GUI.TextField(new Rect(x + 95f, y, 220f, 24f), username ?? "", 32);
            y += 30f;
            GUI.Label(new Rect(x, y, 90f, 24f), "Password");
            password = GUI.PasswordField(new Rect(x + 95f, y, 220f, 24f), password ?? "", '*', 64);
            y += 34f;

            GUI.enabled = !busy;
            if (GUI.Button(new Rect(x + 95f, y, 110f, 28f), busy ? "..." : "Log in")) StartCoroutine(Login());
            if (GUI.Button(new Rect(x + 215f, y, 100f, 28f), "Close")) SetOpen(false);
            GUI.enabled = true;
            y += 38f;

            if (!string.IsNullOrEmpty(loginMessage)) GUI.Label(new Rect(x, y, w, 44f), loginMessage, wrap);
            y += 48f;
            GUI.Label(new Rect(x, y, w, 60f),
                "Only a salted PBKDF2 hash of each password is stored. 5 wrong passwords lock the account for 5 minutes. " +
                "Viewers can read the reports; only admins see the audit log. Every login is in the audit log.", wrap);
        }

        private void DrawLoggedIn(float x, float y, float w, float available)
        {
            GUI.Label(new Rect(x, y, w - 280f, 24f), $"Logged in as {username} ({role})");
            GUI.enabled = !busy;
            if (GUI.Button(new Rect(x + w - 270f, y, 150f, 24f), "Save & sync now")) StartCoroutine(SaveAndSync());
            GUI.enabled = true;
            if (GUI.Button(new Rect(x + w - 112f, y, 112f, 24f), "Log out")) StartCoroutine(Logout());
            y += 30f;

            // View buttons: Game vs Database, then the eight reports.
            int perRow = 5;
            float bw = (w - (perRow - 1) * 4f) / perRow;
            for (int i = 0; i <= ReportNames.Length; i++)
            {
                int row = i / perRow, col = i % perRow;
                string label = i == CompareView ? "Game vs DB" : ReportNames[i - 1];
                Rect r = new Rect(x + col * (bw + 4f), y + row * 28f, bw, 24f);
                bool selected = view == i;
                Color old = GUI.color;
                if (selected) GUI.color = new Color(0.6f, 1f, 0.6f, 1f);
                if (GUI.Button(r, label) && !busy)
                {
                    view = i;
                    Refresh();
                }
                GUI.color = old;
            }
            y += 60f;

            Rect content = new Rect(x, y, w, available - 90f);
            if (!string.IsNullOrEmpty(viewMessage))
            {
                GUI.Label(new Rect(content.x, content.y, content.width, 44f), viewMessage, wrap);
                content.y += 46f;
                content.height -= 46f;
            }

            if (view == CompareView) DrawComparison(content);
            else DrawReport(content);
        }

        private void DrawComparison(Rect area)
        {
            if (saveController == null)
            {
                GUI.Label(area, "No GameSaveController in this scene.", wrap);
                return;
            }

            PlayerSaveData game = saveController.Capture();
            var rows = new List<string[]>
            {
                Row("Money (pesos)", game.money, latest?.money),
                Row("Chapter", game.chapterIndex + 1, latest != null ? latest.chapterIndex + 1 : (int?)null),
                Row("Day", game.dayIndex + 1, latest != null ? latest.dayIndex + 1 : (int?)null),
                Row("Earned today", game.earnedToday, latest?.earnedToday),
                Row("Passengers today", game.passengersToday, latest?.passengersToday),
                Row("Pangako", game.pangako, latest?.pangako),
                Row("Upgrades owned", game.vehicle != null && game.vehicle.ownedUpgradeIds != null ? game.vehicle.ownedUpgradeIds.Count : 0, latest?.upgrades),
                Row("Story rides done", game.storyRidesDoneToday != null ? game.storyRidesDoneToday.Count : 0, latest?.storyRides),
            };

            string snapshot = latest == null || !latest.found ? "no snapshot yet" : $"snapshot {latest.snapshotId}, saved {latest.savedAtUtc}";
            GUI.Label(new Rect(area.x, area.y, area.width, 22f), "Database side = " + snapshot, wrap);
            DrawTable(new Rect(area.x, area.y + 24f, area.width, area.height - 70f),
                new[] { "Field", "In the game now", "In the database", "Check" }, rows);
            GUI.Label(new Rect(area.x, area.yMax - 44f, area.width, 44f),
                "The database updates every time the game saves (drop-off, end of day, upgrade, pause). " +
                "Press 'Save & sync now' to save this exact moment; every row should then say MATCH.", wrap);
        }

        private string[] Row(string field, int game, int? database)
        {
            if (latest == null || !latest.found || database == null) return new[] { field, game.ToString(), "-", "" };
            return new[] { field, game.ToString(), database.Value.ToString(), game == database.Value ? "MATCH" : "changed since last save" };
        }

        private void DrawReport(Rect area)
        {
            if (report == null || report.columns == null) return;
            GUI.Label(new Rect(area.x, area.y, area.width, 22f), report.title, header);
            var rows = new List<string[]>();
            if (report.rows != null)
                foreach (RowDto r in report.rows) rows.Add(r.cells ?? new string[0]);
            if (rows.Count == 0) GUI.Label(new Rect(area.x, area.y + 24f, area.width, 22f), "(no rows)");
            else DrawTable(new Rect(area.x, area.y + 24f, area.width, area.height - 24f), report.columns, rows);
        }

        private void DrawTable(Rect area, string[] columns, List<string[]> rows)
        {
            // Column widths follow the longest text in each column, then scale to fit.
            int count = columns.Length;
            var weights = new float[count];
            for (int c = 0; c < count; c++)
            {
                int longest = columns[c].Length;
                foreach (string[] r in rows)
                    if (c < r.Length && r[c] != null) longest = Mathf.Max(longest, Mathf.Min(r[c].Length, 40));
                weights[c] = Mathf.Max(4, longest);
            }
            float total = 0f;
            foreach (float wgt in weights) total += wgt;

            const float line = 20f;
            float contentHeight = (rows.Count + 1) * line;
            Rect inner = new Rect(0f, 0f, area.width - 20f, contentHeight);
            scroll = GUI.BeginScrollView(area, scroll, inner);

            float cx = 0f;
            for (int c = 0; c < count; c++)
            {
                float cw = inner.width * weights[c] / total;
                GUI.Label(new Rect(cx, 0f, cw - 4f, line), columns[c], header);
                for (int r = 0; r < rows.Count; r++)
                    GUI.Label(new Rect(cx, (r + 1) * line, cw - 4f, line), c < rows[r].Length ? rows[r][c] : "", cell);
                cx += cw;
            }
            GUI.EndScrollView();
        }

        // ------------------------------------------------------------------ Server calls

        private IEnumerator StatusLoop()
        {
            while (open)
            {
                yield return Request("GET", "/api/status", null, false, (code, text) =>
                {
                    if (code == 200)
                    {
                        status = JsonUtility.FromJson<StatusDto>(text);
                        serverProblem = "";
                    }
                });
                yield return new WaitForSecondsRealtime(2f);
            }
        }

        private IEnumerator Login()
        {
            busy = true;
            loginMessage = "Checking...";
            string body = JsonUtility.ToJson(new LoginBody { username = username, password = password });
            yield return Request("POST", "/api/login", body, false, (code, text) =>
            {
                LoginDto dto = Parse<LoginDto>(text);
                if (code == 200 && dto != null && !string.IsNullOrEmpty(dto.token))
                {
                    token = dto.token;
                    role = dto.role;
                    loginMessage = "";
                    view = CompareView;
                }
                else
                {
                    loginMessage = dto != null && !string.IsNullOrEmpty(dto.error) ? dto.error : $"Login failed ({code}).";
                }
            });
            password = ""; // never keep the password around
            busy = false;
            if (!string.IsNullOrEmpty(token)) Refresh();
        }

        private IEnumerator Logout()
        {
            yield return Request("POST", "/api/logout", "{}", true, (code, text) => { });
            token = "";
            role = "";
            report = null;
            latest = null;
            loginMessage = "Logged out.";
        }

        private IEnumerator SaveAndSync()
        {
            if (saveController == null)
            {
                viewMessage = "No GameSaveController in this scene.";
                yield break;
            }
            busy = true;
            saveController.Save();
            viewMessage = saveController.LastMessage + "  Waiting for the database tool...";
            yield return new WaitForSecondsRealtime(1.6f); // the tool checks the file every second
            busy = false;
            view = CompareView;
            Refresh();
        }

        private void Refresh()
        {
            if (!isActiveAndEnabled || string.IsNullOrEmpty(token)) return;
            StartCoroutine(view == CompareView ? LoadLatest() : LoadReport(view));
        }

        private IEnumerator LoadLatest()
        {
            busy = true;
            yield return Request("GET", "/api/latest", null, true, (code, text) =>
            {
                if (code == 200)
                {
                    latest = JsonUtility.FromJson<LatestDto>(text);
                    viewMessage = status != null && status.lastStatus == "REJECTED"
                        ? "Last file change was REJECTED (edited outside the game). The database kept the last valid save."
                        : "";
                }
                else HandleError(code, text);
            });
            busy = false;
        }

        private IEnumerator LoadReport(int id)
        {
            busy = true;
            yield return Request("GET", "/api/report?id=" + id, null, true, (code, text) =>
            {
                if (code == 200)
                {
                    report = JsonUtility.FromJson<ReportDto>(text);
                    viewMessage = "";
                }
                else
                {
                    report = null;
                    HandleError(code, text);
                }
            });
            busy = false;
        }

        private void HandleError(long code, string text)
        {
            ErrorDto dto = Parse<ErrorDto>(text);
            string error = dto != null && !string.IsNullOrEmpty(dto.error) ? dto.error : $"Request failed ({code}).";
            if (code == 401)
            {
                token = "";
                loginMessage = error;
            }
            viewMessage = code == 403 ? "ACCESS DENIED (403): " + error + " Logged in as a viewer." : error;
        }

        private static T Parse<T>(string text) where T : class
        {
            if (string.IsNullOrEmpty(text)) return null;
            try { return JsonUtility.FromJson<T>(text); }
            catch (Exception) { return null; }
        }

        /// <summary>One HTTP call to the local tool. onDone(statusCode, body); 0 = could not connect.</summary>
        private IEnumerator Request(string method, string path, string jsonBody, bool auth, Action<long, string> onDone)
        {
            using (var request = new UnityWebRequest(serverUrl.TrimEnd('/') + path, method))
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                if (jsonBody != null)
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
                    request.SetRequestHeader("Content-Type", "application/json");
                }
                if (auth && !string.IsNullOrEmpty(token)) request.SetRequestHeader("Authorization", "Bearer " + token);
                request.timeout = 4;

                UnityWebRequestAsyncOperation operation;
                try
                {
                    operation = request.SendWebRequest();
                }
                catch (InvalidOperationException)
                {
                    serverProblem = "Unity blocked the HTTP call. Edit > Project Settings > Player > Other Settings > " +
                                    "Allow downloads over HTTP: set to 'Always allowed' (it only talks to 127.0.0.1).";
                    onDone(0, "");
                    yield break;
                }
                yield return operation;

                if (request.result == UnityWebRequest.Result.ConnectionError)
                {
                    serverProblem = "Database tool is not running. In a terminal, in the folder with sakay_db.py:  python sakay_db.py serve";
                    status = null;
                    onDone(0, "");
                }
                else
                {
                    serverProblem = "";
                    onDone(request.responseCode, request.downloadHandler != null ? request.downloadHandler.text : "");
                }
            }
        }
    }
}
