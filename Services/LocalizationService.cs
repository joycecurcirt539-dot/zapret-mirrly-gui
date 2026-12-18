using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace ZapretMirrlyGUI.Services;

public static class LocalizationService
{
    public static string SelectedLanguage { get; private set; } = "auto";
    public static string EffectiveLanguage { get; private set; } = "ru";
    public static bool IsEnglish => string.Equals(EffectiveLanguage, "en", StringComparison.OrdinalIgnoreCase);

    public static event Action? LanguageChanged;

    private static readonly DependencyProperty OrigTextProperty = DependencyProperty.RegisterAttached(
        "OrigText", typeof(string), typeof(LocalizationService), new PropertyMetadata(null));
    private static readonly DependencyProperty OrigContentProperty = DependencyProperty.RegisterAttached(
        "OrigContent", typeof(string), typeof(LocalizationService), new PropertyMetadata(null));
    private static readonly DependencyProperty OrigHeaderProperty = DependencyProperty.RegisterAttached(
        "OrigHeader", typeof(string), typeof(LocalizationService), new PropertyMetadata(null));
    private static readonly DependencyProperty OrigPlaceholderProperty = DependencyProperty.RegisterAttached(
        "OrigPlaceholder", typeof(string), typeof(LocalizationService), new PropertyMetadata(null));
    private static readonly DependencyProperty OrigToolTipProperty = DependencyProperty.RegisterAttached(
        "OrigToolTip", typeof(string), typeof(LocalizationService), new PropertyMetadata(null));
    private static readonly DependencyProperty OrigOnContentProperty = DependencyProperty.RegisterAttached(
        "OrigOnContent", typeof(string), typeof(LocalizationService), new PropertyMetadata(null));
    private static readonly DependencyProperty OrigOffContentProperty = DependencyProperty.RegisterAttached(
        "OrigOffContent", typeof(string), typeof(LocalizationService), new PropertyMetadata(null));
    private static readonly DependencyProperty OrigAutomationNameProperty = DependencyProperty.RegisterAttached(
        "OrigAutomationName", typeof(string), typeof(LocalizationService), new PropertyMetadata(null));

