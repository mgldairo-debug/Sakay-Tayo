using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SakayTayo.Save
{
    /// <summary>
    /// Saves PlayerSaveData as a text file in the app's private storage.
    ///
    /// File layout (two parts):
    ///   line 1 :  HMAC-SHA256:&lt;signature&gt;
    ///   rest   :  the save data as JSON
    ///
    /// The signature is computed from the JSON with a secret key. On load we recompute it and
    /// compare: if someone edited the JSON (money, upgrades), the signatures no longer match
    /// and the save is rejected. Every verified save is also kept as a .bak backup.
    ///
    /// Honest limit: the key lives inside the game, so this stops casual editing (Notepad),
    /// not someone who decompiles the app. Stronger protection needs a server to hold the key.
    /// </summary>
    public class JsonFileSaveStore : ISaveStore
    {
        private const string SignaturePrefix = "HMAC-SHA256:";
        private const string DefaultSecret = "CHANGE-ME-before-release-sakay-tayo-key";

        private readonly byte[] key;

        public string FilePath { get; }
        public string BackupPath => FilePath + ".bak";
        public string Location => FilePath;
        public bool HasSave => File.Exists(FilePath) || File.Exists(BackupPath);

        public JsonFileSaveStore(string fileName = "talaan.json", string secret = DefaultSecret)
        {
            FilePath = Path.Combine(Application.persistentDataPath, fileName);
            key = Encoding.UTF8.GetBytes(secret);
        }

        // ---------------------------------------------------------------- Save

        public void Save(PlayerSaveData data)
        {
            data.savedAtUtc = DateTime.UtcNow.ToString("o");

            string body = JsonUtility.ToJson(data, true);
            string text = SignaturePrefix + Sign(body) + "\n" + body;

            // Keep the last GOOD save as a backup (never back up a file that fails verification).
            if (ReadAndVerify(FilePath, out _) == LoadStatus.Ok)
                File.Copy(FilePath, BackupPath, true);

            // Write to a temp file first, then swap it in, so a crash mid-write cannot destroy the save.
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, text);
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(temp, FilePath);
        }

        // ---------------------------------------------------------------- Load

        public LoadStatus TryLoad(out PlayerSaveData data)
        {
            LoadStatus main = ReadAndVerify(FilePath, out data);
            if (main == LoadStatus.Ok) return LoadStatus.Ok;

            LoadStatus backup = ReadAndVerify(BackupPath, out PlayerSaveData backupData);
            if (backup == LoadStatus.Ok)
            {
                data = backupData;
                return LoadStatus.RestoredFromBackup;
            }

            data = null;
            return main; // NoSaveFile, Tampered or Corrupt
        }

        public void Delete()
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
            if (File.Exists(BackupPath)) File.Delete(BackupPath);
        }

        private LoadStatus ReadAndVerify(string file, out PlayerSaveData data)
        {
            data = null;
            if (!File.Exists(file)) return LoadStatus.NoSaveFile;

            string text;
            try { text = File.ReadAllText(file); }
            catch (Exception) { return LoadStatus.Corrupt; }

            int newline = text.IndexOf('\n');
            if (newline < 0 || !text.StartsWith(SignaturePrefix, StringComparison.Ordinal))
                return LoadStatus.Corrupt;

            string claimed = text.Substring(SignaturePrefix.Length, newline - SignaturePrefix.Length).Trim();
            string body = text.Substring(newline + 1);

            if (!SameText(claimed, Sign(body))) return LoadStatus.Tampered;

            try { data = JsonUtility.FromJson<PlayerSaveData>(body); }
            catch (Exception) { return LoadStatus.Corrupt; }

            return data == null ? LoadStatus.Corrupt : LoadStatus.Ok;
        }

        // ---------------------------------------------------------------- Signature

        private string Sign(string body)
        {
            using (var hmac = new HMACSHA256(key))
            {
                byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(body));
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>Compares in constant time so timing cannot leak how many characters matched.</summary>
        private static bool SameText(string a, string b)
        {
            if (a.Length != b.Length) return false;
            int difference = 0;
            for (int i = 0; i < a.Length; i++) difference |= a[i] ^ b[i];
            return difference == 0;
        }

        // ---------------------------------------------------------------- Demo helpers

        /// <summary>DEMO ONLY: edits the money in the file without fixing the signature, like a player in Notepad.</summary>
        public bool DemoTamperMoney(int fakeMoney)
        {
            if (!File.Exists(FilePath)) return false;

            string text = File.ReadAllText(FilePath);
            string edited = Regex.Replace(text, "\"money\"\\s*:\\s*-?\\d+", "\"money\": " + fakeMoney);
            if (edited == text) return false;

            File.WriteAllText(FilePath, edited);
            return true;
        }

        /// <summary>DEMO ONLY: the raw file text, for showing the professor.</summary>
        public string ReadRawFile()
        {
            return File.Exists(FilePath) ? File.ReadAllText(FilePath) : "(no save file)";
        }
    }
}
