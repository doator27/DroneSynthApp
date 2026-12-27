using System.Collections.Concurrent;

namespace DroneSynth.Core;

/// <summary>
/// Records stereo 24-bit WAV on its own thread. The header is refreshed every second so a crash still leaves a
/// playable file, and a new part is started before the 4 GB WAV limit (about 3.8 hours).
/// </summary>
public sealed class WavRecorder : IDisposable
{
    private readonly BlockingCollection<float[]> _queue = new(4096);
    private readonly Thread _thread;
    private readonly string _path;
    private readonly long _maxBytes;
    private long _frames;
    private volatile bool _closed;

    public string FilePath => _path;
    public Exception? Error { get; private set; }
    public TimeSpan Length => TimeSpan.FromSeconds(Interlocked.Read(ref _frames) / (double)SynthEngine.SampleRate);

    public WavRecorder(string path, long maxBytesPerFile = 3_900_000_000)
    {
        _path = path;
        _maxBytes = maxBytesPerFile;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var first = new FileStream(path, FileMode.CreateNew); // fail here, on the caller's thread
        _thread = new Thread(() => Run(first)) { IsBackground = true, Name = "WAV recorder" };
        _thread.Start();
    }

    /// <summary>Called on the audio thread; never blocks on the disk.</summary>
    public void Write(ReadOnlySpan<float> interleaved)
    {
        if (_closed) return;
        try { if (_queue.TryAdd(interleaved.ToArray())) Interlocked.Add(ref _frames, interleaved.Length / 2); }
        catch (InvalidOperationException) { } // stopped at the same moment
    }

    private void Run(FileStream file)
    {
        try
        {
            long data = 0, lastHeader = 0;
            int part = 1;
            Header(file, 0);
            foreach (var block in _queue.GetConsumingEnumerable())
            {
                if (data + block.Length * 3 > _maxBytes)
                {
                    Header(file, data);
                    file.Dispose();
                    part++;
                    file = new FileStream(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_path))!,
                        $"{Path.GetFileNameWithoutExtension(_path)}_part{part}.wav"), FileMode.CreateNew);
                    Header(file, 0);
                    data = lastHeader = 0;
                }
                var bytes = new byte[block.Length * 3];
                for (int i = 0; i < block.Length; i++)
                {
                    int v = (int)(Math.Clamp(block[i], -1f, 1f) * 8388607f);
                    bytes[i * 3] = (byte)v; bytes[i * 3 + 1] = (byte)(v >> 8); bytes[i * 3 + 2] = (byte)(v >> 16);
                }
                file.Write(bytes);
                data += bytes.Length;
                if (data - lastHeader > SynthEngine.SampleRate * 6) { Header(file, data); lastHeader = data; }
            }
            Header(file, data);
        }
        catch (Exception e) { Error = e; _closed = true; }
        finally { file.Dispose(); }
    }

    private static void Header(FileStream f, long data)
    {
        const int rate = SynthEngine.SampleRate;
        f.Position = 0;
        var w = new BinaryWriter(f);
        w.Write("RIFF"u8); w.Write((uint)(36 + data)); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 6); w.Write((short)6); w.Write((short)24);
        w.Write("data"u8); w.Write((uint)data);
        w.Flush();
        f.Position = 44 + data;
        f.Flush();
    }

    /// <summary>Finishes writing and closes the file.</summary>
    public void Dispose()
    {
        _closed = true;
        _queue.CompleteAdding();
        _thread.Join();
    }
}
