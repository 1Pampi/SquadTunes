#include <windows.h>

#include <string>
#include <vector>

#include "somike/common/hresult.h"
#include "somike/installer/system_install.h"

namespace somike::installer {

namespace {

class ServiceHandle {
public:
    explicit ServiceHandle(SC_HANDLE handle) noexcept : handle_(handle) {}
    ~ServiceHandle() {
        if (handle_ != nullptr) {
            ::CloseServiceHandle(handle_);
        }
    }
    ServiceHandle(const ServiceHandle&) = delete;
    ServiceHandle& operator=(const ServiceHandle&) = delete;

    [[nodiscard]] SC_HANDLE get() const noexcept { return handle_; }
    explicit operator bool() const noexcept { return handle_ != nullptr; }

private:
    SC_HANDLE handle_;
};

HRESULT WaitForState(SC_HANDLE service, DWORD wanted, DWORD timeout_ms) {
    const ULONGLONG deadline = ::GetTickCount64() + timeout_ms;
    for (;;) {
        SERVICE_STATUS status{};
        if (!::QueryServiceStatus(service, &status)) {
            return win32::LastErrorAsHResult();
        }
        if (status.dwCurrentState == wanted) {
            return S_OK;
        }
        if (::GetTickCount64() > deadline) {
            return HRESULT_FROM_WIN32(ERROR_SERVICE_REQUEST_TIMEOUT);
        }
        ::Sleep(200);
    }
}

// Running services that need Windows Audio (Realtek installs one), in the order to stop them.
HRESULT RunningDependents(SC_HANDLE service, std::vector<std::wstring>& names) {
    DWORD bytes = 0;
    DWORD count = 0;
    if (::EnumDependentServicesW(service, SERVICE_ACTIVE, nullptr, 0, &bytes, &count)) {
        return S_OK;  // none
    }
    if (::GetLastError() != ERROR_MORE_DATA) {
        return win32::LastErrorAsHResult();
    }
    std::vector<ENUM_SERVICE_STATUSW> list(bytes / sizeof(ENUM_SERVICE_STATUSW) + 1);
    if (!::EnumDependentServicesW(service, SERVICE_ACTIVE, list.data(),
                                  static_cast<DWORD>(list.size() * sizeof(ENUM_SERVICE_STATUSW)),
                                  &bytes, &count)) {
        return win32::LastErrorAsHResult();
    }
    for (DWORD i = 0; i < count; ++i) {
        names.emplace_back(list[i].lpServiceName);
    }
    return S_OK;
}

HRESULT StopService(SC_HANDLE service) {
    SERVICE_STATUS status{};
    if (!::ControlService(service, SERVICE_CONTROL_STOP, &status)) {
        const DWORD error = ::GetLastError();
        if (error != ERROR_SERVICE_NOT_ACTIVE) {
            return HRESULT_FROM_WIN32(error);
        }
    }
    return WaitForState(service, SERVICE_STOPPED, 20000);
}

HRESULT StartServiceAgain(SC_HANDLE service) {
    if (!::StartServiceW(service, 0, nullptr) &&
        ::GetLastError() != ERROR_SERVICE_ALREADY_RUNNING) {
        return win32::LastErrorAsHResult();
    }
    return WaitForState(service, SERVICE_RUNNING, 20000);
}

}  // namespace

HRESULT RestartAudioService(Report& report, const std::function<HRESULT()>& while_stopped) {
    ServiceHandle manager(::OpenSCManagerW(nullptr, nullptr, SC_MANAGER_CONNECT));
    if (!manager) {
        return win32::LastErrorAsHResult();
    }
    ServiceHandle service(::OpenServiceW(manager.get(), L"Audiosrv",
                                         SERVICE_STOP | SERVICE_START | SERVICE_QUERY_STATUS |
                                             SERVICE_ENUMERATE_DEPENDENTS));
    if (!service) {
        return win32::LastErrorAsHResult();
    }

    std::vector<std::wstring> dependents;
    if (const HRESULT hr = RunningDependents(service.get(), dependents); FAILED(hr)) {
        return hr;
    }

    HRESULT result = S_OK;
    std::vector<std::wstring> stopped;
    for (const std::wstring& name : dependents) {
        ServiceHandle dependent(::OpenServiceW(manager.get(), name.c_str(),
                                               SERVICE_STOP | SERVICE_QUERY_STATUS));
        result = dependent ? StopService(dependent.get()) : win32::LastErrorAsHResult();
        if (FAILED(result)) {
            report.push_back(L"Could not stop the service " + name + L", which needs Windows Audio.");
            break;
        }
        stopped.push_back(name);
    }
    if (SUCCEEDED(result)) {
        result = StopService(service.get());
    }
    if (SUCCEEDED(result) && while_stopped) {
        result = while_stopped();
    }

    // Whatever happened above, everything that was stopped is started again.
    const HRESULT started = StartServiceAgain(service.get());
    for (auto name = stopped.rbegin(); name != stopped.rend(); ++name) {
        ServiceHandle dependent(::OpenServiceW(manager.get(), name->c_str(),
                                               SERVICE_START | SERVICE_QUERY_STATUS));
        if (!dependent || FAILED(StartServiceAgain(dependent.get()))) {
            report.push_back(L"Could not start the service " + *name + L" again; a reboot does.");
        }
    }
    if (FAILED(result)) {
        return result;
    }
    if (FAILED(started)) {
        return started;
    }
    report.emplace_back(L"Windows Audio service restarted.");
    return S_OK;
}

}  // namespace somike::installer
