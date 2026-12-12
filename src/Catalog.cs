using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.IO.Compression;
using System.Linq;
using System.Text;

internal sealed class Book
{
    public string Author, Genre, Title, Series, Number, File, Extension, Date, Language, Archive;
    private string authorRecord;
    public string ShortAuthor
    {
        get
        {
            return string.Join("; ", authorRecord.Split(new[] { ':' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(author => {
                    var parts = author.Split(',');
                    return parts[0].Trim() + string.Concat(parts.Skip(1).Take(2).Select(p => p.Trim())
                        .Where(p => p.Length > 0).Select(p => " " + StringInfo.GetNextTextElement(p) + "."));
                }));
        }
    }
    public string AuthorRecord { set { authorRecord = value; } }
    public string SpokenLanguage
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Language)) return UiText.T("не указан");
            switch (Language.ToLowerInvariant())
            {
                case "ru": return UiText.T("русский");
                case "en": return UiText.T("английский");
                case "uk": return UiText.T("украинский");
                case "de": return UiText.T("немецкий");
                case "fr": return UiText.T("французский");
                case "es": return UiText.T("испанский");
                case "it": return UiText.T("итальянский");
            }
            try { return CultureInfo.GetCultureInfo(Language).NativeName; }
            catch (CultureNotFoundException) { return Language; }
        }
    }
    public string Label { get { return Title + " — " + Author; } }
    public string MemberName { get { return File + "." + Extension; } }
    public string Details(string availability)
    {
        return UiText.T("Автор: ") + Author + "\r\n" + UiText.T("Серия: ") + Series + " " + Number +
            "\r\n" + UiText.T("Жанры: ") + Genre + "\r\n" + UiText.T("Язык: ") + Language + "\r\n" + UiText.T("Дата добавления: ") + Date +
            "\r\n" + UiText.T("Архив: ") + Archive + "\r\n" + UiText.T("Файл: ") + MemberName +
            "\r\n" + availability;
    }
}

internal sealed class SearchCriteria
{
    public readonly string Author, Title, Series, Genre, Language;

    public SearchCriteria(string author, string title, string series, string genre, string language)
    {
        Author = author.Trim();
        Title = title.Trim();
        Series = series.Trim();
        Genre = genre.Trim();
        Language = language.Trim();
    }

    public bool HasFilters
    {
        get { return Author.Length + Title.Length + Series.Length + Genre.Length + Language.Length > 0; }
    }
}

internal sealed class ArchiveInspection
{
    public readonly List<string> Readable = new List<string>();
    public readonly List<string> Missing = new List<string>();
    public readonly List<string> Errors = new List<string>();
    public readonly List<string> ArchivesWithMissingBooks = new List<string>();
    public readonly List<Book> MissingBooks = new List<Book>();
    public int CheckedRecords;
    public int MissingBookRecords { get { return MissingBooks.Count; } }

    public static string DescribeMissingBook(Book book)
    {
        return book.Archive + " / " + book.MemberName + " — " + book.Title;
    }

    public void SaveReport(string path, string summary)
    {
        if (!string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
            throw new IOException(UiText.T("Для отчёта укажите имя с расширением .txt."));

        string temporary = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName() + ".tmp");
        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output)
            using (var writer = new StreamWriter(output, new UTF8Encoding(true)))
            {
                writer.WriteLine(UiText.T("Проверка архивов"));
                writer.WriteLine();
                writer.WriteLine(summary);
                if (MissingBooks.Count > 0)
                {
                    writer.WriteLine();
                    writer.WriteLine(UiText.T("Все записи без файла") + " (" + MissingBooks.Count + ")");
                    foreach (var book in MissingBooks) writer.WriteLine(DescribeMissingBook(book));
                }
            }
            File.Move(temporary, path);
            temporary = null;
        }
        finally
        {
            if (temporary != null) File.Delete(temporary);
        }
    }
}

