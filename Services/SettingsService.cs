using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace BlueNamer.Services
{
    public class SettingsService : ISettingsService
    {
        private readonly string _settingsFilePath;
        private readonly Dictionary<string, string> _settings = new(StringComparer.OrdinalIgnoreCase);

        public SettingsService()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appDir = Path.Combine(localAppData, "BlueNamer");
            Directory.CreateDirectory(appDir);
            _settingsFilePath = Path.Combine(appDir, "settings.ini");
        }

        public Task LoadAsync()
        {
            _settings.Clear();
            if (!File.Exists(_settingsFilePath))
            {
                return Task.CompletedTask;
            }

            try
            {
                foreach (string line in File.ReadAllLines(_settingsFilePath))
                {
                    int sep = line.IndexOf('=');
                    if (sep <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, sep).Trim();
                    string value = line.Substring(sep + 1).Trim();
                    if (key.Length > 0)
                    {
                        _settings[key] = value;
                    }
                }
            }
            catch
            {
                _settings.Clear();
            }

            return Task.CompletedTask;
        }

        public Task SaveAsync()
        {
            try
            {
                var lines = new List<string>(_settings.Count);
                foreach (var pair in _settings)
                {
                    lines.Add($"{pair.Key}={pair.Value}");
                }

                File.WriteAllLines(_settingsFilePath, lines);
            }
            catch
            {
                // Ignore persistence errors so UI remains usable.
            }

            return Task.CompletedTask;
        }

        public T Get<T>(string key, T defaultValue)
        {
            if (!_settings.TryGetValue(key, out string? raw))
            {
                return defaultValue;
            }

            try
            {
                return (T)Convert.ChangeType(raw, typeof(T));
            }
            catch
            {
                return defaultValue;
            }
        }

        public void Set<T>(string key, T value)
        {
            _settings[key] = Convert.ToString(value) ?? string.Empty;
            _ = SaveAsync();
        }
    }
}
