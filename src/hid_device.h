// SPDX-License-Identifier: MPL-2.0
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at
// https://mozilla.org/MPL/2.0/.
//
// hid_device.h — Перечисление DualSense, обёртка Win32 HID (overlapped I/O) и точный таймер.
#pragma once
#include <windows.h>
#include <setupapi.h>
extern "C" {
#include <hidsdi.h>
#include <hidpi.h>
}
#include <mmsystem.h>

#include <algorithm>
#include <cstdint>
#include <cwctype>
#include <mutex>
#include <string>
#include <vector>

namespace ds5 {

struct DeviceInfo {
    std::wstring path;
    USHORT vid = 0, pid = 0;
    std::wstring product;
    bool bluetooth = false;
    USHORT inLen = 0, outLen = 0, featLen = 0;
    std::wstring instanceId;   // ruta de instancia (la que usa HidHide)
};

inline bool isDualSense(USHORT vid, USHORT pid) {
    return vid == 0x054C && (pid == 0x0CE6 || pid == 0x0DF2);  // DualSense / DualSense Edge
}

inline std::vector<DeviceInfo> enumerateDualSense() {
    std::vector<DeviceInfo> found;
    GUID hidGuid;
    HidD_GetHidGuid(&hidGuid);
    HDEVINFO devs = SetupDiGetClassDevsW(&hidGuid, nullptr, nullptr, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
    if (devs == INVALID_HANDLE_VALUE) return found;

    SP_DEVICE_INTERFACE_DATA ifd{};
    ifd.cbSize = sizeof(ifd);
    for (DWORD i = 0; SetupDiEnumDeviceInterfaces(devs, nullptr, &hidGuid, i, &ifd); ++i) {
        DWORD need = 0;
        SetupDiGetDeviceInterfaceDetailW(devs, &ifd, nullptr, 0, &need, nullptr);
        if (!need) continue;
        std::vector<uint8_t> raw(need);
        auto* det = reinterpret_cast<SP_DEVICE_INTERFACE_DETAIL_DATA_W*>(raw.data());
        det->cbSize = sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W);
        SP_DEVINFO_DATA devInfo{};
        devInfo.cbSize = sizeof(devInfo);
        if (!SetupDiGetDeviceInterfaceDetailW(devs, &ifd, det, need, nullptr, &devInfo)) continue;
        wchar_t instBuf[512] = {};
        std::wstring instanceId;
        if (SetupDiGetDeviceInstanceIdW(devs, &devInfo, instBuf, 512, nullptr)) instanceId = instBuf;

        HANDLE h = CreateFileW(det->DevicePath, 0, FILE_SHARE_READ | FILE_SHARE_WRITE,
                               nullptr, OPEN_EXISTING, 0, nullptr);
        if (h == INVALID_HANDLE_VALUE) continue;

        HIDD_ATTRIBUTES attr{};
        attr.Size = sizeof(attr);
        if (HidD_GetAttributes(h, &attr) && isDualSense(attr.VendorID, attr.ProductID)) {
            DeviceInfo di;
            di.path = det->DevicePath;
            di.instanceId = instanceId;
            di.vid = attr.VendorID;
            di.pid = attr.ProductID;
            wchar_t name[128] = {};
            if (HidD_GetProductString(h, name, sizeof(name))) di.product = name;
            PHIDP_PREPARSED_DATA pp = nullptr;
            if (HidD_GetPreparsedData(h, &pp)) {
                HIDP_CAPS caps{};
                if (HidP_GetCaps(pp, &caps) == HIDP_STATUS_SUCCESS) {
                    di.inLen = caps.InputReportByteLength;
                    di.outLen = caps.OutputReportByteLength;
                    di.featLen = caps.FeatureReportByteLength;
                }
                HidD_FreePreparsedData(pp);
            }
            std::wstring low = di.path;
            std::transform(low.begin(), low.end(), low.begin(), [](wchar_t c) { return wchar_t(std::towlower(c)); });
            // GUID del servicio HID de Bluetooth clásico, o reportes de entrada > 64 bytes
            di.bluetooth = low.find(L"00001124-0000-1000-8000-00805f9b34fb") != std::wstring::npos || di.inLen > 64;
            found.push_back(di);
        }
        CloseHandle(h);
    }
    SetupDiDestroyDeviceInfoList(devs);
    return found;
}

class HidDevice {
public:
    ~HidDevice() { close(); }

    bool open(const DeviceInfo& di) {
        info_ = di;
        h_ = CreateFileW(di.path.c_str(), GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                         nullptr, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, nullptr);
        if (h_ == INVALID_HANDLE_VALUE) return false;
        wev_ = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        rev_ = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        return wev_ && rev_;
    }

    void close() {
        if (h_ != INVALID_HANDLE_VALUE) { CancelIo(h_); CloseHandle(h_); h_ = INVALID_HANDLE_VALUE; }
        if (wev_) { CloseHandle(wev_); wev_ = nullptr; }
        if (rev_) { CloseHandle(rev_); rev_ = nullptr; }
    }

    bool enableFullMode() {
        std::vector<uint8_t> buf(std::max<USHORT>(info_.featLen, 64), 0);
        buf[0] = 0x05;
        bool ok = HidD_GetFeature(h_, buf.data(), ULONG(buf.size())) != FALSE;
        HidD_FlushQueue(h_);
        return ok;
    }

