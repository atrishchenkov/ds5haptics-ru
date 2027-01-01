// SPDX-License-Identifier: MPL-2.0
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at
// https://mozilla.org/MPL/2.0/.
//
// status_share.h — Обмен живым статусом между ds5haptics.exe и SettingsLauncher.exe
// через общую память Windows (Memory-Mapped File, без записи на диск).
#pragma once
#include <windows.h>

#include <algorithm>
#include <cstring>
#include <string>

namespace ds5 {

class LiveStatusShare {
public:
    ~LiveStatusShare() { close(); }

    void open() {
        hMap_ = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0, 512, L"Local\\ds5haptics-status");
        if (hMap_) view_ = static_cast<char*>(MapViewOfFile(hMap_, FILE_MAP_WRITE, 0, 0, 512));
    }

    void write(const std::string& text) {
        if (!view_) return;
        size_t n = std::min<size_t>(text.size(), 511);
        std::memcpy(view_, text.data(), n);
        view_[n] = '\0';
    }

    void close() {
        if (view_) { UnmapViewOfFile(view_); view_ = nullptr; }
        if (hMap_) { CloseHandle(hMap_); hMap_ = nullptr; }
    }

private:
    HANDLE hMap_ = nullptr;
    char* view_ = nullptr;
};

}  // namespace ds5