    private static readonly Dictionary<string, string> RuToEn = new(StringComparer.Ordinal)
    {
        // Shared / Generic
        ["-- мс"] = "-- ms",
        ["2 сек"] = "2 sec",
        ["5 сек"] = "5 sec",
        ["10 сек"] = "10 sec",
        ["15 сек"] = "15 sec",
        ["Готово"] = "Done",
        ["Закрыть"] = "Close",
        ["Применить"] = "Apply",
        ["Отменить изменения"] = "Discard changes",
        ["Сбросить"] = "Reset",
        ["Удалить"] = "Delete",
        ["Выбрать"] = "Select",
        ["Обзор..."] = "Browse...",
        ["Открыть"] = "Open",
        ["Открыть окно"] = "Open window",
        ["Выйти"] = "Exit",
        ["Выход"] = "Exit",
        ["Запуск"] = "Start",
        ["Запустить"] = "Start",
        ["Стоп"] = "Stop",
        ["Проверить"] = "Check",
        ["Обновить"] = "Update",
        ["Скачать"] = "Download",
        ["Скачать обновление"] = "Download update",
        ["Пропустить"] = "Skip",
        ["Заменить"] = "Replace",
        ["Сохранить список"] = "Save list",
        ["Переустановить"] = "Reinstall",
        ["Создать бэкап"] = "Create backup",
        ["Восстановить из ZIP"] = "Restore from ZIP",
        ["Рекомендуется"] = "Recommended",
        ["Новый"] = "New",
        ["Релиз"] = "Release",
        ["Предрелиз"] = "Pre-release",
        ["Не определена"] = "Not detected",
        ["НЕ ПРОВЕРЕНО"] = "NOT CHECKED",
        ["Проверка..."] = "Checking...",

        // Navigation & Shell (MainWindow)
        ["Развернуть или свернуть меню"] = "Expand or collapse menu",
        ["DPI обход"] = "DPI bypass",
        ["Обход блокировок Discord и YouTube (winws2)"] = "Discord and YouTube DPI bypass (winws2)",
        ["Прокси Telegram на базе mirrlyengine (MTProto / SOCKS5)"] = "Telegram proxy powered by mirrlyengine (MTProto / SOCKS5)",
        ["Списки"] = "Lists",
        ["Редактирование списков доменов и IP-исключений"] = "Edit domain lists and IP exclusions",
        ["Диагностика"] = "Diagnostics",
        ["Тестирование стратегий и системные проверки"] = "Strategy testing and system checks",
        ["Версия актуальна"] = "Up to date",
        ["Приложение актуально"] = "Application is up to date",
        ["Установлена последняя версия Zapret Mirrly GUI (v2.1.3)."] = "You have the latest version of Zapret Mirrly GUI (v2.1.3).",
        ["Поддержать"] = "Support",
        ["Поддержка разработки и авторы компонентов"] = "Support development and component authors",
        ["Настройки"] = "Settings",
        ["Параметры приложения, фильтров и обновлений"] = "Application, filter, and update settings",
        ["Что нового в v2.1.3"] = "What is new in v2.1.3",
        ["Версия 2.1.3"] = "Version 2.1.3",

        // Tray Window
        ["Доступно обновление"] = "Update available",
        ["Остановлен"] = "Stopped",
        ["АКТИВНЫЙ ПРЕСЕТ"] = "ACTIVE PRESET",
        ["Запустить всё"] = "Start all",
        ["Подключить Telegram к прокси"] = "Connect Telegram to proxy",
        ["Подключить Telegram"] = "Connect Telegram",
        ["MTProto • Выкл"] = "MTProto • Off",

        // DashboardPage
        ["Локальный перехватчик winws2.exe и мониторинг доступности"] = "Local winws2.exe packet interceptor and reachability monitor",
        ["Потери"] = "Loss",
        ["Провайдер: определение..."] = "ISP: detecting...",
        ["Запуск и остановка локального процесса winws2.exe для обхода DPI-блокировок."] = "Start and stop the local winws2.exe process for DPI bypass.",
        ["Запустить обход"] = "Start bypass",
        ["ЖУРНАЛ ЗАПУСКА"] = "LAUNCH LOG",
        ["События запуска winws2.exe, загрузки списков и службы Windows."] = "winws2.exe launch events, list loads, and Windows service logs.",
        ["Копировать журнал"] = "Copy log",
        ["Очистить журнал"] = "Clear log",
        ["СТРАТЕГИЯ ОБХОДА"] = "BYPASS STRATEGY",
        ["Активный пресет"] = "Active preset",
        ["Выбор сценария (.bat) для winws2. Оптимальную стратегию можно определить на вкладке «Диагностика»."] = "Select a winws2 (.bat) script. You can find the best strategy in the Diagnostics tab.",
        ["Пресет изменён"] = "Preset changed",
        ["АРГУМЕНТЫ WINWS2"] = "WINWS2 ARGUMENTS",
        ["Итоговые параметры командной строки, с которыми запускается winws2.exe."] = "Final command-line arguments passed to winws2.exe.",
        ["Копировать аргументы"] = "Copy arguments",
        ["РЕЗУЛЬТАТ ДИАГНОСТИКИ"] = "DIAGNOSTIC RESULT",
        ["Оптимальная стратегия применена"] = "Optimal strategy applied",
        ["По результатам тестирования система выбрала наиболее успешный пресет для текущей сети."] = "Based on test results, the top-performing preset was selected for the current network.",

        // TgWsProxyPage
        ["Нативное ядро mirrlyengine: MTProto и SOCKS5, Auto-Pilot, DoH и DPI-обход"] = "Native mirrlyengine core: MTProto and SOCKS5, Auto-Pilot, DoH, and DPI bypass",
        ["Сеть"] = "Network",
        ["Чаты"] = "Chats",
        ["Медиа"] = "Media",
        ["Запустить или остановить авто-калибровку профилей"] = "Start or stop automatic profile calibration",
        ["Калибровать"] = "Calibrate",
        ["Проба"] = "Probe",
        ["Проверить доступность транспорта через mirrlyengine"] = "Check transport reachability through mirrlyengine",
        ["Копировать ссылку tg://"] = "Copy tg:// link",
        ["ЖУРНАЛ MIRRLYENGINE"] = "MIRRLYENGINE LOG",
        ["ОСНОВНЫЕ ПАРАМЕТРЫ"] = "CORE SETTINGS",
        ["Протокол"] = "Protocol",
        ["Локальный порт"] = "Local port",
        ["Хост прослушивания"] = "Listen host",
        ["127.0.0.1 — только локальный ПК; 0.0.0.0 — вся локальная сеть."] = "127.0.0.1 — local PC only; 0.0.0.0 — entire local network.",
        ["Секрет MTProto (32 hex / dd / ee)"] = "MTProto secret (32 hex / dd / ee)",
        ["32-значный hex"] = "32-char hex",
        ["Auto-Pilot (владение DPI-настройками)"] = "Auto-Pilot (DPI ownership)",
        ["Full Auto (авто-подбор)"] = "Full Auto (auto-tuning)",
        ["Manual (ручное управление)"] = "Manual (manual control)",
        ["Emergency Rescue (аварийный)"] = "Emergency Rescue",
        ["Автозапуск с приложением"] = "Auto-start with app",
        ["Логин (опц.)"] = "Username (opt.)",
        ["Пароль (опц.)"] = "Password (opt.)",
        ["СЕТЬ И DOH"] = "NETWORK & DOH",
        ["Встроенный DoH"] = "Built-in DoH",
        ["Автоопределение"] = "Auto-detect",
        ["Профиль буферов"] = "Buffer profile",
        ["ECO (128 КБ)"] = "ECO (128 KB)",
        ["BALANCED (256 КБ)"] = "BALANCED (256 KB)",
        ["TURBO (512 КБ)"] = "TURBO (512 KB)",
        ["ULTRA (1 МБ)"] = "ULTRA (1 MB)",
        ["Cloudflare / Edge маршрутизация"] = "Cloudflare / Edge routing",
        ["Домен Cloudflare Worker (опционально)"] = "Cloudflare Worker domain (optional)",
        ["Точная настройка DPI и сети"] = "Advanced DPI & network tuning",
        ["Режим Split"] = "Split mode",
        ["TLS поверх туннеля"] = "TLS over tunnel",
        ["HTTP:80 Fallback при сбое TLS"] = "HTTP:80 fallback on TLS failure",
        ["Применить параметры"] = "Apply settings",
        ["Сбросить кэш профилей калибровки"] = "Reset calibration profile cache",

        // ListsPage
        ["СПИСКИ ПРАВИЛ"] = "RULE LISTS",
        ["Домены и исключения DPI"] = "Domains and DPI exclusions",
        ["Поиск домена или IP..."] = "Search domain or IP...",
        ["Перейти к первому совпадению"] = "Jump to first match",
        ["Открыть папку lists"] = "Open lists folder",
        ["Папка lists"] = "lists folder",

        // DiagnosticsPage
        ["Диагностика и подбор стратегий"] = "Diagnostics and strategy tuning",
        ["Тестирование конфигураций winws2.exe (Flowseal v2.0) и аудит системы"] = "Testing winws2.exe configs (Flowseal v2.0) and system audit",
        ["Тестирование стратегий"] = "Strategy testing",
        ["Системная диагностика"] = "System diagnostics",
        ["Отчеты"] = "Reports",
        ["Открыть папку с отчетами test results"] = "Open test results reports folder",
        ["ПАРАМЕТРЫ ПРОВЕРКИ"] = "TEST PARAMETERS",
        ["Тип проверки"] = "Test mode",
        ["Стандартный (HTTP)"] = "Standard (HTTP)",
        ["Режим прогона"] = "Run scope",
        ["Все пресеты"] = "All presets",
        ["Выборочно"] = "Custom selection",
        ["Стратегии для проверки"] = "Strategies to test",
        ["Таймаут"] = "Timeout",
        ["Свой хост DPI Checker:"] = "Custom DPI Checker host:",
        ["По умолчанию suite.v2.json (например: cdn.example.com)"] = "Default suite.v2.json (e.g. cdn.example.com)",
        ["Нажмите «Запустить проверку»"] = "Click \"Start test\"",
        ["ТАБЛИЦА ЛИДЕРОВ"] = "LEADERBOARD",
        ["Рейтинг стратегий winws2"] = "winws2 strategy ranking",
        ["ОПТИМАЛЬНАЯ СТРАТЕГИЯ"] = "BEST STRATEGY",
        ["Как службу"] = "As service",
        ["ХОД ПРОВЕРКИ"] = "TEST OUTPUT",
        ["Копировать лог диагностики"] = "Copy diagnostics log",
        ["АУДИТ СРЕДЫ"] = "ENVIRONMENT AUDIT",
        ["16 ПРОВЕРОК СИСТЕМЫ FLOWSEAL v2.0"] = "16 FLOWSEAL v2.0 SYSTEM CHECKS",
        ["Проверка BFE, WinDivert64.sys, TCP Timestamps, системного прокси, DoH, файла hosts и конфликтующих фильтров."] = "Checks BFE, WinDivert64.sys, TCP Timestamps, system proxy, DoH, hosts file, and conflicting filters.",
        ["Запустить проверку"] = "Run check",
        ["ИСПРАВЛЕНИЕ И ОЧИСТКА"] = "FIXES & CLEANUP",
        ["Устранить конфликты и драйвер"] = "Fix conflicts and driver",
        ["Очистить кэш Discord (все ветки)"] = "Clear Discord cache (all branches)",
        ["Системная проверка не запускалась"] = "System diagnostics has not been run yet",
        ["Будут проверены драйвер WinDivert64.sys, BFE, прокси, DoH, hosts, пути и конфликтующее ПО."] = "Checks WinDivert64.sys driver, BFE, proxy, DoH, hosts, paths, and conflicting software.",

        // SettingsPage Navigation & Subpages
        ["Приложение, фильтры и обновления"] = "App, filters, and updates",
        ["Приложение"] = "Application",
        ["Фильтры DPI"] = "DPI Filters",
        ["Файлы и пути"] = "Files & Paths",
        ["Обновления"] = "Updates",
        ["Параметры приложения"] = "Application settings",
        ["Оформление, системная служба Windows и поведение в трее"] = "Appearance, Windows service, and tray behavior",
        ["ОФОРМЛЕНИЕ И ЭФФЕКТЫ"] = "APPEARANCE & EFFECTS",
        ["Язык интерфейса"] = "Interface language",
        ["Язык интерфейса приложения (RU / EN)"] = "Application interface language (RU / EN)",
        ["Авто (Система)"] = "Auto (System)",
        ["Цветовая тема"] = "Color theme",
        ["Светлая, Тёмная или Чёрный графит (AMOLED)"] = "Light, Dark, or Pitch Graphite (AMOLED)",
        ["Тёмная"] = "Dark",
        ["Чёрный графит"] = "Pitch Graphite",
        ["Светлая"] = "Light",
        ["Фон главного окна"] = "Main window backdrop",
        ["Mica — минимум нагрузки на GPU; Acrylic — матовое стекло"] = "Mica — minimal GPU load; Acrylic — frosted glass",
        ["Mica (Рекомендуется)"] = "Mica (Recommended)",
        ["Acrylic (Матовое стекло)"] = "Acrylic (Frosted glass)",
        ["Сплошной фон"] = "Solid background",
        ["Размытие виджета в трее (Acrylic)"] = "Tray widget blur (Acrylic)",
        ["Полупрозрачный фон окна в области уведомлений"] = "Translucent background for the notification tray popup",
        ["СЛУЖБА WINDOWS (WINWS2)"] = "WINDOWS SERVICE (WINWS2)",
        ["Состояние службы zapret"] = "zapret service status",
        ["Фоновая служба Windows для запуска обхода DPI при старте системы без открытого окна."] = "Windows background service to run DPI bypass at boot without an open window.",
        ["Установить службу"] = "Install service",
        ["ЗАПУСК И СИСТЕМНЫЙ ТРЕЙ"] = "STARTUP & SYSTEM TRAY",
        ["Запускать вместе с Windows"] = "Start with Windows",
        ["Автоматический старт GUI при входе в систему"] = "Launch GUI automatically at user logon",
        ["Сворачивать в трей при закрытии"] = "Minimize to tray on close",
        ["Кнопка «Закрыть» скрывает окно в область уведомлений"] = "Closing the window hides it to the system tray",
        ["Сворачивать в трей при минимизации"] = "Minimize to tray when minimized",
        ["Скрывает окно с панели задач при обычном сворачивании"] = "Hides the window from the taskbar when minimized",
        ["Фильтры DPI (Flowseal v2.0)"] = "DPI Filters (Flowseal v2.0)",
        ["Управление портами GameFilter, профилем YouTube WS, активными UDP-фейками и списками IP"] = "Manage GameFilter ports, YouTube WS profile, active UDP fakes, and IP lists",
        ["ИГРОВОЙ ФИЛЬТР ПОРТОВ (GAMEFILTER)"] = "GAME PORT FILTER (GAMEFILTER)",
        ["Отключен (только стандартные порты)"] = "Disabled (standard ports only)",
        ["Минимальная нагрузка, без обработки игровых портов 1024+"] = "Minimal overhead, skips gaming ports 1024+",
        ["TCP и UDP порты"] = "TCP and UDP ports",
        ["Расширяет обход DPI на порты 1024-65535 (необходимо для голосовых каналов и игр)."] = "Extends DPI bypass to ports 1024-65535 (needed for voice channels and games).",
        ["Только TCP порты"] = "TCP ports only",
        ["Фильтрация только TCP-соединений в указанном диапазоне"] = "Filter only TCP connections within the specified range",
        ["Только UDP порты"] = "UDP ports only",
        ["Фильтрация только UDP-пакетов (голос, игры, WebRTC)"] = "Filter only UDP packets (voice, gaming, WebRTC)",
        ["Пользовательские диапазоны портов (опционально, например 1024-1934,1936-65535)"] = "Custom port ranges (optional, e.g. 1024-1934,1936-65535)",
        ["YOUTUBE WS И АКТИВНЫЕ UDP-ФЕЙКИ"] = "YOUTUBE WS & ACTIVE UDP FAKES",
        ["Профиль YouTube WS (Lua wssize)"] = "YouTube WS profile (Lua wssize)",
        ["Специальный профиль для googlevideo.com"] = "Dedicated profile for googlevideo.com",
        ["ws-disorder (По умолчанию)"] = "ws-disorder (Default)",
        ["ws-disorder2 (альтернатива)"] = "ws-disorder2 (alternative)",
        ["Отключен (disabled)"] = "Disabled",
        ["АВТООБУЧЕНИЕ И СЕТЕВОЙ АДАПТЕР"] = "AUTO-HOSTLIST & NETWORK ADAPTER",
        ["Автообучение списка (Auto Hostlist)"] = "Auto Hostlist learning",
        ["Добавлять сбойные домены в lists\\autohostlist.txt в GUI и службе"] = "Append failing domains to lists\\autohostlist.txt in GUI and service",
        ["Привязка к интерфейсу (--wf-iface)"] = "Interface binding (--wf-iface)",
        ["Ограничить winws2 выбранным сетевым адаптером"] = "Restrict winws2 to the selected network adapter",
        ["РЕЖИМ СПИСКОВ IP (IPSET)"] = "IP LIST MODE (IPSET)",
        ["Только адреса из ipset-all.txt (loaded)"] = "Addresses from ipset-all.txt only (loaded)",
        ["Применять IP-правила строго для списка ipset-all.txt"] = "Apply IP rules strictly to ipset-all.txt",
        ["Отключен (none)"] = "Disabled (none)",
        ["Использовать только списки доменов без фильтрации ipset-all.txt"] = "Use domain lists only without ipset-all.txt filtering",
        ["Все IP кроме исключений (any)"] = "All IPs except exclusions (any)",
        ["Перехватывать любой неисключённый трафик"] = "Intercept all non-excluded traffic",
        ["Файлы и каталоги"] = "Files & Directories",
        ["Пути расположения winws2, пользовательские списки, резервные копии и сброс"] = "winws2 paths, custom lists, backups, and reinstall",
        ["Быстрый доступ к папкам"] = "Quick folder access",
        ["Открыть рабочий каталог zapret или папку со списками доменов"] = "Open zapret working folder or domain lists directory",
        ["Папка zapret"] = "zapret folder",
        ["Автоопределение рабочих путей"] = "Auto-detect working paths",
        ["Отключите, чтобы задать пользовательские папки вручную"] = "Disable to specify custom directories manually",
        ["Папка zapret (где находится bin\\winws2.exe)"] = "zapret folder (containing bin\\winws2.exe)",
        ["Папка списков доменов (lists)"] = "Domain lists folder (lists)",
        ["zapret\\lists (по умолчанию)"] = "zapret\\lists (default)",
        ["РЕЗЕРВНОЕ КОПИРОВАНИЕ (ZIP)"] = "BACKUP & RESTORE (ZIP)",
        ["Выберите папку для бэкапов"] = "Select backup folder",
        ["Переустановка ядра zapret v2.0.0"] = "Reinstall zapret v2.0.0 core",
        ["Распакует чистые бинарники и Lua-скрипты с сохранением пользовательских списков"] = "Re-extracts clean binaries and Lua scripts while keeping custom lists",
        ["Центр обновлений"] = "Update Center",
        ["Проверка версий GUI, ядра Flowseal zapret2, базы IPSet и системного hosts"] = "Check versions of GUI, Flowseal zapret2 core, IPSet database, and hosts",
        ["АВТОМАТИЧЕСКАЯ ПРОВЕРКА ПРИ СТАРТЕ"] = "AUTOMATIC CHECKS ON STARTUP",
        ["Проверять обновления Zapret Mirrly GUI"] = "Check Zapret Mirrly GUI updates",
        ["Проверять обновления ядра Flowseal zapret2"] = "Check Flowseal zapret2 core updates",
        ["Обновлять базу ipset-all.txt при запуске"] = "Update ipset-all.txt database on startup",
        ["Ядро Flowseal (winws2)"] = "Flowseal core (winws2)",
        ["База IP-адресов (ipset-all.txt)"] = "IP database (ipset-all.txt)",
        ["Системный файл hosts"] = "System hosts file",
        ["Очистить записи Discord/YT"] = "Clear Discord/YT entries",

        // SupportPage
        ["О проекте и поддержка"] = "About & Support",
        ["Ключевые компоненты и авторы экосистемы Mirrly"] = "Core components and authors of the Mirrly ecosystem",
        ["ПОДДЕРЖАТЬ РАЗРАБОТЧИКА"] = "SUPPORT THE DEVELOPER",
        ["СБП и Mir Pay"] = "SBP & Mir Pay",
        ["Отсканируйте QR-код камерой или откройте страницу оплаты."] = "Scan the QR code with a camera or open the payment page.",
        ["Открыть CloudTips"] = "Open CloudTips",
        ["Скопировать ссылку CloudTips"] = "Copy CloudTips link",
        ["Яндекс Чаевые"] = "Yandex Tips",
        ["ОСНОВА СТЕКА"] = "CORE STACK",
        ["Набор стратегий и сценариев обхода блокировок Discord, YouTube и голосовых каналов на базе zapret2."] = "Strategies and bypass scripts for Discord, YouTube, and voice channels based on zapret2.",
        ["Нативное ядро Telegram-прокси (MTProto и SOCKS5) со встроенным DoH, Auto-Pilot и балансировкой Anycast CDN."] = "Native Telegram proxy engine (MTProto & SOCKS5) with built-in DoH, Auto-Pilot, and Anycast CDN balancing.",
        ["Движок пакетной десинхронизации winws2 и Lua-скрипты модификации трафика через WinDivert."] = "winws2 packet desynchronization engine and Lua traffic-modification scripts via WinDivert.",
        ["Драйвер перехвата и модификации сетевых пакетов в пользовательском режиме Windows."] = "Windows packet capture and modification driver.",
        ["ЭКОСИСТЕМА MIRRLY"] = "MIRRLY ECOSYSTEM",
        ["Мобильный MTProto и SOCKS5 прокси для Android на том же ядре mirrlyengine."] = "Mobile MTProto & SOCKS5 proxy for Android powered by the same mirrlyengine core.",
        ["Открытый клиент Telegram со встроенным ядром mirrlyengine, заметками и Яндекс Картами."] = "Open-source Telegram client with embedded mirrlyengine core, local notes, and Yandex Maps.",
        ["Кроссплатформенный стенд тестирования и A/B-сравнения mirrlyengine для Android и ПК."] = "Cross-platform benchmarking and A/B testing suite for mirrlyengine on Android and desktop.",
        ["Клиент зеркалирования экрана Android для Windows (USB / Wi-Fi QR) на базе scrcpy."] = "Android screen-mirroring client for Windows (USB / Wi-Fi QR) powered by scrcpy.",
        ["MirrlyDev (Сайт)"] = "MirrlyDev (Website)",
        ["Сайт"] = "Website",
        ["Единый официальный портал всех проектов, релизов и документации экосистемы MirrlyDev."] = "Unified official portal for all projects, releases, and docs in the MirrlyDev ecosystem.",
        ["Автор: joycecurcirt539-dot"] = "Author: joycecurcirt539-dot",
        ["Zapret Mirrly GUI v2.1.3 — оболочка для winws2 (Flowseal v2.0) и mirrlyengine."] = "Zapret Mirrly GUI v2.1.3 — shell for winws2 (Flowseal v2.0) and mirrlyengine.",
        ["Zapret Mirrly GUI v2.1.3  •  Flowseal zapret2 + mirrlyengine"] = "Zapret Mirrly GUI v2.1.3  •  Flowseal zapret2 + mirrlyengine",

        // SettingsPage — Global HotKeys
        ["ГОРЯЧИЕ КЛАВИШИ"] = "GLOBAL HOTKEYS",
        ["Глобальные сочетания работают поверх любых окон. Нажмите на кнопку и задайте комбинацию; Esc — отмена, Backspace — очистка."] = "Global shortcuts work over any window. Click a button and press a combination; Esc cancels, Backspace clears.",
        ["Сбросить"] = "Reset",
        ["Включить глобальные горячие клавиши"] = "Enable global hotkeys",
        ["Быстрое переключение обхода DPI и Telegram Proxy"] = "Quick toggle for DPI bypass and Telegram Proxy",
        ["Переключить DPI обход"] = "Toggle DPI bypass",
        ["Запуск или остановка winws2.exe"] = "Start or stop winws2.exe",
        ["Переключить Telegram Proxy"] = "Toggle Telegram Proxy",
        ["Запуск или остановка mirrlyengine"] = "Start or stop mirrlyengine",
        ["Переключить всё"] = "Toggle all",
        ["Одновременный запуск или остановка DPI и прокси"] = "Simultaneously start or stop DPI bypass and proxy",
        ["Нажмите и задайте новое сочетание клавиш"] = "Click and press a new key combination",
        ["Очистить сочетание"] = "Clear shortcut",
        ["Нажмите на поле комбинации и введите новое сочетание, затем нажмите «Применить»."] = "Click a shortcut box, press the new key combination, then click \"Apply\".",
        ["Монохромная иконка в трее"] = "Monochrome tray icon",
        ["Монохромная иконка в области уведомлений, адаптируется под цвет панели задач Windows"] = "Monochrome notification area icon adapting to Windows taskbar theme",

        // Extra strings referenced by code-behind / XAML fragments
        ["DPI обход Discord и YouTube"] = "Discord & YouTube DPI bypass",
        ["Обход для голосовых каналов Discord (WebRTC) и онлайн-игр"] = "Bypass for Discord voice channels (WebRTC) and online games",
        ["Flowseal Anycast CDN (Рекомендуется)"] = "Flowseal Anycast CDN (Recommended)",
        ["Переустановка ядра zapret v2.0.0"] = "Reinstall zapret v2.0.0 core",
        ["ДВИЖОК MIRRLYENGINE"] = "MIRRLYENGINE CORE",
        ["МОНИТОР ПЕРЕХВАТА WINWS2"] = "WINWS2 BYPASS MONITOR",
        ["-- мс"] = "-- ms",
        ["Пакет Unigram (UWP)"] = "Unigram package (UWP)",
        ["Автозапуск прокси с приложением"] = "Auto-start proxy with app",
        ["Секрет MTProto"] = "MTProto secret",
        ["Домен Cloudflare Worker"] = "Cloudflare Worker domain",
        ["Логин SOCKS5"] = "SOCKS5 username",
        ["Пароль SOCKS5"] = "SOCKS5 password",
        ["Точная настройка DPI и сети"] = "Advanced DPI & network tuning",
        ["Список стратегий (пресет)"] = "Bypass strategy preset",
        ["Список типов тестирования"] = "Test mode",
        ["Выбор пресетов"] = "Preset selection",
        ["Таймаут проверки"] = "Probe timeout",
        ["Свой домен или хост для проверки"] = "Custom domain or host to probe",
        ["Журнал диагностики"] = "Diagnostics log",
        ["Поиск по списку"] = "Search list",
        ["Редактор списка доменов и IP"] = "Domain and IP list editor",
        ["Порт TCP для игр"] = "Custom TCP game ports",
        ["Порт UDP для игр"] = "Custom UDP game ports",
        ["Профиль фейков Discord"] = "Discord fake profile",
        ["Профиль фейков для игр"] = "Game fake profile",
        ["Путь к папке zapret"] = "zapret folder path",
        ["Путь к папке lists"] = "lists folder path",
        ["Путь к папке бэкапов"] = "Backups folder path",
        ["Подключение к активному прокси"] = "Connect active proxy",
        ["Управление прокси Telegram"] = "Toggle Telegram proxy",
        ["Выбрать активный пресет DPI"] = "Select active DPI preset",
        ["Запустить или остановить всё"] = "Start or stop all services",
        ["Закрыть окно приложения в трей"] = "Hide app",
        ["Оптимизирует доставку пакетов без задержки"] = "Send small packets immediately without Nagle buffering",
        ["QR-код CloudTips для поддержки разработки"] = "CloudTips QR code for supporting development",
        ["Выбрать папку zapret"] = "Browse zapret folder",
        ["Выбрать папку lists"] = "Browse lists folder",
        ["Выбрать папку для бэкапов"] = "Browse backup folder",

        // Upgrade Lists Migration Modal
        ["Выбор списков после обновления"] = "Choose lists after update",
        ["Обновление списков доменов и IP"] = "Domain and IP lists update",
        ["Версия обновлена"] = "Version updated",
        ["СПИСКИ"] = "LISTS",
        ["Сохранить мои списки"] = "Keep my current lists",
        ["Обновить системные, оставить мои (*-user.txt)"] = "Update system lists, keep mine (*-user.txt)",
        ["Заменить все на новые из обновления"] = "Replace all with lists from update",
        ["Сохранить текущие списки"] = "Keep current lists",
        ["Обновить системные списки, но сохранить пользовательские"] = "Update system lists while keeping user lists",
        ["Заменить все списки новыми из обновления"] = "Replace all lists with new ones from update",

        // Large-List Virtualized Editor (ListsPage)
        ["Добавить"] = "Add",
        ["Открыть файл"] = "Open file",
        ["Добавить домен или IP/CIDR..."] = "Add domain or IP/CIDR...",
        ["Добавить домен или IP в список"] = "Add domain or IP to list",
        ["Открыть текущий файл во внешнем редакторе"] = "Open current file in external editor",
        ["Перечитать списки с диска"] = "Reload lists from disk",
        ["Виртуализированный список доменов и IP"] = "Virtualized domain and IP list",
        ["Удалить запись"] = "Remove entry",
        ["Загрузка большого списка"] = "Loading large list",
        ["Первая страница"] = "First page",
        ["Предыдущая страница"] = "Previous page",
        ["Следующая страница"] = "Next page",
        ["Последняя страница"] = "Last page"
    };

