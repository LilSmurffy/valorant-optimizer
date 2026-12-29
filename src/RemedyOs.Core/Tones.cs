using System.Buffers.Binary;

namespace RemedyOs.Core;

/// <param name="At">When it begins, in seconds.</param>
/// <param name="Length">Until it cannot be heard any more, in seconds.</param>
public readonly record struct Note(double At, double Pitch, double Length);

/// <summary>The short sounds of RemedyOS. They are calculated from sine waves when they are first needed, so there is no recording and no file.</summary>
public static class Tones
{
    private const int Rate = 32000;
    private const double Attack = 0.004, EchoAfter = 0.055, Echo = 0.2;

    public static byte[] Press() => Wave(0.13, [new(0, 587, 0.09)]);
    public static byte[] Select() => Wave(0.12, [new(0, 784, 0.08), new(0.035, 1047, 0.11)]);
    public static byte[] Done() => Wave(0.17, [new(0, 523, 0.4), new(0.09, 784, 0.4), new(0.18, 1175, 0.5)]);
    public static byte[] Problem() => Wave(0.16, [new(0, 392, 0.25), new(0.12, 311, 0.35)]);

    /// <summary>A whole wave file in memory: one channel, 16 bits.</summary>
    /// <param name="loudness">Of one note, from 0 to 1.</param>
    internal static byte[] Wave(double loudness, ReadOnlySpan<Note> notes)
    {
        var end = 0.0;
        foreach (var note in notes) end = Math.Max(end, note.At + note.Length);
        var samples = new double[(int)((end + EchoAfter) * Rate)];
        foreach (var note in notes)
        {
            var phase = 0.0;
            var count = (int)(note.Length * Rate);
            for (var i = 0; i < count; i++)
            {
                var time = (double)i / Rate;
                // Glides up into its pitch at the start, like a bubble, and then fades evenly to nothing
                phase += Math.Tau * note.Pitch * (1 - 0.18 * Math.Exp(-time / 0.012)) / Rate;
                var strength = Math.Min(time / Attack, 1) * Math.Exp(-5 * time / note.Length) * (1 - (double)i / count);
                samples[(int)(note.At * Rate) + i] += loudness * strength * (Math.Sin(phase) + 0.18 * Math.Sin(2 * phase));
            }
        }
        var delay = (int)(EchoAfter * Rate);
        for (var i = samples.Length - 1; i >= delay; i--) samples[i] += Echo * samples[i - delay];

        const int Header = 44;
        var bytes = new byte[Header + samples.Length * 2];
        var file = bytes.AsSpan();
        "RIFF"u8.CopyTo(file); "WAVEfmt "u8.CopyTo(file[8..]); "data"u8.CopyTo(file[36..]);
        foreach (var (at, value) in new[] { (4, bytes.Length - 8), (16, 16), (20, 1 | 1 << 16), (24, Rate), (28, Rate * 2), (32, 2 | 16 << 16), (40, samples.Length * 2) }) BinaryPrimitives.WriteInt32LittleEndian(file[at..], value);
        for (var i = 0; i < samples.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(file[(Header + i * 2)..], (short)(Math.Clamp(samples[i], -1, 1) * short.MaxValue));
        return bytes;
    }
}
