using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.System.UserProfile;
using WinLockscreen.Core;

namespace WinLockscreen.App;

/// <summary>Hands a rendered image to Windows and keeps the image folder tidy.</summary>
public static class LockScreenSetter
{
    public static string ImageDirectory => Path.Combine(ConfigLoader.DataDirectory, "images");

    /// <summary>
    /// Windows refuses to set an image whose file name matches the previous one, so every
    /// render gets a unique, timestamped name.
    /// </summary>
    public static string NextImagePath() =>
        Path.Combine(ImageDirectory, $"lockscreen_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg");

    public static async Task<bool> SetAsync(string imagePath)
    {
        var file = await StorageFile.GetFileFromPathAsync(imagePath).AsTask().ConfigureAwait(false);

        // Preferred API on Windows 10/11.
        if (UserProfilePersonalizationSettings.IsSupported())
        {
            var ok = await UserProfilePersonalizationSettings.Current.TrySetLockScreenImageAsync(file).AsTask().ConfigureAwait(false);
            if (ok)
                return true;
            Log.Write("TrySetLockScreenImageAsync returned false, trying LockScreen.SetImageFileAsync.");
        }

        // Older API. Throws if the lock screen is managed by group policy.
        await LockScreen.SetImageFileAsync(file).AsTask().ConfigureAwait(false);
        return true;
    }

    /// <summary>Deletes all but the newest <paramref name="keep"/> rendered images.</summary>
    public static void Cleanup(int keep = 3)
    {
        if (!Directory.Exists(ImageDirectory))
            return;

        var old = new DirectoryInfo(ImageDirectory)
            .GetFiles("lockscreen_*.jpg")
            .OrderByDescending(f => f.CreationTimeUtc)
            .Skip(keep);

        foreach (var f in old)
        {
            try { f.Delete(); }
            catch (IOException) { /* still in use; next run will retry */ }
            catch (UnauthorizedAccessException) { }
        }
    }
}
