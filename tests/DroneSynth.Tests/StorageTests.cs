using DroneSynth.Core;

namespace DroneSynth.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-" + Guid.NewGuid());
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void PatchRoundTripsThroughJson()
    {
        var p = PresetStore.Factory[8];
        var q = Patch.FromJson(p.ToJson());
        Assert.Equal(p.Values, q.Values);
        Assert.Equal(p.Cables, q.Cables);
        Assert.Equal(p.Name, q.Name);
    }

    [Fact]
    public void BadPresetValuesAreRepaired()
    {
        var p = Patch.FromJson("""{"Name":"X","Values":{"Cutoff1":99,"LfoWave1":-4,"Nope":1},"Cables":[{"From":"Wave1Out","To":"Bogus","Level":1},{"From":"Wave1Out","To":"Wave2Out","Level":1}]}""");
        Assert.Equal(1, p[ParamId.Cutoff1]);
        Assert.Equal(0, p[ParamId.LfoWave1]);
        Assert.Empty(p.Cables);
    }

    [Fact]
    public void CablesFollowPatchBayRules()
    {
        var p = new Patch();
        Assert.False(p.Connect(Jack.Wave1Out, Jack.Wave2Out));
        Assert.True(p.Connect(Jack.Pwm1In, Jack.Wave1Out)); // either order
        Assert.True(p.Connect(Jack.Wave1Out, Jack.Pwm2In)); // outputs fan out
        Assert.True(p.Connect(Jack.Wave2Out, Jack.Pwm1In)); // inputs take one cable
        Assert.Equal(2, p.Cables.Count);
        Assert.True(p.Disconnect(Jack.Pwm1In));
        Assert.Single(p.Cables);
    }

    [Fact]
    public void UserPresetsSaveListLoadDelete()
    {
        var s = new PresetStore(_dir);
        Assert.Empty(s.UserPresets());
        var p = new Patch { Name = "../My: Drone" };
        p[ParamId.Reso1] = 0.77f;
        s.SaveUser(p);
        Assert.Equal(["My Drone"], s.UserPresets());
        Assert.Equal(0.77f, s.LoadUser("My Drone")[ParamId.Reso1]);
        s.DeleteUser("My Drone");
        Assert.Empty(s.UserPresets());
    }

    [Fact]
    public void DamagedSessionAndSettingsAreIgnored()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "last-session.json"), "{oops");
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "");
        var s = new PresetStore(_dir);
        Assert.Null(s.LoadSession());
        Assert.Empty(s.LoadSettings().MidiMap);
    }

    [Fact]
    public void RecorderWritesValidWavAndSplitsParts()
    {
        string f = Path.Combine(_dir, "a.wav");
        using (var r = new WavRecorder(f, 6000))
        {
            var block = Enumerable.Repeat(0.5f, 1000).ToArray(); // 500 frames, 3000 bytes
            for (int i = 0; i < 3; i++) r.Write(block);
        }
        var b = File.ReadAllBytes(f);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal(6000, BitConverter.ToInt32(b, 40));
        Assert.Equal(6044, b.Length);
        Assert.Equal(4194303, b[44] | b[45] << 8 | b[46] << 16);
        Assert.Equal(3044, new FileInfo(Path.Combine(_dir, "a_part2.wav")).Length);
    }

    [Fact]
    public void MidiParserHandlesRunningStatusClockAndSysEx()
    {
        var m = new MidiParser();
        var got = new List<MidiMessage>();
        foreach (byte b in new byte[] { 0x90, 60, 0xF8, 100, 62, 0, 0xF0, 1, 2, 0xF7, 5, 0xB0, 74, 64 })
            if (m.Feed(b, out var x)) got.Add(x);
        Assert.Equal([new(0x90, 60, 100), new(0x90, 62, 0), new(0xB0, 74, 64)], got);
        Assert.True(got[0].IsNoteOn); Assert.True(got[1].IsNoteOff); Assert.True(got[2].IsControlChange);
    }
}
