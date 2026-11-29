using System;
using System.Collections.Generic;
using UnityEngine;
using SakayTayo.Vehicle;

namespace SakayTayo.Story
{
    /// <summary>
    /// [Story] One scripted ride: a story character waiting (idle) for Del, where they want to go,
    /// and which of their conversations plays on boarding and on drop-off.
    /// </summary>
    [Serializable]
    public class StoryRide
    {
        [Tooltip("Auto-filled label so the list reads like the script. You do not need to edit it.")]
        public string title;

        [Tooltip("Auto-filled. Saved in the Talaan so a finished ride is not replayed after loading. " +
                 "Do not rename after release.")]
        public string id;

        [Tooltip("The story character asset (SC_...).")]
        public StoryCharacter character;

        [Tooltip("Where they go. A Destination's object name or display name: Market, School, Park, Church, " +
                 "PoliceStation, BarangayHall, BasketballCourt... Case, spaces, underscores and the " +
                 "'Destination_' prefix are ignored.")]
        public string destination;

        [Tooltip("Optional. Id of a StoryPickupSpot in the scene. Empty = wherever this character's " +
                 "StoryPassenger NPC is placed in the scene (their usual spot).")]
        public string pickupSpot;

        [Tooltip("Optional. Label of the character's conversation to play on boarding (e.g. 'Palengke'). " +
                 "Empty = automatic: this character's Nth ride in this chapter plays their Nth Pickup " +
                 "conversation whose From Chapter is this chapter, in list order.")]
        public string pickupConversation;

        [Tooltip("Optional. Label of the conversation to play on drop-off (e.g. 'PalengkeDrop'). " +
                 "Empty = automatic, same rule as above with Dropoff conversations.")]
        public string dropoffConversation;

        [Tooltip("Fare in whole pesos. 0 = automatic, using the same distance formula as the FareMatrix.")]
        [Min(0)] public int fare;

        [Tooltip("Extra pesos paid on drop-off on top of the fare (Chapter 5 thank-you tips, etc.).")]
        [Min(0)] public int tip;
    }

    /// <summary>[Story] A dialogue-only story beat ("[STORY BEAT]" in the script): no ride, just a conversation.</summary>
    [Serializable]
    public class StoryBeat
    {
        public StoryCharacter character;

        [Tooltip("Label of the conversation to play. Empty = this character's newest 'Other' conversation for this chapter.")]
        public string conversation;

        [Tooltip("Optional story-gift upgrade given after this beat (Ch.1: Liza's Family Photo). Must be in the UpgradeCatalog. " +
                 "Given once; replaying the beat does nothing.")]
        public VehicleUpgrade giftUpgrade;
    }

    /// <summary>One day inside a chapter: the Talaan goal the player must reach before the day counts.</summary>
    [Serializable]
    public class DayPlan
    {
        public string title = "Day";
        [Tooltip("Pesos of fares + tips to earn this day.")]
        [Min(0)] public int goalPesos = 150;
        [Tooltip("Passengers that must be delivered this day.")]
        [Min(0)] public int minPassengers = 3;
        [Tooltip("Length of the day in real seconds. 0 = no timer (tutorial).")]
        [Min(0)] public float timeLimitSeconds = 240f;
        [Tooltip("Old placeholder, not read by anything. Use Rides below.")]
        public string[] scriptedPassengerIds;
        [Tooltip("IDs of special events for this day (rival, collector, temptation, flood...).")]
        public string[] eventIds;

        [Header("Story mode (StoryRideDirector)")]
        [Tooltip("Dialogue-only beats played when the day starts, in order (e.g. Liza at home, Bossing Dado's Hulog).")]
        public StoryBeat[] openingBeats;

        [Tooltip("The scripted story passengers of this day, in story order.")]
        public StoryRide[] rides;
    }

