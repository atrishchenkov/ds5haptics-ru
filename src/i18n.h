// SPDX-License-Identifier: MPL-2.0
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at
// https://mozilla.org/MPL/2.0/.
//
// i18n.h — Idioma de los mensajes: español, inglés o ruso.
// tr("texto en español", "English text") devuelve el del idioma activo.
// En ruso se busca la traducción por el texto en inglés (lang_ru.h); si falta, queda el inglés.
// El idioma se elige al arrancar (Windows, ds5haptics.ini o --lang) y no cambia después.
#pragma once
#include <atomic>

#include "lang_ru.h"

namespace ds5 {

inline std::atomic<bool>& englishFlag() {
    static std::atomic<bool> en{false};
    return en;
}
inline std::atomic<bool>& russianFlag() {
    static std::atomic<bool> ru{false};
    return ru;
}
// Inglés y ruso son excluyentes: activar uno apaga el otro.
inline void setEnglish(bool en) {
    englishFlag() = en;
    if (en) russianFlag() = false;
}
inline void setRussian(bool ru) {
    russianFlag() = ru;
    if (ru) englishFlag() = false;
}
inline bool isEnglish() { return englishFlag().load(std::memory_order_relaxed); }
inline bool isRussian() { return russianFlag().load(std::memory_order_relaxed); }

// "idioma = argento": español con modismos rioplatenses en algunos mensajes y en la voz.
inline std::atomic<bool>& argentoFlag() {
    static std::atomic<bool> ar{false};
    return ar;
}
inline void setArgento(bool ar) { argentoFlag() = ar; }
inline bool isArgento() {
    return !isEnglish() && !isRussian() && argentoFlag().load(std::memory_order_relaxed);
}

// format_arg: el compilador revisa los %d/%s del texto en español en cada printf.
// (Que el inglés y el ruso tengan los mismos los verificó el script que generó las traducciones.)
#if defined(__GNUC__) || defined(__clang__)
#define DS5_FORMAT_ARG(n) __attribute__((format_arg(n)))
#else
#define DS5_FORMAT_ARG(n)
#endif
DS5_FORMAT_ARG(1) inline const char* tr(const char* es, const char* en) {
    if (isEnglish()) return en;
    if (isRussian()) {
        const char* ru = ru_detail::lookup(en);
        return ru ? ru : en;
    }
    return es;
}
inline const wchar_t* trw(const wchar_t* es, const wchar_t* en) {
    if (isEnglish()) return en;
    if (isRussian()) {
        const wchar_t* ru = ru_detail::lookupW(en);
        return ru ? ru : en;
    }
    return es;
}
// Como tr, con una tercera versión para "idioma = argento"
DS5_FORMAT_ARG(1) inline const char* tra(const char* es, const char* en, const char* ar) {
    if (isEnglish()) return en;
    if (isRussian()) {
        const char* ru = ru_detail::lookup(en);
        return ru ? ru : en;
    }
    return isArgento() ? ar : es;
}

}  // namespace ds5