internal sealed class Catalog
{
    public readonly List<Book> Books = new List<Book>();
    public int InvalidRecords { get; private set; }
    public int MissingArchives { get; private set; }
    public readonly List<string> ArchiveErrors = new List<string>();
    private readonly HashSet<string> archiveNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly string directory;
    public Catalog(string directory) { this.directory = directory; }
    public int ExpectedArchives { get { return archiveNames.Count; } }

    public void Load(string path)
    {
        using (var zip = ZipFile.OpenRead(path))
        {
            foreach (var entry in zip.Entries.Where(e => e.Name.EndsWith(".inp", StringComparison.OrdinalIgnoreCase)))
            {
                string archive = Path.ChangeExtension(entry.Name, ".zip");
                archiveNames.Add(archive);
                HashSet<string> archiveFiles = null;
                using (var reader = new StreamReader(entry.Open(), new UTF8Encoding(false, true)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var f = line.Split('\x04');
                        if (f.Length < 12 || !SafeName(f[5]) || !SafeName(f[9]))
                        {
                            InvalidRecords++;
                            continue;
                        }
                        if (f[8] == "1")
                        {
                            if (archiveFiles == null) archiveFiles = ReadArchiveFiles(archive);
                            if (!archiveFiles.Contains(f[5] + "." + f[9])) continue;
                        }
                        Books.Add(new Book {
                            AuthorRecord = f[0],
                            Author = string.Join("; ", f[0].Split(new[] { ':' }, StringSplitOptions.RemoveEmptyEntries)
                                .Select(a => a.Replace(',', ' ').Trim())),
                            Genre = f[1].TrimEnd(':').Replace(":", ", "), Title = f[2], Series = f[3],
                            Number = f[4], File = f[5], Extension = f[9], Date = f[10], Language = f[11], Archive = archive
                        });
                    }
                }
            }
        }
        if (Books.Count == 0) throw new InvalidDataException(UiText.T("В индексе нет записей в поддерживаемом формате."));
    }

