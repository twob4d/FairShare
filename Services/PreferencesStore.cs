using System.IO;
using System.Text.Json;
using FairShare.Models;

namespace FairShare.Services;

// Reads and writes lightweight UI preferences outside the main database.
public sealed class PreferencesStore
{
    private readonly string _filePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FairShare",
        "preferences.json");

    public UserPreferences Load()
    {
        // Invalid or inaccessible preference files fall back to safe defaults.
        try
        {
            return File.Exists(_filePath)
                ? JsonSerializer.Deserialize<UserPreferences>(File.ReadAllText(_filePath)) ?? new()
                : new();
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save(UserPreferences preferences)
    {
        // Preference failures must not prevent the main application from working.
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            File.WriteAllText(_filePath, JsonSerializer.Serialize(preferences, new JsonSerializerOptions
            {
                WriteIndented = true
            }));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Preferences are a convenience; the current session remains fully functional.
        }
    }
}
