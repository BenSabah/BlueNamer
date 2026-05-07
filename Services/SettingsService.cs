using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace BlueNamer.Services
{
    public class SettingsService : ISettingsService
    {
        private readonly string _settingsFilePath;
        private Dictionary<string, object> _settings = new();

        public SettingsService()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appDir = Path.Combine(localAppData, "BlueNamer");
            Directory.CreateDirectory(appDir);
            _settingsFilePath = Path.Combine(appDir, "settings.json");
        }

        public async Task LoadAsync()
        {
            if (File.Exists(_settingsFilePath))
            {
                try
                {
                    string json = await File.ReadAllTextAsync(_settingsFilePath);
                    _settings = JsonSerializer.Deserialize<Dictionary<string, object>>(json) ?? new();
                }
                catch
                {
                    _settings = new();
                }
            }
        }

        public async Task SaveAsync()
        {
            try
            {
                string json = JsonSerializer.Serialize(_settings);
                await File.WriteAllTextAsync(_settingsFilePath, json);
            }
            catch
            {
                // Log or handle error
            }
        }

        public T Get<T>(string key, T defaultValue)
        {
            if (_settings.TryGetValue(key, out object? value))
            {
                if (value is JsonElement element)
                {
                    return JsonSerializer.Deserialize<T>(element.GetRawText()) ?? defaultValue;
                }
                if (value is T typedValue)
                {
                    return typedValue;
                }
            }
            return defaultValue;
        }

        public void Set<T>(string key, T value)
        {
            _settings[key] = value!;
            _ = SaveAsync(); // Fire and forget save
        }
    }
}
