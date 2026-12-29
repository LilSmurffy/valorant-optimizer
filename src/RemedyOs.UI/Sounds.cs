using System.Runtime.InteropServices;
using RemedyOs.Core;

namespace RemedyOs.UI;

internal enum Sound { Press, Select, Done, Problem }

/// <summary>Plays the sounds of RemedyOS, when the user wants them. They belong to the system sounds, so their slider in Windows makes them louder or quieter.</summary>
internal static class Sounds
{
    // Windows reads from this memory while it plays, so it must neither move nor go away
    private static readonly Dictionary<Sound, byte[]> Ready = [];

    public static void Play(Sound sound)
    {
        if (!App.Get<AppSettings>().Sounds) return;
        // The first sound wakes the sound card, and the window must not wait for that
        ThreadPool.QueueUserWorkItem(_ =>
        {
            lock (Ready)
            {
                if (!Ready.TryGetValue(sound, out var wave))
                {
                    var made = sound switch { Sound.Press => Tones.Press(), Sound.Select => Tones.Select(), Sound.Done => Tones.Done(), _ => Tones.Problem() };
                    made.CopyTo(Ready[sound] = wave = GC.AllocateUninitializedArray<byte>(made.Length, pinned: true), 0);
                }
                const uint Async = 0x1, NoDefault = 0x2, Memory = 0x4, SystemSounds = 0x20_0000;
                PlaySoundW(Marshal.UnsafeAddrOfPinnedArrayElement(wave, 0), 0, Async | NoDefault | Memory | SystemSounds);
            }
        });
    }

    [DllImport("winmm.dll")] private static extern int PlaySoundW(nint sound, nint module, uint flags);
}
