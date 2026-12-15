// Estimates how long a mic's battery will last from how fast it has been draining.
using System;
using System.Collections.Generic;

namespace MicPulse
{
    sealed class DrainEstimator
    {
        struct Sample { public DateTime Time; public int Battery; public bool Initial; }

        static readonly TimeSpan Window = TimeSpan.FromMinutes(90), OfflineReset = TimeSpan.FromMinutes(3);
        readonly List<Sample> samples = new List<Sample>();
        DateTime? offlineSince;

        // Records a reading. Only changes of the percentage are kept.
        public void Add(int battery, DateTime now)
        {
            offlineSince = null;
            bool initial = samples.Count == 0;
            if (samples.Count > 0)
            {
                int last = samples[samples.Count - 1].Battery;
                if (battery == last) return;
                if (battery > last) { samples.Clear(); initial = false; }   // charged or swapped: start over
            }
            samples.Add(new Sample { Time = now, Battery = battery, Initial = initial });
            // Keep the last 90 minutes so the estimate follows the current load.
            while (samples.Count > 3 && now - samples[1].Time > Window) samples.RemoveAt(0);
        }

        // The mic is not reporting. After a few minutes the history no longer applies.
        public void Missing(DateTime now)
        {
            if (!offlineSince.HasValue) offlineSince = now;
            else if (now - offlineSince.Value > OfflineReset) samples.Clear();
        }

        // Null until at least 2% have been lost over a few observed minutes.
        public TimeSpan? Remaining(DateTime now)
        {
            if (samples.Count < 2) return null;
            int start = 0;
            while (start < samples.Count && samples[start].Initial) start++;   // the first reading is not a real change point
            if (start >= samples.Count - 1) return null;
            Sample from = samples[start], to = samples[samples.Count - 1];
            double minutes = (to.Time - from.Time).TotalMinutes;
            int drop = from.Battery - to.Battery;
            if (drop < 2 || minutes < 3) return null;
            double left = to.Battery / (drop / minutes);
            return TimeSpan.FromMinutes(Math.Min(left, 48 * 60));
        }
    }
}
