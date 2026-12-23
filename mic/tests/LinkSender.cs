using System;
using System.Threading;

// Started by link_test.cpp: sends a 1000 Hz tone for the given number of milliseconds.
static class LinkSender
{
    static int Main(string[] args)
    {
        using (var link = SquadTunes.MicLink.Open())
        {
            if (link == null) return 1;
            long t = 0;
            link.Start(delegate(float[] data, int frames)
            {
                for (int i = 0; i < frames; i++, t++) data[i * 2] = data[i * 2 + 1] = (float)(0.3 * Math.Sin(2 * Math.PI * 1000 * t / 48000));
            });
            Thread.Sleep(int.Parse(args[0]));
        }
        return 0;
    }
}
