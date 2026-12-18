# История изменений (Changelog) — Zapret Mirrly GUI

Все важные изменения проекта **Zapret Mirrly GUI** документируются в этом файле.

---

## [v2.1.3] — 2026-12-18
### Надёжное сохранение списков, миграция при обновлении и виртуализация больших списков

* **Исправление сохранения и живого применения списков (`Services\ListFileHelper.cs`, `ViewModels\ListsViewModel.cs`, `Services\ZapretService.cs`, `Services\ServiceStagingManager.cs`, `Services\PresetManager.cs`)**:
  * Устранена запись одиночных переводов строки `\r` (`0x0D`) из `TextBox` WinUI 3 без `\n` (`0x0A`) и удалена запись UTF-8 BOM (`EF BB BF`), из-за которых `winws2.exe` склеивал записи и не применял правила. Все `.txt` списки теперь записываются в UTF-8 без BOM с переносами `CRLF` (с сохранением пустого `0`-байтного `ipset-all.txt` в режиме `any`), а повреждённые файлы автоматически исправляются при загрузке и запуске.
  * Сохраняются все изменённые списки одновременно (`SaveAndApplyAsync`), переключение вкладок с `HasAnyModified` больше не затирает правки, а ошибки записи и синхронизации выводятся в баннере вместо ложного сообщения об успехе.
  * Реализовано автоматическое применение списков в активном обходе (`ApplyListChangesToActiveBypass`): синхронизация `%ProgramData%\ZapretMirrlyGUI\service\lists` с перезапуском службы `zapret` или перезапуск локального процесса `winws2.exe` (также вызывается при импорте бэкапа, смене путей, режима `ipset-all.txt` и обновлении `ipset`).
