using System.Diagnostics;
using AppBar.App.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AppBar.App.Bar;

/// <summary>
/// Pętla klatek tylko na czas animacji: <c>DwmFlush</c> (takt kompozytora, np. 144 Hz) → obsługa wiadomości → klatka.
/// Poza nią wątek śpi w <c>GetMessage</c> (0 % CPU).
/// </summary>
internal static unsafe class FrameClock
{
    /// <summary>Loguj liczbę klatek na sekundę w trakcie animacji (<c>--debug-fps</c>).</summary>
    public static bool DebugFps { get; set; }

    private const float MaxDtSeconds = 0.05f; // po zawieszeniu nie skaczemy o całą animację

    public static void RunWhile(Func<float, bool> frame)
    {
        var sw = Stopwatch.StartNew();
        double last = 0, fpsStart = 0, maxGap = 0, firstFrame = -1;
        int fpsFrames = 0, frames = 0;
        while (true)
        {
            PInvoke.DwmFlush();
            while (PInvoke.PeekMessage(out var m, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
            {
                if (m.message == PInvoke.WM_QUIT)
                {
                    PInvoke.PostQuitMessage((int)m.wParam.Value); // pętla główna też musi to zobaczyć
                    LogRun(frames, maxGap, firstFrame);
                    return;
                }
                PInvoke.TranslateMessage(&m);
                PInvoke.DispatchMessage(&m);
            }

            double now = sw.Elapsed.TotalSeconds;
            if (frames > 0) maxGap = Math.Max(maxGap, now - last);
            float dt = (float)Math.Min(now - last, MaxDtSeconds);
            last = now;

            if (DebugFps)
            {
                fpsFrames++;
                if (now - fpsStart >= 1)
                {
                    Log.Info($"fps {fpsFrames / (now - fpsStart):F0}");
                    fpsStart = now;
                    fpsFrames = 0;
                }
            }

            bool more = frame(dt);
            frames++;
            if (firstFrame < 0) firstFrame = sw.Elapsed.TotalSeconds;
            if (!more)
            {
                LogRun(frames, maxGap, firstFrame);
                return;
            }
        }
    }

    /// <summary>Podsumowanie jednej animacji: pierwsza klatka (od pobudki) i najdłuższa przerwa między klatkami.</summary>
    private static void LogRun(int frames, double maxGap, double firstFrame)
    {
        if (!DebugFps) return;
        Log.Info(FormattableString.Invariant(
            $"animacja: {frames} kl., pierwsza klatka po {firstFrame * 1000:F1} ms, najdłuższa przerwa {maxGap * 1000:F1} ms"));
    }
}
