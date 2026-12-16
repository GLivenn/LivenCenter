<div align="center">

# LivenCenter

**Открытый, легковесный и модульный центр утилит для Windows 10/11**

[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20(x64)-0078D6?style=flat-square&logo=windows)](https://github.com/GLivenn/LivenCenter/releases)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![UI](https://img.shields.io/badge/UI-Avalonia%2011-7C3AED?style=flat-square)](https://avaloniaui.net/)
[![Telegram](https://img.shields.io/badge/Telegram-LivenCenter-26A5E4?style=flat-square&logo=telegram)](https://t.me/LivenCenter)
[![License](https://img.shields.io/badge/License-GPLv3-10B981?style=flat-square)](LICENSE)

<br />

<img src="docs/screenshots/home-liquid-glass.png" alt="LivenCenter — Liquid Glass" width="880" />

</div>

---

## О проекте

**LivenCenter** — это единая оболочка, которая централизует повседневные инструменты на ПК без рекламы, скрытых лимитов, микротранзакций и лишней нагрузки в фоне.

Приложение построено по **модульной архитектуре**: само ядро (`LivenCenter.exe`) остаётся минималистичной оболочкой, а нужные модули загружаются напрямую с GitHub, включаются/отключаются в один клик и обновляются независимо от самого приложения.

---

## Интерфейс и темы

Поддерживаются **Системная**, **Светлая**, **Тёмная** темы (с градиентом по умолчанию и 6 цветовыми акцентами на выбор) и полноценная тема **Liquid Glass** с живым системным размытием Windows DWM (`AcrylicBlur`), светлым/тёмным оттенком стекла и единым ползунком плотности.

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/screenshots/settings-liquid-glass.png" alt="Настройки Liquid Glass" />
      <br /><sub><b>Настройки · Liquid Glass</b> (оттенок, плотность, акценты, прокси)</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/screenshots/home-dark.png" alt="Тёмная тема с градиентом" />
      <br /><sub><b>Тёмная тема</b> (градиент по умолчанию + 6 акцентов)</sub>
    </td>
  </tr>
  <tr>
    <td align="center" colspan="2">
      <img src="docs/screenshots/home-light.png" alt="Светлая тема с акцентом" width="68%" />
      <br /><sub><b>Светлая тема</b> (градиент или любой выбранный цветовой акцент)</sub>
    </td>
  </tr>
</table>

---

## Ключевые возможности ядра

- **Динамические модули с GitHub:** модули изолированно загружаются, обновляются и удаляются как `.dll`-плагины (`AssemblyLoadContext`). Новые модули и обновления появляются на главной автоматически из подписанного реестра — обновлять сам центр не требуется.
- **Portable-режим из коробки:** все настройки (`Data/settings.json`) и модули (`Modules/`) хранятся рядом с `LivenCenter.exe`. Если папка доступна только для чтения (например, `Program Files`), приложение автоматически использует `%LOCALAPPDATA%\LivenCenter`.
- **Единый прокси для всех модулей:** поддержка `HTTP`, `HTTPS` и `SOCKS5` с проверкой соединения и шифрованием пароля через **Windows DPAPI** (`ProtectedData`).
- **Локализация и системный трей:** переключение языка `RU / EN`, сворачивание в трей при закрытии (отключается в настройках) и защита от повторного запуска нескольких копий.

---

## Официальные модули

| Модуль | Ветка | Что умеет |
| :--- | :--- | :--- |
| **SMDownloader** | `module/sm-downloader` | Загрузка видео и аудио с **YouTube, Twitch (VOD/клипы) и TikTok** (включая метод TikWM HD без логина и водяных знаков). Одиночная загрузка и пакетная очередь, выбор качества, раздельный планировщик запросов по площадкам, история, компактный/обычный режим и встроенный прокси. |
| **AppHub** | `module/app-hub` | Быстрая установка проверенных программ (Zen Browser, Firefox, Chrome, Opera, Steam, Epic Games, Riot Games, Spotify, Яндекс Музыка, SoundCloud, Telegram, Discord, OBS Studio, Figma, Happ, INCY, CapCut, DaVinci Resolve) с выбором папки, экспортом/импортом пресетов (`.livenpreset.json`) и **глубоким удалением программ** (очистка остаточных папок и ключей реестра в Корзину). |
| **MediaConverter** | `module/media-converter` | Локальный офлайн-конвертер **фото, видео и аудио** без ограничений и загрузки файлов в сеть: Drag & Drop, пакетная очередь, MP4 → MP3/GIF, PNG/JPG/WEBP/ICO/AVIF, WAV/FLAC/OGG и др. на базе FFmpeg. |

---

## Установка и запуск

1. Перейдите в раздел **[Releases](https://github.com/GLivenn/LivenCenter/releases)**.
2. Скачайте актуальный архив:
   - `LivenCenter-v1.1.0-win-x64.zip` — чистое ядро (модули устанавливаются прямо внутри программы с GitHub);
   - или `LivenCenter-v1.1.0-full-win-x64.zip` — полная портативная сборка сразу со всеми официальными модулями.
3. Распакуйте архив в удобную папку и запустите **`LivenCenter.exe`** (`.NET 8` уже встроен внутрь — доустанавливать ничего не нужно).

> **Примечание про Windows SmartScreen:** поскольку open-source сборки не подписаны платным коммерческим EV-сертификатом Microsoft, при первом запуске Windows может показать предупреждение *«Система Windows защитила ваш компьютер»*. Нажмите **«Подробнее» → «Выполнить в любом случае»**. Проверить подлинность скачанного архива можно по файлу `.sha256` рядом с релизом, либо собрать проект самостоятельно из исходников.

---

## Безопасность и открытый код

Проект полностью открыт для аудита. Защита от подмены модулей построена на асимметричной криптографии:
- **Подпись Ed25519:** в `LivenCenter.exe` вшит только **публичный ключ проверки**. Подписать каталог модулей `registry/registry.json` может только приватный ключ автора — любой поддельный или изменённый файл отклоняется.
- **Проверка SHA-256:** каждый скачиваемый архив модуля, установщик и внешний бинарник сверяется по контрольной сумме SHA-256 до распаковки и запуска.
- **Защита архивов и доменов:** строгая проверка от Zip-Slip при распаковке и белый список доверенных доменов GitHub.
- **Хранение секретов:** пароли прокси шифруются системным механизмом **Windows DPAPI** с привязкой к текущему пользователю Windows.

---

## Сборка из исходников

Требования: **Windows 10/11 (x64)** и установленный **.NET 8 SDK**.

```powershell
dotnet build LivenCenter.sln -c Release
dotnet test LivenCenter.sln -c Release
.\scripts\release.ps1
```

---

## Использованные технологии и заимствования

LivenCenter использует открытые библиотеки и сторонние инструменты (благодарность их авторам):

- **[Avalonia UI](https://avaloniaui.net/)** (`MIT`) — кроссплатформенный UI-фреймворк.
- **[BouncyCastle.Cryptography](https://www.bouncycastle.org/)** (`MIT`) — криптографическая подпись и проверка Ed25519.
- **[Manrope](https://github.com/sharanda/manrope)** и **[JetBrains Mono](https://www.jetbrains.com/lp/mono/)** (`SIL Open Font License 1.1`) — интерфейсные и моноширинные шрифты.
- **[yt-dlp](https://github.com/yt-dlp/yt-dlp)** (`Unlicense`) — внешний консольный движок загрузки в модуле `SMDownloader` (не вшит в исходники, скачивается по запросу пользователя из официальных GitHub Releases).
- **[FFmpeg](https://ffmpeg.org/)** (`LGPL / GPL`) и сборки **[BtbN FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds)** — внешний консольный движок обработки медиа в `SMDownloader` и `MediaConverter` (не вшит в исходники и не линкуется статически; загружается отдельно как независимый CLI-инструмент).
- **[TikWM](https://www.tikwm.com/)** — опциональный публичный API для загрузки TikTok в модуле `SMDownloader`.
- **[Microsoft WinGet](https://github.com/microsoft/winget-cli)** — чтение официальных манифестов приложений в модуле `AppHub`.

---

## Торговые марки и отказ от ответственности

- **Права на бренд:** исходный код распространяется по лицензии **GNU GPLv3**, однако названия **LivenCenter**, **Livn** и оригинальный логотип принадлежат **GLivenn**. Сторонние форки и пересборки не должны выдавать себя за официальные релизы LivenCenter.
- **Сторонние приложения (`AppHub`):** все названия и логотипы программ (Telegram, Discord, Steam, Google Chrome, Mozilla Firefox, Zen Browser, Figma, CapCut, DaVinci Resolve, Happ, INCY и др.) являются торговыми марками их законных правообладателей. LivenCenter не модифицирует и не перепаковывает установщики — загрузка идёт напрямую с официальных источников с проверкой SHA-256.
- **Загрузка медиа (`SMDownloader`):** инструмент предназначен исключительно для личного архивирования и образовательных целей. Пользователь самостоятельно несёт ответственность за соблюдение авторских прав и правил использования сторонних платформ.

---

## Лицензия

Copyright © 2026 **GLivenn**

Проект распространяется под лицензией **GNU General Public License v3.0 (GPL-3.0)**. Вы можете свободно изучать, изменять и распространять исходный код при условии сохранения той же открытой лицензии GPLv3 и указания авторства. Полный текст — в файле [LICENSE](LICENSE).