* **Сохранение списков и выбор миграции между версиями (`Services\AssetsExtractor.cs`, `Services\SettingsManager.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`)**:
  * При обновлении версии GUI (`gui_version.txt` / `LastSeenVersion`) существующие списки больше не перезаписываются при старте до выбора пользователя.
  * Добавлен оверлей выбора миграции `ListsMigrationOverlay` с тремя вариантами: сохранить текущие списки, обновить только системные (сохранив `*-user.txt`) или заменить все на новые из обновления; перед перезаписью создаётся автоматический бэкап в `%LocalAppData%\ZapretMirrlyGUI\backups\`, а `AutoUpdateDatabase` откладывается до завершения выбора.
* **Виртуализация и оптимизация больших списков (`Pages\ListsPage.xaml`, `Pages\ListsPage.xaml.cs`, `ViewModels\ListsViewModel.cs`, до 1 000 000+ строк)**:
  * Списки свыше `1 500` строк или `100 КБ` (включая `ipset-all.txt` на 33 336 строк и базы на 1 000 000+ доменов) больше не читаются синхронно при запуске вкладки: применены потоковый 64-КБ сканер/запись в `ListFileHelper` без крупных строковых аллокаций в LOH, ленивая фоновая загрузка `StartLoadLargeFileAsync` и постраничное отображение (`500` строк на страницу) в виртуализированном `ListView` (`ItemsStackPanel`).
  * Добавлены быстрое добавление и удаление строк, фоновый поиск с дебаунсом, переключение страниц, перечитывание с диска и открытие во внешнем редакторе; подсчёт строк и совпадений переведён на zero-allocation `ReadOnlySpan<char>`, а на полях редактора и поиска отключены `SpellCheck` и `TextPrediction`.

---

## [v2.1.2] — 2026-12-18
### Безопасность установщика, совместимость с Unigram UWP и доступность интерфейса

* **Безопасность установщика и деинсталлятора (`ZapretMirrlyGUI-Setup.exe`)**:
  * В `Installer\SystemChecks.cs` добавлена проверка целевого пути установки и удаления с использованием `SHGetKnownFolderPath`: блокируются системные каталоги, корень диска и профиля, пользовательские папки (`Downloads`, `Desktop`, `Documents` и др.), их родительские каталоги и точки повторного анализа (`ReparsePoint`).
  * В диалоге выбора папки (`Installer\MainWindow.xaml.cs`) при выборе защищённой папки автоматически добавляется подпапка `\Zapret Mirrly GUI`.
  * В `Installer\InstallEngine.cs` при установке записывается манифест `.zapret-mirrly-install-manifest.txt`; удаление теперь удаляет только файлы из манифеста и встроенного `payload.zip` и только пустые подкаталоги (без `rmdir /s /q`), а кнопка удаления и тихий деинсталлятор блокируются, если каталог не существует или не проходит проверку безопасности.
* **Совместимость с Unigram UWP (AppContainer) и Dual-Stack IPv6**:
  * Обновлена нативная библиотека `Assets\mirrlyengine.dll` с поддержкой локального IPv6-слушателя Dual-Stack `[::1]`.
  * Добавлены `Services\UnigramLoopbackCore.cs` и `Services\UnigramLoopbackService.cs`: при установке, запуске TG WS Proxy и через автоисправление в диагностике автоматически выдаётся исключение `LoopbackExempt` (`FirewallAPI.dll`) для пакетов Unigram из `AppModel\Repository\Families`.
* **Инклюзивная доступность (NVDA / Narrator, клавиатура и снижение движения)**:
  * Добавлен сервис `Services\AccessibilityService.cs` (отслеживание `UISettings.AnimationsEnabled` и UI Automation уведомления `RaiseNotificationEvent`).
  * На всех страницах, в главном окне, окне трея и установщике добавлены `AutomationProperties.Name`, закрытие по `Escape`, восстановление фокуса и режим без анимаций.

---

## [v2.1.1] — 2026-12-17
### Монохромная иконка в трее и исправление статуса прокси в HUD

* **Монохромная иконка в трее**:
  * Добавлены многоразрешенные иконки `AppIconMonoLight.ico` и `AppIconMonoDark.ico` (16–48 px) и переключатель **«Монохромная иконка в трее»** в разделе **«Настройки -> Приложение -> Оформление и эффекты»**.
  * Иконка автоматически адаптируется под цвет панели задач Windows (`SystemUsesLightTheme` через `WM_SETTINGCHANGE`), корректно освобождает GDI-дескрипторы (`DestroyIcon`) и восстанавливается после перезапуска Explorer (`TaskbarCreated`).
* **Исправление статуса прокси в правом верхнем HUD-оверлее и трее**:
  * Исправлен разбор JSON-полей телеметрии `mirrlyengine` в `TgWsProxyService.GetStatsSnapshot()` (`bytes_up`/`bytes_down`, `connections_*`, `balancer_*`, маршруты `routes[*].rankings[*].probe_rtt_ms` и закреплённый домен из `applied_profile.flowseal_dc_domains`).
  * В `NetworkLatencyService.MeasureTgProxyDcLatencyAsync` прямое зондирование заблокированных DC IP заменено на проверку активного транспорта `ProbeTransportHealth`, пинг активного edge-домена и честную проверку доступности локального слушателя (`OK`), исключив ложный статус `--` при работающем прокси.
  * В `OverlayNotificationWindow.ShowHotKeyToast` реализован параллельный запуск замеров с актуальным портом `TgWsProxyService.ActivePort` и защитой от устаревших ответов.

---

## [v2.1.0] — 2026-12-17
### Фирменный установщик, деинсталлятор и настраиваемые горячие клавиши

* **Фирменный стилизованный установщик и деинсталлятор (`ZapretMirrlyGUI-Setup.exe`)**:
  * Новое безрамочное окно на базе `.NET Framework 4.7.2` (работает даже на системах без `.NET 10` и `VC++` и корректно сообщает причину несовместимости на Windows 7/8/8.1 или `x86`).
  * Предстартовая проверка ОС (`RtlGetVersion >= Windows 10 1809 / 17763 x64`), `Microsoft Visual C++ 2015-2022 Redistributable (x64)` и службы `BFE`.
  * При отсутствии `VC++ x64` установщик скачивает официальный `vc_redist.x64.exe`, проверяет цифровую подпись Microsoft через `WinVerifyTrust` и устанавливает его автоматически.
  * Распаковка приложения в `C:\Program Files\Zapret Mirrly GUI` (ускоряет старт и устраняет сбои самораспаковки Single-File в `%TEMP%`), создание ярлыков, регистрация в «Приложения и возможности» и встроенный деинсталлятор `Uninstall.exe` с полной очисткой службы `zapret`/`WinDivert` и `%ProgramData%\ZapretMirrlyGUI`.
* **Настраиваемые глобальные горячие клавиши**:
  * Добавлено сохранение пользовательских комбинаций (`HotKeysEnabled`, `HotKeyToggleDpi`, `HotKeyToggleTg`, `HotKeyToggleAll`) в `settings.json` и управление ими на вкладке **«Настройки -> Приложение»** (запись нажатия клавиш, `Esc` — отмена, `Backspace` — очистка, сброс, проверка дубликатов и системных конфликтов `RegisterHotKey`, приостановка хуков во время записи).
  * Исправлено снятие горячих клавиш при выходе через трей (`ExitAppPublic`) и добавлено отображение реально назначенной комбинации в HUD-уведомлениях.
* **Диагностика сбоев запуска (`Program.cs`, `App.xaml.cs`)**:
  * Логи сбоев перенесены в `%LocalAppData%\ZapretMirrlyGUI\crash_reports\`, добавлен перехват ранних ошибок инициализации WinUI 3 с выводом `startup_crash.log` и диагностического диалога Windows.

---

## [v2.0.2] — 2026-12-17
### Актуализация экосистемы MirrlyDev и документации

* **Страница «О проекте и поддержка» (`SupportPage.xaml`) и локализация (`RU / EN`)**:
  * Полностью удалена карточка и упоминания прекращённого проекта `Mirrly Companion`.
  * Добавлены актуальные проекты экосистемы со сверенными ссылками: **`Mirrly TG Proxy`**, **`MirrlyGram`**, **`MirrlyBench`**, **`Mirrly`** и портал **`MirrlyDev`** (`https://joycecurcirt539-dot.github.io/Mirrly-TG-Proxy-Web/`), а также ссылки автора (`Telegram` и `GitHub`).
