using System.Threading.Tasks;

namespace BlueNamer.Services
{
    public interface ISettingsService
    {
        Task LoadAsync();
        Task SaveAsync();
        T Get<T>(string key, T defaultValue);
        void Set<T>(string key, T value);
    }
}
