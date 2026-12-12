[English](README.md) | [Русский](README.ru.md)

# BookUnbox

BookUnbox is a portable desktop catalog for people who keep a local ebook collection in ZIP archives with an INPX index. Search the catalog and copy individual books or a marked group to a Books folder beside the application.

## Features

- Search titles, authors, series, and genre codes. Use Advanced search to narrow the query by field or language code.
- Sort the full result set with a keyboard or by clicking a column header. Browse 200 books per page, or jump to any page.
- Refresh the catalog in place and filter the list to local ZIPs. Book details can check whether the book file is present. Records marked as deleted in the index appear when their files are found in local ZIPs.
- Check ZIP file listings against the catalog. The report distinguishes missing archives, read errors, and missing book files and can be saved as TXT.
- Export individual or marked books from read-only ZIPs. BookUnbox assigns the final filename after a successful copy and numbers files when a name is already taken.
- Use the keyboard, screen-reader labels, four color themes, and text sizes from 13 to 22 pt. The English and Russian interfaces follow the Windows display language by default.

## Download and run

Download [BookUnbox 1.0.2 for Windows](downloads/BookUnbox-1.0.2-windows.zip), extract it, and place BookUnbox.exe beside your INPX index and ZIP archives. Run the EXE and wait for the catalog to load. If there are multiple indexes, select one. See [GitHub Releases](https://github.com/AkhmetshinRustem/BookUnbox/releases) for release notes.

The application supports the Flibusta FB2 INPX layout. It expects a ZIP archive with the same base name as each INP section. The catalog is loaded into memory at startup. Press F5 to refresh after replacing the current INPX or adding archives.

## System requirements

- Windows 10 or Windows 11.
- .NET Framework 4.5 or newer, normally included with these Windows versions.
- Sufficient RAM for the index and write access beside the EXE for exported books and saved preferences.

The executable is unsigned. Windows may show an unknown-publisher or reputation warning. Check the download's SHA-256 against [SHA256SUMS.txt](downloads/SHA256SUMS.txt). A checksum verifies file integrity.

The About dialog links to GitHub repositories of the author.

## Keyboard

Tab and Shift+Tab move between controls. Up and Down browse books. Enter opens book details, Space marks or unmarks a book, and Ctrl+S exports. F1 opens help, F5 refreshes the catalog, and F6 opens library status and archive checks. Enter or Escape closes book details and the export report. Successfully exported books are unmarked.

## Build from source

On Windows, open PowerShell in this repository and run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\src\build.ps1
```

The script uses the system .NET Framework C# compiler. Output is build/BookUnbox.exe. It requires no NuGet packages. The icon and its generation script are included in src.

## License

[GNU GPL version 3 only](LICENSE), SPDX identifier GPL-3.0-only. Copyright © 2026 Ахметшин Рустем. The project license covers its code, icon, and documentation. Books and library indexes are subject to their own rights and terms.
