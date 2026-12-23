// The real C# sender (src/MicLink.cs) and the real DLL together, with a made-up microphone.
// Uses its own temporary %ProgramData%, so nothing is installed and no sound device is used.
#include <windows.h>
#include <audioenginebaseapo.h>
#include <audiomediatype.h>

#include <gtest/gtest.h>

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <numbers>
#include <string>
#include <vector>

#include "somike/common/guid.h"
#include "somike/common/mapped_file.h"
#include "somike/dsp/ring_writer.h"
#include "somike/protocol/apo_identity.h"
#include "somike/protocol/shared_ring.h"

namespace {

using namespace somike;
namespace proto = somike::protocol;

// src/MicLink.cs writes to these fixed places.
static_assert(offsetof(proto::RegionHeader, producer) == 64);
static_assert(offsetof(proto::ProducerBlock, heartbeat_ms) == 8);
static_assert(offsetof(proto::ProducerBlock, state) == 16);
static_assert(offsetof(proto::ProducerBlock, session) == 20);
static_assert(offsetof(proto::ProducerBlock, inject_gain_bits) == 24);
static_assert(offsetof(proto::ProducerBlock, mic_gain_bits) == 28);
static_assert(offsetof(proto::RegionHeader, consumer) == 128);

std::wstring Here() {
    wchar_t path[MAX_PATH];
    std::wstring s(path, ::GetModuleFileNameW(nullptr, path, MAX_PATH));
    return s.substr(0, s.find_last_of(L'\\') + 1);
}

class FloatType final : public IAudioMediaType {
public:
    FloatType(UINT32 rate, UINT32 channels) {
        format_.guidFormatType = {0x00000003, 0x0000, 0x0010, {0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71}};
        format_.dwSamplesPerFrame = channels;
        format_.dwBytesPerSampleContainer = 4;
        format_.dwValidBitsPerSample = 32;
        format_.fFramesPerSecond = static_cast<float>(rate);
        format_.dwChannelMask = 0;
    }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID, void** object) override { *object = nullptr; return E_NOINTERFACE; }
    ULONG STDMETHODCALLTYPE AddRef() override { return 2; }
    ULONG STDMETHODCALLTYPE Release() override { return 1; }
    HRESULT STDMETHODCALLTYPE IsCompressedFormat(BOOL* compressed) override { *compressed = FALSE; return S_OK; }
    HRESULT STDMETHODCALLTYPE IsEqual(IAudioMediaType*, DWORD*) override { return E_NOTIMPL; }
    const WAVEFORMATEX* STDMETHODCALLTYPE GetAudioFormat() override { return nullptr; }
    HRESULT STDMETHODCALLTYPE GetUncompressedAudioFormat(UNCOMPRESSEDAUDIOFORMAT* out) override { *out = format_; return S_OK; }

private:
    UNCOMPRESSEDAUDIOFORMAT format_{};
};

// One microphone stream with the effect on it.
class Microphone {
public:
    Microphone(UINT32 rate, UINT32 channels) : rate_(rate), channels_(channels), block_(rate / 100), type_(rate, channels) {}
    ~Microphone() {
        if (config_ != nullptr) { config_->UnlockForProcess(); config_->Release(); }
        if (rt_ != nullptr) rt_->Release();
        if (apo_ != nullptr) apo_->Release();
    }

