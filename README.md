<div align="center">

<img src="Assets/SidebarLogoNav.png" alt="Zapret Mirrly GUI Logo" width="180" />

# Zapret Mirrly GUI для Windows

**Графическое приложение (WinUI 3 / .NET 10) для управления DPI-обходом `zapret2` (`winws2.exe`, сборка Flowseal v2.0.0) и нативным Telegram-прокси `Mirrlyengine V6` (Rust/Tokio)**

<br/>

[![Windows](https://img.shields.io/badge/Windows-10_1809%2B_%2F_11_(x64)-1E293B?logo=windows&logoColor=0078D6)](#2-системные-требования-и-совместимость)
[![.NET 10](https://img.shields.io/badge/.NET-10.0_(SDK_10.0.116)-1E293B?logo=dotnet&logoColor=512BD4)](global.json)
[![WinUI 3](https://img.shields.io/badge/UI-WinUI_3_(Fluent)-1E293B?logo=windows&logoColor=005A9E)](https://learn.microsoft.com/windows/apps/winui/winui3/)
[![WinDivert](https://img.shields.io/badge/Kernel-WinDivert64-1E293B?logo=cplusplus&logoColor=00599C)](https://reqcrypt.org/windivert.html)
[![Zapret Engine](https://img.shields.io/badge/zapret2-Flowseal_v2.0.0-1E293B?logo=github&logoColor=F5A623)](https://github.com/Flowseal/zapret-discord-youtube)
[![mirrlyengine](https://img.shields.io/badge/Proxy-Mirrlyengine_V6_(Rust)-1E293B?logo=rust&logoColor=DEA584)](https://github.com/joycecurcirt539-dot/mirrlyengine)
<br/>
[![Version](https://img.shields.io/badge/Релиз-v2.1.3-1E293B?logo=github&logoColor=00E676)](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/releases)
[![Language](https://img.shields.io/badge/Язык-RU_%7C_EN-1E293B?logo=translate&logoColor=26A5E4)](Services/LocalizationService.cs)
[![Genesis](https://img.shields.io/badge/Генезис-20.07.2026-1E293B?logo=git&logoColor=00E676)](CHANGELOG.md)
[![Downloads](https://img.shields.io/github/downloads/joycecurcirt539-dot/zapret-mirrly-gui/total?color=1E293B&logo=github&logoColor=0088CC)](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/releases)
[![Stars](https://img.shields.io/github/stars/joycecurcirt539-dot/zapret-mirrly-gui?color=1E293B&logo=github&logoColor=F5A623)](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/stargazers)
[![Closed Issues](https://img.shields.io/github/issues-closed/joycecurcirt539-dot/zapret-mirrly-gui?color=1E293B&logo=github&logoColor=28A745)](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/issues?q=is%3Aissue+is%3Aclosed)
[![Issues](https://img.shields.io/github/issues/joycecurcirt539-dot/zapret-mirrly-gui?color=1E293B&logo=github&logoColor=E53935)](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/issues)
<br/>
[![Telegram](https://img.shields.io/badge/Telegram-@WhyOKyHb-1E293B?logo=telegram&logoColor=26A5E4)](https://t.me/WhyOKyHb)
[![Privacy](https://img.shields.io/badge/Приватность-No_Logs-1E293B)](#16-безопасность-приватность-и-проверка-целостности)
[![Single EXE](https://img.shields.io/badge/Формат-Single_File_EXE-1E293B?logo=windows&logoColor=0078D6)](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/releases/latest)
[![Attestation](https://img.shields.io/badge/Сборка-Reproducible_%26_Provenance-1E293B?logo=githubactions&logoColor=2088FF)](.github/workflows/release.yml)
[![Changelog](https://img.shields.io/badge/CHANGELOG-1E293B)](CHANGELOG.md)
[![License](https://img.shields.io/badge/MIT-1E293B)](LICENSE)

*Локальная десинхронизация пакетов DPI (`zapret2` / `winws2.exe` с Lua-стратегиями Flowseal v2.0.0) и нативный Rust-движок `mirrlyengine.dll` (MTProto + SOCKS5, Auto-Pilot, DoH, Anycast CDN). Автономная сборка Single-File EXE для Windows 10 (1809+) и Windows 11 x64 без установки внешних рантаймов и без перенаправления трафика на сторонние VPN-серверы.*

<br/>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/blob/output/github-contribution-grid-snake-dark.svg?raw=true">
  <source media="(prefers-color-scheme: light)" srcset="https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/blob/output/github-contribution-grid-snake.svg?raw=true">
  <img alt="github contribution grid snake animation" src="https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/blob/output/github-contribution-grid-snake.svg?raw=true">
</picture>

---

<h3>Поддержать разработку</h3>

Zapret Mirrly GUI распространяется бесплатно и с открытым исходным кодом. Поддержать дальнейшее развитие проекта можно банковской картой, через СБП, Mir Pay или Яндекс Пэй:

<br/>

[![CloudTips](https://img.shields.io/badge/CloudTips-СБП_%C2%B7_Mir_Pay-1E293B?style=for-the-badge&labelColor=0F172A&logo=contactlesspayment&logoColor=00E676)](https://pay.cloudtips.ru/p/e8c24aee)
&nbsp;
[![Яндекс Чаевые](https://img.shields.io/badge/Яндекс_Чаевые-СБП_%C2%B7_Яндекс_Пэй-1E293B?style=for-the-badge&labelColor=0F172A&logo=lightning&logoColor=FFCC00)](https://tips.yandex.ru/guest/payment/3754149)
&nbsp;
[![DaLink](https://img.shields.io/badge/DaLink-Карты_%C2%B7_Кошельки-1E293B?style=for-the-badge&labelColor=0F172A&logo=githubsponsors&logoColor=26A5E4)](https://dalink.to/cartneyzix)

---

</div>

## Оглавление

1. [Что такое Zapret Mirrly GUI](#1-что-такое-zapret-mirrly-gui)
2. [Системные требования и совместимость](#2-системные-требования-и-совместимость)
3. [Технический принцип работы](#3-технический-принцип-работы)
4. [Архитектура системы](#4-архитектура-системы)
5. [Ключевые возможности и модули](#5-ключевые-возможности-и-модули)
6. [Обзор пресетов и стратегий обхода (Flowseal v2.0.0)](#6-обзор-пресетов-и-стратегий-обхода-flowseal-v200)
7. [Галерея интерфейса](#7-галерея-интерфейса)
8. [Быстрый старт и установка](#8-быстрый-старт-и-установка)
9. [Конфигурация и параметры (`settings.json`)](#9-конфигурация-и-параметры-settingsjson)
10. [Создание и настройка личного Cloudflare Worker](#10-создание-и-настройка-личного-cloudflare-worker)
11. [Экосистема Mirrly (Android, Core, Benchmarks)](#11-экосистема-mirrly-android-core-benchmarks)
12. [Структура проекта и воспроизводимая сборка из исходного кода](#12-структура-проекта-и-воспроизводимая-сборка-из-исходного-кода)
13. [Сравнение с альтернативами](#13-сравнение-с-альтернативами)
14. [График активности разработки и динамика звезд](#14-график-активности-разработки-и-динамика-звезд)
15. [Хронология развития](#15-хронология-развития)
16. [Безопасность, приватность и проверка целостности](#16-безопасность-приватность-и-проверка-целостности)
17. [Благодарности и лицензия](#17-благодарности-и-лицензия)

---

## 1. Что такое Zapret Mirrly GUI

**Zapret Mirrly GUI** — бесплатное Windows-приложение с открытым исходным кодом на базе WinUI 3, объединяющее движок обхода DPI `zapret2` (`winws2.exe`, сборка Flowseal v2.0.0) и нативный прокси-движок Telegram **Mirrlyengine V6** (`mirrlyengine.dll`, Rust/Tokio).

Вместо запуска разрозненных `.bat`-файлов и ручной правки списков программа предоставляет:
* управление пресетами `winws2.exe`, Lua-стратегиями, `YouTube WS` и диапазонами `GameFilter`;
* установку, запуск и остановку изолированной службы Windows (`%ProgramData%\ZapretMirrlyGUI\service\`);
* встроенный локальный прокси Telegram (`MTProto` и `SOCKS5`) с `Auto-Pilot`, `DoH` и раздачей по локальной сети (`0.0.0.0`);
* тестирование стратегий, 16 системных проверок Flowseal v2.0.0, редактор списков доменов и компактный виджет в системном трее.

---

## 2. Системные требования и совместимость

| Параметр | Минимальное / обязательное требование |
| :--- | :--- |
| **Операционная система** | **Windows 10 версии 1809 (сборка 17763) или новее** (включая `Windows 10 LTSC 2019 / 2021`), либо **Windows 11** |
| **Архитектура** | Строго **64-bit (`x64`)** |
| **Права запуска** | **Права Администратора** (манифест `requireAdministrator`; обязательны для драйвера ядра `WinDivert64.sys` и службы Windows `zapret`) |
| **Дополнительные рантаймы** | **Не требуются** — релизный EXE собран в режиме `Self-Contained` и включает `.NET 10`, `Windows App SDK 1.8`, `mirrlyengine.dll` и архив `zapret` |
| **Системные компоненты** | Активная служба фильтрации **Base Filtering Engine (`BFE`)** и включённые **TCP Timestamps** (проверяются и исправляются во вкладке «Диагностика») |
| **Поддерживаемые клиенты Telegram** | `Telegram Desktop`, `AyuGram`, `Velogram`, `Kotatogram`, `64Gram`, `MaterialGram`, `exteraGram`, `Unigram` |

> [!WARNING]
> ### Неподдерживаемые системы и архитектуры
> * **Windows 7, Windows 8 и Windows 8.1 не поддерживаются** — приложение немедленно завершится ошибкой при запуске. Это ограничение базового стека: **WinUI 3 (`Windows App SDK 1.8`)** требует системные WinRT/Composition API не ниже **Windows 10 1809 (`17763`)**, а **`.NET 10`**, современный тулчейн **Rust (`mirrlyengine`)** и **`Cygwin 3.5+`** в составе `winws2.exe` полностью прекратили поддержку Windows 7/8/8.1.
> * **32-разрядная Windows (`x86`) и нативный Windows `ARM64` не поддерживаются** — сборка нацелена только на `win-x64` и комплектуется 64-битным драйвером `WinDivert64.sys`.
> * **Linux, macOS и Android** не поддерживаются данным десктоп-клиентом (статусы обсуждений по Android и Linux отслеживаются в [#1](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/issues/1) и [#11](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/issues/11)). Для Android используйте нативные проекты экосистемы: **[Mirrly TG Proxy](https://github.com/joycecurcirt539-dot/Mirrly-TG-Proxy)** и **[MirrlyGram](https://github.com/joycecurcirt539-dot/MirrlyGram)**.

---

## 3. Технический принцип работы

Приложение разделяет трафик на два независимых локальных контура обработки без перенаправления всего интернет-канала через сторонний VPN:

```text
+-----------------------------------------------------------------------------------------------+
| Компьютер пользователя (Windows 10 1809+ / Windows 11 x64)                                    |
|                                                                                               |
|  [Браузер / Discord / Игры] ----(Прямой трафик TCP/UDP 80, 443, 19294+)-------+               |
|                                                                               |               |
|                                                                               v               |
|  [Сетевой стек Windows / BFE] <====(Перехват пакетов)===> [WinDivert64.sys]                   |
|                                                                 ^                             |
|                                                                 | (%ProgramData% Service)     |
|                                                        [winws2.exe + Lua (Flowseal v2.0.0)]   |
|                                                         Десинхронизация:                      |
|                                                         - FakeTLS / HostFakeSplit / MultiSplit|
|                                                         - YouTube WS / QUIC Desync / UDP Fake |
|                                                                                               |
|  [Telegram / AyuGram / Velogram] --(127.0.0.1:1443 / 10808)-->[mirrlyengine.dll (Rust/Tokio)]|
|                                                                 | Auto-Pilot / DoH / WSS / H2 |
|                                                                 v                             |
+-----------------------------------------------------------------|-----------------------------+
                                                                  |
                                                                  v
+-----------------------------------------------------------------------------------------------+
| Сеть Cloudflare Anycast CDN (Flowseal Pool) / Личный Cloudflare Worker                        |
|                                                                                               |
|  [Cloudflare Edge Node] <---------------------------------------+                             |
+------------------------------|----------------------------------------------------------------+
                               | TCP (443 / 80)
                               v
+-----------------------------------------------------------------------------------------------+
| Серверы Telegram (DC1 - DC5)                                                                  |
+-----------------------------------------------------------------------------------------------+
```

### Ключевые инженерные принципы
1. **Kernel-level перехват (`WinDivert64.sys`):** `winws2.exe` модифицирует только стартовые пакеты рукопожатия (`ClientHello`, `SYN`, заданные UDP-шаблоны), оставляя остальной поток данных на полной скорости тарифа провайдера.
2. **Изоляция привилегированной службы:** перед установкой или запуском службы Windows `zapret` файлы `winws2.exe`, `WinDivert64.sys`, `WinDivert.dll`, `cygwin1.dll`, Lua-скрипты и списки разворачиваются в `%ProgramData%\ZapretMirrlyGUI\service\` с защищёнными правами `NTFS ACL` (`SYSTEM`/`Administrators` — полный доступ, `Users` — только чтение и выполнение) и проверкой `SHA-256`.
3. **Нативный прокси `Mirrlyengine V6`:** все соединения Telegram обрабатываются в многопоточном рантайме `Tokio` на Rust со строгой проверкой TLS-сертификатов (`rustls` + `webpki-roots`), балансировщиком дата-центров, встроенным `DoH` и автономным режимом `Auto-Pilot`.

---

## 4. Архитектура системы

```mermaid
flowchart TD
    subgraph UILayer ["1. Пользовательский интерфейс (WinUI 3 / MVVM)"]
        Dashboard["DPI обход (Пресеты, Пинг, Консоль)"]
        TgWsProxyUI["Telegram Proxy (MTProto / SOCKS5, Телеметрия)"]
        DiagnosticsUI["Диагностика (Тесты стратегий + 16 проверок)"]
        ListsUI["Редактор списков (Системные и пользовательские)"]
        SettingsUI["Настройки (Темы, Фильтры, Служба, RU/EN)"]
        TrayUI["Системный трей (ЛКМ Виджет / ПКМ Меню)"]
    end

    subgraph ServiceLayer ["2. Сервисный слой (.NET 10 / C#)"]
        ZapretSvc["ZapretService и Win32ServiceManager"]
        StagingMgr["ServiceStagingManager (ProgramData ACL + SHA-256)"]
        PresetMgr["PresetManager (zapret2 .bat, YouTube WS, GameFilter, Fakes)"]
        DiagEngine["DiagnosticEngine и SystemDiagnosticsService"]
        TgWsSvc["TgWsProxyService и TelegramLinkLauncher"]
        NativeBridge["MirrlyEngineNative (P/Invoke C-ABI)"]
    end

    subgraph TgWsEngine ["3. Нативное ядро mirrlyengine.dll (Rust)"]
        TgServer["MTProto и SOCKS5 Listeners"]
        WsPoolEngine["Warm Pool и Domain Balancer (HTTP/2 + WSS)"]
        FrontingPool["Встроенный DoH и TLS DPI Evasion"]
        AutoPilot["Auto-Pilot (Manual / Full Auto / Rescue)"]
    end

    subgraph KernelLayer ["4. Контур обхода DPI Windows"]
        WinwsProc["winws2.exe (Flowseal v2.0.0 + Lua)"]
        WinDivertDrv["WinDivert.dll / WinDivert64.sys"]
        WindowsBFE["Base Filtering Engine (BFE) и TCP Timestamps"]
    end

    Dashboard --> ZapretSvc
    Dashboard --> PresetMgr
    TgWsProxyUI --> TgWsSvc
    TrayUI --> ZapretSvc
    TrayUI --> TgWsSvc
    DiagnosticsUI --> DiagEngine
    SettingsUI --> ZapretSvc
    SettingsUI --> PresetMgr

    ZapretSvc --> StagingMgr --> WinwsProc --> WinDivertDrv --> WindowsBFE
    TgWsSvc --> NativeBridge --> TgServer
    TgServer --> WsPoolEngine
    TgServer --> FrontingPool
    TgServer --> AutoPilot
```

---

## 5. Ключевые возможности и модули

### Интерфейс WinUI 3 и системный трей
* **Темы и материалы Windows:** `Тёмная`, `Светлая` и `Чёрный графит (AMOLED)`, подложки `Mica` и `Acrylic` для главного окна и виджета трея.
* **Компактная навигация:** удалены лишние вкладки («Журнал логов», «Инструкция»); журналы работы отображаются непосредственно на рабочих экранах `DPI обход`, `Telegram Proxy` и `Диагностика`.
* **Настраиваемые глобальные горячие клавиши:** переключение обхода DPI, Telegram Proxy или обоих режимов сразу из любого приложения; переназначение комбинаций и проверка конфликтов прямо в **Настройки -> Приложение**.
* **Локализация `RU / EN`:** переключение языка интерфейса на лету через `LocalizationService` и `settings.json` (`auto` / `ru` / `en`).

### Нативный Telegram-прокси (`Mirrlyengine V6`)
* **Протоколы `MTProto` и `SOCKS5`:** генерация секретов (`dd` / `ee`), опциональная авторизация `SOCKS5`, поддержка режима раздачи в локальной сети (`0.0.0.0`).
* **Auto-Pilot и DoH:** режимы `Manual`, `Full Auto` и `Emergency Rescue`, встроенный DNS-over-HTTPS (`auto`, `system_only`, `yandex`, `adguard`, `cloudflare_clean`, `comss`), профили TLS-отпечатков и нарезка `ClientHello`.
* **Трёхплоскостная телеметрия и калибровка:** живой мониторинг состояния (`Сеть`, `Чаты`, `Медиа`), прогресс авто-калибровки и кэш профилей.
* **Надёжное подключение клиента (`TelegramLinkLauncher`):** 5-ступенчатое открытие `tg://proxy` / `tg://socks` — сначала прямая передача запущенному клиенту (`Telegram`, `AyuGram`, `Velogram`, `Kotatogram`, `64Gram`, `MaterialGram`, `exteraGram`), затем системный обработчик `tg://`, сканирование реестра, стандартные каталоги установки, резервный переход на `https://t.me/...` и копирование ссылки в буфер при ошибке.

### Ядро DPI-обхода (`Flowseal zapret2 v2.0.0`)
* **Переход на `winws2.exe` и Lua:** десинхронизация через `zapret-lib.lua`, `zapret-antidpi.lua`, `blobs.lua`, `quic-upgrade.lua`, `wssize-compensate.lua` и `wssize-retry.lua`.
* **Гибкая настройка фильтров:** управление `YouTube WS` (`disabled`, `ws-fake`, `ws-disorder`, `ws-disorder2`), выбор пользовательских TCP/UDP-портов для `GameFilter` и замена активных UDP-фейков (`ACTIVE_DISCORD_UDP.bin`, `ACTIVE_GAME_UDP.bin`).
* **Удалённые обновления списков:** обновление `.service/ipset-service.txt` и `.service/hosts` привязано к неизменяемому commit SHA с обязательной проверкой `SHA-256` и валидацией содержимого.

### Диагностика окружения и стратегий
* **16 проверок системы Flowseal v2.0.0:** проверка путей (кириллица, OneDrive), `winws2.exe`, `WinDivert64.sys`, службы `BFE`, системного прокси, `TCP Timestamps`, конфликтов (`AdGuard`, `Killer`, `Intel Connectivity`, `Check Point`, `SmartByte`), служб VPN, DoH, записей `hosts` и зависших драйверов, плюс очистка кэша Discord (`Stable`, `PTB`, `Canary`, `Development`).
* **Тестирование стратегий:** прогон пресетов с изоляцией от локального и системного прокси (`curl -q --noproxy *`), строгая проверка TLS-сертификатов, режим `DPI Checker (TCP 16-20)` и сохранение отчётов в `zapret/utils/test results/`.

---

## 6. Обзор пресетов и стратегий обхода (Flowseal v2.0.0)

| Пресет | Метод десинхронизации | Основное назначение |
| :--- | :--- | :--- |
| **`general.bat`** | Базовый сбалансированный профиль `zapret2` | Стартовый профиль для большинства провайдеров. |
| **`general (ALT1)`..`(ALT14).bat`** | Вариации Lua `fake`, `multisplit`, `multidisorder`, `hostfakesplit`, `udplen` | Альтернативные профили под разные алгоритмы ТСПУ и провайдеров. |
| **`general (EXP).bat`** | Экспериментальная сегментация Lua `hostfakesplit` + `multisplit` | Резервный профиль для сложных комбинированных фильтров. |
| **`general (FAKE TLS AUTO ALT1)`..`(ALT4).bat`** | Генерация фейкового TLS `ClientHello` + `quic-upgrade` | Профили для магистральных провайдеров и `googlevideo.com`. |
| **`general (SIMPLE FAKE).bat` / `ALT` / `ALT2`** | Упрощённый Lua-фейк с минимальной обработкой | Минимальная нагрузка при мягкой фильтрации DPI. |
| **`YouTube WS`** | Отдельный профиль `wssize` (`disabled`, `ws-fake`, `ws-disorder`, `ws-disorder2`) | Стабилизация загрузки видеопотоков YouTube. |
| **`GameFilter (TCP / UDP)`** | Исключение и фильтрация пользовательских портов | Голосовые каналы Discord (WebRTC) и онлайн-игры с ручными диапазонами. |

---

## 7. Галерея интерфейса

<div align="center">

<img src="docs/assets/release_v2_collage.png" alt="Обзор интерфейса Zapret Mirrly GUI v2" width="940" />

<br/><br/>

| Главная панель (DPI обход `winws2`) | Telegram Proxy (`Mirrlyengine V6`) |
| :-: | :-: |
| <img src="docs/screenshots/dashboard.png" alt="Панель управления DPI" width="460" /> | <img src="docs/screenshots/tg_ws_proxy.png" alt="Telegram Proxy Mirrlyengine V6" width="460" /> |

<br/>

| Диагностика и 16 проверок системы | Редактор списков доменов и IP |
| :-: | :-: |
| <img src="docs/screenshots/diagnostics.png" alt="Модуль диагностики" width="460" /> | <img src="docs/screenshots/lists.png" alt="Редактор списков" width="460" /> |

<br/>

| Настройки приложения (Темы, служба, RU / EN) | Светлая тема (Light) |
| :-: | :-: |
| <img src="docs/screenshots/settings.png" alt="Настройки" width="460" /> | <img src="docs/screenshots/light_theme.png" alt="Светлая тема" width="460" /> |

<br/>

| Тёмный графит (AMOLED) | Системный трей (ЛКМ и ПКМ) |
| :-: | :-: |
| <img src="docs/screenshots/amoled_theme.png" alt="Тема AMOLED" width="460" /> | <img src="docs/screenshots/tray_lmb.png" alt="Трей ЛКМ" width="220" /> &nbsp; <img src="docs/screenshots/tray_rmb.png" alt="Трей ПКМ" width="220" /> |

</div>

---

## 8. Быстрый старт и установка

1. Убедитесь, что используется **Windows 10 версии 1809+ (x64)** или **Windows 11 (x64)**.
2. Скачайте со страницы **[Релизов GitHub](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/releases/latest)**:
   * **Рекомендуется:** **`ZapretMirrlyGUI-Setup.exe`** — фирменный установщик, который проверяет совместимость ОС и `BFE`, при необходимости устанавливает подписанный **Microsoft Visual C++ 2015–2022 Redistributable (x64)**, разворачивает приложение в распакованном виде в `C:\Program Files\Zapret Mirrly GUI`, создаёт ярлыки и добавляет деинсталлятор в «Приложения и возможности».
   * **Альтернатива:** **`ZapretMirrlyGUI-Portable.exe`** — одиночный переносимый EXE без установки (поместите в каталог без кириллицы и вне OneDrive).
3. При первом запуске подтвердите запрос UAC (права Администратора необходимы для драйвера `WinDivert64.sys`).
4. На вкладке **«DPI обход»** выберите пресет (или проверьте оптимальный профиль во вкладке **«Диагностика»**) и нажмите **«Запустить обход»**, либо установите фоновую службу в **«Настройках»**.
5. Для работы Telegram без общего VPN перейдите на вкладку **«Telegram Proxy»**, включите `mirrlyengine` и нажмите **«Подключить Telegram»**. При необходимости переназначьте глобальные горячие клавиши в **«Настройки -> Приложение»**.

> [!TIP]
> ### Настройки браузера для стабильной работы YouTube
> 1. При проблемах с загрузкой видео отключите экспериментальный `QUIC` (`chrome://flags/#enable-quic` -> **Disabled**) или используйте профиль `YouTube WS`.
> 2. Включите безопасный DNS (`DNS over HTTPS`) в браузере (например, `Cloudflare`, `AdGuard` или `Yandex`), если провайдер подменяет обычные DNS-ответы.

---

## 9. Конфигурация и параметры (`settings.json`)

Настройки приложения хранятся в `%LocalAppData%\ZapretMirrlyGUI\settings.json` (`Services/SettingsManager.cs`):

| Ключ | Значение по умолчанию | Описание |
| :--- | :--- | :--- |
| `LastSelectedPreset` | `"general.bat"` | Активный пресет `zapret2` (`winws2.exe`) |
| `AppTheme` | `"Dark"` | Тема интерфейса (`Dark`, `Light`, `Amoled`) |
| `AppLanguage` | `"auto"` | Язык интерфейса (`auto`, `ru`, `en`) |
| `AppBackdropType` | `"Mica"` | Подложка главного окна (`Mica`, `Acrylic`, `None`) |
| `TrayBackdropType` | `"Acrylic"` | Подложка окна в трее (`Acrylic`, `Mica`, `None`) |
| `ProxyMode` | `"MTPROTO"` | Протокол Telegram-прокси (`MTPROTO`, `SOCKS5`) |
| `TgWsProxyHost` | `"127.0.0.1"` | Адрес прослушивания (`127.0.0.1` или `0.0.0.0` для LAN) |
| `TgWsProxyPort` | `1443` | Локальный порт `MTProto` |
| `Socks5ProxyPort` | `10808` | Локальный порт `SOCKS5` |
| `AutoPilotMode` | `1` | Режим `Auto-Pilot` (`0` = Manual, `1` = Full Auto, `2` = Emergency Rescue) |
| `ProxyDohMode` | `"auto"` | Режим DoH (`auto`, `system_only`, `yandex`, `adguard`, `cloudflare_clean`, `comss`) |
| `ProxySpeedPreset` | `"TURBO"` | Профиль сокетных буферов (`ECO`, `BALANCED`, `TURBO`, `ULTRA`) |
| `TgWsProxyWorkerDomains` | `""` | Домен личного Cloudflare Worker (опционально) |
| `BindInterface` | `"default"` | Сетевой интерфейс привязки для `winws2` |
| `IpProtocolMode` | `"ipv4"` | Семейство протоколов (`ipv4`, `all`) |
| `HotKeysEnabled` | `true` | Включение глобальных горячих клавиш |
| `HotKeyToggleDpi` | `"Ctrl+Alt+Z"` | Горячая клавиша переключения обхода DPI |
| `HotKeyToggleTg` | `"Ctrl+Alt+X"` | Горячая клавиша переключения Telegram Proxy |
| `HotKeyToggleAll` | `"Ctrl+Alt+C"` | Горячая клавиша одновременного переключения DPI и прокси |
| `GameFilterCustomTcpPorts` | `""` | Пользовательские диапазоны TCP-портов для `GameFilter` |
| `GameFilterCustomUdpPorts` | `""` | Пользовательские диапазоны UDP-портов для `GameFilter` |

---

## 10. Создание и настройка личного Cloudflare Worker

При желании можно подключить собственный домен Cloudflare Worker вместо общего пула Anycast CDN:

1. Откройте [dash.cloudflare.com](https://dash.cloudflare.com/) и перейдите в **Workers & Pages** -> **Create application** -> **Create Worker**.
2. Задайте имя воркера, разверните код с поддержкой `cloudflare:sockets` и скопируйте адрес вида `my-proxy.user.workers.dev`.
3. В **Zapret Mirrly GUI** откройте вкладку **«Telegram Proxy»**, укажите домен в поле **«Домен Cloudflare Worker»**, выберите режим `Worker` при использовании `SOCKS5` и нажмите **«Применить параметры»**.

---

## 11. Экосистема Mirrly (Android, Core, Benchmarks)

Проекты экосистемы **Mirrly** используют единое сетевое ядро и общие инженерные стандарты под разные платформы:

| Проект | Платформа | Назначение и ключевой стек | Репозиторий |
| :--- | :--- | :--- | :--- |
| **`mirrlyengine`** | Windows, Linux, macOS, Android, iOS | Каноническое прокси-ядро на Rust (`Tokio`, `rustls`, `h2`, `AutoPilot`, 101 `C-FFI` / 65 `JNI`) | [mirrlyengine](https://github.com/joycecurcirt539-dot/mirrlyengine) |
| **`Zapret Mirrly GUI`** | Windows 10 (1809+) / 11 `x64` | Десктоп-оболочка `WinUI 3` для `Flowseal zapret2` и встроенного прокси `mirrlyengine.dll` | [zapret-mirrly-gui](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui) |
| **`Mirrly TG Proxy`** | Android 8.0+ | Локальный шлюз для Telegram без root и без системного VPN (`Kotlin`, `Compose`, `libmirrlyengine.so`) | [Mirrly-TG-Proxy](https://github.com/joycecurcirt539-dot/Mirrly-TG-Proxy) |
| **`MirrlyGram`** | Android 6.0+ | Открытый форк Telegram (`13.2.2`) со встроенным `libmirrlyengine.so`, заметками и Яндекс Картами | [MirrlyGram](https://github.com/joycecurcirt539-dot/MirrlyGram) |
| **`MirrlyBench`** | Windows, Linux, Android | Изолированный кроссплатформенный стенд тестирования, профилирования и сравнения `mirrlyengine` | [MirrlyBench](https://github.com/joycecurcirt539-dot/MirrlyBench) |
| **`Mirrly`** | Windows 10 / 11 `x64` | Портативная `WinUI`-оболочка для `scrcpy` и `adb` (USB / Wi-Fi QR pairing) | [Mirrly](https://github.com/joycecurcirt539-dot/Mirrly) |
| **`MirrlyDev (Сайт)`** | Web | Единый официальный сайт проектов, релизов и документации экосистемы MirrlyDev | [Сайт](https://joycecurcirt539-dot.github.io/Mirrly-TG-Proxy-Web/) / [GitHub](https://github.com/joycecurcirt539-dot/Mirrly-TG-Proxy-Web) |

---

## 12. Структура проекта и воспроизводимая сборка из исходного кода

### Структура каталогов

```text
ZapretMirrlyGUI/
├── .github/workflows/           # CI/CD релизный workflow (двойная проверка SHA-256 и provenance)
├── .service/                    # Удалённо обновляемые hosts, ipset-service.txt и version.txt
├── Assets/                      # Встроенные ресурсы (иконки, CloudTips QR, mirrlyengine.dll, zapret.zip)
├── docs/
│   ├── assets/                  # Коллаж release_v2_collage.png и social_preview.png
│   └── screenshots/             # Актуальные скриншоты интерфейса v2
├── Pages/                       # Страницы WinUI 3 (Dashboard, TgWsProxy, Lists, Diagnostics, Support, Settings)
├── scripts/
│   └── build.bat                # Скрипт локальной Release-сборки
├── Services/                    # Бизнес-логика (ZapretService, ServiceStagingManager, PresetManager, TelegramLinkLauncher и др.)
├── ViewModels/                  # ViewModel-слой (CommunityToolkit.Mvvm)
├── zapret/                      # Бандл Flowseal zapret2 v2.0.0 (winws2.exe, WinDivert64.sys, lua, lists, utils)
├── global.json                  # Точная фиксация .NET SDK (10.0.116, rollForward: disable)
├── packages.lock.json           # Зафиксированный граф зависимостей NuGet с хешами SHA-512
├── MainWindow.xaml / .cs        # Главное окно WinUI 3 и контроллер тем/локализации
├── TrayWindow.xaml / .cs        # Виджет (ЛКМ) и меню (ПКМ) системного трея
└── ZapretMirrlyGUI.csproj       # Проект .NET 10 (net10.0-windows10.0.26100.0) / Windows App SDK 1.8
```

### Воспроизводимая сборка из исходного кода

**Требования для разработчика:**
* ОС для сборки: **Windows 10 / 11 `x64`** или `windows-2025` runner;
* **.NET SDK `10.0.116`** (строго зафиксирован в [global.json](global.json));
* Компоненты Windows App SDK 1.8 / Windows SDK `10.0.26100.0` (подтягиваются по [packages.lock.json](packages.lock.json)).

```powershell
# 1. Клонирование точного релизного тега
git clone --branch v2.1.0 --depth 1 https://github.com/joycecurcirt539-dot/zapret-mirrly-gui.git
cd zapret-mirrly-gui
$sha = (git rev-parse HEAD).Trim()

# 2. Детерминированное окружение и сборка в Single-File EXE
$env:TZ = "UTC"
$env:LC_ALL = "C.UTF-8"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"

dotnet publish ZapretMirrlyGUI.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -m:1 `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:SkipZipZapret=true `
  -p:ContinuousIntegrationBuild=true `
  -p:Deterministic=true `
  -p:DeterministicSourcePaths=true `
  -p:RestoreLockedMode=true `
  -p:SourceRevisionId=$sha `
  -o release
```

---

## 13. Сравнение с альтернативами

| Возможность | Zapret Mirrly GUI | GoodbyeDPI | GoodbyeDPI GUI | Консольный zapret |
| :--- | :---: | :---: | :---: | :---: |
| **Графический интерфейс** | **WinUI 3 (Dark / Light / AMOLED)** | Нет | WinForms | Нет |
| **Встроенный прокси Telegram** | **Mirrlyengine V6 (Rust: MTProto + SOCKS5)** | Нет | Нет | Нет |
| **Ядро обхода DPI** | **Flowseal `zapret2` (`winws2.exe` + Lua)** | `goodbyedpi.exe` | `goodbyedpi.exe` | `winws2.exe` / `winws.exe` |
| **Управление службой Windows** | **Win32 API + `%ProgramData%` ACL / SHA-256** | Через `.cmd` | Ограничено | Через `service.bat` |
| **Диагностика сети** | **16 проверок среды + тесты стратегий** | Нет | Нет | PowerShell / CMD скрипт |
| **Формат поставки** | **Self-Contained Single EXE (Win10 1809+ x64)** | Архив | Архив | Архив |
| **Синхронная экосистема с Android** | **`Mirrly TG Proxy` / `MirrlyGram` (`mirrlyengine`)** | Нет | Нет | Нет |

---

## 14. График активности разработки и динамика звезд

<div align="center">

[![Activity Graph](https://github-readme-activity-graph.vercel.app/graph?username=joycecurcirt539-dot&repo=zapret-mirrly-gui&theme=tokyo-night&hide_border=true)](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui)

<br/><br/>

<a href="https://www.star-history.com/?repos=joycecurcirt539-dot%2Fzapret-mirrly-gui&type=date&legend=top-left">
 <picture>
   <source media="(prefers-color-scheme: dark)" srcset="https://api.star-history.com/chart?repos=joycecurcirt539-dot/zapret-mirrly-gui&type=date&theme=dark&legend=top-left" />
   <source media="(prefers-color-scheme: light)" srcset="https://api.star-history.com/chart?repos=joycecurcirt539-dot/zapret-mirrly-gui&type=date&legend=top-left" />
   <img alt="Star History Chart" src="https://api.star-history.com/chart?repos=joycecurcirt539-dot/zapret-mirrly-gui&type=date&legend=top-left" />
 </picture>
</a>

</div>

---

## 15. Хронология развития

| Версия / Дата | Ключевой этап | Основные изменения |
| :--- | :--- | :--- |
| **`v1.0.0`** (20.07.2026) | Генезис | Первый публичный релиз: базовый интерфейс WinUI 3, интеграция `winws`, управление службами Windows. |
| **`v1.1.0–1.1.7`** | Fluent, трей и диагностика | Поддержка Mica/Acrylic, виджет и меню системного трея, первые модули диагностики и редактор списков. |
| **`v1.1.8–1.2.0`** | Ранний прокси и GameFilter | Интеграция прокси-подсистемы и пользовательских портов GameFilter на базе ранних сборок Flowseal. |
| **`v2.0.0`** (17.12.2026) | `zapret2` + `Mirrlyengine V6` | Переход на Flowseal `zapret2` (`winws2.exe`, Lua), замена прокси на нативный `mirrlyengine.dll` (Rust), 16 проверок диагностики, редизайн UI/трея, `RU / EN`, усиление безопасности и детерминированная сборка. |
| **`v2.0.1`** (17.12.2026) | Стабилизация и `tg://` фикс | 5-ступенчатый резолвер `TelegramLinkLauncher` (исправлена ошибка «Приложение не найдено»), обновление галереи скриншотов, коллажа и системных требований. |
| **`v2.0.2`** (17.12.2026) | Экосистема MirrlyDev | Актуализирована страница «О проекте и поддержка» (`Mirrly TG Proxy`, `MirrlyGram`, `MirrlyBench`, `Mirrly`, портал `MirrlyDev`), удалены устаревшие карточки и обновлены ссылки репозиториев. |
| **`v2.1.0`** (17.12.2026) | Установщик Setup и горячие клавиши | Создан фирменный GUI-установщик и деинсталлятор (`ZapretMirrlyGUI-Setup.exe`) с проверкой Windows 10 1809+ x64, автоустановкой VC++ Redistributable x64 и распакованным развёртыванием; добавлена настройка глобальных горячих клавиш в UI и лог сбоев запуска в `Program.cs`. |

---

## 16. Безопасность, приватность и проверка целостности

* **Локальная обработка и отсутствие трекинга:** приложение не содержит аналитики, рекламы и не пропускает ваш общий трафик через сторонние VPN-серверы; определение провайдера в `IspService` использует только HTTPS без авто-редиректов.
* **Строгая валидация TLS:** и в HTTPS-диагностике (`NetworkLatencyService`), и внутри `mirrlyengine.dll` (`rustls` + `webpki-roots`) отключены любые обходы проверки сертификатов.
* **Защищённый запуск службы (`ServiceStagingManager`):** бинарники `winws2.exe`, `WinDivert64.sys` и конфигурации разворачиваются в `%ProgramData%\ZapretMirrlyGUI\service\` с контролем reparse point, строгими `NTFS ACL` и проверкой `SHA-256` перед запуском службы от `LocalSystem`.
* **Криптографическая проверка релиза:** к каждому релизу прилагаются файл контрольных сумм `SHA256SUMS.txt` и аттестация GitHub Build Provenance (`actions/attest-build-provenance`). Статус добавления доверенной CA Authenticode-подписи отслеживается в [#5](https://github.com/joycecurcirt539-dot/zapret-mirrly-gui/issues/5).

### Проверка файла после скачивания (`PowerShell`)

```powershell
# 1. Сверка локального SHA-256 с SHA256SUMS.txt из релиза
(Get-FileHash -Algorithm SHA256 ".\ZapretMirrlyGUI.exe").Hash.ToLowerInvariant()

# 2. Криптографическая проверка аттестации сборки через GitHub CLI
gh attestation verify ".\ZapretMirrlyGUI.exe" -R joycecurcirt539-dot/zapret-mirrly-gui
```

---

## 17. Благодарности и лицензия

* **[bol-van](https://github.com/bol-van)** — автор движка десинхронизации [zapret](https://github.com/bol-van/zapret) (`winws` / `winws2`).
* **[Flowseal](https://github.com/Flowseal)** — автор конфигураций [zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) и концепции [tg-ws-proxy](https://github.com/Flowseal/tg-ws-proxy).
* **[basil00 (WinDivert)](https://reqcrypt.org/windivert.html)** — автор драйвера перехвата пакетов Windows Packet Divert.
* **[ValdikSS (GoodbyeDPI)](https://github.com/ValdikSS)** — исследователь методов противодействия DPI.
* **[joycecurcirt539-dot](https://github.com/joycecurcirt539-dot)** — автор и разработчик экосистемы Mirrly (`zapret-mirrly-gui`, `mirrlyengine`, `Mirrly-TG-Proxy`, `MirrlyGram`, `MirrlyBench`, `Mirrly`).

Распространяется на условиях лицензии [MIT](LICENSE).
