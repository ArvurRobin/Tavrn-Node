using System.Text.Json;

namespace Tavrn.TestClient;

/// <summary>Keeps the profile in a file that only its owner can read.</summary>
internal sealed class ProfileFile
{
    private readonly string _path;

    /// <param name="path">The file. It is created when something is saved for the first time.</param>
    public ProfileFile(string path)
    {
        _path = path;
    }

    /// <exception cref="JsonException">The file is damaged.</exception>
    public Profile Read()
    {
        if (!File.Exists(_path))
        {
            return new Profile();
        }

        using FileStream file = File.OpenRead(_path);
        return JsonSerializer.Deserialize(file, ProfileFormat.Default.Profile) ?? new Profile();
    }

    public void Save(Profile profile)
    {
        // Written next to the old file and then moved, so that a crash never leaves half a file.
        string newPath = _path + ".new";
        File.Delete(newPath);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var file = new FileStream(newPath, options))
        {
            JsonSerializer.Serialize(file, profile, ProfileFormat.Default.Profile);
        }

        File.Move(newPath, _path, overwrite: true);
    }
}