    /// <summary>
    /// One chapter of the story as DATA. Raven and the team edit these assets; no code changes needed
    /// to change a goal. Create via Assets > Create > Sakay Tayo > Chapter.
    /// </summary>
    [CreateAssetMenu(menuName = "Sakay Tayo/Chapter", fileName = "Chapter_")]
    public class ChapterData : ScriptableObject
    {
        public string chapterId = "ch1_talo";
        public string displayName = "Talo";
        [TextArea(2, 5)] public string summary;
        [Tooltip("Chapter 1 = false (no upgrades yet).")]
        public bool upgradesUnlocked = false;
        public DayPlan[] days = { new DayPlan() };

        // ---------------------------------------------------------------- [Story] ride helpers

        /// <summary>The ride at (day, index), or null.</summary>
        public StoryRide GetRide(int dayIndex, int rideIndex)
        {
            if (days == null || dayIndex < 0 || dayIndex >= days.Length) return null;
            StoryRide[] rides = days[dayIndex] != null ? days[dayIndex].rides : null;
            if (rides == null || rideIndex < 0 || rideIndex >= rides.Length) return null;
            return rides[rideIndex];
        }

        /// <summary>Stable save ID of a ride. Uses the stored id, or a position-based one if it is empty.</summary>
        public string GetRideId(int dayIndex, int rideIndex)
        {
            StoryRide ride = GetRide(dayIndex, rideIndex);
            if (ride != null && !string.IsNullOrWhiteSpace(ride.id)) return ride.id.Trim();
            return DefaultRideId(dayIndex, rideIndex);
        }

        /// <summary>True if any day of this chapter has a ride with this ID (used to validate loaded saves).</summary>
        public bool HasRideId(int dayIndex, string rideId)
        {
            if (string.IsNullOrEmpty(rideId) || days == null || dayIndex < 0 || dayIndex >= days.Length) return false;
            StoryRide[] rides = days[dayIndex] != null ? days[dayIndex].rides : null;
            if (rides == null) return false;
            for (int i = 0; i < rides.Length; i++)
                if (GetRideId(dayIndex, i) == rideId) return true;
            return false;
        }

        /// <summary>
        /// How many rides of this character come before (dayIndex, rideIndex) in this chapter.
        /// Used to pick "the Nth conversation" automatically when no label is given.
        /// </summary>
        public int CountEarlierRidesOf(StoryCharacter character, int dayIndex, int rideIndex)
        {
            if (character == null || days == null) return 0;
            int count = 0;
            for (int d = 0; d <= dayIndex && d < days.Length; d++)
            {
                StoryRide[] rides = days[d] != null ? days[d].rides : null;
                if (rides == null) continue;
                int end = d == dayIndex ? Mathf.Min(rideIndex, rides.Length) : rides.Length;
                for (int r = 0; r < end; r++)
                    if (rides[r] != null && rides[r].character == character) count++;
            }
            return count;
        }

        private string DefaultRideId(int dayIndex, int rideIndex)
        {
            string chapter = string.IsNullOrWhiteSpace(chapterId) ? name : chapterId.Trim();
            return $"{chapter}_d{dayIndex + 1}_r{rideIndex + 1}";
        }

        private void OnValidate()
        {
            if (days == null) return;

            // Fill missing IDs, and give a fresh one to a duplicate (Unity copies the ID when you
            // duplicate a list element, which would make two rides share one save entry).
            var seen = new HashSet<string>();
            for (int d = 0; d < days.Length; d++)
            {
                StoryRide[] rides = days[d] != null ? days[d].rides : null;
                if (rides == null) continue;

                for (int r = 0; r < rides.Length; r++)
                {
                    StoryRide ride = rides[r];
                    if (ride == null) continue;

                    string id = string.IsNullOrWhiteSpace(ride.id) ? DefaultRideId(d, r) : ride.id.Trim();
                    if (seen.Contains(id))
                    {
                        id = DefaultRideId(d, r);
                        int suffix = 2;
                        while (seen.Contains(id)) id = DefaultRideId(d, r) + "_" + suffix++;
                    }
                    seen.Add(id);
                    ride.id = id;

                    string who = ride.character != null ? ride.character.displayName : "(no character)";
                    string where = string.IsNullOrWhiteSpace(ride.destination) ? "?" : ride.destination.Trim();
                    ride.title = $"{who} -> {where}";
                }
            }
        }
    }
}
