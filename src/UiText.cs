using System.Collections.Generic;
using System.Globalization;

internal static class UiText
{
    public static int Language { get; set; }

    public static bool English
    {
        get { return Language == 2 || (Language == 0 && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ru"); }
    }

    public static string T(string russian)
    {
        string english;
        return English && EnglishText.TryGetValue(russian, out english) ? english : russian;
    }

    private static readonly Dictionary<string, string> EnglishText = new Dictionary<string, string>
    {
        { "&О программе", "&About" },
        { "О программе", "About" },
        { "Открывает список репозиториев в браузере", "Opens the list of repositories in your browser" },
        { "Не удалось открыть ссылку", "Could not open the link" },
        { "Результаты поиска", "Search results" },
        { "&Поиск", "&Search" },
        { "Автор, название или жанр", "Author, title or genre" },
        { "&Найти", "&Find" },
        { "&Тема", "&Theme" },
        { "Тема оформления", "Color theme" },
        { "Тёмная", "Dark" },
        { "Светлая", "Light" },
        { "Высокий контраст", "High contrast" },
        { "Системная", "System" },
        { "Автор", "Author" },
        { "Название", "Title" },
        { "Дата добавления", "Date added" },
        { "Язык", "Language" },
        { "&Назад", "&Previous" },
        { "Предыдущая страница", "Previous page" },
        { "&Далее", "&Next" },
        { "Следующая страница", "Next page" },
        { "&Карточка", "Book &details" },
        { "Enter в списке книг", "Enter in the book list" },
        { "&Отметить / снять", "&Mark / unmark" },
        { "Пробел в списке книг", "Space in the book list" },
        { "Выбранные &книги", "Mar&ked books" },
        { "Экспорт", "Export" },
        { "Экспорт контрол плюс эс", "Export Control plus S" },
        { "Состояние библиотеки", "Library status" },
        { " — добавлена ", " — added " },
        { " — язык ", " — language " },
        { " — отмечено", " — marked" },
        { "Загружаем каталог библиотеки. Пожалуйста, подождите немного.", "Loading the library catalog. Please wait a moment." },
        { "Положите программу рядом с индексом INPX и запустите снова.", "Place the application next to the INPX index and start it again." },
        { "Выберите индекс библиотеки", "Select a library index" },
        { "Индекс INPX", "INPX index" },
        { "Ошибка чтения индекса.", "Could not read the index." },
        { "Ошибка чтения каталога", "Could not load the catalog" },
        { "Поиск…", "Searching…" },
        { "Книги не найдены.", "No books found." },
        { ". Архив отсутствует", ". Archive unavailable" },
        { "Сортировка…", "Sorting…" },
        { "Найдено: ", "Found: " },
        { ". Выбрано: ", ". Marked: " },
        { " Страница ", " Page " },
        { " из ", " of " },
        { "Результаты поиска. ", "Search results. " },
        { "Карточка книги", "Book details" },
        { "Сведения о книге", "Book information" },
        { "&Закрыть", "&Close" },
        { "Выбранные книги", "Marked books" },
        { "&Убрать из выбранных", "&Unmark book" },
        { "Экспорт книг", "Exporting books" },
        { "Ход экспорта", "Export progress" },
        { "&Отменить", "&Cancel" },
        { "Отмена…", "Canceling…" },
        { "Подготовка экспорта", "Preparing export" },
        { "Обработано ", "Processed " },
        { "Ошибка экспорта: ", "Export error: " },
        { "Результат экспорта", "Export results" },
        { "Папка: ", "Folder: " },
        { "не указан", "not specified" },
        { "русский", "Russian" },
        { "английский", "English" },
        { "украинский", "Ukrainian" },
        { "немецкий", "German" },
        { "французский", "French" },
        { "испанский", "Spanish" },
        { "итальянский", "Italian" },
        { "Автор: ", "Author: " },
        { "Серия: ", "Series: " },
        { "Жанры: ", "Genres: " },
        { "Язык: ", "Language: " },
        { "Дата добавления: ", "Date added: " },
        { "Архив: ", "Archive: " },
        { "Файл: ", "File: " },
        { "Архив доступен", "Archive available" },
        { "Архив отсутствует", "Archive unavailable" },
        { "В индексе нет записей в поддерживаемом формате.", "The index contains no records in a supported format." },
        { "Экспорт отменён. ", "Export canceled. " },
        { "Скопировано: ", "Copied: " },
        { ". Ошибок: ", ". Errors: " },
        { "Файл отсутствует в ZIP", "File not found in the ZIP archive" },
        { "Автор не указан", "Unknown author" },
        { "дата не указана", "date unknown" },
        { "Слишком длинный путь к папке Books.", "The path to the Books folder is too long." },
        { "&Язык", "&Language" },
        { "Язык интерфейса", "Interface language" },
        { "Системный язык", "System language" },
    };
}
