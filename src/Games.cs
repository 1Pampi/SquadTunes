namespace SquadTunes
{
    // Tells games from other programs by where they are installed. Only games are connected by themselves,
    // so that music never reaches a work call because a browser opened the microphone.
    static class Games
    {
        static readonly string[] Folders = { "\\steamapps\\common\\", "\\epic games\\", "\\riot games\\", "\\roblox\\", "\\xboxgames\\", "\\ubisoft game launcher\\games\\", "\\ea games\\", "\\gog galaxy\\games\\", "\\gog games\\", "\\rockstar games\\" };

        // Also accepts Windows' name of a sound session, which contains the program's path. The game's process is never opened.
        public static bool IsGame(string path)
        {
            if (path == null) return false;
            path = path.ToLowerInvariant();
            if (path.Contains("\\launcher\\") || path.Contains("\\riot client\\")) return false;
            foreach (string f in Folders) if (path.Contains(f)) return true;
            return false;
        }
    }
}
