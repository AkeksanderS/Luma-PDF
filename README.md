# Luma PDF
 
**1.3.0 Reader Experience — тестовая сборка.** См. [инструкцию и проверку](READER-RU.txt).


1.2.3: колесо — плавная прокрутка, Ctrl + колесо — масштаб, Shift + колесо — горизонтально. На границе PDF после паузы 350 мс следующий шаг открывает соседнюю вкладку, если включено «Листать между PDF». Для анимации включите эффекты анимации Windows.
 
**1.2.3 — тестовая сборка.** См. [изменения и ограничения](SECURITY.md) и [конфиденциальность](PRIVACY.md).

Windows x64, .NET SDK 10, PowerShell из корня проекта:
```powershell
dotnet restore LumaPdf.sln --locked-mode
dotnet build LumaPdf.sln -c Release --no-restore
dotnet test LumaPdf.sln -c Release --no-build
dotnet publish src/LumaPdf.App -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=true
```
Запуск: `src/LumaPdf.App/bin/Release/net10.0-windows/win-x64/publish/LumaPdf.exe`.


Luma PDF is a Windows desktop PDF viewer built with WPF and C#.

## PDF engine choice

| Function | Candidate / version | License | Confirmed scope and limits |
|---|---|---|---|
| Page rendering (MVP) | PDFtoImage 5.4.0, backed by native PDFium and SkiaSharp | MIT wrapper; bundled native and transitive components have their own notices/licenses | Rendering individual pages and querying page count are documented. PDFium calls are serialized by the package because its native engine is not thread-safe. This is not a PDF editing API. Windows x64 native support is included by its NuGet dependency graph; verify the published output when packaging. |
| Text-note annotations and page rotation | PDFsharp 6.2.4 | MIT | Places a standard text-note annotation at a clicked point or rotates the current page by 90 degrees, then saves a separate copy and reopens it for verification. This does not edit existing page text. |
| Text extraction/search | PdfPig 0.1.16 | Apache-2.0 | Extracts text from pages for local full-document search. Scanned pages without a text layer need OCR, which is not included. PdfPig is not the rendering engine or a general editor. |
| PDFiumCore (alternative) | PDFiumCore | Package/repository and PDFium notices must be assessed for selected version | Low-level .NET Standard P/Invoke bindings and Windows x64 native binaries; potentially useful for functionality not exposed through PDFtoImage, but requires careful native-handle lifecycle and a larger integration surface. Not used in this MVP. |
| Editing existing PDF content | Foxit PDF SDK under evaluation | Commercial license; terms/pricing must be confirmed with vendor | Foxit documentation describes finding a text graphics object at a page point, changing its text, and saving. This looks like a possible basis for real text editing, but integration, redistribution terms, .NET 10 compatibility and behavior on representative PDFs still need a proof of concept. [SDK FAQ](https://developers.foxit.com/documents/development-guide/pdf-sdk-desktop-server/tech/faq.html); vendor currently advertises a 30-day trial. |

The app targets **.NET 10 LTS** and `net10.0-windows`. The selected dependency versions were checked against NuGet/documentation during project setup. The renderer password argument exists, but protected-file prompting is not implemented in this milestone. OCR is not included: image-only pages remain scans and will not magically have a text layer.

### Planned stages

1. **Viewer foundation:** modern WPF window, open dialog and drag-and-drop, continuous vertically scrollable document rendering, page navigation, zoom and error display.
2. **Current:** multiple document tabs with per-document page and zoom state; visible document pages and thumbnails are loaded lazily. Searchable PDF text can be searched, selected across lines/pages, and copied. Results include a highlighted text snippet and navigate to the matching page. Bookmarks and print remain future work.
3. **Current editing slice:** place a PDF note annotation and rotate the current page; each operation saves and checks a separate copy. More annotation types, form support and page operations remain future work.
4. Evaluate a full PDF SDK for editing text/images, forms, signatures, redaction, page operations, printing and search. These features need a compatible SDK and extensive document testing; the current application is not yet an Acrobat Pro replacement.

## Build and run

Requirements: Windows 10/11 x64 and .NET 10 SDK.

```powershell
dotnet restore LumaPdf.sln
dotnet build LumaPdf.sln -c Release
dotnet test LumaPdf.sln -c Release
dotnet run --project src/LumaPdf.App/LumaPdf.App.csproj
```

To publish a self-contained Windows x64 app:

```powershell
dotnet publish src/LumaPdf.App/LumaPdf.App.csproj -c Release -r win-x64 --self-contained true
```

Review the generated publish folder for native PDFium files and retain all required third-party license/notice files when redistributing. Self-contained publish does not remove third-party licensing requirements.

## Windows installer and PDF default app

The self-contained publish output can be packaged with Inno Setup using `installer/LumaPdf.iss`. The generated installer is `artifacts/installer/LumaPdf-Setup-1.3.0-win-x64.exe`. It installs Luma PDF, adds Start menu shortcuts, and registers the app as a handler candidate for `.pdf`. It does not change the Windows default app without the user's confirmation.

After installation, choose Luma PDF in **Settings → Apps → Default apps**: search for `.pdf` (or select the current PDF app and change its `.pdf` association), then choose **Luma PDF**. Windows may show a confirmation step. Opening a PDF from Explorer passes its path to Luma PDF.

## Controls

- **Ctrl+O:** open a PDF.
- **Ctrl+F:** open the search panel and focus the search field; Enter runs the search. Select a result to navigate to its page.
- **Ctrl+Tab / Ctrl+Shift+Tab:** switch tabs; **Ctrl+W:** close the selected tab.
- Drag a tab outside the Luma PDF window to open it in a separate window, or drag it onto another Luma PDF window to move it there.
- **Page Up / Page Down:** previous / next page.
- **Ctrl+Plus / Ctrl+Minus:** zoom in / out.
- Use the page number field and Enter to navigate.
- Drop a PDF file onto the window.
- Drag over document text to select across lines or pages; use **Ctrl+C** to copy. **Ctrl+A** selects all available text in the open PDF. Image-only scans require OCR and cannot be selected.
- Click the page to place a note, enter its text and choose **Сохранить копию с заметкой**. Use **Налево / Направо** to rotate the current page. Each operation saves a separate copy; the source is never overwritten.
- In **Организовать**, use page ranges such as `1-3,5,8-10` to extract pages, remove pages from a copy, or rotate multiple pages. **Объединить PDF…** combines two or more selected documents. Every operation saves a new PDF and retains all sources.

The light/dark theme toggle and Russian user-facing labels are available. English localization resources have not yet been added.

## Current limitations

- Tabs, lazily rendered continuous pages, thumbnails, text selection/copying, and text search in PDFs with a text layer are implemented; there is no recent-file list or bookmarks yet.
- No print, PNG export, OCR, annotation editing/deletion, page reordering, or editing existing page text. Search does not find text in image-only scans unless OCR text is embedded. PDFsharp's AcroForm support is limited and form editing has not been enabled pending compatibility tests.
- Password-protected PDFs cannot yet prompt for a password. The renderer API can accept one, but this UI milestone does not.
- Saving modifications to digitally signed PDFs can invalidate their signatures. The current UI does not detect signatures or warn about them; keep the original and verify the exported copy before relying on it.
- PDF parsers process untrusted input. Local-only processing reduces data exposure but does not prevent parser vulnerabilities; keep dependencies updated and do not treat this application as certified or immune to attacks.
- Before parsing, Luma PDF accepts only `.pdf` files up to 500 MB with a PDF header in the first 1,024 bytes, and rejects documents with more than 10,000 pages. These checks reduce accidental and resource-exhaustion cases; they are not a substitute for parser-process isolation, which remains planned for hostile documents.
- A malicious PDF must be treated as untrusted input. Current validation reduces common resource-exhaustion risks but cannot guarantee that every PDF-engine vulnerability is harmless. The next security milestone is a separate restricted process for PDF rendering and text extraction, with no network access and limits on time and memory.
- Visible pages are rendered on demand; rapid requests cancel stale work, though an already-running native PDFium render is not interruptible.
- Automated tests cover tab behavior, text-search results on a generated searchable PDF, and note creation/reopening on a generated PDF. Validate normal, encrypted, damaged, rotated and large PDFs manually before relying on this viewer for archival or business-critical work.

## Verification

`dotnet build LumaPdf.sln -c Release` compiles the application and tests. `dotnet test LumaPdf.sln -c Release` covers tab behavior, text search, notes, rotation, extracting/removing page ranges, and merging generated PDFs, including preservation of source files. GUI checks (opening real PDFs, copying text, thumbnails, dragging, rendering, zooming, theme switching and error dialogs) must be performed interactively on Windows; a successful build alone does not establish rendering correctness for every PDF.
