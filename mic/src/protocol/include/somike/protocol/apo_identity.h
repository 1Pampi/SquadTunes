// Identity of the SquadTunes capture APO. Shared by the APO DLL (which reports it
// through GetRegistrationProperties) and the installer (which writes it to the
// registry), so both always agree.
#pragma once

#include <cstdint>

namespace somike::protocol {

// {AB6BB1AF-9C4C-45B3-A592-D08B57AE3885}: our own, so that Somike can be installed next to it
inline constexpr wchar_t kApoClsidString[] = L"{AB6BB1AF-9C4C-45B3-A592-D08B57AE3885}";

struct GuidParts {
    std::uint32_t data1;
    std::uint16_t data2;
    std::uint16_t data3;
    std::uint8_t data4[8];
};

inline constexpr GuidParts kApoClsid = {
    0xAB6BB1AF, 0x9C4C, 0x45B3, {0xA5, 0x92, 0xD0, 0x8B, 0x57, 0xAE, 0x38, 0x85}};

inline constexpr wchar_t kApoFriendlyName[] = L"SquadTunes Microphone Injector";
inline constexpr wchar_t kApoCopyright[] = L"Copyright (c) Somike and SquadTunes contributors";
inline constexpr wchar_t kApoDllName[] = L"squadtunes_mic.dll";

inline constexpr std::uint32_t kApoMajorVersion = 0;
inline constexpr std::uint32_t kApoMinorVersion = 1;

// APO_FLAG_INPLACE | APO_FLAG_DEFAULT, where APO_FLAG_DEFAULT =
// SAMPLESPERFRAME_MUST_MATCH | FRAMESPERSECOND_MUST_MATCH | BITSPERSAMPLE_MUST_MATCH.
// Verified against the SDK enum by a static_assert inside the APO.
inline constexpr std::uint32_t kApoFlags = 0x0000000F;

}  // namespace somike::protocol
