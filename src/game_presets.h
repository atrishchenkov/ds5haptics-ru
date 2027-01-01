// SPDX-License-Identifier: MPL-2.0
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at
// https://mozilla.org/MPL/2.0/.
//
// game_presets.h — Автоматические пресеты ощущений (триггеры, баланс гаптики, цвет)
// по жанру игры. Используются, когда auto_presets = yes и пользователь не задал
// собственные значения в профиле игры.
#pragma once
#include <cstdint>
#include <string>

namespace ds5 {

enum TriggerPreset {
    kTrigOff = 0,
    kTrigWeapon = 1,      // упор + щелчок (шутеры)
    kTrigResistance = 2,  // плавное сопротивление (педаль газа/тормоза, прицел)
    kTrigBow = 3,         // тяжёлая натяжка (лук / сильный удар)
    kTrigHair = 4,        // короткий ход (быстрые клики)
    kTrigVibrate = 5,     // вибрация при нажатии
};

inline const char* triggerPresetName(int t) {
    switch (t) {
        case kTrigWeapon: return "weapon";
        case kTrigResistance: return "resistance";
        case kTrigBow: return "bow";
        case kTrigHair: return "hair";
        case kTrigVibrate: return "vibrate";
        default: return "off";
    }
}

inline int parseTriggerPreset(std::string v) {
    for (auto& c : v) c = char(std::tolower((unsigned char)c));
    size_t a = v.find_first_not_of(" \t\r\n"), b = v.find_last_not_of(" \t\r\n");
    v = a == std::string::npos ? "" : v.substr(a, b - a + 1);
    if (v == "off" || v == "no" || v == "none" || v == "0") return kTrigOff;
    if (v == "weapon" || v == "click" || v == "shooter" || v == "gun") return kTrigWeapon;
    if (v == "resistance" || v == "pedal" || v == "gas" || v == "brake" || v == "soft") return kTrigResistance;
    if (v == "bow" || v == "heavy" || v == "tension") return kTrigBow;
    if (v == "hair" || v == "short" || v == "fast") return kTrigHair;
    if (v == "vibrate" || v == "rumble" || v == "pulse") return kTrigVibrate;
    return -1;
}

// Заполняет 11 байт параметров мотора курка (формат USB output report: bytes 11..21 для R2, 22..32 для L2)
// strengthPct: 10..100% — мягкая регулировка силы сопротивления
inline void fillTriggerEffect(uint8_t dst[11], int preset, int strengthPct = 50) {
    for (int i = 0; i < 11; ++i) dst[i] = 0;
    const float k = float(strengthPct < 10 ? 10 : strengthPct > 100 ? 100 : strengthPct) / 100.0f;
    auto scale = [k](int base) -> uint8_t {
        int v = int(base * k + 0.5f);
        return uint8_t(v < 12 ? 12 : v > 255 ? 255 : v);
    };
    switch (preset) {
        case kTrigWeapon:
            // Section resistance (0x02): мягкий упор и чёткий срыв
            dst[0] = 0x02;
            dst[1] = 0x26;   // начало упора
            dst[2] = 0x5E;   // точка срыва
            dst[3] = scale(0xC0);   // при 50% -> ~0x60 (комфортный щелчок)
            break;
        case kTrigResistance:
            // Continuous resistance (0x01): плавная педаль
            dst[0] = 0x01;
            dst[1] = 0x28;   // начало хода
            dst[2] = scale(0x88);   // при 50% -> ~0x44 (лёгкая педаль)
            break;
        case kTrigBow:
            // Section resistance (0x02): упругая натяжка без перегруза пальца
            dst[0] = 0x02;
            dst[1] = 0x24;
            dst[2] = 0x7A;
            dst[3] = scale(0xD8);   // при 50% -> ~0x6C
            break;
        case kTrigHair:
            // Короткий щелчок в самом начале хода
            dst[0] = 0x02;
            dst[1] = 0x10;
            dst[2] = 0x24;
            dst[3] = scale(0xA0);   // при 50% -> ~0x50
            break;
        case kTrigVibrate:
            // Vibration (0x06): мягкая пульсация при нажатии
            dst[0] = 0x06;
            dst[1] = 0x28;   // позиция старта
            dst[2] = scale(0x80);   // при 50% -> ~0x40
            dst[3] = 0x16;   // частота (~22 Гц)
            break;
        default:
            // Off (0x05 = выключить эффект)
            dst[0] = 0x05;
            break;
    }
}

struct AutoGamePreset {
    const char* genreEn = nullptr;
    const char* genreRu = nullptr;
    int trigL = kTrigOff;
    int trigR = kTrigOff;
    int hapticAmbient = 50;   // 0..100%
    int sensitivity = 5;
    int lightColor = -1;      // 0xRRGGBB или -1
};

inline bool lookupGamePreset(const std::string& baseExeLower, AutoGamePreset& out) {
    struct Entry { const char* key; int kind; };
    // kind: 1 = shooter, 2 = racing, 3 = action/rpg, 4 = sports/fighting
    static const Entry kGames[] = {
        // Шутеры и экшены со стрельбой
        {"cyberpunk", 1}, {"rdr2", 1}, {"gta5", 1}, {"gtav", 1}, {"cod", 1}, {"mw2", 1}, {"mw3", 1},
        {"warzone", 1}, {"bf2042", 1}, {"bfv", 1}, {"bf1", 1}, {"bf4", 1}, {"r5apex", 1}, {"apex", 1},
        {"doom", 1}, {"metro", 1}, {"stalker", 1}, {"halo", 1}, {"destiny", 1}, {"farcry", 1},
        {"re2", 1}, {"re3", 1}, {"re4", 1}, {"re7", 1}, {"re8", 1}, {"wolf", 1}, {"borderlands", 1},
        {"control", 1}, {"alanwake", 1}, {"maxpayne", 1}, {"mafia", 1}, {"daysgone", 1}, {"tlou", 1},
        {"uncharted", 1}, {"helldivers", 1}, {"remnant", 1}, {"bioshock", 1}, {"fallout", 1},
        {"starfield", 1}, {"watchdogs", 1}, {"sniper", 1}, {"grw", 1}, {"grb", 1}, {"thedivision", 1},
        {"titanfall", 1}, {"deusex", 1}, {"crysis", 1}, {"arma", 1}, {"readyornot", 1}, {"payday", 1},
        {"left4dead", 1}, {"back4blood", 1}, {"gears", 1}, {"deadspace", 1}, {"massEffect", 1},
        {"masseffect", 1}, {"robocop", 1}, {"atomic", 1}, {"tombraider", 1}, {"sottr", 1}, {"rottr", 1},
        {"metalgear", 1}, {"mgsv", 1}, {"hitman", 1}, {"specops", 1}, {"deathloop", 1}, {"prey", 1},
        // Гонки и автосимуляторы
        {"forza", 2}, {"nfs", 2}, {"needforspeed", 2}, {"assetto", 2}, {"acs", 2}, {"ac2", 2},
        {"f1_", 2}, {"f120", 2}, {"dirt", 2}, {"wrc", 2}, {"grid", 2}, {"pcars", 2}, {"beamng", 2},
        {"snowrunner", 2}, {"mudrunner", 2}, {"thecrew", 2}, {"burnout", 2}, {"trackmania", 2},
        {"eurotrucks", 2}, {"amtrucks", 2}, {"hotwheels", 2}, {"wreckfest", 2}, {"carx", 2},
        {"motogp", 2}, {"ride4", 2}, {"ride5", 2}, {"testdrive", 2}, {"tokyoxtreme", 2}, {"txr", 2},
        // Экшен-RPG, слэшеры, соулслайки, приключения
        {"eldenring", 3}, {"darksouls", 3}, {"sekiro", 3}, {"armoredcore", 3}, {"witcher", 3},
        {"doubledragon", 3}, {"silverpines", 3}, {"terminator", 1},
        {"skyrim", 3}, {"oblivion", 3}, {"bg3", 3}, {"diablo", 3}, {"godofwar", 3}, {"gow", 3},
        {"spider-man", 3}, {"spiderman", 3}, {"batman", 3}, {"assassin", 3}, {"acvalhalla", 3},
        {"acodyssey", 3}, {"acorigins", 3}, {"acmirage", 3}, {"hogwarts", 3}, {"liesofp", 3},
        {"hollowknight", 3}, {"hades", 3}, {"deadcells", 3}, {"devilmaycry", 3}, {"dmc5", 3},
        {"nier", 3}, {"monsterhunter", 3}, {"mhw", 3}, {"mhrise", 3}, {"yakuza", 3}, {"likeadragon", 3},
        {"persona", 3}, {"ff7", 3}, {"ffxvi", 3}, {"ghostoftsushima", 3}, {"jedi", 3}, {"wukong", 3},
        {"b1-win64", 3}, {"dragonage", 3}, {"kingdomcome", 3}, {"horizon", 3}, {"returnal", 3},
        {"ratchet", 3}, {"deathstranding", 3}, {"banishers", 3}, {"lords", 3}, {"nioh", 3},
        {"wolong", 3}, {"stellarblade", 3}, {"palworld", 3}, {"valheim", 3},
        // Спорт и файтинги
        {"fifa", 4}, {"fc24", 4}, {"fc25", 4}, {"efootball", 4}, {"nba2k", 4}, {"madden", 4},
        {"nhl", 4}, {"tekken", 4}, {"streetfighter", 4}, {"mk1", 4}, {"mk11", 4}, {"guiltygear", 4},
        {"rocketleague", 4}, {"wwe2k", 4}, {"ufc", 4}, {"tony", 4},
    };
    if (baseExeLower.empty()) return false;
    for (const auto& e : kGames) {
        if (baseExeLower.find(e.key) == std::string::npos) continue;
        switch (e.kind) {
            case 1:
                out = {"Shooter", "Шутер", kTrigResistance, kTrigWeapon, 20, 4, 0xE03020};
                return true;
            case 2:
                out = {"Racing", "Гонки", kTrigResistance, kTrigResistance, 45, 4, 0x1090FF};
                return true;
            case 3:
                out = {"Action / RPG", "Экшен / RPG", kTrigOff, kTrigBow, 30, 4, 0x8A38F5};
                return true;
            case 4:
                out = {"Sports / Fighting", "Спорт / Файтинг", kTrigOff, kTrigOff, 15, 5, 0x18C860};
                return true;
        }
    }
    return false;
}

}  // namespace ds5
