using System;
using System.IO;
using UnityEngine;
using GES.Data;
using GES.Engines;
using GES.Integrated;

namespace GES.Persistence
{
    [Serializable]
    public sealed class GESSaveEnvelope
    {
        public int schemaVersion = 3;
        public WorldState world;
        public IntegratedWorld integrated;
        public WorldState[] history;
    }

    public sealed class JsonSaveRepository : ISaveRepository
    {
        private readonly string path;
        public string SavePath { get { return path; } }

        public JsonSaveRepository(string fileName = "ges_save.json")
        {
            if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("Invalid save filename.", nameof(fileName));
            path = Path.Combine(Application.persistentDataPath, fileName);
        }

        // Legacy interface retained for compatibility with older callers.
        public void Save(WorldState state) { Save(state, null, null); }

        public void Save(WorldState state, IntegratedWorld integrated) { Save(state, integrated, null); }

        public void Save(WorldState state, IntegratedWorld integrated, WorldState[] history)
        {
            MacroEngine.Validate(state);
            IntegratedSimulationEngine.Validate(state, integrated);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var envelope = new GESSaveEnvelope { schemaVersion = 3, world = state, integrated = integrated, history = history ?? new WorldState[0] };
            string json = JsonUtility.ToJson(envelope, true);
            string temp = path + ".tmp";
            string backup = path + ".bak";
            File.WriteAllText(temp, json);
            if (File.Exists(path))
            {
                try { File.Replace(temp, path, backup, true); }
                catch (PlatformNotSupportedException) { ReplaceFallback(temp, backup); }
                catch (IOException) { ReplaceFallback(temp, backup); }
            }
            else File.Move(temp, path);
        }

        private void ReplaceFallback(string temp, string backup)
        {
            File.Copy(path, backup, true);
            File.Delete(path);
            File.Move(temp, path);
        }

        public WorldState Load()
        {
            GESSaveEnvelope envelope = LoadEnvelope();
            return envelope == null ? null : envelope.world;
        }

        public IntegratedWorld LoadIntegrated()
        {
            GESSaveEnvelope envelope = LoadEnvelope();
            return envelope == null ? null : envelope.integrated;
        }

        public WorldState[] LoadHistory()
        {
            GESSaveEnvelope envelope = LoadEnvelope();
            return envelope == null || envelope.history == null ? new WorldState[0] : envelope.history;
        }

        public bool HasSave { get { return File.Exists(path); } }

        private GESSaveEnvelope LoadEnvelope()
        {
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path);
            // v1.0.0 wrote WorldState directly. If the envelope has no world field,
            // parse the file as the legacy root and let the engine rebuild integrated state.
            GESSaveEnvelope envelope = JsonUtility.FromJson<GESSaveEnvelope>(json);
            if (envelope != null && envelope.world != null)
            {
                if (envelope.schemaVersion < 2 || envelope.schemaVersion > 3) throw new InvalidDataException("Unsupported GES save schema: " + envelope.schemaVersion);
                MacroEngine.Validate(envelope.world);
                // Integrated account validation/migration is deferred to
                // IntegratedSimulationEngine so older sector totals can be reconciled.
                return envelope;
            }
            WorldState legacy = JsonUtility.FromJson<WorldState>(json);
            if (legacy == null || legacy.countries == null) throw new InvalidDataException("Save file could not be parsed: " + path);
            MacroEngine.Validate(legacy);
            return new GESSaveEnvelope { schemaVersion = 1, world = legacy, integrated = null };
        }
    }
}
