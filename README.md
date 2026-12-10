[English](README.md) | [Русский](README.ru.md)

# BookUnbox

BookUnbox is a portable desktop catalog for people who keep a local ebook collection in ZIP archives with an INPX index. Search the catalog and copy individual books or a marked group to a Books folder beside the application.

## Features

- Search titles, authors, series, and genre codes. Results have author, title, date added, and language columns, with sorting across all results.
- Browse 200 results per page and view book details.
- Export directly from ZIP archives opened read-only. Existing exported files receive numbered filenames.
- Keep books from missing archives visible. Records marked as deleted in the index are included when the corresponding file is present in a local archive.
- Use keyboard navigation, screen-reader labels, Russian and English interfaces, and four color themes. Language follows Windows by default and can be selected manually.

## Download and run

Download [BookUnbox 1.0.1 for Windows](downloads/BookUnbox-1.0.1-windows.zip), extract it, and place BookUnbox.exe beside your INPX index and ZIP archives. Run the EXE and wait for the catalog to load. If there are multiple indexes, select one.

The application supports the Flibusta FB2 INPX layout. It expects a ZIP archive with the same base name as each INP section. The catalog is loaded into memory at startup. Updating the index or adding archives requires a restart.

## System requirements

- Windows 10 or Windows 11.
- .NET Framework 4.5 or newer, normally included with these Windows versions.
- Sufficient RAM for the index and write access beside the EXE for exported books and saved preferences.

The executable is unsigned. Windows may show an unknown-publisher or reputation warning. Check the download's SHA-256 against [SHA256SUMS.txt](downloads/SHA256SUMS.txt). A checksum verifies file integrity.

The About dialog links to GitHub repositories of the author.

## Keyboard

Tab and Shift+Tab move between controls. Up/Down browse books, Enter opens book details, Space marks a book, Ctrl+S exports, and F6 opens the current status. Enter or Escape closes book details and the export report. Successfully exported books are unmarked.

## Build from source

On Windows, open PowerShell in this repository and run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\src\build.ps1
```

The script uses the system .NET Framework C# compiler. Output is build/BookUnbox.exe. It requires no NuGet packages. The icon and its generation script are included in src.

## License

[GNU GPL version 3 only](LICENSE), SPDX identifier GPL-3.0-only. Copyright © 2026 Ахметшин Рустем. The project license covers its code, icon, and documentation. Books and library indexes are subject to their own rights and terms.