* **Документация и системные требования**:
  * В `README.md` добавлен подробный раздел «Системные требования и совместимость» (Windows 10 версии 1809 / сборка 17763+ `x64` и Windows 11 `x64`, ограничения для Windows 7/8/8.1 и 32-bit систем) и синхронизированы ссылки экосистемы.
  * Версия приложения обновлена до `v2.0.2`.

---

## [v2.0.1] — 2026-12-17
### Исправление подключения Telegram (`tg://`), обновление скриншотов и финализация крупного релиза v2

* **Исправление быстрого подключения в Telegram (`TelegramLinkLauncher`)**:
  * Устранена ошибка «Приложение не найдено» при запуске `tg://proxy?...` и `tg://socks?...` (в том числе при запуске с правами Администратора или битой ассоциации `UserChoice` в Windows).
  * Реализована 5-ступенчатая цепочка запуска с кнопки на экране прокси и из системного трея: прямой вызов активного процесса (`Telegram`, `AyuGram`, `Velogram`, `Kotatogram`, `64Gram`, `MaterialGram`, `exteraGram`) -> системный обработчик `tg://` -> перебор валидных команд в реестре (`HKCU`/`HKLM`) -> стандартные каталоги установки -> резервный переход на `https://t.me/proxy?...` / `https://t.me/socks?...` + автокопирование ссылки в буфер при ошибке.
  * В `TgWsProxyService.GetConnectTelegramUrl()` при активном сервере используется фактический режим `ActiveMode`.
* **Документация и скриншоты репозитория**:
  * Удалены устаревшие скриншоты v1.x; обновлена галерея `docs/screenshots/` и добавлен обзорный коллаж `docs/assets/release_v2_collage.png`.
  * Синхронизирована версия приложения `2.0.1` во всех окнах, трее и локализации.

---

## [v2.0.0] — 2026-12-17
### Переход на Flowseal zapret2 v2.0.0, нативное ядро mirrlyengine (Rust) и обновление диагностики

* **Обновление ядра DPI-обхода до Flowseal zapret2 v2.0.0**:
  * Полный переход с `winws.exe` на `winws2.exe` и Lua-конфигурации десинхронизации (`zapret/lua/*.lua`, `blobs.lua`, `quic-upgrade.lua`, `wssize-compensate.lua`, `wssize-retry.lua`).
  * Интегрированы все актуальные стратегии Flowseal v2.0.0, включая `general (ALT14).bat` и `general (FAKE TLS AUTO ALT4).bat`, а также обновленный `ipset-service.txt`.
  * Добавлено управление режимом `YouTube WS` (`disabled`, `ws-fake`, `ws-disorder`, `ws-disorder2`) и инструментом замены активных UDP-фейков (`ACTIVE_DISCORD_UDP.bin`, `ACTIVE_GAME_UDP.bin`).
  * Обновлен парсер `.bat`-сценариев и формат `utils/game_filter.enabled` (`mode`, `tcp`, `udp`) с валидацией диапазонов портов и поддержкой `--chdir` для службы Windows.
* **Замена прокси-подсистемы на нативный движок `mirrlyengine` (Rust)**:
  * Удалена устаревшая C#-реализация `Services/TgWsProxy/*`; все проксирование Telegram переведено на библиотеку `mirrlyengine.dll` (P/Invoke к C-ABI `include/mirrlyengine.h`).
  * Поддержка локальных режимов `MTProto` и `SOCKS5` (`Flowseal Anycast CDN` / `Cloudflare Worker`), `Auto-Pilot` (`Manual`, `Full Auto`, `Emergency Rescue`), встроенного DoH (`auto`, `system_only`, `yandex`, `adguard`, `cloudflare_clean`, `comss`), профилей TLS и калибровки с 3-plane телеметрией (`Сеть`, `Чаты`, `Медиа`).
  * Реализовано бесшовное обновление сокетов при смене сети (`NotifyNetworkChanged` / `ResetNetworkSockets`) и горячее применение настроек без перезапуска слушателя.
