# Luma PDF — заметки для продолжения работы

Краткая рабочая памятка для следующих изменений. Перед работой достаточно начать с этого файла и открыть указанные компоненты; весь проект заново читать не нужно. Обновляйте памятку, если меняются архитектура, команды или статус функций.

## Проект

- WPF-приложение на C#, `net10.0-windows10.0.19041.0`, Windows x64.
- `src/LumaPdf.App/Views/MainWindow.xaml` и `.xaml.cs` — основное окно и обработчики UI.
- `src/LumaPdf.App/ViewModels/MainViewModel.cs` — открытые документы/вкладки и команды навигации.
- `src/LumaPdf.App/ViewModels/PdfTabViewModel.cs` — состояние вкладки, масштаб и коллекция всех страниц документа; `PdfPageViewModel.cs` лениво рендерит видимые страницы.
- `src/LumaPdf.App/ViewModels/PageThumbnailViewModel.cs` — ленивый preview страницы; видимые миниатюры кэшируются во вкладке, при ошибке рендер повторяется один раз, затем показывается ручная кнопка повтора.
- `src/LumaPdf.App/Services/IPdfRenderingService.cs` — контракт открытия и отрисовки; `PdfiumRenderingService.cs` — PDFium через пакет PDFtoImage.
- `src/LumaPdf.App/Services/PdfTextSearchService.cs` — асинхронный поиск текста с PdfPig; `PdfTextLayerService.cs` извлекает строки и нормализованные координаты. `PdfTextSelection.cs` хранит общий диапазон выделения и собирает текст в порядке страниц/строк.
- `src/LumaPdf.App/Services/SingleInstanceService.cs` — именованный канал для передачи PDF из нового процесса уже открытому окну.
- `src/LumaPdf.App/Services/PdfDocumentEditingService.cs` — операции с копиями PDF через PDFsharp; `ReorderPagesCopyAsync` принимает полную перестановку номеров, проверяет уникальность/границы и после записи проверяет количество страниц.
- `src/LumaPdf.App/Views/PageOrderWindow.xaml(.cs)` — модальный порядок страниц: виртуализированный список миниатюр, drag/drop и команды перемещения вверх/вниз.
- `tests/LumaPdf.Tests/` — xUnit-тесты view model и PDF-операций.
- `installer/LumaPdf.iss` — сценарий Inno Setup; publish и готовый установщик находятся в `src/LumaPdf.App/bin/Release/.../publish` и `artifacts/installer`.

## Текущие библиотеки и ограничения

- CommunityToolkit.Mvvm 8.4.2, PDFtoImage 5.4.0/PDFium, PDFsharp 6.2.4, PdfPig 0.1.16 (Apache-2.0).
- `PdfTextSearchService` выполняет асинхронный поиск по `Page.Text`; ограничение результатов — 10 000. Выделение и копирование доступны для PDF со встроенным текстовым слоем; сканам нужен OCR.
- PDFium — нативная библиотека, не потокобезопасна в типичной конфигурации PDFtoImage: `PdfRenderQueue` сериализует рендеры, ставит текущие страницы выше миниатюр, сохраняет FIFO-порядок среди одинаковых приоритетов и пропускает отменённые ожидающие запросы. Миниатюры ограничены размером 140×180 px.
- Диагностика времени пишет в `Trace`: открытие метаданных, общая операция открытия, рендер страницы и извлечение текстового слоя.
- Пользователь выбрал бесплатные библиотеки; коммерческий SDK без явного согласия не добавлять.
- Ассоциация `.pdf` регистрируется установщиком как кандидат; default app пользователь назначает через настройки Windows.
- `PdfInputPolicy` — первая линия защиты для недоверенных файлов: расширение `.pdf`, заголовок `%PDF-` в первых 1 024 байтах, размер не более 500 МБ и не более 10 000 страниц. Полноценная изоляция PDFium/PdfPig в ограниченном отдельном процессе пока не реализована.
- Панель **Организовать** использует `PdfDocumentEditingService` и PDFsharp: объединяет документы, извлекает/удаляет/дублирует/переставляет страницы и поворачивает диапазон (`1-3,5,8-10`). Все операции сохраняют проверенную новую копию и запрещают перезапись источника.

## Команды Windows (из корня репозитория)

```powershell
dotnet restore LumaPdf.sln
dotnet build LumaPdf.sln -c Release
dotnet test LumaPdf.sln -c Release
Remove-Item -Recurse -Force src/LumaPdf.App/bin/Release/net10.0-windows10.0.19041.0/win-x64/publish -ErrorAction SilentlyContinue
dotnet publish src/LumaPdf.App/LumaPdf.App.csproj -c Release -r win-x64 --self-contained true
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" installer\LumaPdf.iss
```

**ВАЖНО:** Не задавайте `RuntimeIdentifier` и `SelfContained` постоянно в `.csproj`: это ломает ссылку тестового проекта. Для автономного выпуска передавайте `-r win-x64 --self-contained true` именно команде `dotnet publish`.

Перед удалением папки `publish` сохраните необходимые файлы: очистка предотвращает попадание устаревших файлов в установщик. Актуальный путь — `src/LumaPdf.App/bin/Release/net10.0-windows10.0.19041.0/win-x64/publish`; имя установщика задаётся версией в `installer/LumaPdf.iss`. Релиз для меню проверки обновлений публикуется GitHub Actions при push тега `vX.Y.Z`, совпадающего с версией в csproj.

Историческая запись версии 1.2.1: self-contained сборка win-x64 находилась в `src/LumaPdf.App/bin/Release/net10.0-windows/win-x64/publish`; установщик — `artifacts/installer/LumaPdf-Setup-1.2.1-win-x64.exe`. Проверка: `dotnet test LumaPdf.sln -c Release` (30 тестов успешно). Непрерывную прокрутку, выделение текста на реальных PDF и повторное открытие файла из Проводника дополнительно проверяйте вручную. Положение окна ограничивается виртуальным рабочим столом, поэтому приложение не должно открываться вне видимых экранов.

## Предлагаемый порядок улучшений

1. Печать с системным диалогом.
2. По диагностическим логам определить узкое место на больших реальных PDF; при необходимости добавить ограниченный кэш между вкладками и предзагрузку соседних страниц.
3. Улучшить миниатюры: компактная сетка/режим списка и более заметная рамка активной страницы.
4. Позже: оглавление/закладки и история файлов.
# Риск печати

WPF `PrintDialog.PrintDocument` и `DocumentPaginator` вызываются синхронно. Во время фактической печати ожидание общей очереди PDFium или драйвера всё ещё может блокировать UI; изменение этого контракта требует отдельной проверки совместимости с WPF и драйверами.
