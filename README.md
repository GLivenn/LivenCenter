<div align="center">

# LivenCenter

**Модульный центр утилит для Windows 10/11 — без рекламы, лимитов и лишней нагрузки**

[![Windows](https://img.shields.io/badge/Windows-10%20%2F%2011%20(x64)-0078D6?style=flat-square&logo=windows)](https://github.com/GLivenn/LivenCenter/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![Avalonia](https://img.shields.io/badge/UI-Avalonia%2011-7C3AED?style=flat-square)](https://avaloniaui.net/)
[![Telegram](https://img.shields.io/badge/Telegram-LivenCenter-26A5E4?style=flat-square&logo=telegram)](https://t.me/LivenCenter)
[![License](https://img.shields.io/badge/License-GPLv3-10B981?style=flat-square)](LICENSE)

[Скачать](https://github.com/GLivenn/LivenCenter/releases/latest) · [Модули](#модули) · [Интерфейс](#интерфейс) · [Безопасность](#безопасность) · [Telegram](https://t.me/LivenCenter)

<br />

<img src="docs/screenshots/home-liquid-glass.png" alt="LivenCenter — Liquid Glass" width="880" />

</div>

---

**LivenCenter** — лёгкая open-source оболочка с динамическими модулями. Вы ставите только нужные инструменты в один клик прямо из приложения; модули обновляются и удаляются независимо от ядра, поддерживают единый прокси (`HTTP/S`, `SOCKS5`) и языки `RU / EN`.

## Модули

| Модуль | Описание | Ветка |
| :--- | :--- | :--- |
| **SMDownloader** | Загрузка видео и аудио с YouTube, Twitch и TikTok (очередь, выбор качества, TikWM HD, прокси) | `module/sm-downloader` |
| **AppHub** | Установка программ пресетами в один клик и глубокое удаление с очисткой остатков | `module/app-hub` |
| **MediaConverter** | Офлайн-конвертер видео, аудио и изображений на базе FFmpeg без ограничений | `module/media-converter` |
| **Boost** | Оптимизация и настройка Windows 10/11: телеметрия, интерфейс, очистка, 20 исправлений и откат | `module/boost` |

## Интерфейс

Доступны **Системная**, **Светлая**, **Тёмная** темы (градиент + 6 акцентов с регулировкой интенсивности) и **Liquid Glass** на базе системного `AcrylicBlur`.

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/screenshots/settings-liquid-glass.png" alt="Liquid Glass — Настройки" />
      <br /><sub><b>Liquid Glass · Настройки</b></sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/screenshots/home-dark.png" alt="Тёмная тема" />
      <br /><sub><b>Тёмная тема</b></sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="docs/screenshots/home-light.png" alt="Светлая тема" />
      <br /><sub><b>Светлая тема</b></sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/screenshots/boost-overview.png" alt="Модуль Boost" />
      <br /><sub><b>Модуль Boost</b></sub>
    </td>
  </tr>
</table>

## Установка

1. Откройте **[последний релиз](https://github.com/GLivenn/LivenCenter/releases/latest)** и скачайте `LivenCenter-v1.2.0-win-x64.zip` (чистое ядро — нужные модули устанавливаются в один клик прямо внутри программы).
2. Распакуйте в любую папку и запустите **`LivenCenter.exe`** (`.NET 8` уже встроен, установка не требуется).

> Нужен готовый портативный архив сразу со всеми модулями (`full`)? Он публикуется в **[Telegram-канале](https://t.me/LivenCenter)**.
>
> **SmartScreen:** так как open-source билды не подписаны коммерческим EV-сертификатом, при первом запуске Windows может показать предупреждение — нажмите **«Подробнее» → «Выполнить в любом случае»**. Проверить архив можно по SHA-256 на странице релиза или собрать проект из исходников.

## Безопасность

- **Ed25519 + SHA-256:** каталог `registry.json` подписан ключом автора, а каждый архив модуля и внешний бинарник сверяется по SHA-256 до распаковки.
- **Защита данных:** пароли прокси шифруются через **Windows DPAPI**; распаковка защищена от Zip-Slip, загрузки ограничены доверенными доменами.
- **Прозрачная работа:** без телеметрии и скрытых фоновых служб; модуль `Boost` работает через нативный C#/Win32 движок с бэкапами и откатом.

---

<details>
<summary><b>Сборка из исходников</b></summary>

<br />

Требования: **Windows 10/11 (x64)** и **.NET 8 SDK**.

```powershell
dotnet build LivenCenter.sln -c Release
dotnet test LivenCenter.sln -c Release
.\scripts\release.ps1
```

</details>

<details>
<summary><b>Использованные проекты и правовая информация</b></summary>

<br />

**Открытые компоненты и сервисы:**
- [Avalonia UI](https://avaloniaui.net/) (`MIT`) — UI-фреймворк
- [BouncyCastle.Cryptography](https://www.bouncycastle.org/) (`MIT`) — подпись и проверка Ed25519
- [Manrope](https://github.com/sharanda/manrope) и [JetBrains Mono](https://www.jetbrains.com/lp/mono/) (`OFL-1.1`) — шрифты
- [yt-dlp](https://github.com/yt-dlp/yt-dlp) (`Unlicense`), [FFmpeg](https://ffmpeg.org/) / [BtbN FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds) (`LGPL/GPL`) — внешние CLI-движки (загружаются отдельно по запросу)
- [TikWM](https://www.tikwm.com/) и [Microsoft WinGet](https://github.com/microsoft/winget-cli) — опциональные источники данных в `SMDownloader` и `AppHub`

**Торговые марки и ответственность:**
- **Бренд:** исходный код открыт под **GNU GPLv3**, но названия **LivenCenter**, **Livn** и оригинальный логотип принадлежат **GLivenn** — сторонние форки не должны выдавать себя за официальные релизы.
- **Стороннее ПО (`AppHub`):** названия и логотипы программ принадлежат их правообладателям; установщики скачиваются напрямую с официальных источников без модификаций.
- **Загрузка медиа (`SMDownloader`):** инструмент предназначен только для личного архивирования и обучения; ответственность за соблюдение прав и правил платформ лежит на пользователе.

</details>

---

## Лицензия

Copyright © 2026 **GLivenn** · Распространяется под лицензией **[GNU GPLv3](LICENSE)**.
