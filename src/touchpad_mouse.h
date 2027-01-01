// SPDX-License-Identifier: MPL-2.0
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at
// https://mozilla.org/MPL/2.0/.
//
// touchpad_mouse.h — Тачпад DualSense как мышь в режиме Xbox:
//   - свайп 1 пальцем -> курсор мыши (чувствительность настраивается)
//   - свайп 2 пальцами вверх/вниз -> колесо прокрутки (MOUSEEVENTF_WHEEL)
//   - короткий тап 1 пальцем -> ЛКМ; 2 пальцами -> ПКМ
#pragma once
#include <windows.h>

#include <algorithm>
#include <cmath>
#include <cstdint>

namespace ds5 {

class TouchpadMouse {
public:
    void setSensitivity(int pct) {
        pct = std::clamp(pct, 20, 250);
        sens_ = 0.72f * (float(pct) / 100.0f);
    }

    void feed(const uint8_t usb[64], DWORD nowMs) {
        const bool d0 = (usb[33] & 0x80) == 0;
        const bool d1 = (usb[37] & 0x80) == 0;
        const int x0 = usb[34] | ((usb[35] & 0x0F) << 8);
        const int y0 = (usb[35] >> 4) | (usb[36] << 4);
        if (d0) {
            if (!down_) {
                down_ = true;
                twoFinger_ = d1;
                scrolled_ = false;
                startMs_ = nowMs;
                prevX_ = x0;
                prevY_ = y0;
                moved_ = 0;
                accX_ = accY_ = accScroll_ = 0.0f;
            } else {
                if (d1) twoFinger_ = true;
                int dx = x0 - prevX_;
                int dy = y0 - prevY_;
                prevX_ = x0;
                prevY_ = y0;
                if (std::abs(dx) < 300 && std::abs(dy) < 300) {
                    moved_ += std::abs(dx) + std::abs(dy);
                    if (d1) {
                        // Прокрутка двумя пальцами вверх/вниз
                        accScroll_ -= dy * 1.4f;
                        int wh = int(accScroll_);
                        if (std::abs(wh) >= 24) {
                            accScroll_ -= wh;
                            scrolled_ = true;
                            INPUT in{};
                            in.type = INPUT_MOUSE;
                            in.mi.dwFlags = MOUSEEVENTF_WHEEL;
                            in.mi.mouseData = DWORD(wh);
                            SendInput(1, &in, sizeof(in));
                        }
                    } else if (!scrolled_) {
                        accX_ += dx * sens_;
                        accY_ += dy * sens_;
                        int mx = int(accX_);
                        int my = int(accY_);
                        if (mx != 0 || my != 0) {
                            accX_ -= mx;
                            accY_ -= my;
                            INPUT in{};
                            in.type = INPUT_MOUSE;
                            in.mi.dx = mx;
                            in.mi.dy = my;
                            in.mi.dwFlags = MOUSEEVENTF_MOVE;
                            SendInput(1, &in, sizeof(in));
                        }
                    }
                }
            }
        } else if (down_) {
            down_ = false;
            if (!scrolled_ && nowMs - startMs_ < 230 && moved_ < 28) {
                INPUT in[2] = {};
                in[0].type = in[1].type = INPUT_MOUSE;
                in[0].mi.dwFlags = twoFinger_ ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN;
                in[1].mi.dwFlags = twoFinger_ ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_LEFTUP;
                SendInput(2, in, sizeof(in));
            }
        }
    }

    void reset() { down_ = false; scrolled_ = false; }

private:
    float sens_ = 0.72f;
    bool down_ = false, twoFinger_ = false, scrolled_ = false;
    DWORD startMs_ = 0;
    int prevX_ = 0, prevY_ = 0, moved_ = 0;
    float accX_ = 0.0f, accY_ = 0.0f, accScroll_ = 0.0f;
};

}  // namespace ds5
