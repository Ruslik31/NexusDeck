# Nexus Deck

Независимая Windows-библиотека для модов Nexus Mods. Не требует Vortex и не устанавливает моды в папки игр.

- Импорт своей истории скачиваний с Nexus Mods.
- Карточки с обложками, поиск, фильтры по играм, избранное и экспорт CSV.
- Проверка обновлений относительно последнего скачивания с Nexus Mods, а не версии, установленной в игре.
- Выбор файла и версии с размером, датой и разделами для дополнений и старых версий.
- Очередь фоновых скачиваний с прогрессом и отменой. На Free прямая ссылка запрашивается мгновенно без ожидания таймера Slow Download (с запасным откатом на обычный Slow Download).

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

Раздел «История просмотров» хранится в локальном профиле Deck, отдельно от скачиваний Nexus. Повторное открытие поднимает мод наверх и меняет время последнего просмотра. Список можно фильтровать или очистить отдельно от библиотеки.

«Перевести» в описании и обсуждениях отправляет в Google Translate только текст текущей вкладки, без ключа Nexus, cookies, адресов ссылок и вложений. Автоперевод по умолчанию выключен; его можно включить в карточке мода или в настройках. Текст группируется по абзацам с маркерами, по подходу [TWP](https://github.com/FilipePS/Traduzir-paginas-web). Используется веб-сервис перевода, доступность которого зависит от Google. Язык перевода можно запомнить отдельно; исходный вариант интерфейса пока русский. Кнопка «Оригинал» возвращает исходный текст.

## Тесты

    node --test test-instant.cjs
    node --test test-slow.cjs
    node test-history.cjs

## Релизы

В GitHub открой **Actions → Build and release → Run workflow**. Workflow запустит тесты, увеличит версию из `NexusDeck.csproj`, соберёт Windows x64, сохранит новую версию в репозитории и опубликует ZIP-файл в GitHub Release. Версия увеличивается по десятичному циклу: например, `1.0.8 → 1.0.9 → 1.1.0 → 1.1.1`. Для публикации нужны права на запись в репозиторий.

## License

MIT. См. [LICENSE](LICENSE).

*Unofficial Windows library for Nexus Mods: view your download history, track updates, and download a selected file version without installing it into a game.*

## Online catalog

Open **Каталог** to browse the public Nexus Mods catalog without importing history. Search
mods or authors, look up games, select a category, and sort or page through results.
A mod card shows the description and Nexus requirements, offers the same file/version
picker and download queue as the library, and can be bookmarked locally.
The app does not automatically install a mod or its dependencies. Discussion and
full changelog links open the original Nexus Mods site. The catalog uses the official
Nexus Mods GraphQL API and excludes adult results.

Windows QA: run `NexusDeck.exe --qa-catalog` from the build directory to test live public
catalog browsing and the file picker (no account access or downloads).