    private HashSet<string> ReadArchiveFiles(string archive)
    {
        var files = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            using (var zip = ZipFile.OpenRead(Path.Combine(directory, archive)))
                foreach (var entry in zip.Entries) files.Add(entry.FullName);
        }
        catch (FileNotFoundException) { MissingArchives++; files.Clear(); }
        catch (UnauthorizedAccessException) { ArchiveErrors.Add(archive + " — " + UiText.T("Нет доступа к архиву.")); files.Clear(); }
        catch (InvalidDataException) { ArchiveErrors.Add(archive + " — " + UiText.T("Архив повреждён или не поддерживается.")); files.Clear(); }
        catch (IOException error) { ArchiveErrors.Add(archive + " — " + error.Message); files.Clear(); }
        return files;
    }

    private static bool SafeName(string name)
    {
        return name.Length > 0 && name != "." && name != ".." && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    public bool Available(Book b) { return File.Exists(Path.Combine(directory, b.Archive)); }

    public string CheckBook(Book book)
    {
        try
        {
            using (var zip = ZipFile.OpenRead(Path.Combine(directory, book.Archive)))
                return UiText.T(zip.GetEntry(book.MemberName) != null
                    ? "Файл найден в ZIP." : "Файл отсутствует в ZIP");
        }
        catch (FileNotFoundException) { return UiText.T("Архив отсутствует"); }
        catch (UnauthorizedAccessException) { return UiText.T("Нет доступа к архиву."); }
        catch (InvalidDataException) { return UiText.T("Архив повреждён или не поддерживается."); }
        catch (IOException error) { return UiText.T("Не удалось прочитать архив. ") + error.Message; }
    }

    public List<Book> Find(string text)
    {
        var words = Words(text);
        return words.Length == 0 ? new List<Book>(Books) : Books.Where(b => Matches(b, words)).ToList();
    }

    public HashSet<string> ScanAvailableArchives()
    {
        return new HashSet<string>(archiveNames.Where(name => File.Exists(Path.Combine(directory, name))),
            StringComparer.OrdinalIgnoreCase);
    }

    public ArchiveInspection InspectArchives()
    {
        var inspection = new ArchiveInspection();
        var recordsByArchive = Books.ToLookup(book => book.Archive, StringComparer.OrdinalIgnoreCase);
        foreach (string name in archiveNames.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                using (var zip = ZipFile.OpenRead(Path.Combine(directory, name)))
                {
                    inspection.Readable.Add(name + " (" + zip.Entries.Count + ")");
                    int checkedRecords = 0;
                    int missingRecords = 0;
                    foreach (var book in recordsByArchive[name])
                    {
                        checkedRecords++;
                        string member = book.MemberName;
                        if (zip.GetEntry(member) != null) continue;
                        missingRecords++;
                        inspection.MissingBooks.Add(book);
                    }
                    inspection.CheckedRecords += checkedRecords;
                    if (missingRecords > 0)
                        inspection.ArchivesWithMissingBooks.Add(name + " — " +
                            string.Format(UiText.T("{0} из {1} записей без файла"), missingRecords, checkedRecords));
                }
            }
            catch (FileNotFoundException) { inspection.Missing.Add(name); }
            catch (DirectoryNotFoundException) { inspection.Missing.Add(name); }
            catch (UnauthorizedAccessException) { inspection.Errors.Add(name + " — " + UiText.T("Нет доступа к архиву.")); }
            catch (InvalidDataException) { inspection.Errors.Add(name + " — " + UiText.T("Архив повреждён или не поддерживается.")); }
            catch (IOException error) { inspection.Errors.Add(name + " — " + error.Message); }
        }
        return inspection;
    }

    public List<Book> FindInAvailableArchives(string text, HashSet<string> available)
    {
        var found = Find(text);
        found.RemoveAll(book => !available.Contains(book.Archive));
        return found;
    }

    public List<Book> FindAdvanced(string text, SearchCriteria criteria, HashSet<string> available)
    {
        if (!criteria.HasFilters)
            return available == null ? Find(text) : FindInAvailableArchives(text, available);

        var query = Words(text);
        var author = Words(criteria.Author);
        var title = Words(criteria.Title);
        var series = Words(criteria.Series);
        var genre = Words(criteria.Genre.Replace(',', ' '));
        var language = criteria.Language;
        return Books.Where(book =>
            (available == null || available.Contains(book.Archive)) &&
            (language.Length == 0 || string.Equals(book.Language, language, StringComparison.OrdinalIgnoreCase)) &&
            FieldMatches(book.Author, author) && FieldMatches(book.Title, title) &&
            FieldMatches(book.Series, series) && GenreMatches(book.Genre, genre) &&
            (query.Length == 0 || Matches(book, query))).ToList();
    }

    public List<Book> RestoreMarks(IEnumerable<Book> previousMarks)
    {
        var keys = new HashSet<string>(previousMarks.Select(MarkKey), StringComparer.Ordinal);
        if (keys.Count == 0) return new List<Book>();
        var restored = new List<Book>();
        foreach (var book in Books)
        {
            if (keys.Remove(MarkKey(book))) restored.Add(book);
            if (keys.Count == 0) break;
        }
        return restored;
    }

    private static string MarkKey(Book book)
    {
        return book.Archive.ToUpperInvariant() + "\0" + book.MemberName;
    }

    private static string Normalize(string value) { return value.ToLowerInvariant().Replace('ё', 'е'); }
    private static string[] Words(string value)
    {
        return Normalize(value).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
    }

    private static bool FieldMatches(string value, string[] words)
    {
        if (words.Length == 0) return true;
        string normalized = Normalize(value);
        return words.All(normalized.Contains);
    }

    private static bool GenreMatches(string value, string[] codes)
    {
        if (codes.Length == 0) return true;
        var genres = Words(value.Replace(',', ' '));
        return codes.All(code => Array.IndexOf(genres, code) >= 0);
    }
    private static bool Matches(Book book, string[] words)
    {
        string title = Normalize(book.Title);
        string author = null, series = null, genre = null;
        foreach (string word in words)
        {
            if (title.Contains(word) ||
                (author ?? (author = Normalize(book.Author))).Contains(word) ||
                (series ?? (series = Normalize(book.Series))).Contains(word) ||
                (genre ?? (genre = Normalize(book.Genre))).Contains(word)) continue;
            return false;
        }
        return true;
    }

    public string ExportBatch(Book[] books, string folder, System.Threading.CancellationToken cancel, IProgress<int> progress, List<Book> written)
    {
        Directory.CreateDirectory(folder);
        int processed = 0;
        var errors = new List<string>();
        foreach (var group in books.GroupBy(b => b.Archive, StringComparer.OrdinalIgnoreCase))
        {
            if (cancel.IsCancellationRequested) break;
            try
            {
                using (var zip = ZipFile.OpenRead(Path.Combine(directory, group.Key)))
                {
                    foreach (var book in group)
                    {
                        if (cancel.IsCancellationRequested) break;
                        try { Export(book, folder, zip, cancel); written.Add(book); }
                        catch (OperationCanceledException) { break; }
                        catch (Exception error) { errors.Add(book.Label + ": " + error.Message); }
                        progress.Report(++processed);
                    }
                }
            }
            catch (Exception error)
            {
                foreach (var book in group) errors.Add(book.Label + ": " + error.Message);
                processed += group.Count();
                progress.Report(processed);
            }
        }
        return (cancel.IsCancellationRequested ? UiText.T("Экспорт отменён. ") : "") + UiText.T("Скопировано: ") + written.Count +
            UiText.T(" из ") + books.Length + UiText.T(". Ошибок: ") + errors.Count + ".\r\n\r\n" + string.Join("\r\n", errors);
    }

    public void Export(Book book, string folder, ZipArchive zip, System.Threading.CancellationToken cancel)
    {
        string member = book.MemberName;
        var entry = zip.GetEntry(member);
        if (entry == null) throw new FileNotFoundException(UiText.T("Файл отсутствует в ZIP"), member);
        string name = (string.IsNullOrWhiteSpace(book.ShortAuthor) ? UiText.T("Автор не указан") : book.ShortAuthor) + " - " + book.Title;
        string date = " (" + (string.IsNullOrWhiteSpace(book.Date) ? UiText.T("дата не указана") : book.Date) + ")";
        var invalid = Path.GetInvalidFileNameChars();
        name = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        date = new string(date.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        string temporary = Path.Combine(folder, Path.GetRandomFileName() + ".tmp");
        cancel.ThrowIfCancellationRequested();
        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output)
            using (var input = entry.Open())
            {
                var buffer = new byte[81920];
                int count;
                long length = 0;
                while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, count);
                    length += count;
                }
                if (length != entry.Length) throw new InvalidDataException(UiText.T("Размер скопированной книги не совпадает с указанным в ZIP."));
            }
            MoveExport(book, folder, name, date, temporary, cancel);
            temporary = null;
        }
        finally
        {
            if (temporary != null) File.Delete(temporary);
        }
    }

    private static void MoveExport(Book book, string folder, string name, string date, string temporary,
        System.Threading.CancellationToken cancel)
    {
        for (int i = 0; ; i++)
        {
            cancel.ThrowIfCancellationRequested();
            string suffix = date + (i == 0 ? "" : " (" + i + ")") + "." + book.Extension;
            int limit = Math.Min(255, 259 - folder.Length - 1) - suffix.Length;
            if (limit < 1) throw new PathTooLongException(UiText.T("Слишком длинный путь к папке Books."));
            if (name.Length > limit && char.IsHighSurrogate(name[limit - 1])) limit--;
            string target = Path.Combine(folder, name.Substring(0, Math.Min(name.Length, limit)).TrimEnd(' ', '.') + suffix);
            try { File.Move(temporary, target); }
            catch (IOException) { if (File.Exists(target) || Directory.Exists(target)) continue; throw; }
            return;
        }
    }
}

