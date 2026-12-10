using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class LibraryWindow : Form
{
    private const int PageSize = 200;
    private readonly string directory = AppDomain.CurrentDomain.BaseDirectory;
    private readonly TextBox query = new TextBox();
    private readonly StatusLabel status = new StatusLabel { AutoSize = true };
    private readonly DataGridView results = new DataGridView { Dock = DockStyle.Fill, AccessibleName = UiText.T("Результаты поиска") };
    private readonly Button search = new Button(), previous = new Button(), next = new Button(), details = new Button(),
        toggle = new Button(), export = new Button(), basket = new Button(), about = new Button();
    private readonly HashSet<Book> selected = new HashSet<Book>();
    private List<Book> matches = new List<Book>();
    private Catalog catalog;
    private int page;
    private int sortColumn = -1;
    private bool descending;
    private bool busy;
    private readonly ComboBox interfaceLanguage = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 165 };
    private readonly Label themeLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label languageLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
    private Label searchLabel;
    private bool translating;

    private readonly ComboBox theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly string preferences = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Library.theme");

    [STAThread]
    private static void Main()
    {
        int language = 0;
        try
        {
            string settings = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Library.language");
            if (File.Exists(settings)) int.TryParse(File.ReadAllText(settings), out language);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        UiText.Language = Math.Max(0, Math.Min(2, language));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new LibraryWindow());
    }

    public LibraryWindow()
    {
        Text = "BookUnbox " + Application.ProductVersion;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 13f);
        Size = new Size(1120, 760);
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(580, 460);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 6 };
        for (int i = 0; i < 6; i++) layout.RowStyles.Add(i == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        var searchBar = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2 };
        searchBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchLabel = AddField(searchBar, 0, UiText.T("&Поиск"), query);
        query.AccessibleDescription = UiText.T("Автор, название или жанр");
        query.HandleCreated += delegate { SendMessage(query.Handle, 0x1501, new IntPtr(1), query.AccessibleDescription); };
        Configure(search, UiText.T("&Найти"), async delegate { await Search(); });
        searchBar.Controls.Add(search, 1, 0);
        searchBar.ColumnCount = 3;
        searchBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchBar.Controls.Add(export, 2, 0);
        layout.Controls.Add(searchBar, 0, 0);

        var filters = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        filters.Controls.Add(themeLabel);
        theme.AccessibleName = UiText.T("Тема оформления");
        theme.Width = 220;
        ConfigureComboAppearance(theme);
        ConfigureComboAppearance(interfaceLanguage);
        theme.Items.AddRange(new object[] { UiText.T("Тёмная"), UiText.T("Светлая"), UiText.T("Высокий контраст"), UiText.T("Системная") });
        filters.Controls.Add(theme);
        filters.Controls.Add(languageLabel);
        interfaceLanguage.Margin = new Padding(3, 3, 3, 6);
        interfaceLanguage.Items.AddRange(new object[] { UiText.T("Системный язык"), "Русский", "English" });
        interfaceLanguage.SelectedIndex = UiText.Language;
        filters.Controls.Add(interfaceLanguage);
        Configure(about, UiText.T("&О программе"), delegate { ShowAbout(); });
        filters.Controls.Add(about);
        var footer = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, TabIndex = 5 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(filters, 0, 0);
        footer.Controls.Add(new Label { Text = "© Ахметшин Рустем 2026 · GNU GPL v3", AutoSize = true, Anchor = AnchorStyles.Right }, 1, 0);
        filters.Padding = new Padding(0, 4, 0, 6);
        theme.Margin = new Padding(3, 3, 3, 6);
        layout.Controls.Add(footer, 0, 5);

        status.Margin = new Padding(3, 10, 3, 5);
        layout.Controls.Add(status, 0, 1);
        results.RowTemplate = new BookRow();
        results.ReadOnly = true;
        results.AllowUserToAddRows = false;
        results.AllowUserToDeleteRows = false;
        results.AllowUserToResizeRows = false;
        results.MultiSelect = false;
        results.RowHeadersVisible = false;
        results.SelectionMode = DataGridViewSelectionMode.CellSelect;
        results.CurrentCellChanged += delegate { results.Invalidate(); };
        results.CellPainting += delegate(object sender, DataGridViewCellPaintingEventArgs e) {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || results.CurrentCell == null ||
                e.RowIndex != results.CurrentCell.RowIndex) return;
            e.Paint(e.ClipBounds, e.PaintParts & ~DataGridViewPaintParts.Focus & ~DataGridViewPaintParts.ContentForeground);
            using (var brush = new SolidBrush(e.CellStyle.SelectionBackColor))
            {
                var bounds = e.CellBounds;
                bounds.Width--;
                bounds.Height--;
                e.Graphics.FillRectangle(brush, bounds);
            }
            e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor;
            e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
            e.Paint(e.ClipBounds, DataGridViewPaintParts.ContentForeground | DataGridViewPaintParts.Focus);
            e.Handled = true;
        };
        results.CellMouseDown += delegate(object sender, DataGridViewCellMouseEventArgs e) {
            if (e.RowIndex >= 0 && e.ColumnIndex > 0 && e.Button == MouseButtons.Left)
                BeginInvoke(new Action(() => {
                    if (e.RowIndex < results.Rows.Count) results.CurrentCell = results.Rows[e.RowIndex].Cells[0];
                }));
        };
        results.EnableHeadersVisualStyles = false;
        results.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        results.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        results.DefaultCellStyle.Padding = new Padding(5, 1, 5, 1);
        results.Columns.Add(new DataGridViewColumn(new BookCell()) { Name = "author", HeaderText = UiText.T("Автор") });
        results.Columns.Add(new DataGridViewColumn(new BookCell()) { Name = "title", HeaderText = UiText.T("Название") });
        results.Columns.Add(new DataGridViewColumn(new BookCell()) { Name = "date", HeaderText = UiText.T("Дата добавления") });
        results.Columns.Add(new DataGridViewColumn(new BookCell()) { Name = "language", HeaderText = UiText.T("Язык") });
        foreach (DataGridViewColumn column in results.Columns)
        {
            column.SortMode = DataGridViewColumnSortMode.Programmatic;
            column.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        }
        results.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        results.Columns[0].FillWeight = 28;
        results.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        results.Columns[1].FillWeight = 72;
        results.Columns[0].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        results.Columns[1].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        layout.Controls.Add(results, 0, 2);
        var paging = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        Configure(previous, UiText.T("&Назад"), delegate { page--; ShowPage(); results.Focus(); });
        previous.AccessibleName = UiText.T("Предыдущая страница");
        Configure(next, UiText.T("&Далее"), delegate { page++; ShowPage(); results.Focus(); });
        next.AccessibleName = UiText.T("Следующая страница");
        paging.Controls.AddRange(new Control[] { previous, next });
        layout.Controls.Add(paging, 0, 3);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        Configure(details, UiText.T("&Карточка"), delegate { ShowBook(); });
        details.AccessibleDescription = UiText.T("Enter в списке книг");
        Configure(toggle, UiText.T("&Отметить / снять"), delegate { ToggleBook(); });
        toggle.AccessibleDescription = UiText.T("Пробел в списке книг");
        Configure(basket, UiText.T("Выбранные &книги"), delegate { ShowBasket(); });
        Configure(export, UiText.T("Экспорт"), delegate { Export(); });
        export.AccessibleName = UiText.T("Экспорт контрол плюс эс");
        actions.Controls.AddRange(new Control[] { details, toggle, basket });
        layout.Controls.Add(actions, 0, 4);
        layout.Controls.SetChildIndex(footer, layout.Controls.Count - 1);
        searchBar.TabIndex = 0; results.TabIndex = 2; paging.TabIndex = 3; actions.TabIndex = 4;
        int choice = 0;
        try { if (File.Exists(preferences)) int.TryParse(File.ReadAllText(preferences), out choice); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        theme.SelectedIndex = Math.Max(0, Math.Min(theme.Items.Count - 1, choice));
        theme.SelectedIndexChanged += delegate {
            if (translating) return;
            ApplyTheme(this);
            ApplyTitleTheme();
            try { File.WriteAllText(preferences, theme.SelectedIndex.ToString()); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        };
        ApplyTheme(this);
        ApplyTitleTheme();
        AcceptButton = search;
        status.AccessibleRole = AccessibleRole.StatusBar;
        KeyPreview = true;
        KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.F6) { e.SuppressKeyPress = true; ShowText(UiText.T("Состояние библиотеки"), status.Text); } };
        results.SelectionChanged += delegate { UpdateButtons(); };
        results.ColumnHeaderMouseClick += async delegate(object sender, DataGridViewCellMouseEventArgs e) {
            if (e.Button == MouseButtons.Left) await SortResults(e.ColumnIndex);
        };
        results.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) ShowBook(); };
        interfaceLanguage.SelectedIndexChanged += delegate {
            if (translating || interfaceLanguage.SelectedIndex < 0) return;
            UiText.Language = interfaceLanguage.SelectedIndex;
            ApplyLanguage();
            try { File.WriteAllText(Path.Combine(directory, "Library.language"), UiText.Language.ToString()); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        };
        ApplyLanguage();

        Shown += async delegate { await LoadCatalog(); };
        UpdateButtons();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyTitleTheme();
    }

    private void ApplyTitleTheme()
    {
        ApplyTitleTheme(this);
    }

    private void ApplyTitleTheme(Form window)
    {
        if (!window.IsHandleCreated) return;
        int dark = !SystemInformation.HighContrast && (theme.SelectedIndex == 0 || theme.SelectedIndex == 2) ? 1 : 0;
        if (DwmSetWindowAttribute(window.Handle, 20, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(window.Handle, 19, ref dark, sizeof(int));
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private void ApplyTheme(Control control)
    {
        bool system = SystemInformation.HighContrast || theme.SelectedIndex == 3;
        bool light = theme.SelectedIndex == 1;
        bool contrast = theme.SelectedIndex == 2;
        Color background = light ? Color.FromArgb(240, 244, 249) :
            contrast ? Color.Black : Color.FromArgb(24, 28, 36);
        Color surface = light ? Color.White : contrast ? Color.Black : Color.FromArgb(38, 44, 56);
        Color ink = light ? Color.FromArgb(18, 27, 43) : contrast ? Color.Yellow : Color.FromArgb(247, 249, 255);
        bool input = control is TextBoxBase || control is ListBox || control is ComboBox;
        control.BackColor = system ? (input ? SystemColors.Window : SystemColors.Control) :
            (input || control is Button ? surface : background);
        control.ForeColor = system ? (input ? SystemColors.WindowText : SystemColors.ControlText) : ink;
        if (control is DataGridView || control is TextBoxBase || control is ListBox || control is ComboBox || control is ScrollBar || control is ScrollableControl)
            SetScrollTheme(control);
        if (control == results)
        {
            results.BackgroundColor = system ? SystemColors.Window : surface;
            results.GridColor = system ? SystemColors.ControlDark : light ? Color.FromArgb(190, 203, 220) :
                contrast ? ink : Color.FromArgb(78, 93, 116);
            results.DefaultCellStyle.BackColor = results.BackgroundColor;
            results.DefaultCellStyle.ForeColor = control.ForeColor;
            results.DefaultCellStyle.SelectionBackColor = system ? SystemColors.Highlight :
                contrast ? Color.Yellow : Color.FromArgb(27, 83, 154);
            results.DefaultCellStyle.SelectionForeColor = system ? SystemColors.HighlightText :
                contrast ? Color.Black : Color.White;
            results.ColumnHeadersDefaultCellStyle.BackColor = system ? SystemColors.Control : background;
            results.ColumnHeadersDefaultCellStyle.ForeColor = control.ForeColor;
        }
        var button = control as Button;
        if (button != null)
        {
            button.FlatStyle = system ? FlatStyle.System : FlatStyle.Flat;
            button.UseVisualStyleBackColor = system;
            button.FlatAppearance.BorderColor = system ? SystemColors.ControlDark :
                contrast ? ink : light ? Color.FromArgb(109, 128, 151) : Color.FromArgb(116, 137, 167);
            if (!system && !contrast && (button == search || button == export))
            {
                button.BackColor = Color.FromArgb(27, 83, 154);
                button.ForeColor = Color.White;
            }
            button.FlatAppearance.MouseOverBackColor = light ? Color.FromArgb(214, 226, 242) : Color.FromArgb(67, 75, 93);
        }
        foreach (Control child in control.Controls) ApplyTheme(child);
        if (control == results) foreach (DataGridViewRow row in results.Rows) StyleMarkedRow(row);
    }

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string application, string subId);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, string text);

    private void SetScrollTheme(Control control)
    {
        control.HandleCreated -= ScrollHandleCreated;
        control.HandleCreated += ScrollHandleCreated;
        if (control.IsHandleCreated) ScrollHandleCreated(control, EventArgs.Empty);
    }

    private void ScrollHandleCreated(object sender, EventArgs e)
    {
        var control = (Control)sender;
        bool dark = !SystemInformation.HighContrast && (theme.SelectedIndex == 0 || theme.SelectedIndex == 2);
        SetWindowTheme(control.Handle, dark ? "DarkMode_Explorer" : null, null);
    }

    private sealed class StatusLabel : Label
    {
        public StatusLabel()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = false;
        }
    }

    private sealed class BookCell : DataGridViewTextBoxCell
    {
        protected override AccessibleObject CreateAccessibilityInstance() { return new BookCellAccessibility(this); }

        private sealed class BookCellAccessibility : DataGridViewCellAccessibleObject
        {
            private readonly BookCell cell;
            public BookCellAccessibility(BookCell cell) : base(cell) { this.cell = cell; }
            public override string Name
            {
                get { var row = cell.OwningRow as BookRow; return row == null ? base.Name : row.SpokenName; }
                set { base.Name = value; }
            }
            public override string Value { get { return ""; } set { } }
            public override AccessibleStates State { get { return base.State & ~(AccessibleStates.Selectable | AccessibleStates.Selected); } }
        }
    }

    private sealed class BookRow : DataGridViewRow
    {
        public bool Marked;

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new BookRowAccessibility(this);
        }

        private sealed class BookRowAccessibility : DataGridViewRowAccessibleObject
        {
            public BookRowAccessibility(BookRow row) : base(row) { }

            public override string Name { get { return ""; } set { } }
            public override string Value { get { return ""; } set { } }
            public override AccessibleStates State { get { return base.State & ~(AccessibleStates.Selectable | AccessibleStates.Selected); } }
        }
        public string SpokenName
        {
            get
            {
                var book = Tag as Book;
                if (book == null) return "";
                return book.Author + " — " + book.Title + UiText.T(" — добавлена ") + book.Date +
                    UiText.T(" — язык ") + book.SpokenLanguage + (Marked ? UiText.T(" — отмечено") : "");
            }
        }
    }

    private void StyleMarkedRow(DataGridViewRow row)
    {
        var bookRow = (BookRow)row;
        bookRow.Marked = selected.Contains((Book)row.Tag);
        bool system = SystemInformation.HighContrast || theme.SelectedIndex == 3;
        bool light = theme.SelectedIndex == 1;
        Color marked = system ? SystemColors.Highlight : light ? Color.FromArgb(214, 240, 226) :
            theme.SelectedIndex == 2 ? Color.FromArgb(0, 66, 52) : Color.FromArgb(19, 73, 64);
        row.DefaultCellStyle.BackColor = bookRow.Marked ? marked : Color.Empty;
        row.DefaultCellStyle.ForeColor = bookRow.Marked && system ? SystemColors.HighlightText : Color.Empty;
        row.DefaultCellStyle.SelectionBackColor = bookRow.Marked && !system ? Color.FromArgb(0, 96, 76) : Color.Empty;
        row.DefaultCellStyle.SelectionForeColor = bookRow.Marked && !system ? Color.White : Color.Empty;
    }

    private void StyleDialog(Form dialog)
    {
        dialog.Font = Font;
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        dialog.AutoScaleDimensions = new SizeF(96, 96);
        ApplyTheme(dialog);
        dialog.HandleCreated += delegate { ApplyTitleTheme(dialog); };
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keys)
    {
        if (keys == (Keys.Control | Keys.S)) { Export(); return true; }
        if (results.ContainsFocus && ((keys & Keys.KeyCode) == Keys.Left ||
            (keys & Keys.KeyCode) == Keys.Right)) return true;
        if (results.ContainsFocus && keys == Keys.Enter) { ShowBook(); return true; }
        if (results.ContainsFocus && keys == Keys.Space) { ToggleBook(); return true; }
        return base.ProcessCmdKey(ref message, keys);
    }

    private static Label AddField(TableLayoutPanel layout, int row, string caption, TextBox field)
    {
        var line = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2 };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var label = new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left };
        line.Controls.Add(label, 0, 0);
        field.AccessibleName = caption.Replace("&", "");
        field.Dock = DockStyle.Fill;
        line.Margin = new Padding(3, 5, 3, 5);
        line.Controls.Add(field, 1, 0);
        layout.Controls.Add(line, 0, row);
        return label;
    }

    private static void Configure(Button button, string text, EventHandler handler)
    {
        button.Text = text;
        button.AutoSize = true;
        button.Padding = new Padding(8, 4, 8, 4);
        button.Click += handler;
    }

    private static void ConfigureComboAppearance(ComboBox combo)
    {
        combo.FlatStyle = FlatStyle.Flat;
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.DrawItem += delegate(object sender, DrawItemEventArgs e) {
            if (e.Index < 0) return;
            bool highlighted = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(highlighted ? SystemColors.Highlight : combo.BackColor))
                e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, combo.Items[e.Index].ToString(), combo.Font, e.Bounds,
                highlighted ? SystemColors.HighlightText : combo.ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            e.DrawFocusRectangle();
        };
        combo.FontChanged += delegate { combo.ItemHeight = combo.Font.Height + 6; };
        combo.ItemHeight = combo.Font.Height + 6;
    }

    private void ApplyLanguage()
    {
        translating = true;
        try
        {
            searchLabel.Text = UiText.T("&Поиск");
            query.AccessibleName = searchLabel.Text.Replace("&", "");
            query.AccessibleDescription = UiText.T("Автор, название или жанр");
            if (query.IsHandleCreated) SendMessage(query.Handle, 0x1501, new IntPtr(1), query.AccessibleDescription);
            search.Text = UiText.T("&Найти");
            themeLabel.Text = UiText.T("&Тема");
            theme.AccessibleName = UiText.T("Тема оформления");
            languageLabel.Text = UiText.T("&Язык");
            interfaceLanguage.AccessibleName = UiText.T("Язык интерфейса");
            interfaceLanguage.Items[0] = UiText.T("Системный язык");
            interfaceLanguage.SelectedIndex = UiText.Language;
            string[] themes = { "Тёмная", "Светлая", "Высокий контраст", "Системная" };
            int selectedTheme = theme.SelectedIndex;
            for (int i = 0; i < themes.Length; i++) theme.Items[i] = UiText.T(themes[i]);
            theme.SelectedIndex = selectedTheme;
            string[] headers = { "Автор", "Название", "Дата добавления", "Язык" };
            for (int i = 0; i < headers.Length; i++) results.Columns[i].HeaderText = UiText.T(headers[i]);
            previous.Text = UiText.T("&Назад");
            previous.AccessibleName = UiText.T("Предыдущая страница");
            next.Text = UiText.T("&Далее");
            next.AccessibleName = UiText.T("Следующая страница");
            details.Text = UiText.T("&Карточка");
            details.AccessibleDescription = UiText.T("Enter в списке книг");
            toggle.Text = UiText.T("&Отметить / снять");
            toggle.AccessibleDescription = UiText.T("Пробел в списке книг");
            basket.Text = UiText.T("Выбранные &книги");
            about.Text = UiText.T("&О программе");
            export.Text = UiText.T("Экспорт");
            export.AccessibleName = UiText.T("Экспорт контрол плюс эс");
            foreach (DataGridViewRow row in results.Rows)
                row.Cells[1].Value = BookTitle((Book)row.Tag);
            results.AccessibleName = UiText.T("Результаты поиска");
            if (catalog != null && !busy) RefreshStatus();
        }
        finally { translating = false; }
    }

    private void SetStatus(string text)
    {
        status.Text = text;
        status.AccessibleName = text;
        AccessibleStatusChanged();
    }

    private void AccessibleStatusChanged()
    {
        if (status.IsHandleCreated)
            NotifyWinEvent(0x800C, status.Handle, -4, 0);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void NotifyWinEvent(uint eventId, IntPtr window, int objectId, int childId);
    private void UpdateButtons()
    {
        interfaceLanguage.Enabled = !busy;
        search.Enabled = !busy && catalog != null;
        results.Enabled = !busy;
        previous.Enabled = !busy && page > 0;
        next.Enabled = !busy && (page + 1) * PageSize < matches.Count;
        details.Enabled = toggle.Enabled = !busy && results.CurrentRow != null;
        basket.Enabled = !busy && selected.Count > 0;
        export.Enabled = !busy && (selected.Count > 0 || results.CurrentRow != null);
    }

    private async Task LoadCatalog()
    {
        busy = true;
        UpdateButtons();
        SetStatus(UiText.T("Загружаем каталог библиотеки. Пожалуйста, подождите немного."));
        status.Focus();
        try
        {
            var paths = Directory.GetFiles(directory, "*.inpx");
            if (paths.Length == 0)
                throw new FileNotFoundException(UiText.T("Положите программу рядом с индексом INPX и запустите снова."));
            string path = paths[0];
            if (paths.Length > 1)
            {
                using (var picker = new OpenFileDialog { Title = UiText.T("Выберите индекс библиотеки"), Filter = UiText.T("Индекс INPX") + "|*.inpx", InitialDirectory = directory, FileName = Path.GetFileName(path) })
                {
                    if (picker.ShowDialog(this) != DialogResult.OK) { Close(); return; }
                    path = picker.FileName;
                }
            }
            catalog = await Task.Run(() => {
                var loaded = new Catalog(Path.GetDirectoryName(path));
                loaded.Load(path);
                return loaded;
            });
        }
        catch (Exception error)
        {
            SetStatus(UiText.T("Ошибка чтения индекса."));
            ShowText(UiText.T("Ошибка чтения каталога"), error.Message);
        }
        finally { busy = false; UpdateButtons(); }
        if (catalog != null) { await Search(false); query.Focus(); }
    }

    private async Task Search(bool focusResults = true)
    {
        if (busy || catalog == null) return;
        string text = query.Text;
        busy = true;
        UpdateButtons();
        SetStatus(UiText.T("Поиск…"));
        try { matches = await Task.Run(() => OrderBooks(catalog.Find(text))); page = 0; }
        finally { busy = false; }
        ShowPage();
        if (!focusResults) return;
        if (matches.Count > 0) results.Focus();
        else ShowText(UiText.T("Результаты поиска"), UiText.T("Книги не найдены."));
    }

    private string BookTitle(Book book)
    {
        return book.Title +
            (catalog.Available(book) ? "" : UiText.T(". Архив отсутствует"));
    }

    private async Task SortResults(int column)
    {
        if (busy || column < 0) return;
        descending = sortColumn == column && !descending;
        sortColumn = column;
        foreach (DataGridViewColumn header in results.Columns)
            header.HeaderCell.SortGlyphDirection = header.Index != column ? SortOrder.None :
                descending ? SortOrder.Descending : SortOrder.Ascending;
        busy = true;
        UpdateButtons();
        SetStatus(UiText.T("Сортировка…"));
        try { matches = await Task.Run(() => OrderBooks(matches)); page = 0; }
        finally { busy = false; UpdateButtons(); }
        ShowPage();
        if (results.Rows.Count > 0)
        {
            results.CurrentCell = results.Rows[0].Cells[0];
            results.Focus();
        }
    }

    private List<Book> OrderBooks(List<Book> books)
    {
        if (sortColumn < 0) return books;
        Func<Book, string> key;
        switch (sortColumn)
        {
            case 0: key = book => book.Author; break;
            case 1: key = book => book.Title; break;
            case 2: key = book => book.Date; break;
            default: key = book => book.Language; break;
        }
        var comparer = sortColumn == 2 ? StringComparer.Ordinal : StringComparer.CurrentCultureIgnoreCase;
        return (descending ? books.OrderByDescending(key, comparer) : books.OrderBy(key, comparer)).ToList();
    }

    private void ShowPage()
    {
        results.Rows.Clear();
        foreach (var book in matches.Skip(page * PageSize).Take(PageSize))
        {
            int index = results.Rows.Add(book.ShortAuthor, BookTitle(book), book.Date, book.Language);
            results.Rows[index].Tag = book;
            StyleMarkedRow(results.Rows[index]);
        }
        if (results.Rows.Count > 0) results.CurrentCell = results.Rows[0].Cells[0];
        RefreshStatus();
        UpdateButtons();
    }

    private void RefreshStatus()
    {
        string summary = UiText.T("Найдено: ") + matches.Count + UiText.T(". Выбрано: ") + selected.Count + ".";
        if (matches.Count > 0) summary += UiText.T(" Страница ") + (page + 1) + UiText.T(" из ") + ((matches.Count - 1) / PageSize + 1) + ".";
        SetStatus(summary);
        results.AccessibleName = UiText.T("Результаты поиска. ") + summary;
    }

    private Book Current()
    {
        return results.CurrentRow == null ? null : (Book)results.CurrentRow.Tag;
    }

    private void ToggleBook()
    {
        var book = Current();
        if (busy || book == null) return;
        if (!selected.Remove(book)) selected.Add(book);
        StyleMarkedRow(results.CurrentRow);
        NotifyWinEvent(0x800C, results.Handle, -4, 0);
        RefreshStatus();
        UpdateButtons();
        results.Focus();
    }

    private void ShowAbout()
    {
        using (var dialog = new Form { Text = UiText.T("О программе"), Size = new Size(560, 290),
            MinimumSize = new Size(400, 250), StartPosition = FormStartPosition.CenterParent })
        using (var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16),
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true })
        using (var version = new Label { Text = "BookUnbox " + Application.ProductVersion, AutoSize = true,
            Margin = new Padding(3, 3, 3, 12) })
        using (var github = new Button())
        using (var copyright = new Label { Text = "© 2026 Akhmetshin Rustem", AutoSize = true,
            Margin = new Padding(3, 8, 3, 12) })
        using (var close = new Button())
        {
            Configure(github, "AkhmetshinRustem · GitHub", delegate {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                        FileName = "https://github.com/AkhmetshinRustem?tab=repositories",
                        UseShellExecute = true
                    });
                }
                catch (Exception error)
                {
                    ShowText(UiText.T("Не удалось открыть ссылку"), error.Message);
                }
            });
            github.AccessibleDescription = UiText.T("Открывает список репозиториев в браузере");
            Configure(close, UiText.T("&Закрыть"), delegate { dialog.Close(); });
            close.DialogResult = DialogResult.Cancel;
            layout.Controls.Add(version);
            layout.Controls.Add(github);
            layout.Controls.Add(copyright);
            layout.Controls.Add(close);
            dialog.Controls.Add(layout);
            dialog.CancelButton = close;
            dialog.ActiveControl = github;
            StyleDialog(dialog);
            dialog.ShowDialog(this);
        }
    }
    private void ShowBook()
    {
        var book = Current();
        if (busy || book == null) return;
        using (var dialog = new Form { Text = UiText.T("Карточка книги"), Size = new Size(740, 490),
            MinimumSize = new Size(420, 300), StartPosition = FormStartPosition.CenterParent })
        using (var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18),
            ColumnCount = 1, RowCount = 3 })
        using (var title = new Label { AutoSize = true, Text = book.Title })
        using (var body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, TabStop = true,
            AccessibleName = UiText.T("Сведения о книге"), Padding = new Padding(4) })
        using (var close = new Button { DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Right })
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.Controls.Add(title);
            foreach (string line in book.Details(catalog.Available(book)).Split(new[] { "\r\n" }, StringSplitOptions.None))
                body.Controls.Add(new Label { AutoSize = true, Text = line, Margin = new Padding(3, 5, 3, 5) });
            body.SizeChanged += delegate {
                foreach (Control label in body.Controls)
                    label.MaximumSize = new Size(Math.Max(80, body.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 18), 0);
            };
            body.AccessibleDescription = book.Title + ". " + book.Details(catalog.Available(book)).Replace("\r\n", ". ");
            Configure(close, UiText.T("&Закрыть"), delegate { dialog.Close(); });
            layout.Controls.Add(body, 0, 1);

            layout.Controls.Add(close, 0, 2);
            dialog.Controls.Add(layout);
            dialog.CancelButton = close;
            dialog.AcceptButton = close;
            dialog.ActiveControl = body;
            StyleDialog(dialog);
            using (var heading = new Font(Font.FontFamily, 17, FontStyle.Bold))
            {
                title.Font = heading;
                dialog.ShowDialog(this);
            }
        }
    }

    private void ShowBasket()
    {
        using (var dialog = new Form { Text = UiText.T("Выбранные книги"), Size = new Size(730, 440), StartPosition = FormStartPosition.CenterParent })
        using (var list = new ListBox { Dock = DockStyle.Fill, AccessibleName = UiText.T("Выбранные книги") })
        using (var controls = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true })
        using (var remove = new Button())
        using (var close = new Button())
        {
            var books = selected.ToList();
            foreach (var book in books) list.Items.Add(book.Label);
            Configure(remove, UiText.T("&Убрать из выбранных"), delegate {
                int index = list.SelectedIndex;
                if (index < 0) return;
                selected.Remove(books[index]);
                books.RemoveAt(index);
                list.Items.RemoveAt(index);
                if (list.Items.Count > 0) list.SelectedIndex = Math.Min(index, list.Items.Count - 1);
                list.Focus();
            });
            Configure(close, UiText.T("&Закрыть"), delegate { dialog.Close(); });
            close.DialogResult = DialogResult.Cancel;
            dialog.CancelButton = close;
            controls.Controls.AddRange(new Control[] { remove, close });
            dialog.Controls.Add(list);
            dialog.Controls.Add(controls);
            list.SelectedIndex = 0;
            dialog.ActiveControl = list;
            StyleDialog(dialog);
            dialog.ShowDialog(this);
        }
        int current = results.CurrentRow == null ? -1 : results.CurrentRow.Index;
        ShowPage();
        if (current >= 0 && current < results.Rows.Count) results.CurrentCell = results.Rows[current].Cells[0];
    }

    private void ShowText(string title, string text)
    {
        using (var dialog = new Form { Text = title, Size = new Size(700, 430), StartPosition = FormStartPosition.CenterParent })
        using (var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, TabStop = true,
            AccessibleName = title, AccessibleDescription = text, Padding = new Padding(14) })
        using (var content = new Label { AutoSize = true, Text = text, UseMnemonic = false, Location = new Point(14, 14) })
        using (var close = new Button { Text = UiText.T("&Закрыть"), Dock = DockStyle.Bottom, DialogResult = DialogResult.Cancel })
        {
            close.AutoSize = true;
            close.Padding = new Padding(8, 4, 8, 4);
            scroll.Controls.Add(content);
            Action fitText = () => content.MaximumSize =
                new Size(Math.Max(80, scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 28), 0);
            scroll.SizeChanged += delegate { fitText(); };
            dialog.Controls.Add(scroll);
            dialog.Controls.Add(close);
            dialog.CancelButton = close;
            dialog.AcceptButton = close;
            dialog.ActiveControl = scroll;
            StyleDialog(dialog);
            fitText();
            dialog.ShowDialog(this);
        }
    }

    private void Export()
    {
        if (busy) return;
        var books = selected.Count > 0 ? selected.ToArray() : new[] { Current() };
        if (books[0] == null) return;
        string destination = Path.Combine(directory, "Books");
        using (var cancel = new System.Threading.CancellationTokenSource())
        using (var dialog = new Form { Text = UiText.T("Экспорт книг"), Size = new Size(480, 210), StartPosition = FormStartPosition.CenterParent })
        using (var counter = new TextBox { Dock = DockStyle.Top, ReadOnly = true, AccessibleName = UiText.T("Ход экспорта") })
        using (var stop = new Button { Text = UiText.T("&Отменить"), Dock = DockStyle.Bottom })
        {
            var written = new List<Book>();
            string report = null;
            bool finished = false;
            stop.Click += delegate { cancel.Cancel(); counter.Text = UiText.T("Отмена…"); };
            dialog.CancelButton = stop;
            dialog.FormClosing += delegate(object sender, FormClosingEventArgs args) {
                if (!finished) { args.Cancel = true; cancel.Cancel(); }
            };
            dialog.Controls.Add(counter);
            dialog.Controls.Add(stop);
            dialog.ActiveControl = counter;
            counter.Text = UiText.T("Подготовка экспорта");
            dialog.Shown += async delegate {
                try
                {
                    var exportProgress = new Progress<int>(count => {
                        if (finished || cancel.IsCancellationRequested) return;
                        counter.Text = UiText.T("Обработано ") + count + UiText.T(" из ") + books.Length;
                    });
                    report = await Task.Run(() => catalog.ExportBatch(books, destination, cancel.Token, exportProgress, written));
                }
                catch (Exception error) { report = UiText.T("Ошибка экспорта: ") + error.Message; }
                finally { finished = true; dialog.Close(); }
            };
            StyleDialog(dialog);
            dialog.ShowDialog(this);
            selected.ExceptWith(written);
            foreach (DataGridViewRow row in results.Rows) StyleMarkedRow(row);
            RefreshStatus();
            UpdateButtons();
            ShowText(UiText.T("Результат экспорта"), UiText.T("Папка: ") + destination + "\r\n\r\n" + report);
        }
    }
}
