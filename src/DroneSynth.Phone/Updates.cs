using System.Security.Cryptography;
using System.Text.Json;

namespace DroneSynth.Phone;

public enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Installing, Failed }

/// <summary>Looks for a newer release on GitHub and downloads its APK. The phone's own installer does the rest.</summary>
public sealed class Updates(HttpClient http, string currentVersion, string folder, Action<string> install)
{
    public const string Repository = "doator27/DroneSynthApp", ApkName = "DroneSynth-android.apk";
    private string? _url, _sha256;
    private long _size;

    public UpdateState State { get; private set; }
    public string CurrentVersion => currentVersion;
    public string NewVersion { get; private set; } = "";
    public string Problem { get; private set; } = "";
    public float Progress { get; private set; }

    /// <summary>True when a is a later version than b, such as 0.10.0 and 0.9.1.</summary>
    public static bool IsNewer(string a, string b) => Version.TryParse(a.TrimStart('v'), out var x) && Version.TryParse(b.TrimStart('v'), out var y) && x > y;

    public async Task Check()
    {
        if (State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing) return;
        State = UpdateState.Checking;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
            request.Headers.UserAgent.ParseAdd("DroneSynth"); // GitHub refuses requests without one
            using var reply = await http.SendAsync(request).ConfigureAwait(false);
            if (reply.StatusCode == System.Net.HttpStatusCode.NotFound) { Fail("No release has been published yet, or the project is private"); return; }
            reply.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await reply.Content.ReadAsStringAsync().ConfigureAwait(false));
            string tag = json.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!IsNewer(tag, currentVersion)) { State = UpdateState.UpToDate; return; }
            foreach (var asset in json.RootElement.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != ApkName) continue;
                string? url = asset.GetProperty("browser_download_url").GetString();
                if (url?.StartsWith($"https://github.com/{Repository}/", StringComparison.OrdinalIgnoreCase) != true) break;
                _url = url;
                _size = asset.GetProperty("size").GetInt64();
                _sha256 = asset.TryGetProperty("digest", out var d) && d.GetString() is { } s && s.StartsWith("sha256:") ? s[7..] : null;
                NewVersion = tag.TrimStart('v');
                State = UpdateState.Available;
                return;
            }
            Fail($"Version {tag} has no Android download yet");
        }
        catch (Exception e) when (IsExpected(e)) { Fail("Couldn't check for updates. Is the phone online?"); }
    }

    public async Task Download()
    {
        if (_url is null || State != UpdateState.Available) return;
        (State, Progress) = (UpdateState.Downloading, 0);
        try
        {
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, ApkName);
            using (var reply = await http.GetAsync(_url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                reply.EnsureSuccessStatusCode();
                await using var from = await reply.Content.ReadAsStreamAsync().ConfigureAwait(false);
                await using var to = File.Create(file);
                var buffer = new byte[1 << 16];
                long done = 0;
                for (int n; (n = await from.ReadAsync(buffer).ConfigureAwait(false)) > 0; Progress = Math.Min(1f, done / (float)_size))
                {
                    await to.WriteAsync(buffer.AsMemory(0, n)).ConfigureAwait(false);
                    if ((done += n) > _size) break;
                }
                if (done != _size) { Fail("The download was incomplete. Try again"); return; }
            }
            if (_sha256 is not null)
            {
                await using var check = File.OpenRead(file);
                if (!Convert.ToHexString(await SHA256.HashDataAsync(check).ConfigureAwait(false)).Equals(_sha256, StringComparison.OrdinalIgnoreCase))
                {
                    Fail("The download was damaged. Try again");
                    return;
                }
            }
            State = UpdateState.Installing;
            install(file);
        }
        catch (Exception e) when (IsExpected(e)) { Fail($"Couldn't download the update: {e.Message}"); }
    }

    /// <summary>The installer reports back here when it didn't install.</summary>
    public void Fail(string problem) { Problem = problem; State = UpdateState.Failed; }
    public void Cancelled() => State = _url is null ? UpdateState.Idle : UpdateState.Available;

    private static bool IsExpected(Exception e) => e is HttpRequestException or IOException or TaskCanceledException or JsonException
        or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException;
}
