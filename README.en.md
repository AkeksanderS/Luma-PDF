# Luma PDF · Windows x64

**1.7.4 · Smoother Mixed-Orientation Reading.** Page layout now reserves both width and height before rendering so portrait and landscape pages no longer resize the virtualized list when their bitmap arrives. Zoom anchoring was also tightened to reduce visible jumps. Page reordering, compact controls, safe window restoration, local Windows OCR, AcroForm inspection and PDF organization tools remain included.

[Русский](README.md) · [Releases](https://github.com/AkeksanderS/Luma-PDF/releases) · [CI](https://github.com/AkeksanderS/Luma-PDF/actions)

Read, search, print and organize PDFs locally. The application UI is Russian. The installer offers English and Russian.

- **Desktop:** install for your account or all users. Keep the original scope when upgrading. Settings: `%LocalAppData%\LumaPdf`. Windows controls the default PDF association.
- **Portable:** extract the entire archive to a writable folder. Leave `portable.flag` next to `LumaPdf.exe`. Settings and bookmarks are stored in `Data`.

Ctrl+O opens a file, Ctrl+F finds text, Ctrl+D toggles a bookmark, F11 toggles full screen. Ctrl+P prints rasterized pages at 150, 180 or 300 dpi. Printed copies may lose searchable text.

Reading does not require an account. Only the manual update command queries GitHub Releases; it does not upload documents or install binaries. Signatures are optional in the build pipeline. Check the publisher and release checksums. PDF processing is not sandboxed.

## Build on Windows

Use .NET SDK 10. Run `dotnet restore LumaPdf.sln --locked-mode`, then `dotnet test LumaPdf.sln -c Release`. See [distribution](DISTRIBUTION.md) and [contributing](CONTRIBUTING.md) for packaging and release checks.
