using System.Runtime.InteropServices;
using Android.Content;
using Android.Database;
using Android.Media;
using Android.Provider;
using Android.Webkit;
using DroneSynth.Core;
using Uri = global::Android.Net.Uri;

namespace DroneSynth.Android;

/// <summary>Sound files from elsewhere on the phone.</summary>
internal static class SoundFiles
{
    /// <summary>Copies what the user picked or shared into a folder, under its own name. Android only gives access to it as a stream.</summary>
    public static string Copy(ContentResolver from, Uri uri, string folder)
    {
        string? name = null;
        if (uri.Scheme == ContentResolver.SchemeContent)
        {
            using var found = from.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
            if (found?.MoveToFirst() == true) name = found.GetString(0);
        }
        name = Path.GetFileName((name ?? uri.LastPathSegment ?? "sound").Replace('\\', '/').Replace(':', ' '));
        if (name is "" or "." or "..") name = "sound";
        if (Path.GetExtension(name).Length == 0 && from.GetType(uri) is { } type)
            name += type.Contains("zip") ? ".zip" : "." + (MimeTypeMap.Singleton?.GetExtensionFromMimeType(type) ?? "wav");
        Directory.CreateDirectory(folder);
        string to = Path.Combine(folder, name);
        for (int i = 2; File.Exists(to); i++) to = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} {i}{Path.GetExtension(name)}");
        using var input = from.OpenInputStream(uri) ?? throw new IOException("The file can't be opened");
        using var output = File.Create(to);
        input.CopyTo(output);
        return to;
    }

    /// <summary>Reads any sound the phone can play, such as MP3, M4A, FLAC or OGG. Null when it can't.</summary>
    public static Sample? Decode(string path)
    {
        MediaExtractor? file = null;
        MediaCodec? codec = null;
        try
        {
            file = new MediaExtractor();
            file.SetDataSource(path);
            MediaFormat? format = null;
            for (int i = 0; i < file.TrackCount && format is null; i++)
                if (file.GetTrackFormat(i) is { } f && f.GetString(MediaFormat.KeyMime)?.StartsWith("audio/", StringComparison.Ordinal) == true) { file.SelectTrack(i); format = f; }
            if (format is null) return null;
            codec = MediaCodec.CreateDecoderByType(format.GetString(MediaFormat.KeyMime)!);
            codec.Configure(format, null, null, MediaCodecConfigFlags.None);
            codec.Start();
            int rate = format.GetInteger(MediaFormat.KeySampleRate), channels = format.GetInteger(MediaFormat.KeyChannelCount), idle = 0;
            bool real = false, fed = false, cut = false;
            var sound = new List<float>(rate * 4);
            var info = new MediaCodec.BufferInfo();
            while (idle < 500) // five seconds without anything coming out
            {
                if (!fed && codec.DequeueInputBuffer(5000) is >= 0 and var room)
                {
                    int n = file.ReadSampleData(codec.GetInputBuffer(room)!, 0);
                    fed = n < 0;
                    codec.QueueInputBuffer(room, 0, Math.Max(0, n), fed ? 0 : file.SampleTime, fed ? MediaCodecBufferFlags.EndOfStream : MediaCodecBufferFlags.None);
                    if (!fed) file.Advance();
                }
                int ready = codec.DequeueOutputBuffer(info, 5000);
                if (ready == (int)MediaCodecInfoState.OutputFormatChanged)
                {
                    var now = codec.OutputFormat!;
                    (rate, channels) = (now.GetInteger(MediaFormat.KeySampleRate), now.GetInteger(MediaFormat.KeyChannelCount));
                    real = now.ContainsKey(MediaFormat.KeyPcmEncoding) && now.GetInteger(MediaFormat.KeyPcmEncoding) == (int)Encoding.PcmFloat;
                    continue;
                }
                if (ready < 0) { idle++; continue; }
                idle = 0;
                if (info.Size > 0)
                {
                    var raw = new byte[info.Size];
                    using (var from = codec.GetOutputBuffer(ready)!) { from.Position(info.Offset); from.Get(raw); }
                    int width = (real ? 4 : 2) * channels;
                    for (int at = 0; at + width <= raw.Length; at += width)
                        for (int c = 0; c < 2; c++)
                        {
                            int k = at + Math.Min(c, channels - 1) * (real ? 4 : 2);
                            sound.Add(real ? BitConverter.ToSingle(raw, k) : BitConverter.ToInt16(raw, k) / 32768f);
                        }
                }
                codec.ReleaseOutputBuffer(ready, false);
                if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0) break;
                if (sound.Count >= rate * 2 * WavFile.LongestSeconds) { cut = true; break; }
            }
            if (sound.Count == 0) return null;
            if (cut) CollectionsMarshal.SetCount(sound, rate * 2 * WavFile.LongestSeconds);
            return new(Path.GetFileNameWithoutExtension(path), [.. sound], rate);
        }
        catch (Exception e) when (e is Java.Lang.Exception or IOException or MediaCodec.CodecException) { return null; }
        finally
        {
            try { codec?.Stop(); } catch (Java.Lang.IllegalStateException) { }
            codec?.Release();
            file?.Release();
        }
    }
}