    bool Open() {
        const HMODULE dll = ::LoadLibraryW((Here() + proto::kApoDllName).c_str());
        if (dll == nullptr) return false;
        using Get = HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**);
        const auto get = reinterpret_cast<Get>(::GetProcAddress(dll, "DllGetClassObject"));
        IClassFactory* factory = nullptr;
        if (get == nullptr || FAILED(get(guid::FromParts(proto::kApoClsid), __uuidof(IClassFactory), reinterpret_cast<void**>(&factory)))) return false;
        const HRESULT hr = factory->CreateInstance(nullptr, __uuidof(IAudioProcessingObject), reinterpret_cast<void**>(&apo_));
        factory->Release();
        if (FAILED(hr) || FAILED(apo_->Initialize(0, nullptr))) return false;
        if (FAILED(apo_->QueryInterface(__uuidof(IAudioProcessingObjectRT), reinterpret_cast<void**>(&rt_))) ||
            FAILED(apo_->QueryInterface(__uuidof(IAudioProcessingObjectConfiguration), reinterpret_cast<void**>(&config_)))) return false;
        APO_CONNECTION_DESCRIPTOR d{};
        d.u32MaxFrameCount = block_;
        d.pFormat = &type_;
        APO_CONNECTION_DESCRIPTOR* in = &d;
        APO_CONNECTION_DESCRIPTOR* out = &d;
        return SUCCEEDED(config_->LockForProcess(1, &in, 1, &out));
    }

    // 10 ms: speaks a 300 Hz tone into the microphone and keeps what comes out.
    void Step() {
        std::vector<float> buffer(static_cast<std::size_t>(block_) * channels_);
        for (UINT32 i = 0; i < block_; ++i, ++time_)
            for (UINT32 c = 0; c < channels_; ++c)
                buffer[static_cast<std::size_t>(i) * channels_ + c] = Voice(time_);
        spoken_ = buffer;
        APO_CONNECTION_PROPERTY p{};
        p.pBuffer = reinterpret_cast<UINT_PTR>(buffer.data());
        p.u32ValidFrameCount = block_;
        p.u32BufferFlags = BUFFER_VALID;
        APO_CONNECTION_PROPERTY* in = &p;
        APO_CONNECTION_PROPERTY* out = &p;
        rt_->APOProcess(1, &in, 1, &out);
        untouched = buffer == spoken_;
        for (UINT32 i = 0; i < block_; ++i) heard.push_back(buffer[static_cast<std::size_t>(i) * channels_]);
    }

    // How strong one tone is in the last `seconds`. Short windows, because following the
    // microphone's clock changes the pitch of the music very slightly.
    double Level(double hz, double seconds) const {
        const std::size_t window = rate_ / 20;
        const std::size_t windows = std::min(heard.size(), static_cast<std::size_t>(seconds * rate_)) / window;
        double sum = 0;
        for (std::size_t k = 0; k < windows; ++k) {
            double a = 0, b = 0;
            for (std::size_t i = 0; i < window; ++i) {
                const double w = 2 * std::numbers::pi * hz * static_cast<double>(i) / rate_;
                const double v = heard[heard.size() - (k + 1) * window + i];
                a += v * std::cos(w);
                b += v * std::sin(w);
            }
            sum += 2 * std::sqrt(a * a + b * b) / static_cast<double>(window);
        }
        return windows == 0 ? 0 : sum / static_cast<double>(windows);
    }

    std::vector<float> heard;
    bool untouched = false;

private:
    float Voice(std::uint64_t t) const { return static_cast<float>(0.2 * std::sin(2 * std::numbers::pi * 300.0 * static_cast<double>(t) / rate_)); }

    UINT32 rate_, channels_, block_;
    std::uint64_t time_ = 0;
    FloatType type_;
    std::vector<float> spoken_;
    IAudioProcessingObject* apo_ = nullptr;
    IAudioProcessingObjectRT* rt_ = nullptr;
    IAudioProcessingObjectConfiguration* config_ = nullptr;
};

