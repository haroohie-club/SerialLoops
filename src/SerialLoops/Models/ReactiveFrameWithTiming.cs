using System;
using ReactiveUI;
using SkiaSharp;

namespace SerialLoops.Models;

public class ReactiveFrameWithTiming(SKBitmap frame, int timing, Action timingChanged = null) : ReactiveObject
{
    public SKBitmap Frame { get; } = frame;

    public int Timing
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            timingChanged?.Invoke();
        }
    } = timing;
}
