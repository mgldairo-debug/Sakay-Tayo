#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SakayTayo.Story.EditorTools
{
    /// <summary>
    /// Tools > Sakay Tayo > Story > Fill Chapter 1-2 Rides From Script
    ///
    /// Turns the "Sakay Tayo: Passenger Scripts" draft (Ch.1 Talo, Ch.2 Pasada) into data:
    ///  - finds your Chapter assets (or creates Chapter_1_Talo / Chapter_2_Pasada with the script's goals)
    ///  - fills each day's Rides and Opening Beats, in script order, ONLY where they are still empty
    ///  - links your existing StoryCharacter assets by Display Name (Aling Nena, Jhomar, Mang Berto...)
    ///  - creates a StoryCharacter (with the script's lines) only for a character that does not exist yet
    ///  - puts the chapters into the open scene's ChapterProgression if its list is empty
    /// It never overwrites rides, beats, goals or conversations you already made. Safe to run again.
    /// </summary>
    public static class StoryChapterSetupMenu
    {
        private const string ChapterDir = "Assets/Data/Chapters";
        private const string CharacterDir = "Assets/Data/Story/Characters";

        private struct RideLine
        {
            public int chapter, day;
            public string who, destination, pickup, pickupReply, dropoff, dropoffReply;
        }

        private struct BeatLine
        {
            public int chapter, day;
            public string who;
            public string giftUpgradeId;
            public string[] lines; // "Speaker|text" pairs, speaker "" = the character
        }

        private struct DayGoal
        {
            public int chapter, day, goal, minPassengers, fare;
            public float seconds;
            public string title;
        }

        // ---------------------------------------------------------------- The script (Draft 1)

        private static readonly DayGoal[] Goals =
        {
            // fare = what each story ride of that day pays. Chosen so a clean day clears the goal with a
            // little room (D1: 4 x 40 = 160 vs 150); a few collision penalties can still cost the day.
            new DayGoal { chapter = 1, day = 1, goal = 0,   minPassengers = 3, fare = 30, seconds = 0f,   title = "Unang Pasada" },
            new DayGoal { chapter = 2, day = 1, goal = 150, minPassengers = 4, fare = 40, seconds = 240f, title = "Day 1" },
            new DayGoal { chapter = 2, day = 2, goal = 175, minPassengers = 5, fare = 40, seconds = 240f, title = "Day 2" },
            new DayGoal { chapter = 2, day = 3, goal = 200, minPassengers = 5, fare = 45, seconds = 240f, title = "Day 3 - Unang Hulog" },
        };

        private static readonly BeatLine[] Beats =
        {
            new BeatLine { chapter = 1, day = 1, who = "Liza", giftUpgradeId = "family_photo", lines = new[]
            {
                "|Nilagay ni Bea ang picture natin sa loob ng tricycle mo. Tingnan mo ’yan tuwing nahihirapan ka, Del.",
                "Del|Salamat, Liza. Babalik ako na may maiuuwi, pangako."
            }},
            new BeatLine { chapter = 2, day = 3, who = "Bossing Dado", lines = new[]
            {
                "|Magandang hapon, Rodel. Maganda ang sakay mo ngayon. Heto na ang unang hulog, hindi ba?",
                "Del|Opo, Bossing. Heto na po ang unang hulog.",
                "|Hindi ako nagmamadali. Nagpapaalala lang. Mabilis lumipas ang mga araw.",
                "Del|Alam ko po, Bossing. ’Wag lang po kayong ngumiti nang ganyan, kinakabahan ako."
            }},
        };

        private static readonly RideLine[] Rides =
        {
            // Chapter 1: Talo
            R(1, 1, "Aling Nena", "Market",
                "Iho, pa-palengke. Bilisan mo konti ha, baka maubusan ako ng pwesto.", "Sige po, Aling Nena. Kapit lang po kayo.",
                "Salamat, iho. Bago ka ba? Ingat sa kalsada, madulas pag umaga.", "Opo, bago pa po ako. Salamat po sa payo."),
            R(1, 1, "Jhomar", "School",
                "Kuya, sa school po. Ma-late na naman ako, sermon na naman ’yon.", "Sakay na, bata. Aabot tayo, kapit lang.",
                "Thank you po, kuya! Ang bait niyo naman.", "Wala ’yon. Mag-aral ka mabuti, ha."),
            R(1, 1, "Manang Luz", "Church",
                "Sa simbahan tayo, hijo. Magdadasal lang ako, para sa pamilya ko.", "Sige po, Manang. Dahan-dahan lang po tayo.",
                "Ingat ka sa pamamasada. Ipagdadasal din kita.", "Salamat po, Manang. Kailangan ko po talaga ’yan."),

            // Chapter 2: Pasada, Day 1
            R(2, 1, "Mang Berto", "Market",
                "Pare, pa-palengke. Ang bigat ng buhat ko kanina, sakay na ako.", "Sakay na, pare. Ako na ang bahala sa biyahe.",
                "Salamat, pare. Malaking bagay ang ganitong sakay sa buong araw.", "Walang anuman, pare. Balik ka lang."),
            R(2, 1, "Teacher Cora", "School",
                "Magandang umaga. Pa-school po, may klase pa ako ng alas-siyete.", "Magandang umaga po, Ma’am. Sakay na po kayo.",
                "Salamat. Kung may anak kang nag-aaral, ipagpatuloy mo ha. Mahalaga ’yan.", "Opo, Ma’am. Gagawin ko po ang lahat para sa kanya."),
            R(2, 1, "Ate Lorna", "Park",
                "Pa-park po, kuya. Pampa-araw lang ni Baby, ang init kasi sa bahay.", "Sige po, Ate. Dahan-dahan lang tayo para kay Baby.",
                "Salamat. Mahirap talaga ang may maliit na anak, pero kakayanin.", "Kaya po ’yan, Ate. Marami pong tutulong sa inyo."),
            R(2, 1, "Mang Isko", "PoliceStation",
                "Sa police station, iho. Kukuha ako ng clearance para sa pensyon ko.", "Sige po, Mang Isko. Ihahatid ko po kayo.",
                "Matagal ang proseso, pero tuloy lang. Parang pamamasada, ’di ba?", "Opo, tuloy lang po talaga."),

            // Chapter 2, Day 2
            R(2, 2, "Bryan", "BasketballCourt",
                "Kay Kuya Jepoy sana ako, kaso puno na. Ikaw na lang, kuya. Pa-basketball court po.", "Ayos lang, bata. Sakay na, ako na ang bahala sa’yo.",
                "Hindi rin pala masama sa’yo. Mas mabagal lang, hehe.", "Mabagal pero sigurado, ’yan ang motto ko."),
            R(2, 2, "Aling Nena", "Market",
                "Pa-palengke, iho. Mura raw ang itlog ngayon, baka maubusan.", "Sige po, Aling Nena. Maaga pa po, may itlog pa.",
                "Suki ako sa tindahan ni Liza, iho. Matiyaga ’yang asawa mo.", "Opo, Aling Nena. Hindi ko po siya bibiguin."),
            R(2, 2, "Ate Mylene", "School",
                "Kuya, pa-school po. Pang-enroll ito ng kapatid ko. Ito lang ang naipon ko.", "Sakay na po, Ate. Ihahatid ko po kayo nang ligtas.",
                "Salamat po, kuya! Ang bigat sa dibdib, pero kakayanin.", "Ingat po, Ate. Galingan niyo po."),
            R(2, 2, "Ate Grace", "Park",
                "Pa-park, kuya. May zumba kami ng mga kapitbahay, libre pa ’yon.", "Ayos po ’yan, Ate. Sakay na po.",
                "Mura lang ang kasiyahan, kuya. Hindi kailangan ng taya.", "Tama po kayo, Ate."),
            R(2, 2, "Jhomar", "School",
                "Kuya, ikaw ulit! Libre mo na ako ha, biro lang po.", "Libre? Sakay na nga, bata.",
                "Salamat po! Pag lumaki ako, ililibre kita ng pamasahe.", "Aabangan ko ’yan. Mag-aral ka muna."),

            // Chapter 2, Day 3
            R(2, 3, "Tatay Dencio", "BasketballCourt",
                "Pa-basketball court, boss. Nandun ang mga kumpare ko. Basta ’wag mo akong aayaing tumaya, tigil na ako.", "Hindi po ako magyayaya, Tay. Wala na po akong pang-taya.",
                "Dati, libo ang natatalo ko sa isang gabi. Ngayon barya na lang ang kita ko, pero akin lahat ’to.", "Ganyan din po ako dati, Tay. Ang hirap pong bumawi."),
            R(2, 3, "Kuya Rey", "PoliceStation",
                "Boss, pa-police station. Kakagaling ko lang sa duty, antok na antok na ako.", "Sakay na, boss. Matulog ka muna, ihahatid kita.",
                "Salamat, boss. Kung may bumabagabag sa’yo, kausapin mo ang pamilya mo.", "Tama ka, boss. Sila po ang pinakamahalaga."),
            R(2, 3, "Sir Gary", "Park",
                "Pa-park, boss. Teka lang, may tinitingnan lang ako sa phone.", "Sige po, Sir. Ingat po sa phone, baka mahulog.",
                "Maganda raw ang laro ngayon sa app na ’to. Ah, wala. Salamat, boss.", "Ingat po diyan, Sir. Matamis lang sa umpisa ang ganyan."),
            R(2, 3, "Mang Berto", "Market",
                "Pare, ikaw ulit! Pa-palengke, mabigat na naman ang araw.", "Sakay na, pare. Ako na ang bahala.",
                "Alam mo, pare, gumagaan ang pagod kapag may kasama.", "Totoo ’yan, pare. Salamat."),
            R(2, 3, "Manang Luz", "Church",
                "Hijo, ikaw ulit. Pa-simbahan, may novena kami.", "Sige po, Manang. Kapit lang po.",
                "Nakikita kong pursigido ka. Basta tapat ka lang, hijo.", "Susubukan ko po, Manang."),
        };

        private static RideLine R(int chapter, int day, string who, string destination,
            string pickup, string pickupReply, string dropoff, string dropoffReply)
        {
            return new RideLine
            {
                chapter = chapter, day = day, who = who, destination = destination,
                pickup = pickup, pickupReply = pickupReply, dropoff = dropoff, dropoffReply = dropoffReply
            };
        }

        // ---------------------------------------------------------------- Menu

        [MenuItem("Tools/Sakay Tayo/Story/Fill Chapter 1-2 Rides From Script")]
        public static void Fill()
        {
            var report = new List<string>();
            Dictionary<string, StoryCharacter> characters = LoadCharacters();

            ChapterData ch1 = FindOrCreateChapter(1, "ch1_talo", "Talo", false, report);
            ChapterData ch2 = FindOrCreateChapter(2, "ch2_pasada", "Pasada", true, report, ch1);
            var chapters = new Dictionary<int, ChapterData> { [1] = ch1, [2] = ch2 };
            if (ch1.chapterId == ch2.chapterId)
                report.Add($"WARNING: Chapter 1 and 2 both have chapterId '{ch1.chapterId}'. Give each chapter its own id " +
                           "(e.g. ch1_talo, ch2_pasada) before filling rides, so ride IDs stay unique.");

            foreach (KeyValuePair<int, ChapterData> pair in chapters)
            {
                int chapterNumber = pair.Key;
                ChapterData chapter = pair.Value;
                int dayCount = 0;
                foreach (DayGoal g in Goals) if (g.chapter == chapterNumber) dayCount = Mathf.Max(dayCount, g.day);

                EnsureDays(chapter, chapterNumber, dayCount, report);

                for (int day = 1; day <= dayCount; day++)
                {
                    DayPlan plan = chapter.days[day - 1];
                    FillBeats(plan, chapterNumber, day, characters, report, chapter);
                    FillRides(plan, chapter, chapterNumber, day, characters, report);
                }

                EditorUtility.SetDirty(chapter);
            }

            CheckConversationCounts(characters, report);
            WireProgression(new[] { ch1, ch2 }, report);

            AssetDatabase.SaveAssets();
            Selection.activeObject = ch2;
            Debug.Log("[Story setup]\n" + string.Join("\n", report));
        }

        // ---------------------------------------------------------------- Chapters and days

        private static ChapterData FindOrCreateChapter(int number, string id, string displayName, bool upgrades,
            List<string> report, ChapterData notThis = null)
        {
            var all = new List<ChapterData>();
            foreach (string guid in AssetDatabase.FindAssets("t:ChapterData"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<ChapterData>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null && asset != notThis) all.Add(asset);
            }

            // 1) By display name ("Talo", "Pasada"): the most reliable, chapterId is often left at its default.
            string wantedName = StoryRideDirector.NormalizeKey(displayName);
            foreach (ChapterData existing in all)
            {
                if (StoryRideDirector.NormalizeKey(existing.displayName) != wantedName) continue;
                report.Add($"Chapter {number}: using existing '{AssetDatabase.GetAssetPath(existing)}' (matched by name).");
                return existing;
            }

            // 2) By chapterId starting with "ch1" / "ch2".
            foreach (ChapterData existing in all)
            {
                string key = StoryRideDirector.NormalizeKey(existing.chapterId);
                if (!key.StartsWith("ch" + number) || (key.Length > 3 && char.IsDigit(key[3]))) continue;
                report.Add($"Chapter {number}: using existing '{AssetDatabase.GetAssetPath(existing)}' (matched by chapterId).");
                return existing;
            }

            EnsureFolder(ChapterDir);
            var chapter = ScriptableObject.CreateInstance<ChapterData>();
            chapter.chapterId = id;
            chapter.displayName = displayName;
            chapter.upgradesUnlocked = upgrades;
            chapter.days = new DayPlan[0];
            string path = $"{ChapterDir}/Chapter_{number}_{displayName}.asset";
            AssetDatabase.CreateAsset(chapter, path);
            report.Add($"Chapter {number}: created '{path}' with the script's day goals.");
            return chapter;
        }

        private static void EnsureDays(ChapterData chapter, int chapterNumber, int dayCount, List<string> report)
        {
            if (chapter.days == null) chapter.days = new DayPlan[0];
            if (chapter.days.Length >= dayCount) return;

            var days = new List<DayPlan>(chapter.days);
            for (int day = days.Count + 1; day <= dayCount; day++)
            {
                var plan = new DayPlan();
                foreach (DayGoal g in Goals)
                {
                    if (g.chapter != chapterNumber || g.day != day) continue;
                    plan.title = g.title;
                    plan.goalPesos = g.goal;
                    plan.minPassengers = g.minPassengers;
                    plan.timeLimitSeconds = g.seconds;
                }
                days.Add(plan);
                report.Add($"Chapter {chapterNumber}: added Day {day} (goal P{plan.goalPesos}, {plan.minPassengers} passengers).");
            }
            chapter.days = days.ToArray();
        }

        private static void FillBeats(DayPlan plan, int chapterNumber, int day,
            Dictionary<string, StoryCharacter> characters, List<string> report, ChapterData chapter)
        {
            if (plan.openingBeats != null && plan.openingBeats.Length > 0) return;

            var beats = new List<StoryBeat>();
            foreach (BeatLine beat in Beats)
            {
                if (beat.chapter != chapterNumber || beat.day != day) continue;
                StoryCharacter who = GetOrCreateCharacter(beat.who, characters, report);
                var storyBeat = new StoryBeat { character = who };
                if (!string.IsNullOrEmpty(beat.giftUpgradeId))
                {
                    storyBeat.giftUpgrade = FindUpgrade(beat.giftUpgradeId);
                    if (storyBeat.giftUpgrade == null)
                        report.Add($"  No VehicleUpgrade with id '{beat.giftUpgradeId}' found (run Tools > Sakay Tayo > Create Upgrade Assets). Gift left empty.");
                }
                beats.Add(storyBeat);
            }
            if (beats.Count == 0) return;

            plan.openingBeats = beats.ToArray();
            report.Add($"  {chapter.displayName} Day {day}: added {beats.Count} opening beat(s).");
        }

        private static void FillRides(DayPlan plan, ChapterData chapter, int chapterNumber, int day,
            Dictionary<string, StoryCharacter> characters, List<string> report)
        {
            if (plan.rides != null && plan.rides.Length > 0)
            {
                report.Add($"  {chapter.displayName} Day {day}: already has {plan.rides.Length} ride(s), left unchanged.");
                return;
            }

            int fare = 0;
            foreach (DayGoal g in Goals) if (g.chapter == chapterNumber && g.day == day) fare = g.fare;

            var rides = new List<StoryRide>();
            foreach (RideLine line in Rides)
            {
                if (line.chapter != chapterNumber || line.day != day) continue;
                StoryCharacter who = GetOrCreateCharacter(line.who, characters, report);
                rides.Add(new StoryRide
                {
                    id = $"{chapter.chapterId}_d{day}_r{rides.Count + 1}",
                    title = $"{line.who} -> {line.destination}",
                    character = who,
                    destination = line.destination,
                    fare = fare
                });
            }

            plan.rides = rides.ToArray();
            report.Add($"  {chapter.displayName} Day {day}: added {rides.Count} ride(s).");
            if (rides.Count < plan.minPassengers)
                report.Add($"  WARNING {chapter.displayName} Day {day}: {rides.Count} rides but Min Passengers is {plan.minPassengers}.");
        }

        // ---------------------------------------------------------------- Characters

        private static Dictionary<string, StoryCharacter> LoadCharacters()
        {
            var map = new Dictionary<string, StoryCharacter>();
            foreach (string guid in AssetDatabase.FindAssets("t:StoryCharacter"))
            {
                var character = AssetDatabase.LoadAssetAtPath<StoryCharacter>(AssetDatabase.GUIDToAssetPath(guid));
                if (character == null) continue;
                string key = StoryRideDirector.NormalizeKey(character.displayName);
                if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key)) map.Add(key, character);
            }
            return map;
        }

        private static StoryCharacter GetOrCreateCharacter(string displayName, Dictionary<string, StoryCharacter> map, List<string> report)
        {
            string key = StoryRideDirector.NormalizeKey(displayName);
            if (map.TryGetValue(key, out StoryCharacter found)) return found;

            EnsureFolder(CharacterDir);
            var character = ScriptableObject.CreateInstance<StoryCharacter>();
            character.displayName = displayName;
            character.conversations = new List<Conversation>();

            foreach (BeatLine beat in Beats)
            {
                if (StoryRideDirector.NormalizeKey(beat.who) != key) continue;
                var lines = new List<DialogueLine>();
                foreach (string pair in beat.lines)
                {
                    int bar = pair.IndexOf('|');
                    lines.Add(new DialogueLine { speakerOverride = pair.Substring(0, bar), text = pair.Substring(bar + 1) });
                }
                character.conversations.Add(new Conversation
                {
                    label = $"Ch{beat.chapter} D{beat.day} Beat", moment = DialogueMoment.Other,
                    fromChapter = beat.chapter, lines = lines.ToArray()
                });
            }

            foreach (RideLine ride in Rides)
            {
                if (StoryRideDirector.NormalizeKey(ride.who) != key) continue;
                character.conversations.Add(Convo($"Ch{ride.chapter} D{ride.day} Pickup", DialogueMoment.Pickup, ride.chapter, ride.pickup, ride.pickupReply));
                character.conversations.Add(Convo($"Ch{ride.chapter} D{ride.day} Dropoff", DialogueMoment.Dropoff, ride.chapter, ride.dropoff, ride.dropoffReply));
            }

            string safeName = displayName.Replace(" ", "");
            string path = AssetDatabase.GenerateUniqueAssetPath($"{CharacterDir}/SC_{safeName}.asset");
            AssetDatabase.CreateAsset(character, path);
            map[key] = character;
            report.Add($"Created missing character '{displayName}' at {path} with the script's lines.");
            return character;
        }

        private static Conversation Convo(string label, DialogueMoment moment, int chapter, string line, string delReply)
        {
            return new Conversation
            {
                label = label,
                moment = moment,
                fromChapter = chapter,
                lines = new[]
                {
                    new DialogueLine { speakerOverride = "", text = line },
                    new DialogueLine { speakerOverride = "Del", text = delReply }
                }
            };
        }

        /// <summary>Warns when a character rides more often in a chapter than they have conversations for it.</summary>
        private static void CheckConversationCounts(Dictionary<string, StoryCharacter> characters, List<string> report)
        {
            var ridesPerChapter = new Dictionary<string, int>();
            foreach (RideLine ride in Rides)
            {
                string k = StoryRideDirector.NormalizeKey(ride.who) + "#" + ride.chapter;
                ridesPerChapter.TryGetValue(k, out int n);
                ridesPerChapter[k] = n + 1;
            }

            foreach (KeyValuePair<string, int> pair in ridesPerChapter)
            {
                string[] parts = pair.Key.Split('#');
                if (!characters.TryGetValue(parts[0], out StoryCharacter character)) continue;
                int chapter = int.Parse(parts[1]);

                int pickups = 0, drops = 0;
                foreach (Conversation c in character.conversations)
                {
                    if (c == null || c.fromChapter != chapter) continue;
                    if (c.moment == DialogueMoment.Pickup) pickups++;
                    if (c.moment == DialogueMoment.Dropoff) drops++;
                }

                if (pickups < pair.Value || drops < pair.Value)
                    report.Add($"NOTE {character.displayName}: rides {pair.Value}x in chapter {chapter} but has {pickups} Pickup / {drops} " +
                               $"Dropoff conversation(s) with From Chapter = {chapter}. Missing ones reuse the newest earlier line. " +
                               "List them in story order (1st ride = 1st conversation).");
            }
        }

        private static SakayTayo.Vehicle.VehicleUpgrade FindUpgrade(string id)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:VehicleUpgrade"))
            {
                var upgrade = AssetDatabase.LoadAssetAtPath<SakayTayo.Vehicle.VehicleUpgrade>(AssetDatabase.GUIDToAssetPath(guid));
                if (upgrade != null && upgrade.id == id) return upgrade;
            }
            return null;
        }

        // ---------------------------------------------------------------- Scene

        private static void WireProgression(ChapterData[] chapters, List<string> report)
        {
            ChapterProgression progression = Object.FindFirstObjectByType<ChapterProgression>();
            if (progression == null)
            {
                report.Add("No ChapterProgression in the open scene: add the chapters to it by hand.");
                return;
            }

            var so = new SerializedObject(progression);
            SerializedProperty list = so.FindProperty("chapters");
            if (list == null) return;
            if (list.arraySize > 0)
            {
                report.Add($"ChapterProgression already lists {list.arraySize} chapter(s); left unchanged.");
                return;
            }

            list.arraySize = chapters.Length;
            for (int i = 0; i < chapters.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = chapters[i];
            so.ApplyModifiedProperties();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(progression.gameObject.scene);
            report.Add("ChapterProgression: chapters set to Ch.1 Talo, Ch.2 Pasada (save the scene).");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
