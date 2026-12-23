using System.Collections.Generic;

namespace SquadTunes
{
    // Remembers the user's own speaker and microphone, and brings them back if Windows moves the default to the cable.
    // Windows keeps three defaults (general, media, calls) for each direction, so there are six places.
    sealed class DeviceGuard
    {
        public readonly string[] Last = new string[6];

        // Returns the device to restore, or null when nothing has to change.
        public string Check(int place, string current, List<string> real)
        {
            if (current != null && real.Contains(current)) { Last[place] = current; return null; }
            if (current == null) return null;
            if (Last[place] != null && real.Contains(Last[place])) return Last[place];
            return real.Count == 1 ? real[0] : null; // several unknown devices: let the user choose
        }
    }
}
