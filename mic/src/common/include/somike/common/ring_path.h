#pragma once

#include <string>

namespace somike::paths {

// %ProgramData%\SquadTunes
//
// Resolved from the environment instead of SHGetKnownFolderPath so the APO
// does not pull shell32.dll into audiodg.exe.
[[nodiscard]] std::wstring DataDirectory();

// %ProgramData%\SquadTunes\ring-v<version>.bin
[[nodiscard]] std::wstring RingFile();

// %ProgramData%\SquadTunes\apo.log
[[nodiscard]] std::wstring ApoLogFile();

}  // namespace somike::paths