class Link : public ::testing::Test {
protected:
    void SetUp() override {
        wchar_t temp[MAX_PATH];
        ::GetTempPathW(MAX_PATH, temp);
        root_ = std::wstring(temp) + L"squadtunes-mic-" + std::to_wstring(::GetCurrentProcessId());
        ::CreateDirectoryW(root_.c_str(), nullptr);
        ::CreateDirectoryW((root_ + L"\\" + proto::kDataDirectoryName).c_str(), nullptr);
        const std::wstring file = root_ + L"\\" + proto::kRingFileRelativePath;
        const HANDLE h = ::CreateFileW(file.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
        ASSERT_NE(h, INVALID_HANDLE_VALUE);
        LARGE_INTEGER size{};
        size.QuadPart = static_cast<LONGLONG>(proto::kRegionBytes);
        ::SetFilePointerEx(h, size, nullptr, FILE_BEGIN);
        ::SetEndOfFile(h);
        ::CloseHandle(h);
        ASSERT_EQ(ring_.Open(file, proto::kRegionBytes, win32::MappedFile::Access::ReadWrite), S_OK);
        ASSERT_TRUE(dsp::RingWriter(ring_.bytes()).valid());
        ::SetEnvironmentVariableW(L"ProgramData", root_.c_str());
    }

    void Send(const wchar_t* milliseconds) {
        std::wstring line = L"\"" + Here() + L"link-sender.exe\" " + milliseconds;
        STARTUPINFOW start{};
        start.cb = sizeof(start);
        ASSERT_TRUE(::CreateProcessW(nullptr, line.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &start, &sender_)) << "link-sender.exe is missing";
    }

    bool Streaming() { return dsp::InspectRing(ring_.bytes()).producer_streaming; }

    // Runs the microphones in real time.
    template <typename Until>
    void Run(std::vector<Microphone*> mics, ULONGLONG limit_ms, Until until) {
        LARGE_INTEGER f, start, now;
        ::QueryPerformanceFrequency(&f);
        ::QueryPerformanceCounter(&start);
        for (ULONGLONG done = 0; done < limit_ms && !until(); done += 10) {
            for (Microphone* m : mics) m->Step();
            // Never sleeps when it is late: one sleep can take 15 ms, longer than a whole step.
            for (;;) {
                ::QueryPerformanceCounter(&now);
                if (static_cast<ULONGLONG>((now.QuadPart - start.QuadPart) * 1000 / f.QuadPart) >= done + 10) break;
                ::Sleep(1);
            }
        }
    }

    std::wstring root_;
    win32::MappedFile ring_;
    PROCESS_INFORMATION sender_{};
};

TEST_F(Link, FriendsHearVoiceAndMusicAndNothingChangesWithoutMusic) {
    Microphone mono(48000, 1), stereo(44100, 2);
    ASSERT_TRUE(mono.Open());
    ASSERT_TRUE(stereo.Open());
    Run({&mono, &stereo}, 100, [] { return false; });
    EXPECT_TRUE(mono.untouched && stereo.untouched) << "the voice must pass unchanged while nothing is shared";

    Send(L"4000");
    Run({&mono, &stereo}, 15000, [&] { return Streaming(); });
    ASSERT_TRUE(Streaming());
    Run({&mono, &stereo}, 3000, [] { return false; });
    for (const Microphone* m : {&mono, &stereo}) {
        EXPECT_NEAR(m->Level(300, 2), 0.2, 0.01) << "voice";
        EXPECT_NEAR(m->Level(1000, 2), 0.3, 0.04) << "music";
    }
    const auto state = dsp::InspectRing(ring_.bytes()).consumer;
    std::printf("music level %.3f / %.3f, gaps %llu, jumps %llu\n", mono.Level(1000, 2), stereo.Level(1000, 2), state.underruns, state.resyncs);
    EXPECT_GT(state.frames_injected, 48000u);
    EXPECT_LE(state.underruns + state.resyncs, 2u) << "the music must not stutter";

    ::WaitForSingleObject(sender_.hProcess, 10000);
    Run({&mono, &stereo}, 100, [] { return false; });
    EXPECT_TRUE(mono.untouched && stereo.untouched) << "the voice must be unchanged again after sharing";
}

TEST_F(Link, ACrashOfTheAppNeverHarmsTheVoice) {
    Microphone mic(48000, 1);
    ASSERT_TRUE(mic.Open());
    Send(L"20000");
    Run({&mic}, 15000, [&] { return Streaming(); });
    Run({&mic}, 500, [] { return false; });
    ::TerminateProcess(sender_.hProcess, 1);
    ::WaitForSingleObject(sender_.hProcess, 5000);
    Run({&mic}, 800, [] { return false; });
    EXPECT_TRUE(mic.untouched);
}

}  // namespace
