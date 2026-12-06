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
    public string Details(bool available)
    {
        return UiText.T("Автор: ") + Author + "\r\n" + UiText.T("Серия: ") + Series + " " + Number +
            "\r\n" + UiText.T("Жанры: ") + Genre + "\r\n" + UiText.T("Язык: ") + Language + "\r\n" + UiText.T("Дата добавления: ") + Date +
            "\r\n" + UiText.T("Архив: ") + Archive + "\r\n" + UiText.T("Файл: ") + File + "." + Extension +
            "\r\n" + (available ? UiText.T("Архив доступен") : UiText.T("Архив отсутствует"));
    }
}

internal sealed class Catalog
{
    public readonly List<Book> Books = new List<Book>();
    private readonly string directory;
    public Catalog(string directory) { this.directory = directory; }

    public void Load(string path)
    {
        using (var zip = ZipFile.OpenRead(path))
        {
            foreach (var entry in zip.Entries.Where(e => e.Name.EndsWith(".inp", StringComparison.OrdinalIgnoreCase)))
            {
                string archive = Path.ChangeExtension(entry.Name, ".zip");
                HashSet<string> archiveFiles = null;
                using (var reader = new StreamReader(entry.Open(), new UTF8Encoding(false, true)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var f = line.Split('\x04');
                        if (f.Length < 12 || !SafeName(f[5]) || !SafeName(f[9])) continue;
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
        catch (IOException) { files.Clear(); }
        catch (InvalidDataException) { files.Clear(); }
        catch (UnauthorizedAccessException) { files.Clear(); }
        return files;
    }

    private static bool SafeName(string name)
    {
        return name.Length > 0 && name != "." && name != ".." && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    public bool Available(Book b) { return File.Exists(Path.Combine(directory, b.Archive)); }

    public List<Book> Find(string text)
    {
        var words = Normalize(text).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        return Books.Where(b =>
            words.All(w => Contains(b.Title, w) || Contains(b.Author, w) || Contains(b.Series, w) || Contains(b.Genre, w))).ToList();
    }

    private static string Normalize(string value) { return value.ToLowerInvariant().Replace('ё', 'е'); }
    private static bool Contains(string value, string query)
    {
        return query.Length == 0 || Normalize(value).Contains(Normalize(query));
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
                        try { Export(book, folder, zip); written.Add(book); }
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

    public void Export(Book book, string folder, ZipArchive zip)
    {
        string member = book.File + "." + book.Extension;
        var entry = zip.GetEntry(member);
        if (entry == null) throw new FileNotFoundException(UiText.T("Файл отсутствует в ZIP"), member);
        string name = (string.IsNullOrWhiteSpace(book.ShortAuthor) ? UiText.T("Автор не указан") : book.ShortAuthor) + " - " + book.Title;
        string date = " (" + (string.IsNullOrWhiteSpace(book.Date) ? UiText.T("дата не указана") : book.Date) + ")";
        var invalid = Path.GetInvalidFileNameChars();
        name = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        date = new string(date.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        for (int i = 0; ; i++)
        {
            string suffix = date + (i == 0 ? "" : " (" + i + ")") + "." + book.Extension;
            int limit = Math.Min(255, 259 - folder.Length - 1) - suffix.Length;
            if (limit < 1) throw new PathTooLongException(UiText.T("Слишком длинный путь к папке Books."));
            if (name.Length > limit && char.IsHighSurrogate(name[limit - 1])) limit--;
            string target = Path.Combine(folder, name.Substring(0, Math.Min(name.Length, limit)).TrimEnd(' ', '.') + suffix);
            FileStream output;
            try { output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
            catch (IOException) { if (File.Exists(target) || Directory.Exists(target)) continue; throw; }
            try { using (output) using (var input = entry.Open()) input.CopyTo(output); }
            catch { File.Delete(target); throw; }
            return;
        }
    }
}

