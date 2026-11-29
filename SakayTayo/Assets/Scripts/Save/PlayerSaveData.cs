using System;
using System.Collections.Generic;
using SakayTayo.Vehicle;

namespace SakayTayo.Save
{
    /// <summary>
    /// Everything about the player that must survive closing the game, in ONE plain object.
    /// The JSON file is built from this class, and a database table would be built from the
    /// same class later. Teammates add their own fields here (fuel, condition, chapter, pangako).
    /// </summary>
    [Serializable]
    public class PlayerSaveData
    {
        public int schemaVersion = 3; // [Story] 3 = adds storyRidesDoneToday (older saves load fine: the list is just empty)
        public string savedAtUtc;
        public int money;

        // Story progress (ChapterProgression)
        public int chapterIndex;
        public int dayIndex;
        public int earnedToday;
        public int passengersToday;
        public float secondsLeft;
        public int pangako = 50;
        /// <summary>[Story] IDs of today's scripted story rides already delivered (see ChapterProgression).</summary>
        public List<string> storyRidesDoneToday = new List<string>();

        public VehicleSaveData vehicle = new VehicleSaveData();
    }

    public enum LoadStatus
    {
        /// <summary>File found, signature valid, data read.</summary>
        Ok,
        /// <summary>No save yet (first launch).</summary>
        NoSaveFile,
        /// <summary>The signature does not match the data: the file was edited outside the game.</summary>
        Tampered,
        /// <summary>The file could not be read or is not in the expected format.</summary>
        Corrupt,
        /// <summary>The main file was bad, so the last verified backup was loaded instead.</summary>
        RestoredFromBackup
    }

    /// <summary>
    /// Where saves go. Today: a signed JSON file. Later: a database. The game only talks to this
    /// interface, so switching storage means writing one new class and changing one line.
    /// </summary>
    public interface ISaveStore
    {
        string Location { get; }
        bool HasSave { get; }
        void Save(PlayerSaveData data);
        LoadStatus TryLoad(out PlayerSaveData data);
        void Delete();
    }
}
