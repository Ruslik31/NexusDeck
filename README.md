# Nexus Deck

Независимое приложение Windows для Nexus Mods: каталог, история скачиваний и просмотров, проверка обновлений и очередь загрузки. Deck сохраняет архивы, но не устанавливает моды в папки игр.

## Установка на Windows

1. Запусти `NexusDeck-1.6.0-win-x64-Setup.exe`. По умолчанию программа ставится в `%LOCALAPPDATA%\Programs\Nexus Deck` для текущего пользователя, без прав администратора.
2. Запусти **Nexus Deck** из меню «Пуск». Удалить программу можно через **Параметры → Приложения → Установленные приложения** либо через удалятор в папке Nexus Deck. Удаление не очищает библиотеку и не удаляет скачанные архивы.
3. .NET Desktop Runtime включён в установщик. Приложению нужен [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

**Данные и настройки.** Настройки записываются в `settings.json` рядом с программой, а библиотека, избранное, история и учётные данные хранятся в `%APPDATA%\NexusDeck`. Профили WebView2 и их кэш остаются в `%LOCALAPPDATA%\NexusDeck`. API-ключ защищён Windows DPAPI: простое копирование его файла на другой ПК не переносит доступ. При первом запуске нужные данные копируются из старого расположения, не перезаписывая уже перенесённые файлы. Скачивания по-прежнему лежат в `NexusDeck Mods` в папке «Загрузки».

## Возможности

- Каталог Nexus Mods с поиском по автору, карточками пользователей и расширенными фильтрами.
- Импорт истории и проверка обновлений относительно последнего скачивания, а не установленных файлов.
- Версии файлов, требования мода и фоновая очередь с прогрессом и отменой.
- 18 языков интерфейса. По умолчанию используется язык интерфейса Windows, ручной выбор запоминается.

## Запуск из исходников

Нужны Windows, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) и [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

    dotnet run --project NexusDeck.csproj

Собрать переносимую папку для Windows x64:

    dotnet publish -c Release -r win-x64 --self-contained false -o release/NexusDeck

На машине, где запускается собранная версия, нужен .NET Desktop Runtime 10. Запускайте NexusDeck.exe из папки с остальными файлами сборки.

## Подключение

1. В «Импорт истории» войдите в Nexus Mods и импортируйте историю. Если встроенный браузер не открывает историю, используйте локальный помощник из папки `browser-helper` и импорт JSON.
2. Для проверки статусов подключите личный API-ключ того же аккаунта через «Подключить Nexus». Ключ не заменяет вход на сайте.

При сохранённом входе Deck сверяет аккаунты и импортирует новые позиции истории в фоне. Отдельно проверяет обновления по API. Обе функции можно отключить в настройках. Завершённые загрузки из Deck появляются в библиотеке сразу; обновление списков не сбрасывает текущую страницу, фильтры и позицию.
3. В карточке мода нажмите «Скачать», выберите файл, затем «Скачать в фоне». Файлы сохраняются в папку NexusDeck Mods внутри системной папки «Загрузки».

Ключ хранится локально, в зашифрованном виде через Windows DPAPI. История, избранное и сеанс браузера также хранятся локально. Вход происходит на сайте Nexus Mods.

Это неофициальная версия для личного использования и тестирования. Для распространения приложения широкой аудитории нужна [регистрация по правилам Nexus Mods API](https://help.nexusmods.com/article/114-api-acceptable-use-policy). Импорт зависит от формата страницы истории Nexus.

## Авторы в каталоге

В каталоге можно ограничить поиск именем автора. Нажатие на имя открывает профиль в Deck с опубликованными этим аккаунтом модами и отдельным списком модов, где имя указано в авторстве. Если это подпись, а не аккаунт Nexus, остаётся поиск по авторству.

## Ссылки и зависимости

Ссылка на поддерживаемую вкладку мода предлагает открыть её в Deck или в браузере. Внешние адреса и ссылки на конкретный файл, комментарий или тему можно открыть в браузере вручную.

Перед загрузкой Deck показывает требования и примечания автора из Nexus. Основной файл и выбранные зависимости можно поставить в одну очередь либо скачивать по отдельности. Для зависимостей берётся последний основной файл; если автор просит конкретную версию, открой «Версии на Nexus» и выбери файл. Внешние зависимости и DLC проверяются вручную. Deck сохраняет архивы, но не устанавливает их.

## История просмотров и перевод

Раздел «История просмотров» хранится на этом ПК, отдельно от скачиваний Nexus. Повторное открытие поднимает мод наверх и меняет время последнего просмотра. Список можно фильтровать или очистить отдельно от библиотеки.

«Перевести» в описании и обсуждениях отправляет в Google Translate только текст текущей вкладки, без ключа Nexus, cookies, адресов ссылок и вложений. Автоперевод по умолчанию выключен; его можно включить в карточке мода или в настройках. Текст группируется по абзацам с маркерами, по подходу [TWP](https://github.com/FilipePS/Traduzir-paginas-web). Используется веб-сервис перевода, доступность которого зависит от Google. Язык переводчика следует языку Windows или вручную выбранному языку Deck, пока отдельно не задана цель перевода. Кнопка «Оригинал» возвращает исходный текст.

## Тесты

    node --test test-instant.cjs
    node --test test-slow.cjs
    node test-history.cjs

## Сборка установщика

На Windows установите [Inno Setup](https://jrsoftware.org/isinfo.php), затем из корня репозитория запустите в PowerShell:

    dotnet publish -c Release -r win-x64 --self-contained true -o release/payload
    .\installer\Build-Installer.ps1 -PublishDirectory .\release\payload -OutputDirectory .\release\installer

При необходимости передайте путь к `ISCC.exe` параметром `-CompilerPath`. Скрипт собирает EXE-установщик и файл SHA-256, не добавляя пользовательские настройки, кэш и результаты тестов в пакет.

## Релизы

В GitHub открой **Actions → Build and release → Run workflow**. Workflow запустит тесты, увеличит версию из `NexusDeck.csproj`, соберёт Windows x64, сохранит новую версию в репозитории и опубликует ZIP-файл в GitHub Release. Версия увеличивается по десятичному циклу: например, `1.0.8 → 1.0.9 → 1.1.0 → 1.1.1`. Для публикации нужны права на запись в репозиторий.

## License

MIT. См. [LICENSE](LICENSE).

*Unofficial Windows library for Nexus Mods: view your download history, track updates, and download a selected file version without installing it into a game.*

## Online catalog

Open **Каталог** to browse the public Nexus Mods catalog without importing history. Search
mods or authors, look up games, select categories, tags and languages, and sort or page through results.
A mod card shows the description and Nexus requirements, offers the same file/version
picker and download queue as the library, and can be bookmarked locally.
The app does not automatically install a mod or its dependencies. The app can display the mod's posts, activity, reported bugs, and other supported tabs. The catalog uses the official Nexus Mods GraphQL API. Adult results are hidden by default.

Windows QA: run `NexusDeck.exe --qa-catalog` from the build directory to test live public
catalog browsing and the file picker (no account access or downloads).
