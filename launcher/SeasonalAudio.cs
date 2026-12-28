using System.IO;
using System.Media;
using System.Runtime.InteropServices;

namespace NexusLauncher;

internal static class SeasonalAudio
{
    private const uint SndAsync = 0x0001;
    private const uint SndLoop = 0x0008;
    private const uint SndFilename = 0x00020000;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool PlaySound(string? pszSound, IntPtr hmod, uint fdwSound);

    private static readonly string AudioPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NEXUS Launcher", "winter-theme.wav");

    public static void Play(float volume = 0.12f)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(AudioPath)!);
        CreateTrack(AudioPath, Math.Clamp(volume, 0f, 0.3f));
        if (!PlaySound(AudioPath, IntPtr.Zero, SndAsync | SndLoop | SndFilename))
            throw new InvalidOperationException("Windows не смог запустить фоновую мелодию.");
    }

    public static void Stop() => PlaySound(null, IntPtr.Zero, 0);

    private static void CreateTrack(string path, float volume)
    {
        const int sampleRate = 22050;
        const int seconds = 24;
        const int samples = sampleRate * seconds;
        var notes = new[] { 659.25, 783.99, 880.00, 783.99, 659.25, 587.33, 523.25, 587.33,
                            659.25, 783.99, 880.00, 1046.50, 987.77, 880.00, 783.99, 659.25 };
        var noteLength = sampleRate * 3 / 4;

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + samples * 2);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        writer.Write(samples * 2);

        for (var i = 0; i < samples; i++)
        {
            var time = (double)i / sampleRate;
            var beat = (i / noteLength) % notes.Length;
            var within = (i % noteLength) / (double)sampleRate;
            var frequency = notes[beat];
            var bellEnvelope = Math.Exp(-within * 2.8) * Math.Min(1.0, within * 28.0);
            var bell = Math.Sin(2 * Math.PI * frequency * time) * 0.52
                     + Math.Sin(2 * Math.PI * frequency * 2.756 * time) * 0.20
                     + Math.Sin(2 * Math.PI * frequency * 4.07 * time) * 0.08;
            var pad = Math.Sin(2 * Math.PI * (frequency / 2.0) * time) * 0.10
                    + Math.Sin(2 * Math.PI * (frequency / 1.5) * time) * 0.035;
            var fade = Math.Min(1.0, Math.Min(time / 1.2, (seconds - time) / 1.5));
            var value = (bell * bellEnvelope + pad) * volume * Math.Max(0, fade);
            var pcm = (short)Math.Clamp(value * short.MaxValue, short.MinValue, short.MaxValue);
            writer.Write(pcm);
        }
    }
}