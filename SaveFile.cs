using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace MonkeMessaging
{
    public static class SaveFile
    {
        private static string? _savedAccountPath;

        public static void Init(string unityDataDir) {
            _savedAccountPath = Path.Combine(unityDataDir, Constants.Name, "account.json");
        }

        private static string ResolvedPath {
            get {
                if (_savedAccountPath != null) return _savedAccountPath;
                return Path.Combine(Application.persistentDataPath, Constants.Name, "account.json");
            }
        }


        public static SavedAccount? Load(string pid)
        {
            try {
                if (!File.Exists(ResolvedPath)) return null;

                string s = File.ReadAllText(ResolvedPath);
                var acc = JsonConvert.DeserializeObject<SavedAccount>(s);
                if (acc == null || string.IsNullOrEmpty(acc.Token)) return null;
                if (!string.Equals(acc.PlayerId, pid, StringComparison.OrdinalIgnoreCase))
                    return null;

                return acc;
            }
            catch (Exception ex) {
                Plugin.Instance?.Log.WriteException(ex);
                return null;
            }
        }

        public static void Save(SavedAccount acc)
        {
            try
            {
                string? dir = Path.GetDirectoryName(ResolvedPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(ResolvedPath, JsonConvert.SerializeObject(acc, Formatting.Indented));
            } catch (Exception ex) {
                Plugin.Instance?.Log.WriteException(ex);
            }
        }

        public static void Clear() {
            try {
                if (File.Exists(ResolvedPath)) File.Delete(ResolvedPath);
            } catch (Exception ex) {
                Plugin.Instance?.Log.WriteException(ex);
            }
        }
    }
}
