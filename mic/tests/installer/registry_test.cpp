// Installs on a made-up microphone in the real registry and removes it again. Only for throw-away
// machines (GitHub Actions): needs an administrator and SQUADTUNES_THROWAWAY_PC=1.
#include <windows.h>

#include <gtest/gtest.h>

#include <map>
#include <string>

#include "somike/installer/system_install.h"

using namespace somike;
using namespace somike::installer;

namespace {

std::map<std::wstring, reg::RawValue> Dump(const EndpointId& id) {
    std::map<std::wstring, reg::RawValue> all;
    reg::Key key;
    if (FAILED(reg::Key::Open(HKEY_LOCAL_MACHINE, FxPropertiesKeyPath(id), KEY_READ | KEY_WOW64_64KEY, key))) return all;
    wchar_t name[512];
    for (DWORD i = 0;; ++i) {
        DWORD length = 512;
        if (::RegEnumValueW(key.get(), i, name, &length, nullptr, nullptr, nullptr, nullptr) != ERROR_SUCCESS) break;
        all[name] = *key.ReadRaw(name);
    }
    return all;
}

}  // namespace

TEST(Registry, RemovingPutsEveryValueBack) {
    if (::GetEnvironmentVariableW(L"SQUADTUNES_THROWAWAY_PC", nullptr, 0) == 0) GTEST_SKIP() << "only on a throw-away machine";
    ASSERT_EQ(EnableInstallerPrivileges(), S_OK);
    const EndpointId id = *ParseEndpointId(L"{0.0.1.00000000}.{5f0e7c0e-1111-4222-8333-444455556666}");

    // A microphone with Voice Clarity linked and enhancements switched off.
    {
        reg::Key key;
        ASSERT_EQ(reg::Key::CreateForRestore(HKEY_LOCAL_MACHINE, FxPropertiesKeyPath(id), key), S_OK);
        ASSERT_EQ(key.WriteString(fx::kEffectPack, L"SWD\\DRIVERENUM\\VoiceClarity"), S_OK);
        ASSERT_EQ(key.WriteDword(fx::kDisableSysFx, 1), S_OK);
        ASSERT_EQ(key.WriteString(L"{00000000-0000-0000-0000-000000000001},1", L"not ours"), S_OK);
    }
    const auto before = Dump(id);
    ASSERT_EQ(before.size(), 3u);

    for (int round = 0; round < 2; ++round) {  // installing twice must not lose the first backup
        const FxSnapshot now = ReadFxSnapshot(id);
        Report report;
        ASSERT_EQ(ApplyInstallPlan(id, now, PlanInstall(now, Strategy::Auto), Strategy::Auto, report), S_OK);
        const FxSnapshot after = ReadFxSnapshot(id);
        EXPECT_EQ(QueryInstallState(after), InstallState::InstalledEndpointEffect);
        EXPECT_FALSE(after.Has(fx::kEffectPack));
        EXPECT_FALSE(after.EffectsDisabled());
    }

    Report report;
    ASSERT_EQ(RestoreEndpoint(id, report), S_OK);
    EXPECT_TRUE(Dump(id) == before);
    EXPECT_FALSE(HasBackup(id));
    (void)::RegDeleteTreeW(HKEY_LOCAL_MACHINE, EndpointKeyPath(id).c_str());
}