* **Переработка диагностики под Flowseal v2.0.0**:
  * В `DiagnosticEngine` добавлена изоляция тестов от локальных и системных прокси (`curl -q --noproxy *`), строгая проверка SSL-подмены, поддержка `YouTube WS` уведомлений, кастомного хоста для `DPI Checker (TCP 16-20)` и сохранение отчетов в `zapret/utils/test results/`.
  * Создан `SystemDiagnosticsService` с 16 проверками `service.bat :service_diagnostics` (включая кириллицу в пути, OneDrive, `WinDivert64.sys`, `BFE`, системный прокси, TCP Timestamps, `AdGuard`, `Killer`, `Intel Connectivity`, `Check Point`, `SmartByte`, VPN-службы, DoH, `hosts`, зависший `WinDivert` и конфликты служб) и очисткой кэша всех веток Discord (`Stable`, `PTB`, `Canary`, `Development`).
* **Удаление лишних вкладок, локализация и редизайн UI**:
  * Полностью удалены избыточные вкладки «Журнал логов» (`LogsPage`) и «Инструкция» (`GuidePage`); консольный вывод доступен непосредственно на соответствующих экранах.
  * Переработан интерфейс главного окна и системного трея (`Dark`, `Light`, `AMOLED`), добавлен переключатель языка `RU / EN` (`LocalizationService`) и обновлена страница поддержки (`CloudTips` + QR).
  * Добавлены пользовательские списки (`list-general-user.txt`, `list-exclude-user.txt`, `ipset-exclude-user.txt`) в редактор списков `ListsPage`.
* **Безопасность, изоляция службы и воспроизводимая сборка**:
  * `IspService` переведен строго на HTTPS-цепочку запросов без открытого HTTP и без авто-редиректов (`#10`).
  * В `NetworkLatencyService` и `mirrlyengine` (`ws.rs`, `prober.rs`) включена строгая проверка TLS-сертификатов (`#3`, `#8`, `#9`).
  * Запуск службы `winws2.exe` изолирован через `%ProgramData%\ZapretMirrlyGUI\service\` с защищёнными `NTFS ACL`, проверкой reparse point и контролем `SHA-256` (`ServiceStagingManager`, `#4`).
  * Удалённые файлы `.service/ipset-service.txt` и `.service/hosts` зафиксированы по коммиту и `SHA-256` (`#7`).
  * Настроена воспроизводимая сборка: фиксация `.NET SDK` (`global.json`), графа NuGet (`packages.lock.json`), двойная независимая проверка `SHA-256` в CI (`.github/workflows/release.yml`), публикация `SHA256SUMS.txt` и `actions/attest-build-provenance@v2` (`#6`).

---

## [v1.2.0] — 2026-09-27
### Интеграция базы Flowseal Zapret v1.10.3, кастомные порты GameFilter и очистка Hosts

* **Интеграция официального релиза Flowseal Zapret v1.10.3**:
  * Обновлен `lists/list-google.txt` и актуализированы Anycast CDN IP-адреса.
  * Обновлен `.service/version.txt` до `1.10.3`.
* **GameFilter — пользовательские порты (Flowseal 1.10.3)**:
  * Поддержка пользовательских диапазонов портов TCP и UDP в настройках.
* **Сетевой стек и чистка Hosts**:
  * Добавлен инструмент очистки системного файла `hosts` от сторонних записей Discord.

---

## [v1.1.9] — 2026-08-30
### Интеграция Flowseal Zapret v1.10.2 & Обновление стека стратегий

* Добавлены стратегии `general (ALT13).bat`, `general (EXP).bat` и бинарные фейки.

---

## [v1.1.8] — 2026-08-28
### Оптимизация Telegram WS Proxy, система пулов и экосистема Mirrly

* Оптимизация WebSocket-пула и добавление карточки экосистемы во вкладке «Поддержать».

---

## [v1.1.7] — 2026-08-15
### Аппаратная диагностика и оптимизация списков

* Реализован модуль диагностики `DiagnosticEngine` и редактор списков доменов.

---

## [v1.1.5] — 2026-08-05
### Нативное управление службами Windows & Auto Hostlist

* Прямое управление системной службой `zapret` через Win32 Service API.

---

## [v1.1.0] — 2026-07-28
### WinUI 3 Fluent Редизайн & Интерактивный системный трей

* Переход на WinUI 3 с поддержкой Mica, Acrylic и интерактивным окном трея.

---

## [v1.0.0] — 2026-07-20
### Генезис проекта

* Первый публичный релиз графической оболочки Zapret Mirrly GUI.