    public static void Initialize(string? configuredLanguage)
    {
        SetLanguage(configuredLanguage, notify: false);
    }

    public static void SetLanguage(string? configuredLanguage, bool notify = true)
    {
        SelectedLanguage = NormalizeSelection(configuredLanguage);
        EffectiveLanguage = ResolveEffectiveLanguage(SelectedLanguage);
        if (notify)
        {
            LanguageChanged?.Invoke();
        }
    }

    public static void NotifyLanguageChanged()
    {
        LanguageChanged?.Invoke();
    }

    public static string T(string ru, string en) => IsEnglish ? en : ru;

    public static string NormalizeSelection(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "auto";
        var v = value.Trim().ToLowerInvariant();
        return v is "ru" or "en" ? v : "auto";
    }

    private static string ResolveEffectiveLanguage(string selection)
    {
        if (selection is "ru" or "en") return selection;

        var twoLetter = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        return twoLetter is "ru" or "uk" or "be" or "kk" ? "ru" : "en";
    }

    public static string TranslateText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        return IsEnglish && RuToEn.TryGetValue(text, out var en) ? en : text;
    }

    public static void ApplyToTree(DependencyObject? root)
    {
        if (root == null) return;
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        ApplyRecursive(root, visited);
    }

    private static void ApplyRecursive(DependencyObject obj, HashSet<object> visited)
    {
        if (!visited.Add(obj)) return;

        // 1. Translate ToolTip on any UIElement
        if (obj is DependencyObject toolTipOwner)
        {
            var tip = ToolTipService.GetToolTip(toolTipOwner);
            if (tip is string tipStr)
            {
                var nextTip = ResolveSwappedValue(toolTipOwner, OrigToolTipProperty, tipStr);
                if (!ReferenceEquals(nextTip, tipStr) && nextTip != tipStr)
                {
                    ToolTipService.SetToolTip(toolTipOwner, nextTip);
                }
            }
            else if (tip is DependencyObject tipObj)
            {
                ApplyRecursive(tipObj, visited);
            }

            var autoName = Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(toolTipOwner);
            if (!string.IsNullOrEmpty(autoName))
            {
                var nextAuto = ResolveSwappedValue(toolTipOwner, OrigAutomationNameProperty, autoName);
                if (nextAuto != autoName)
                {
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toolTipOwner, nextAuto);
                }
            }
        }

        // 2. Translate properties per element type
        switch (obj)
        {
            case TextBlock tb:
                if (!string.IsNullOrEmpty(tb.Text))
                {
                    var nextText = ResolveSwappedValue(tb, OrigTextProperty, tb.Text);
                    if (nextText != tb.Text) tb.Text = nextText;
                }
                foreach (var inline in tb.Inlines)
                {
                    if (inline is Run run && !string.IsNullOrEmpty(run.Text))
                    {
                        var nextRun = ResolveSwappedValue(run, OrigTextProperty, run.Text);
                        if (nextRun != run.Text) run.Text = nextRun;
                    }
                }
                break;

            case TextBox box:
                if (box.Header is string boxHeader)
                {
                    var next = ResolveSwappedValue(box, OrigHeaderProperty, boxHeader);
                    if (next != boxHeader) box.Header = next;
                }
                else if (box.Header is DependencyObject boxHeaderObj)
                {
                    ApplyRecursive(boxHeaderObj, visited);
                }

                if (!string.IsNullOrEmpty(box.PlaceholderText))
                {
                    var nextPh = ResolveSwappedValue(box, OrigPlaceholderProperty, box.PlaceholderText);
                    if (nextPh != box.PlaceholderText) box.PlaceholderText = nextPh;
                }
                break;

            case ComboBox cb:
                if (cb.Header is string cbHeader)
                {
                    var next = ResolveSwappedValue(cb, OrigHeaderProperty, cbHeader);
                    if (next != cbHeader) cb.Header = next;
                }
                else if (cb.Header is DependencyObject cbHeaderObj)
                {
                    ApplyRecursive(cbHeaderObj, visited);
                }

                foreach (var item in cb.Items)
                {
                    if (item is DependencyObject itemObj)
                        ApplyRecursive(itemObj, visited);
                }
                break;

            case ToggleSwitch ts:
                if (ts.Header is string tsHeader)
                {
                    var next = ResolveSwappedValue(ts, OrigHeaderProperty, tsHeader);
                    if (next != tsHeader) ts.Header = next;
                }
                else if (ts.Header is DependencyObject tsHeaderObj)
                {
                    ApplyRecursive(tsHeaderObj, visited);
                }

                if (ts.OnContent is string onStr && !string.IsNullOrEmpty(onStr))
                {
                    var nextOn = ResolveSwappedValue(ts, OrigOnContentProperty, onStr);
                    if (nextOn != onStr) ts.OnContent = nextOn;
                }
                if (ts.OffContent is string offStr && !string.IsNullOrEmpty(offStr))
                {
                    var nextOff = ResolveSwappedValue(ts, OrigOffContentProperty, offStr);
                    if (nextOff != offStr) ts.OffContent = nextOff;
                }
                break;

            case Expander exp:
                if (exp.Header is string expHeader)
                {
                    var next = ResolveSwappedValue(exp, OrigHeaderProperty, expHeader);
                    if (next != expHeader) exp.Header = next;
                }
                else if (exp.Header is DependencyObject expHeaderObj)
                {
                    ApplyRecursive(expHeaderObj, visited);
                }

                if (exp.Content is DependencyObject expContentObj)
                {
                    ApplyRecursive(expContentObj, visited);
                }
                break;

            case NavigationView nav:
                if (nav.PaneHeader is DependencyObject paneHeaderObj)
                    ApplyRecursive(paneHeaderObj, visited);
                if (nav.PaneFooter is DependencyObject paneFooterObj)
                    ApplyRecursive(paneFooterObj, visited);
                foreach (var mi in nav.MenuItems)
                {
                    if (mi is DependencyObject miObj)
                        ApplyRecursive(miObj, visited);
                }
                foreach (var fmi in nav.FooterMenuItems)
                {
                    if (fmi is DependencyObject fmiObj)
                        ApplyRecursive(fmiObj, visited);
                }
                if (nav.Content is DependencyObject navContentObj)
                    ApplyRecursive(navContentObj, visited);
                break;

            case ContentControl cc:
                if (cc.Content is string ccStr)
                {
                    var next = ResolveSwappedValue(cc, OrigContentProperty, ccStr);
                    if (next != ccStr) cc.Content = next;
                }
                else if (cc.Content is DependencyObject ccContentObj)
                {
                    ApplyRecursive(ccContentObj, visited);
                }
                break;
        }

        // 3. Recurse structural children even if collapsed / offscreen
        switch (obj)
        {
            case Panel panel:
                foreach (var child in panel.Children)
                    ApplyRecursive(child, visited);
                break;
            case Border border when border.Child != null:
                ApplyRecursive(border.Child, visited);
                break;
            case ScrollViewer sv when sv.Content is DependencyObject svContent:
                ApplyRecursive(svContent, visited);
                break;
            case Viewbox vb when vb.Child != null:
                ApplyRecursive(vb.Child, visited);
                break;
            case ItemsControl ic:
                foreach (var item in ic.Items)
                {
                    if (item is DependencyObject itemObj)
                        ApplyRecursive(itemObj, visited);
                }
                break;
        }

        // 4. Visual tree fallback for templated controls (excluding Frame so we don't leak across pages inadvertently unless active)
        if (obj is not Frame)
        {
            int count = VisualTreeHelper.GetChildrenCount(obj);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(obj, i);
                if (child != null)
                    ApplyRecursive(child, visited);
            }
        }
    }

    private static string ResolveSwappedValue(DependencyObject obj, DependencyProperty prop, string currentValue)
    {
        if (string.IsNullOrEmpty(currentValue)) return currentValue;

        var orig = obj.GetValue(prop) as string;
        if (orig != null && RuToEn.TryGetValue(orig, out var mappedEn))
        {
            // Only overwrite if the current value wasn't independently mutated by dynamic ViewModel/code-behind logic.
            if (string.Equals(currentValue, orig, StringComparison.Ordinal) ||
                string.Equals(currentValue, mappedEn, StringComparison.Ordinal))
            {
                return IsEnglish ? mappedEn : orig;
            }
        }

        // Either first visit or dynamic value happened to match a static dictionary key.
        if (RuToEn.TryGetValue(currentValue, out var enValue))
        {
            obj.SetValue(prop, currentValue);
            return IsEnglish ? enValue : currentValue;
        }

        return currentValue;
    }
}
