using System;

namespace SquadTunes
{
    // Joins two audio devices that run on slightly different clocks.
    // Keeps a small steady delay by playing up to 0.3% faster or slower, which is not audible.
    sealed class DriftBuffer
    {
        readonly object gate = new object();
        readonly float[] ring;
        readonly int channels, capacity, target, max;
        long written, readFrame;
        double fraction, average;
        bool primed;

        public DriftBuffer(int channels, int targetFrames)
        {
            this.channels = channels;
            target = targetFrames;
            max = targetFrames * 4;
            capacity = 16384;
            ring = new float[capacity * channels];
        }

        public int Fill { get { lock (gate) return (int)(written - readFrame); } }

        public void Clear() { lock (gate) { readFrame = written; primed = false; fraction = 0; } }

        public void Write(float[] data, int frames)
        {
            lock (gate)
            {
                for (int i = 0; i < frames; i++)
                {
                    int slot = (int)((written + i) % capacity) * channels;
                    for (int c = 0; c < channels; c++) ring[slot + c] = data[i * channels + c];
                }
                written += frames;
                if (written - readFrame > max) readFrame = written - target; // too late to be useful: skip ahead
            }
        }

        // Always fills "frames" frames; returns false when it had to output silence.
        public bool Read(float[] output, int frames)
        {
            lock (gate)
            {
                int fill = (int)(written - readFrame);
                if (!primed && fill >= Math.Max(target, frames + 8)) { primed = true; average = fill; }
                if (primed && fill < frames * 1.004 + 4) primed = false;
                if (!primed) { Array.Clear(output, 0, frames * channels); return false; }

                average += (fill - average) * 0.02;
                double step = 1 + Math.Max(-0.003, Math.Min(0.003, (average - target) / target * 0.01));
                for (int i = 0; i < frames; i++)
                {
                    int a = Slot(0), b = Slot(1), c = Slot(2), d = Slot(3);
                    float t = (float)fraction;
                    for (int ch = 0; ch < channels; ch++)
                    {
                        float p0 = ring[a + ch], p1 = ring[b + ch], p2 = ring[c + ch], p3 = ring[d + ch];
                        output[i * channels + ch] = p1 + 0.5f * t * (p2 - p0 +
                            t * (2 * p0 - 5 * p1 + 4 * p2 - p3 + t * (3 * (p1 - p2) + p3 - p0)));
                    }
                    fraction += step;
                    int whole = (int)fraction;
                    readFrame += whole;
                    fraction -= whole;
                }
                return true;
            }
        }

        int Slot(int offset) { return (int)((readFrame + offset) % capacity) * channels; }
    }

    // Music + microphone -> what friends hear. No allocations: runs on the audio thread.
    sealed class Mixer
    {
        public const float MusicCeiling = 0.5f, TotalCeiling = 0.98f, DuckGain = 0.35f;
        const float Rate = 48000f;

        public volatile float MusicGain = 0.2f, MicGain = 1f;
        public volatile bool MusicOn, MicOn = true, Duck = true;
        public volatile float MusicLevel, MicLevel;
        public volatile bool Speaking;

        float music, mic, duck = 1, musicEnv, totalEnv, floor = 0.001f;
        int hold;

        static float Clean(float x) { return x > -64f && x < 64f ? x : 0f; } // also rejects NaN
        static float Coef(float seconds) { return 1f - (float)Math.Exp(-1f / (seconds * Rate)); }
        static readonly float Smooth = Coef(0.02f), DuckDown = Coef(0.04f), DuckUp = Coef(0.3f), Release = Coef(0.2f);

        // clip: a sound of the user's board, or null. It is not changed by the music volume, and the music steps back for it.
        public void Process(float[] app, float[] voice, float[] output, int frames, float[] clip = null)
        {
            double sum = 0;
            for (int i = 0; i < frames; i++) { voice[i] = Clean(voice[i]); sum += voice[i] * voice[i]; }
            DetectSpeech((float)Math.Sqrt(sum / Math.Max(1, frames)), frames);

            float musicTarget = MusicOn ? MusicGain : 0f, micTarget = MicOn ? MicGain : 0f;
            bool lower = clip != null || (Duck && MicOn && Speaking);
            float duckTarget = lower ? DuckGain : 1f, duckCoef = lower ? DuckDown : DuckUp;
            float musicPeak = 0, micPeak = 0;

            for (int i = 0; i < frames; i++)
            {
                music += (musicTarget - music) * Smooth + 1e-15f;
                mic += (micTarget - mic) * Smooth + 1e-15f;
                duck += (duckTarget - duck) * duckCoef;

                float g = music * duck;
                float l = Clean(app[2 * i]) * g, r = Clean(app[2 * i + 1]) * g;
                if (clip != null) { l += clip[2 * i]; r += clip[2 * i + 1]; }
                float limit = Limit(ref musicEnv, Math.Max(Math.Abs(l), Math.Abs(r)), MusicCeiling);
                l *= limit; r *= limit;
                musicPeak = Math.Max(musicPeak, Math.Max(Math.Abs(l), Math.Abs(r)));

                float v = voice[i] * mic;
                micPeak = Math.Max(micPeak, Math.Abs(v));
                l += v; r += v;
                limit = Limit(ref totalEnv, Math.Max(Math.Abs(l), Math.Abs(r)), TotalCeiling);
                output[2 * i] = l * limit;
                output[2 * i + 1] = r * limit;
            }
            MusicLevel = Math.Max(musicPeak, MusicLevel * 0.9f);
            MicLevel = Math.Max(micPeak, MicLevel * 0.9f);
        }

        static float Limit(ref float envelope, float peak, float ceiling)
        {
            envelope = peak > envelope ? peak : envelope + (peak - envelope) * Release + 1e-15f; // avoids slow denormal maths
            return envelope > ceiling ? ceiling / envelope : 1f;
        }

        // Follows the room's background noise so that it works with quiet and loud microphones.
        void DetectSpeech(float rms, int frames)
        {
            floor = rms < floor ? Math.Max(rms, 0.0002f) : Math.Min(floor * (1 + 0.05f * frames / Rate), 0.02f);
            if (rms > Math.Max(floor * 4f, 0.004f)) hold = (int)(Rate * 0.5f);
            else if (hold > 0) hold -= frames;
            Speaking = hold > 0;
        }
    }

    // Windows lowers the captured copy together with what the user hears, so the copy is raised back by the same amount.
    // "Only friends hear" is the same thing with a volume 80 dB lower.
    static class Whisper
    {
        public const float Quiet = 0.0001f;

        public static void Compensate(float[] data, int count, float gain)
        {
            if (gain <= 1f) return;
            float peak = 0;
            for (int i = 0; i < count; i++) peak = Math.Max(peak, Math.Abs(data[i]));
            if (peak * gain > 1.5f) return; // this block was not lowered; raising it would blast everyone
            for (int i = 0; i < count; i++) data[i] *= gain;
        }
    }
}
