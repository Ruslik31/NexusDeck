# Nexus Deck

Независимое приложение Windows для Nexus Mods: каталог, история скачиваний и просмотров, проверка обновлений и очередь загрузки. Deck сохраняет архивы, но не устанавливает моды в папки игр.

**Для проверки обновлений, отслеживаемых модов и загрузок нужен персональный API-ключ Nexus Mods.** [Как получить и подключить ключ](#персональный-api-ключ-nexus-mods).

## Установка на Windows

1. Запусти файл `NexusDeck-<версия>-win-x64-Setup.exe` из раздела **Releases**. В том же релизе есть контрольная сумма SHA-256 и ZIP для запуска без установки. По умолчанию программа ставится в `%LOCALAPPDATA%\Programs\Nexus Deck` для текущего пользователя, без прав администратора.
2. Запусти **Nexus Deck** из меню «Пуск». Удалить программу можно через **Параметры → Приложения → Установленные приложения** либо через удалятор в папке Nexus Deck. Удаление не очищает библиотеку и не удаляет скачанные архивы.
3. .NET Desktop Runtime включён в установщик. Приложению нужен [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

**Данные и настройки.** Настройки записываются в `settings.json` рядом с программой, а библиотека, избранное, история и учётные данные хранятся в `%APPDATA%\NexusDeck`. Профили WebView2 и их кэш остаются в `%LOCALAPPDATA%\NexusDeck`. API-ключ защищён Windows DPAPI: простое копирование его файла на другой ПК не переносит доступ. При первом запуске нужные данные копируются из старого расположения, не перезаписывая уже перенесённые файлы. Скачивания по-прежнему лежат в `NexusDeck Mods` в папке «Загрузки».

**Portable ZIP.** Распакуй весь архив в папку, куда можно записывать, и запусти `NexusDeck.exe`. Установка не нужна, WebView2 Runtime нужен. Настройки, библиотека, локальная сессия и скачанные архивы остаются рядом, в `portable-data`. Установленная и portable версии используют разные данные. Защищённый API-ключ и веб-сеанс могут потребовать повторного входа при переносе на другой компьютер.

## Обновление программы

В **Настройках** рядом с номером версии нажми **Проверить обновление программы**. Nexus Deck также проверяет наличие стабильного релиза GitHub в фоне, не чаще одного раза за 12 часов. Скачивание и перезапуск требуют подтверждения. Файл скачивается только из этого репозитория и проверяется по SHA-256.

- **Установленная версия:** Deck закрывается и запускает обычный Setup для уже выбранной папки установки.
- **Portable:** Deck скачивает portable ZIP, сохраняет настройки, загрузки и другие файлы в папке, заменяет файлы программы и запускается заново. При ошибке восстанавливает прежние файлы. Если обновление оборвалось и запуск блокируется, не удаляй старую папку: распакуй проверенный portable ZIP в новую папку и перенеси только `portable-data`. Журнал и резервная копия файлов программы находятся в скрытой рабочей папке `.nexusdeck-update-*` рядом с программой.
- **Сборка из исходников без установки:** Deck предлагает открыть страницу релиза, не заменяя файлы рабочей папки.

## Возможности

- Каталог Nexus Mods с поиском по автору, карточками пользователей и расширенными фильтрами.
- Переводы с быстрым скачиванием, список модов, которым нужен этот мод, и коллекции, в которые он входит.
- Импорт истории и проверка обновлений относительно последнего скачивания, а не установленных файлов.
- Версии файлов, требования мода и фоновая очередь с прогрессом и отменой.
- Отметки скачанных файлов: локальные загрузки и отметки с вкладки Files у того же аккаунта Nexus. Чтобы дополнить отметки с сайта, войди через «Импорт истории» и открой список файлов выбранного мода.
- 18 языков интерфейса. По умолчанию используется язык интерфейса Windows, ручной выбор запоминается.

## Запуск из исходников

Нужны Windows, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) и [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

    dotnet run --project NexusDeck.csproj

Собрать переносимую папку для Windows x64:

    dotnet publish -c Release -r win-x64 --self-contained false -o release/NexusDeck

На машине, где запускается собранная версия, нужен .NET Desktop Runtime 10. Запускайте NexusDeck.exe из папки с остальными файлами сборки.

## Подключение

### Персональный API-ключ Nexus Mods

1. Войди в свой аккаунт на Nexus Mods и открой [API Access](https://www.nexusmods.com/users/myaccount?tab=api). Создай или скопируй **Personal API Key**.
2. В Nexus Deck открой **Настройки** или нажми **Подключить Nexus**, вставь ключ в поле **Личный API-ключ Nexus Mods** и нажми **Подключить ключ**. Используй ключ того же аккаунта, с которого импортируешь историю.

Ключ нужен для проверки обновлений, списка отслеживаемых модов и загрузок через Deck. Публичный каталог можно просматривать без ключа. Ключ хранится на этом ПК и защищён Windows DPAPI. Не публикуй его и не отправляй другим людям.

### Импорт истории и загрузки

1. Нажми **Импорт истории** и отдельно войди на сайте Nexus Mods. API-ключ не заменяет этот вход. Если встроенный браузер не открывает историю, используй локальный помощник из папки `browser-helper` и импорт JSON.
2. В карточке мода нажми **Скачать**, выбери файл, затем **Скачать в фоне**. Архив появится в папке `NexusDeck Mods` в «Загрузках».

При сохранённом входе Deck может импортировать новые позиции истории в фоне. Проверка обновлений работает отдельно через API. Обе функции можно отключить в настройках.

Это неофициальная версия для личного использования и тестирования. Для распространения приложения широкой аудитории нужна [регистрация по правилам Nexus Mods API](https://help.nexusmods.com/article/114-api-acceptable-use-policy). Импорт зависит от формата страницы истории Nexus.

## Авторы в каталоге

В каталоге можно ограничить поиск именем автора. Нажатие на имя открывает профиль в Deck с опубликованными этим аккаунтом модами и отдельным списком модов, где имя указано в авторстве. Если это подпись, а не аккаунт Nexus, остаётся поиск по авторству.

## Ссылки и зависимости

Ссылка на поддерживаемую вкладку мода предлагает открыть её в Deck или в браузере. Внешние адреса и ссылки на конкретный файл, комментарий или тему можно открыть в браузере вручную.

Перед загрузкой Deck показывает требования и примечания автора из Nexus. Основной файл и выбранные зависимости можно поставить в одну очередь либо скачивать по отдельности. Для зависимостей берётся последний основной файл; если автор просит конкретную версию, открой «Версии на Nexus» и выбери файл. Внешние зависимости и DLC проверяются вручную. Deck сохраняет архивы, но не устанавливает их.

## Коллекции Nexus Mods

В разделе «Коллекции» можно искать подборки, выбрать игру, отсортировать результаты и сохранить их в локальное избранное. Карточка показывает описание, доступные версии, изменения, инструкции, обязательные и необязательные моды и внешние ресурсы. Коллекции 18+ скрыты, пока не включено их отображение. Ссылки на карточки модов и коллекций можно открывать внутри Deck или в браузере.

Deck не разворачивает коллекции в игре сам. Для коллекций Vortex используется установленный обработчик ссылок Windows, если им назначен Vortex; иначе открывается нужная версия на Nexus. Коллекции Wabbajack открываются на Nexus. Обработчик обычных NXM-ссылок приложение не меняет.

## История просмотров и перевод

Раздел «История просмотров» хранится на этом ПК, отдельно от скачиваний Nexus. Повторное открытие поднимает мод наверх и меняет время последнего просмотра. Список можно фильтровать или очистить отдельно от библиотеки.

«Перевести» в описании и обсуждениях отправляет в Google Translate только текст текущей вкладки, без ключа Nexus, cookies, адресов ссылок и вложений. Автоперевод по умолчанию выключен; его можно включить в карточке мода или в настройках. Текст группируется по абзацам с маркерами, по подходу [TWP](https://github.com/FilipePS/Traduzir-paginas-web). Используется веб-сервис перевода, доступность которого зависит от Google. Язык переводчика следует языку Windows или вручную выбранному языку Deck, пока отдельно не задана цель перевода. Кнопка «Оригинал» возвращает исходный текст.

## Тесты

    $suites = @(Get-ChildItem -File -Filter "test-*.cjs"; Get-ChildItem localization -File -Filter "test-*.cjs")
    $paths = $suites.FullName
    node --test @paths
    dotnet build -c Release -o review-build
    .\test-single-instance.ps1 -Exe .\review-build\NexusDeck.exe

## Сборка установщика

На Windows установите [Inno Setup](https://jrsoftware.org/isinfo.php), затем из корня репозитория запустите в PowerShell:

    dotnet publish -c Release -r win-x64 --self-contained true -o release/payload
    .\installer\Build-Installer.ps1 -PublishDirectory .\release\payload -OutputDirectory .\release\installer

При необходимости передайте путь к `ISCC.exe` параметром `-CompilerPath`. Скрипт собирает EXE-установщик и файл SHA-256, не добавляя пользовательские настройки, кэш и результаты тестов в пакет.

## Релизы

В GitHub открой **Actions → Validate and release Windows → Run workflow** на основной ветке. Workflow прогонит тесты и соберёт самодостаточные пакеты Windows x64: установщик как основной файл и portable ZIP с отдельными контрольными суммами SHA-256. После сборки добавит коммит версии и тег и опубликует файлы в GitHub Release. При обычном push или pull request выполняются только проверки; логи доступны в артефактах запуска. Версия увеличивается по десятичному циклу: например, `1.0.8 → 1.0.9 → 1.1.0 → 1.1.1`. Для публикации нужны права на запись в репозиторий.

## License

MIT. См. [LICENSE](LICENSE).

*Unofficial Windows library for Nexus Mods: view your download history, track updates, and download a selected file version without installing it into a game.*

A [Personal API Key](https://www.nexusmods.com/users/myaccount?tab=api) is required for update checks, tracked mods, and downloads. In Nexus Deck, open **Settings**, paste the key, then select **Connect API key**. Use the same Nexus Mods account for **Import history**, which requires separate website sign-in. The public catalog does not need a key.

## Online catalog

Open **Каталог** to browse the public Nexus Mods catalog without importing history. Search
mods or authors, look up games, select categories, tags and languages, and sort or page through results.
A mod card shows the description and Nexus requirements, offers the same file/version
picker and download queue as the library, and can be bookmarked locally.
The app does not automatically install a mod or its dependencies. The app can display the mod's posts, activity, reported bugs, and other supported tabs. The catalog uses the official Nexus Mods GraphQL API. Adult results are hidden by default.

Windows QA: run `NexusDeck.exe --qa-catalog` from the build directory to test live public
catalog browsing and the file picker (no account access or downloads).

### Testing the 1.6.3 Windows prerelease

Install or extract 1.6.2 first. Close the app entirely and launch its existing executable as `NexusDeck.exe --test-update-1.6.3`. In **Settings**, choose **Check for application updates** and confirm the offer. This opt-in applies to that launch only and uses the same verified installer or portable package as a regular update. A normal launch checks stable releases only; 1.6.3 is not offered to stable users.