    int readReportId(DWORD timeoutMs) {
        std::vector<uint8_t> buf(std::max<USHORT>(info_.inLen, 80), 0);
        OVERLAPPED ov{};
        ov.hEvent = rev_;
        ResetEvent(rev_);
        DWORD n = 0;
        if (!ReadFile(h_, buf.data(), DWORD(info_.inLen ? info_.inLen : buf.size()), nullptr, &ov) &&
            GetLastError() != ERROR_IO_PENDING) return -1;
        if (WaitForSingleObject(rev_, timeoutMs) != WAIT_OBJECT_0) {
            CancelIoEx(h_, &ov);
            GetOverlappedResult(h_, &ov, &n, TRUE);
            return -1;
        }
        if (!GetOverlappedResult(h_, &ov, &n, FALSE) || n == 0) return -1;
        return buf[0];
    }

    int readReport(std::vector<uint8_t>& buf, DWORD timeoutMs) {
        size_t want = info_.inLen ? info_.inLen : 80;
        if (buf.size() < want) buf.resize(want);
        OVERLAPPED ov{};
        ov.hEvent = rev_;
        ResetEvent(rev_);
        DWORD n = 0;
        if (!ReadFile(h_, buf.data(), DWORD(want), nullptr, &ov) && GetLastError() != ERROR_IO_PENDING) return -1;
        if (WaitForSingleObject(rev_, timeoutMs) != WAIT_OBJECT_0) {
            CancelIoEx(h_, &ov);
            GetOverlappedResult(h_, &ov, &n, TRUE);
            return 0;
        }
        if (!GetOverlappedResult(h_, &ov, &n, FALSE)) return -1;
        return int(n);
    }

    bool getFeature(uint8_t id, std::vector<uint8_t>& out) {
        out.assign(std::max<USHORT>(info_.featLen, 64), 0);
        out[0] = id;
        return HidD_GetFeature(h_, out.data(), ULONG(out.size())) != FALSE;
    }

    bool write(const uint8_t* data, size_t len, bool useSetOutputReport, DWORD timeoutMs, DWORD* elapsedUs = nullptr) {
        std::lock_guard<std::mutex> lk(writeMu_);
        size_t total = std::max<size_t>(len, info_.outLen);
        if (scratch_.size() != total) scratch_.assign(total, 0);
        std::copy(data, data + len, scratch_.begin());
        std::fill(scratch_.begin() + len, scratch_.end(), 0);

        LARGE_INTEGER t0, t1, fq;
        QueryPerformanceCounter(&t0);
        bool ok;
        if (useSetOutputReport) {
            ok = HidD_SetOutputReport(h_, scratch_.data(), ULONG(total)) != FALSE;
        } else {
            OVERLAPPED ov{};
            ov.hEvent = wev_;
            ResetEvent(wev_);
            DWORD n = 0;
            ok = WriteFile(h_, scratch_.data(), DWORD(total), nullptr, &ov) != FALSE;
            if (!ok && GetLastError() == ERROR_IO_PENDING) {
                if (WaitForSingleObject(wev_, timeoutMs) == WAIT_OBJECT_0) {
                    ok = GetOverlappedResult(h_, &ov, &n, FALSE) != FALSE;
                } else {
                    CancelIoEx(h_, &ov);
                    GetOverlappedResult(h_, &ov, &n, TRUE);
                    SetLastError(WAIT_TIMEOUT);
                    ok = false;
                }
            }
        }
        DWORD err = ok ? 0 : GetLastError();
        QueryPerformanceCounter(&t1);
        QueryPerformanceFrequency(&fq);
        if (elapsedUs) *elapsedUs = DWORD((t1.QuadPart - t0.QuadPart) * 1000000 / fq.QuadPart);
        if (!ok) SetLastError(err);
        return ok;
    }

    const DeviceInfo& info() const { return info_; }

private:
    DeviceInfo info_;
    HANDLE h_ = INVALID_HANDLE_VALUE;
    HANDLE wev_ = nullptr, rev_ = nullptr;
    std::vector<uint8_t> scratch_;
    std::mutex writeMu_;
};

#ifndef CREATE_WAITABLE_TIMER_HIGH_RESOLUTION
#define CREATE_WAITABLE_TIMER_HIGH_RESOLUTION 0x00000002
#endif

class PreciseClock {
public:
    PreciseClock() {
        QueryPerformanceFrequency(&freq_);
        timeBeginPeriod(1);
        timer_ = CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        hiRes_ = timer_ != nullptr;
        if (!timer_) timer_ = CreateWaitableTimerW(nullptr, TRUE, nullptr);
    }
    ~PreciseClock() { if (timer_) CloseHandle(timer_); timeEndPeriod(1); }

    long long now() const { LARGE_INTEGER t; QueryPerformanceCounter(&t); return t.QuadPart; }
    long long ticks(double sec) const { return (long long)(sec * double(freq_.QuadPart)); }
    double toMs(long long t) const { return t * 1000.0 / double(freq_.QuadPart); }

    void sleepUntil(long long deadline) {
        long long rem = deadline - now();
        long long margin = ticks(hiRes_ ? 0.0003 : 0.0012);
        if (rem > margin && timer_) {
            LARGE_INTEGER due;
            due.QuadPart = -(long long)((rem - margin) * 10000000LL / freq_.QuadPart);
            if (SetWaitableTimer(timer_, &due, 0, nullptr, nullptr, FALSE))
                WaitForSingleObject(timer_, INFINITE);
        }
        while (now() < deadline) YieldProcessor();
    }

    void nap(double sec) {
        if (timer_) {
            LARGE_INTEGER due;
            due.QuadPart = -(long long)(sec * 1e7);
            if (SetWaitableTimer(timer_, &due, 0, nullptr, nullptr, FALSE)) { WaitForSingleObject(timer_, INFINITE); return; }
        }
        Sleep(DWORD(sec * 1000 + 0.5) ? DWORD(sec * 1000 + 0.5) : 1);
    }

private:
    LARGE_INTEGER freq_{};
    HANDLE timer_ = nullptr;
    bool hiRes_ = false;
};

}  // namespace ds5
