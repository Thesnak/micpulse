// Watches the live peak level for two problems while a mic is live (connected and not muted):
// the signal hitting the ceiling (it will distort), and two minutes of silence.
using System;

namespace MicPulse
{
    enum AudioEvent { None, Clipping, Silent }

    sealed class AudioWatch
    {
        const double ClipDb = -1.0, SilenceDb = -80.0;
        static readonly TimeSpan ClipWindow = TimeSpan.FromSeconds(2), ClipCooldown = TimeSpan.FromSeconds(60);
        static readonly TimeSpan SilenceAfter = TimeSpan.FromMinutes(2), SilentCooldown = TimeSpan.FromMinutes(5);

        int clipHits;
        DateTime clipStart, lastClip = DateTime.MinValue, lastSilent = DateTime.MinValue;
        DateTime? silentSince;

        public void Reset() { clipHits = 0; silentSince = null; }

        // Call with each peak reading (dBFS). Returns what to warn about, if anything.
        public AudioEvent Feed(double peakDb, bool live, DateTime now)
        {
            if (!live) { Reset(); return AudioEvent.None; }

            if (peakDb >= ClipDb)
            {
                if (clipHits == 0 || now - clipStart > ClipWindow) { clipHits = 0; clipStart = now; }   // an old pop does not count
                // Four loud readings within two seconds is real clipping, not a single pop.
                if (++clipHits >= 4 && now - lastClip > ClipCooldown)
                {
                    lastClip = now; clipHits = 0;
                    return AudioEvent.Clipping;
                }
            }
            else if (now - clipStart > ClipWindow) clipHits = 0;

            if (peakDb < SilenceDb)
            {
                if (!silentSince.HasValue) silentSince = now;
                else if (now - silentSince.Value > SilenceAfter && now - lastSilent > SilentCooldown)
                {
                    lastSilent = now;
                    return AudioEvent.Silent;
                }
            }
            else silentSince = null;
            return AudioEvent.None;
        }
    }
}
