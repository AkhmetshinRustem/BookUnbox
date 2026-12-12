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
    private const string CopyrightText = "© 2026 Akhmetshin Rustem";
    private static readonly int[] TextSizes = { 13, 16, 19, 22 };
    private readonly string directory = AppDomain.CurrentDomain.BaseDirectory;
    private readonly SearchBox query = new SearchBox();
    private readonly StatusLabel status = new StatusLabel { AutoSize = true };
    private readonly DataGridView results = new DataGridView { Dock = DockStyle.Fill, AccessibleName = UiText.T("Результаты поиска") };
    private readonly Button search = new ThemedButton(), previous = new ThemedButton(), next = new ThemedButton(), details = new ThemedButton(),
        toggle = new ThemedButton(), export = new ThemedButton(), basket = new ThemedButton(), about = new ThemedButton(),
        sort = new ThemedButton(), reload = new ThemedButton(), jump = new ThemedButton(), help = new ThemedButton(),
        textSizeButton = new ThemedButton(), advancedSearch = new ThemedButton();
    private SearchCriteria criteria = new SearchCriteria("", "", "", "", "");
    private readonly ArchiveFilterBox localOnly = new ArchiveFilterBox { AutoSize = true, Anchor = AnchorStyles.Left };
    private string loadError;
    private string indexPath;
    private int lostMarks;
    private readonly HashSet<Book> selected = new HashSet<Book>();
    private List<Book> matches = new List<Book>();
    private Catalog catalog;
    private HashSet<string> availableArchives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private int page;
    private int sortColumn = -1;
    private bool descending;
    private bool busy;
    private bool exporting;
    private readonly ThemedComboBox interfaceLanguage = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FitWidthToItems = true };
    private readonly Label themeLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label languageLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
    private Label searchLabel;
    private bool translating;
    private bool fittingFooter;
    private Font interfaceFont;

    private readonly ThemedComboBox theme = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FitWidthToItems = true };
    private readonly string preferences = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Library.theme");
    private readonly string fontPreferences = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Library.font");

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
        SetTextSize(ReadTextSize());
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
        Configure(search, UiText.T("&Найти"), async delegate { await Search(); });
        searchBar.Controls.Add(search, 1, 0);
        searchBar.ColumnCount = 3;
        searchBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchBar.Controls.Add(export, 2, 0);
        layout.Controls.Add(searchBar, 0, 0);

        var filters = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        theme.AccessibleName = UiText.T("Тема оформления");
        ConfigureComboAppearance(theme);
        ConfigureComboAppearance(interfaceLanguage);
        theme.Items.AddRange(new object[] { UiText.T("Тёмная"), UiText.T("Светлая"), UiText.T("Высокий контраст"), UiText.T("Системная") });
        filters.Controls.Add(SettingField(themeLabel, theme));
        interfaceLanguage.Items.AddRange(new object[] { UiText.T("Системный язык"), "Русский", "English" });
        interfaceLanguage.SelectedIndex = UiText.Language;
        filters.Controls.Add(SettingField(languageLabel, interfaceLanguage));
        Configure(about, UiText.T("&О программе"), delegate { ShowAbout(); });
        Configure(help, UiText.T("Спр&авка"), delegate { ShowHelp(); });
        Configure(textSizeButton, UiText.T("Раз&мер текста…"), delegate { ChooseTextSize(); });
        filters.Controls.AddRange(new Control[] { textSizeButton, help });
        textSizeButton.AutoSize = help.AutoSize = false;
        textSizeButton.Anchor = help.Anchor = AnchorStyles.Left;
        theme.SizeChanged += delegate { FitFooterButtons(); };
        interfaceLanguage.SizeChanged += delegate { FitFooterButtons(); };
        textSizeButton.FontChanged += delegate { FitFooterButtons(); };
        textSizeButton.TextChanged += delegate { FitFooterButtons(); };
        help.TextChanged += delegate { FitFooterButtons(); };
        FitFooterButtons();
        var footer = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, TabIndex = 5 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var credits = new TableLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, ColumnCount = 2,
            RowCount = 1, Margin = Padding.Empty, TabIndex = 1 };
        credits.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        credits.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        about.Anchor = AnchorStyles.None;
        var copyright = new Label { Text = CopyrightText + " · GNU GPL v3", AutoSize = true,
            Anchor = AnchorStyles.Right, Margin = new Padding(3, 3, 12, 3) };
        credits.Controls.Add(copyright, 0, 0);
        credits.Controls.Add(about, 1, 0);
        footer.Controls.Add(filters, 0, 0);
        footer.Controls.Add(credits, 0, 1);
        filters.Padding = new Padding(0, 4, 0, 6);
        layout.Controls.Add(footer, 0, 5);

        status.Margin = new Padding(3, 10, 3, 5);
        layout.Controls.Add(status, 0, 1);
        Action fitLabels = () => {
            int width = Math.Max(100, layout.ClientSize.Width - layout.Padding.Horizontal);
            copyright.MaximumSize = new Size(Math.Max(100, width - about.PreferredSize.Width - 30), 0);
            status.MaximumSize = new Size(Math.Max(80, width - status.Margin.Horizontal), 0);
        };
        layout.SizeChanged += delegate { fitLabels(); };
        about.SizeChanged += delegate { fitLabels(); };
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
        Configure(previous, UiText.T("&Назад"), delegate { GoToPage(page - 1); });
        previous.AccessibleName = UiText.T("Предыдущая страница");
        Configure(next, UiText.T("&Далее"), delegate { GoToPage(page + 1); });
        next.AccessibleName = UiText.T("Следующая страница");
        Configure(jump, UiText.T("К &странице…"), delegate { ChoosePage(); });
        paging.Controls.AddRange(new Control[] { previous, next, jump });
        Configure(sort, UiText.T("Со&ртировка"), async delegate { await ChooseSort(); });
        paging.Controls.Add(sort);
        Configure(advancedSearch, UiText.T("Рас&ширенный поиск…"), async delegate { await ChooseSearchCriteria(); });
        paging.Controls.Add(advancedSearch);
        Configure(reload, UiText.T("О&бновить каталог"), async delegate { await LoadCatalog(); });
        reload.Visible = false;
        localOnly.CheckedChanged += async delegate { await Search(false); };
        layout.Controls.Add(paging, 0, 3);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        Configure(details, UiText.T("&Карточка"), delegate { ShowBook(); });
        details.AccessibleDescription = UiText.T("Enter в списке книг");
        Configure(toggle, UiText.T("&Отметить / снять"), delegate { ToggleBook(); });
        toggle.AccessibleDescription = UiText.T("Пробел в списке книг");
        Configure(basket, UiText.T("Выбранные &книги"), delegate { ShowBasket(); });
        Configure(export, UiText.T("Экспорт"), delegate { Export(); });
        export.AccessibleName = UiText.T("Экспорт контрол плюс эс");
        actions.Controls.AddRange(new Control[] { details, toggle, basket, localOnly, reload });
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
        KeyDown += async delegate(object sender, KeyEventArgs e) {
            if (e.KeyData == Keys.F1) { e.SuppressKeyPress = true; ShowHelp(); }
            if (e.KeyData == Keys.F5) { e.SuppressKeyPress = true; await LoadCatalog(); }
            if (e.KeyData == Keys.F6) { e.SuppressKeyPress = true; await ShowLibraryStatus(); }
        };
        results.SelectionChanged += delegate { UpdateButtons(); };
        results.ColumnHeaderMouseClick += async delegate(object sender, DataGridViewCellMouseEventArgs e) {
            if (e.Button == MouseButtons.Left) await SortResults(e.ColumnIndex, sortColumn == e.ColumnIndex && !descending);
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

        Shown += async delegate { FitMinimumWindow(); FitFooterButtons(); await LoadCatalog(); };
        UpdateButtons();
    }

    private int ReadTextSize()
    {
        try
        {
            int size;
            if (File.Exists(fontPreferences) && int.TryParse(File.ReadAllText(fontPreferences), out size) &&
                Array.IndexOf(TextSizes, size) >= 0) return size;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return TextSizes[0];
    }

    private void SetTextSize(int size)
    {
        var previousFont = interfaceFont;
        interfaceFont = new Font("Segoe UI", size);
        Font = interfaceFont;
        if (previousFont != null) previousFont.Dispose();
    }

    private void FitMinimumWindow()
    {
        int scale = (int)Font.SizeInPoints - TextSizes[0];
        Rectangle workingArea = Screen.FromControl(this).WorkingArea;
        SizeF dpi = CurrentAutoScaleDimensions;
        MinimumSize = new Size(
            Math.Min(workingArea.Width, (int)((610 + scale * 36) * dpi.Width / 96)),
            Math.Min(workingArea.Height, (int)((510 + scale * 31) * dpi.Height / 96)));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && interfaceFont != null)
        {
            interfaceFont.Dispose();
            interfaceFont = null;
        }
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
        var combo = control as ThemedComboBox;
        Color fieldBorder = contrast ? ink : light ? Color.FromArgb(109, 128, 151) : Color.FromArgb(116, 137, 167);
        Color fieldFocus = system ? SystemColors.Highlight : contrast ? ink :
            light ? Color.FromArgb(27, 83, 154) : Color.FromArgb(126, 184, 255);
        if (combo != null)
        {
            combo.UseCustomFrame = !system;
            combo.Invalidate();
        }
        var frame = control as FieldFrame;
        if (frame != null)
        {
            frame.BackColor = system ? SystemColors.Window : surface;
            frame.FrameColor = system ? SystemColors.WindowText : fieldBorder;
            frame.FocusColor = fieldFocus;
            frame.Invalidate();
        }
        if (control == query)
            query.HintColor = system || contrast ? control.ForeColor :
                light ? Color.FromArgb(75, 90, 109) : Color.FromArgb(190, 203, 221);
        if (control == localOnly)
        {
            localOnly.FlatStyle = system ? FlatStyle.System : FlatStyle.Flat;
            localOnly.FrameColor = fieldBorder;
            localOnly.FocusColor = fieldFocus;
            localOnly.MarkColor = contrast ? ink : Color.FromArgb(27, 83, 154);
            localOnly.MarkInk = contrast ? Color.Black : Color.White;
            localOnly.Invalidate();
        }
        var meter = control as ExportMeter;
        if (meter != null)
        {
            meter.BackColor = system ? SystemColors.Window : surface;
            meter.ForeColor = system ? SystemColors.Highlight : fieldFocus;
            meter.FrameColor = system ? SystemColors.WindowText : fieldBorder;
        }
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

    private sealed class ExportProgress : IProgress<int>
    {
        private int count;
        public int Count { get { return System.Threading.Volatile.Read(ref count); } }
        public void Report(int value) { System.Threading.Volatile.Write(ref count, value); }
    }

    private sealed class ExportMeter : ProgressBar
    {
        public Color FrameColor { get; set; }

        public ExportMeter()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            var track = Rectangle.Inflate(ClientRectangle, -2, -2);
            if (track.Width > 0 && track.Height > 0 && Maximum > 0)
            {
                track.Width = (int)((long)track.Width * Value / Maximum);
                using (var fill = new SolidBrush(ForeColor)) e.Graphics.FillRectangle(fill, track);
            }
            DrawFieldFrame(e.Graphics, ClientRectangle, FrameColor, false);
        }
    }

    private sealed class SearchBox : TextBox
    {
        public Color HintColor { get; set; }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg != 0x000F || TextLength != 0 || string.IsNullOrEmpty(AccessibleDescription)) return;
            using (var graphics = Graphics.FromHwnd(Handle))
                TextRenderer.DrawText(graphics, AccessibleDescription, Font, ClientRectangle,
                    HintColor.IsEmpty ? ForeColor : HintColor, TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                    TextFormatFlags.NoPadding);
        }
    }

    private sealed class FieldFrame : TableLayoutPanel
    {
        public Color FrameColor { get; set; }
        public Color FocusColor { get; set; }

        public FieldFrame(Control field, Padding padding)
        {
            DoubleBuffered = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ColumnCount = RowCount = 1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Padding = padding;
            Anchor = AnchorStyles.Left | AnchorStyles.Right;
            field.Margin = Padding.Empty;
            if (field is ComboBox) field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            field.GotFocus += delegate { Invalidate(); };
            field.LostFocus += delegate { Invalidate(); };
            Controls.Add(field, 0, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawFieldFrame(e.Graphics, ClientRectangle, ContainsFocus ? FocusColor : FrameColor, ContainsFocus);
        }
    }

    private sealed class ThemedButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Enabled || FlatStyle != FlatStyle.Flat) return;
            var interior = Rectangle.Inflate(ClientRectangle, -1, -1);
            using (var brush = new SolidBrush(Parent.BackColor)) e.Graphics.FillRectangle(brush, interior);
            TextRenderer.DrawText(e.Graphics, Text, Font, interior, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.HidePrefix);
        }
    }

    private sealed class ArchiveFilterBox : CheckBox
    {
        public Color FrameColor { get; set; }
        public Color FocusColor { get; set; }
        public Color MarkColor { get; set; }
        public Color MarkInk { get; set; }
        private int BoxSize { get { return Math.Max(16, Font.Height - 2); } }
        private int Inset { get { return Math.Max(6, Font.Height / 3); } }

        public override Size GetPreferredSize(Size proposedSize)
        {
            if (FlatStyle == FlatStyle.System) return base.GetPreferredSize(proposedSize);
            var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine);
            return new Size(text.Width + BoxSize + 3 * Inset, Math.Max(BoxSize, text.Height) + 2 * Inset);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (FlatStyle == FlatStyle.System || FrameColor.IsEmpty)
            {
                base.OnPaint(e);
                return;
            }
            e.Graphics.Clear(BackColor);
            if (Focused) DrawFieldFrame(e.Graphics, ClientRectangle, FocusColor, true);
            var box = new Rectangle(Inset, (Height - BoxSize) / 2, BoxSize, BoxSize);
            if (Checked)
            {
                using (var fill = new SolidBrush(MarkColor)) e.Graphics.FillRectangle(fill, box);
                using (var pen = new Pen(MarkInk, Math.Max(2f, BoxSize / 9f)))
                    e.Graphics.DrawLines(pen, new[] {
                        new Point(box.Left + BoxSize / 5, box.Top + BoxSize / 2),
                        new Point(box.Left + BoxSize * 2 / 5, box.Top + BoxSize * 7 / 10),
                        new Point(box.Left + BoxSize * 4 / 5, box.Top + BoxSize * 3 / 10)
                    });
            }
            DrawFieldFrame(e.Graphics, box, Focused ? FocusColor : FrameColor, false);
            var caption = Rectangle.FromLTRB(box.Right + Inset, 0, Width - Inset, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, caption, ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix));
        }
    }

    private sealed class ThemedComboBox : ComboBox
    {
        public bool UseCustomFrame { get; set; }
        public bool FitWidthToItems { get; set; }
        private int ArrowWidth { get { return Math.Max(SystemInformation.VerticalScrollBarWidth, Font.Height + 6); } }
        private int TextInset { get { return Math.Max(6, Font.Height / 3); } }

        public void FitItems()
        {
            int longest = Items.Cast<object>().Select(item => TextRenderer.MeasureText(GetItemText(item), Font).Width)
                .DefaultIfEmpty(0).Max();
            MinimumSize = new Size(longest + ArrowWidth + 2 * TextInset, 0);
            if (FitWidthToItems) Width = MinimumSize.Width;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg != 0x000F || !UseCustomFrame || ClientSize.Width <= ArrowWidth) return;
            using (var graphics = Graphics.FromHwnd(Handle))
            using (var brush = new SolidBrush(BackColor))
            using (var pen = new Pen(ForeColor, Math.Max(1f, Font.Height / 18f)))
            {
                graphics.FillRectangle(brush, ClientRectangle);
                var textBounds = new Rectangle(TextInset, 0, Math.Max(0, ClientSize.Width - ArrowWidth - TextInset),
                    ClientSize.Height);
                TextRenderer.DrawText(graphics, GetItemText(SelectedItem), Font, textBounds, ForeColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int x = ClientSize.Width - ArrowWidth / 2;
                int y = ClientSize.Height / 2;
                int half = Math.Max(4, Font.Height / 5);
                graphics.DrawLines(pen, new[] { new Point(x - half, y - half / 2),
                    new Point(x, y + half / 2), new Point(x + half, y - half / 2) });
            }
        }
    }

    private static void DrawFieldFrame(Graphics graphics, Rectangle bounds, Color color, bool focused)
    {
        if (color.IsEmpty || bounds.Width < 4 || bounds.Height < 4) return;
        using (var brush = new SolidBrush(color))
        {
            int width = focused ? Math.Max(2, (int)Math.Round(graphics.DpiX / 96f)) : 1;
            graphics.FillRectangle(brush, bounds.Left, bounds.Top, bounds.Width, width);
            graphics.FillRectangle(brush, bounds.Left, bounds.Bottom - width, bounds.Width, width);
            graphics.FillRectangle(brush, bounds.Left, bounds.Top, width, bounds.Height);
            graphics.FillRectangle(brush, bounds.Right - width, bounds.Top, width, bounds.Height);
        }
    }

    private sealed class ScrollableTextPanel : FlowLayoutPanel
    {
        public ScrollableTextPanel()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AutoScroll = true;
            FlowDirection = FlowDirection.TopDown;
            WrapContents = false;
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            int position = -AutoScrollPosition.Y;
            switch (keys)
            {
                case Keys.Up: position -= Font.Height; break;
                case Keys.Down: position += Font.Height; break;
                case Keys.PageUp: position -= ClientSize.Height; break;
                case Keys.PageDown: position += ClientSize.Height; break;
                case Keys.Home: position = 0; break;
                case Keys.End: position = DisplayRectangle.Height; break;
                default: return base.ProcessCmdKey(ref message, keys);
            }
            AutoScrollPosition = new Point(0, Math.Max(0, position));
            return true;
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
        line.Margin = new Padding(3, 5, 3, 5);
        field.BorderStyle = BorderStyle.None;
        field.Dock = DockStyle.Fill;
        line.Controls.Add(new FieldFrame(field, new Padding(10, 6, 10, 6)), 1, 0);
        layout.Controls.Add(line, 0, row);
        return label;
    }

    private static void Configure(Button button, string text, EventHandler handler)
    {
        button.Text = text;
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.Padding = new Padding(8, 4, 8, 4);
        button.Click += handler;
    }

    private static Control SettingField(Label label, ThemedComboBox field)
    {
        var group = new TableLayoutPanel { ColumnCount = 2, RowCount = 1,
            Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 12, 3) };
        group.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute));
        group.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        group.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        label.AutoSize = false;
        label.Dock = DockStyle.Fill;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.Margin = new Padding(0, 0, 8, 0);
        group.Controls.Add(label, 0, 0);
        group.Controls.Add(new FieldFrame(field, new Padding(2)) {
            AutoSize = false, Dock = DockStyle.Fill, Margin = Padding.Empty
        }, 1, 0);
        return group;
    }

    private void FitFooterButtons()
    {
        if (fittingFooter) return;
        fittingFooter = true;
        try
        {
            var height = Math.Max(theme.Height + theme.Parent.Padding.Vertical,
                interfaceLanguage.Height + interfaceLanguage.Parent.Padding.Vertical);
            SizeSettingField(theme, themeLabel, height);
            SizeSettingField(interfaceLanguage, languageLabel, height);
            foreach (var button in new[] { textSizeButton, help })
            {
                int textWidth = TextRenderer.MeasureText(button.Text.Replace("&", ""), button.Font, Size.Empty,
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                int width = textWidth + button.Padding.Horizontal + button.Font.Height;
                button.Size = new Size(width, height);
            }
        }
        finally { fittingFooter = false; }
    }

    private static void SizeSettingField(ThemedComboBox field, Label label, int height)
    {
        var frame = field.Parent;
        var group = (TableLayoutPanel)frame.Parent;
        int labelWidth = label.PreferredWidth + label.Margin.Horizontal;
        group.ColumnStyles[0].Width = labelWidth;
        group.Size = new Size(labelWidth + field.MinimumSize.Width + frame.Padding.Horizontal, height);
    }

    private static void ConfigureComboAppearance(ThemedComboBox combo)
    {
        combo.FlatStyle = FlatStyle.Flat;
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.DrawItem += delegate(object sender, DrawItemEventArgs e) {
            if (e.Index < 0) return;
            bool highlighted = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(highlighted ? SystemColors.Highlight : combo.BackColor))
                e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, combo.Items[e.Index].ToString(), combo.Font,
                Rectangle.Inflate(e.Bounds, -4, 0),
                highlighted ? SystemColors.HighlightText : combo.ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        };
        combo.FontChanged += delegate {
            combo.ItemHeight = combo.Font.Height + Math.Max(8, combo.Font.Height / 2);
            combo.FitItems();
        };
        combo.ItemHeight = combo.Font.Height + Math.Max(8, combo.Font.Height / 2);
        combo.FitItems();
    }

    private void ApplyLanguage()
    {
        translating = true;
        try
        {
            searchLabel.Text = UiText.T("&Поиск");
            query.AccessibleName = searchLabel.Text.Replace("&", "");
            query.AccessibleDescription = UiText.T("Автор, название или жанр");
            query.Invalidate();
            search.Text = UiText.T("&Найти");
            advancedSearch.Text = UiText.T("Рас&ширенный поиск…");
            UpdateReloadCaption();
            localOnly.Text = UiText.T("Только из &имеющихся архивов");
            localOnly.AccessibleDescription = UiText.T("Проверяется наличие ZIP. Наличие файла книги проверяется в карточке.");
            sort.Text = UiText.T("Со&ртировка");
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
            interfaceLanguage.FitItems();
            theme.FitItems();
            string[] headers = { "Автор", "Название", "Дата добавления", "Язык" };
            for (int i = 0; i < headers.Length; i++) results.Columns[i].HeaderText = UiText.T(headers[i]);
            previous.Text = UiText.T("&Назад");
            previous.AccessibleName = UiText.T("Предыдущая страница");
            next.Text = UiText.T("&Далее");
            next.AccessibleName = UiText.T("Следующая страница");
            jump.Text = UiText.T("К &странице…");
            details.Text = UiText.T("&Карточка");
            details.AccessibleDescription = UiText.T("Enter в списке книг");
            toggle.Text = UiText.T("&Отметить / снять");
            toggle.AccessibleDescription = UiText.T("Пробел в списке книг");
            basket.Text = UiText.T("Выбранные &книги");
            about.Text = UiText.T("&О программе");
            help.Text = UiText.T("Спр&авка");
            help.AccessibleDescription = UiText.T("Справка по F1");
            textSizeButton.Text = UiText.T("Раз&мер текста…");
            FitFooterButtons();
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
        query.ReadOnly = busy;
        search.Enabled = !busy && catalog != null;
        advancedSearch.Enabled = !busy && catalog != null;
        results.Enabled = !busy;
        previous.Enabled = !busy && page > 0;
        next.Enabled = !busy && page + 1 < PageCount;
        jump.Enabled = !busy && PageCount > 1;
        sort.Enabled = !busy && matches.Count > 0;
        reload.Enabled = !busy;
        localOnly.Enabled = !busy && catalog != null;
        details.Enabled = toggle.Enabled = !busy && results.CurrentRow != null;
        basket.Enabled = !busy && selected.Count > 0;
        export.Enabled = !busy && (selected.Count > 0 || results.CurrentRow != null);
    }

    private void UpdateReloadCaption()
    {
        reload.Text = UiText.T(catalog == null ? "&Повторить загрузку" : "О&бновить каталог");
        reload.AccessibleDescription = UiText.T("Обновление каталога по F5");
    }

    private async Task LoadCatalog()
    {
        if (busy) return;
        bool refreshing = catalog != null;
        bool loadedSuccessfully = false;
        string text = query.Text;
        bool filter = localOnly.Checked;
        Book[] previousMarks = selected.ToArray();
        loadError = null;
        busy = true;
        UpdateButtons();
        SetStatus(UiText.T("Загружаем каталог библиотеки. Пожалуйста, подождите немного."));
        status.Focus();
        try
        {
            string path = indexPath;
            if (path == null)
            {
                var paths = Directory.GetFiles(directory, "*.inpx");
                if (paths.Length == 0)
                    throw new FileNotFoundException(UiText.T("Положите индекс INPX рядом с программой и повторите загрузку."));
                path = paths[0];
                if (paths.Length > 1)
                {
                    using (var picker = new OpenFileDialog { Title = UiText.T("Выберите индекс библиотеки"), Filter = UiText.T("Индекс INPX") + "|*.inpx", InitialDirectory = directory, FileName = Path.GetFileName(path) })
                    {
                        if (picker.ShowDialog(this) != DialogResult.OK)
                        {
                            SetStatus(UiText.T("Выбор индекса отменён."));
                            return;
                        }
                        path = picker.FileName;
                    }
                }
            }
            var snapshot = await Task.Run(() => {
                var loaded = new Catalog(Path.GetDirectoryName(path));
                loaded.Load(path);
                var archives = loaded.ScanAvailableArchives();
                return new {
                    Catalog = loaded,
                    Archives = archives,
                    Matches = FindBooks(loaded, text, filter, archives),
                    Marks = loaded.RestoreMarks(previousMarks)
                };
            });
            catalog = snapshot.Catalog;
            availableArchives = snapshot.Archives;
            indexPath = path;
            matches = snapshot.Matches;
            selected.Clear();
            selected.UnionWith(snapshot.Marks);
            lostMarks = previousMarks.Length - selected.Count;
            page = Math.Min(page, Math.Max(0, PageCount - 1));
            loadedSuccessfully = true;
        }
        catch (Exception error)
        {
            loadError = error.Message;
            SetStatus(UiText.T("Ошибка чтения индекса."));
            ShowText(UiText.T("Ошибка чтения каталога"), loadError);
        }
        finally
        {
            busy = false;
            reload.Visible = true;
            UpdateReloadCaption();
            UpdateButtons();
        }
        if (!loadedSuccessfully)
        {
            if (refreshing) RefreshStatus();
            reload.Focus();
            return;
        }
        ShowPage();
        if (refreshing && matches.Count > 0) results.Focus();
        else query.Focus();
    }

    private async Task Search(bool focusResults = true)
    {
        if (busy || catalog == null) return;
        string text = query.Text;
        bool filter = localOnly.Checked;
        busy = true;
        UpdateButtons();
        SetStatus(UiText.T("Поиск…"));
        try
        {
            var snapshot = await Task.Run(() => {
                var archives = catalog.ScanAvailableArchives();
                return new { Archives = archives, Matches = FindBooks(catalog, text, filter, archives) };
            });
            availableArchives = snapshot.Archives;
            matches = snapshot.Matches;
            page = 0;
        }
        finally { busy = false; UpdateButtons(); }
        ShowPage();
        if (!focusResults) { localOnly.Focus(); return; }
        if (matches.Count > 0) results.Focus();
        else ShowText(UiText.T("Результаты поиска"), UiText.T("Книги не найдены."));
    }

    private List<Book> FindBooks(Catalog source, string text, bool filter, HashSet<string> archives)
    {
        return OrderBooks(source.FindAdvanced(text, criteria, filter ? archives : null));
    }

    private async Task ChooseSearchCriteria()
    {
        string[] names = { "Автор", "Название", "Серия", "Код жанра", "Код языка" };
        string[] values = { criteria.Author, criteria.Title, criteria.Series, criteria.Genre, criteria.Language };
        int extra = Math.Max(0, (int)Font.SizeInPoints - TextSizes[0]);
        Rectangle screen = Screen.FromControl(this).WorkingArea;
        var size = new Size(Math.Min(screen.Width, 680 + extra * 32), Math.Min(screen.Height, 542 + extra * 25));
        using (var dialog = new Form { Text = UiText.T("Расширенный поиск"), Size = size,
            MinimumSize = new Size(Math.Min(screen.Width, 565 + extra * 31), Math.Min(screen.Height, 385)),
            ShowIcon = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent })
        using (var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 })
        using (var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16) })
        using (var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            RowCount = names.Length + 1 })
        using (var note = new Label { AutoSize = true,
            Text = UiText.T("Поля уточняют основной запрос. Коды языка, например, ru и en."),
            Margin = new Padding(0, 0, 0, 14) })
        using (var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(8, 8, 16, 12) })
        using (var apply = new Button { DialogResult = DialogResult.OK, TabIndex = 0 })
        using (var clear = new Button { TabIndex = 1 })
        using (var cancel = new Button { DialogResult = DialogResult.Cancel, TabIndex = 2 })
        {
            var inputs = new TextBox[names.Length];
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields.Controls.Add(note, 0, 0);
            fields.SetColumnSpan(note, 2);
            for (int i = 0; i < names.Length; i++)
            {
                string caption = UiText.T(names[i]);
                var field = new TextBox { AccessibleName = caption, Text = values[i],
                    BorderStyle = BorderStyle.None, Dock = DockStyle.Fill };
                var frame = new FieldFrame(field, new Padding(10, 6, 10, 6));
                fields.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left,
                    Margin = new Padding(0, 3, 12, 3) }, 0, i + 1);
                fields.Controls.Add(frame, 1, i + 1);
                inputs[i] = field;
            }
            Configure(apply, UiText.T("&Применить"), delegate { });
            Configure(clear, UiText.T("&Сбросить поля"), delegate {
                foreach (var field in inputs) field.Clear();
                inputs[0].Focus();
            });
            Configure(cancel, UiText.T("&Отменить"), delegate { });
            buttons.Controls.AddRange(new Control[] { cancel, clear, apply });
            scroll.Controls.Add(fields);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(scroll, 0, 0);
            layout.Controls.Add(buttons, 0, 1);
            dialog.Controls.Add(layout);
            dialog.ActiveControl = inputs[0];
            dialog.AcceptButton = apply;
            dialog.CancelButton = cancel;
            Action fitNote = () => note.MaximumSize = new Size(Math.Max(120,
                scroll.ClientSize.Width - scroll.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth), 0);
            scroll.SizeChanged += delegate { fitNote(); };
            StyleDialog(dialog);
            fitNote();
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            criteria = new SearchCriteria(inputs[0].Text, inputs[1].Text, inputs[2].Text, inputs[3].Text, inputs[4].Text);
        }
        await Search();
    }

    private string BookTitle(Book book)
    {
        return book.Title + (availableArchives.Contains(book.Archive) ? "" : UiText.T(". Архив отсутствует"));
    }

    private int PageCount
    {
        get { return matches.Count == 0 ? 0 : (matches.Count - 1) / PageSize + 1; }
    }

    private void GoToPage(int target)
    {
        if (busy || target < 0 || target >= PageCount) return;
        page = target;
        ShowPage();
        results.Focus();
    }

    private void ChoosePage()
    {
        int count = PageCount;
        int target = page;
        string prompt = string.Format(UiText.T("Номер страницы от 1 до {0}"), count);
        using (var dialog = new Form { Text = UiText.T("Переход к странице"), AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, FormBorderStyle = FormBorderStyle.FixedDialog,
            ShowIcon = false, ShowInTaskbar = false, MinimizeBox = false, MaximizeBox = false,
            StartPosition = FormStartPosition.CenterParent })
        using (var layout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
            ColumnCount = 1, RowCount = 4, Padding = new Padding(16) })
        using (var number = new TextBox { AccessibleName = prompt, Text = (page + 1).ToString(),
            Anchor = AnchorStyles.Left | AnchorStyles.Right })
        using (var shortcuts = new FlowLayoutPanel { AutoSize = true, WrapContents = false })
        using (var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false })
        using (var first = new Button())
        using (var last = new Button())
        using (var open = new Button())
        using (var cancel = new Button { DialogResult = DialogResult.Cancel })
        {
            Configure(first, UiText.T("На &первую"), delegate { target = 0; dialog.DialogResult = DialogResult.OK; });
            Configure(last, UiText.T("На п&оследнюю"), delegate { target = count - 1; dialog.DialogResult = DialogResult.OK; });
            Configure(open, UiText.T("&Перейти"), delegate {
                int value;
                if (!int.TryParse(number.Text, out value) || value < 1 || value > count)
                {
                    ShowText(UiText.T("Неверный номер страницы"), prompt, dialog);
                    number.Focus();
                    number.SelectAll();
                    return;
                }
                target = value - 1;
                dialog.DialogResult = DialogResult.OK;
            });
            Configure(cancel, UiText.T("&Отменить"), delegate { });
            shortcuts.Controls.AddRange(new Control[] { first, last });
            actions.Controls.AddRange(new Control[] { open, cancel });
            layout.Controls.Add(new Label { Text = prompt, AutoSize = true }, 0, 0);
            layout.Controls.Add(number, 0, 1);
            layout.Controls.Add(shortcuts, 0, 2);
            layout.Controls.Add(actions, 0, 3);
            dialog.Controls.Add(layout);
            dialog.ActiveControl = number;
            dialog.AcceptButton = open;
            dialog.CancelButton = cancel;
            StyleDialog(dialog);
            dialog.Shown += delegate { number.SelectAll(); };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
        }
        GoToPage(target);
    }

    private async Task ChooseSort()
    {
        int column;
        bool reverse;
        using (var dialog = new Form { Text = UiText.T("Сортировка книг"), AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(420, 300),
            ShowIcon = false, MinimizeBox = false, MaximizeBox = false, StartPosition = FormStartPosition.CenterParent })
        using (var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(16) })
        using (var field = new ThemedComboBox { Width = 365, Margin = new Padding(3, 3, 3, 12), DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = UiText.T("Поле сортировки") })
        using (var direction = new ThemedComboBox { Width = 365, Margin = new Padding(3, 3, 3, 12), DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = UiText.T("Порядок сортировки") })
        using (var apply = new Button { DialogResult = DialogResult.OK })
        using (var cancel = new Button { DialogResult = DialogResult.Cancel })
        using (var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false })
        {
            foreach (DataGridViewColumn header in results.Columns) field.Items.Add(header.HeaderText);
            field.SelectedIndex = Math.Max(0, sortColumn);
            direction.Items.AddRange(new object[] { UiText.T("По возрастанию"), UiText.T("По убыванию") });
            direction.SelectedIndex = descending ? 1 : 0;
            ConfigureComboAppearance(field);
            ConfigureComboAppearance(direction);
            Configure(apply, UiText.T("&Применить"), delegate { });
            Configure(cancel, UiText.T("&Отменить"), delegate { });
            buttons.Controls.AddRange(new Control[] { apply, cancel });
            layout.Controls.AddRange(new Control[] {
                new Label { AutoSize = true, Text = field.AccessibleName }, new FieldFrame(field, new Padding(2)),
                new Label { AutoSize = true, Text = direction.AccessibleName }, new FieldFrame(direction, new Padding(2)), buttons });
            dialog.Controls.Add(layout);
            dialog.AcceptButton = apply;
            dialog.CancelButton = cancel;
            dialog.ActiveControl = field;
            StyleDialog(dialog);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            column = field.SelectedIndex;
            reverse = direction.SelectedIndex == 1;
        }
        await SortResults(column, reverse);
    }

    private async Task SortResults(int column, bool reverse)
    {
        if (busy || column < 0) return;
        descending = reverse;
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
        SetStatus(status.Text + " " + UiText.T("Сортировка") + " — " + results.Columns[column].HeaderText +
            ", " + UiText.T(descending ? "По убыванию" : "По возрастанию") + ".");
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
        if (matches.Count > 0) summary += UiText.T(" Страница ") + (page + 1) + UiText.T(" из ") + PageCount + ".";
        if (criteria.HasFilters) summary += " " + UiText.T("Включены условия расширенного поиска.");
        if (loadError != null && catalog != null) summary += " " + UiText.T("Обновление не удалось. Показан прежний каталог.");
        if (lostMarks > 0) summary += " " + string.Format(UiText.T("Не восстановлено отметок после обновления: {0}."), lostMarks);
        if (catalog != null && (catalog.MissingArchives > 0 || catalog.ArchiveErrors.Count > 0 || catalog.InvalidRecords > 0))
            summary += " " + UiText.T("Сведения о загрузке доступны по F6.");
        SetStatus(summary);
        results.AccessibleName = UiText.T("Результаты поиска. ") + summary;
    }

    private async Task ShowLibraryStatus()
    {
        string report = status.Text;
        if (loadError != null) report += "\r\n\r\n" + loadError;
        if (catalog != null)
        {
            report += "\r\n\r\n" + string.Format(UiText.T("Найдено ZIP из индекса: {0} из {1}."), availableArchives.Count, catalog.ExpectedArchives) +
                "\r\n" + UiText.T("Некорректных записей пропущено: ") + catalog.InvalidRecords +
                "\r\n" + UiText.T("При проверке удалённых записей не найдено архивов: ") + catalog.MissingArchives +
                "\r\n" + UiText.T("Ошибок чтения при проверке удалённых записей: ") + catalog.ArchiveErrors.Count;
            foreach (string error in catalog.ArchiveErrors) report += "\r\n" + error;
        }
        string check = catalog != null && !busy ? UiText.T("&Проверить архивы") : null;
        if (ShowText(UiText.T("Состояние библиотеки"), report, size: new Size(790, 560), action: check) != DialogResult.Retry) return;

        var focused = ActiveControl;
        ArchiveInspection inspection;
        busy = true;
        UpdateButtons();
        SetStatus(UiText.T("Сверяем записи каталога со списками файлов ZIP…"));
        status.Focus();
        try { inspection = await Task.Run(() => catalog.InspectArchives()); }
        catch (Exception error)
        {
            if (!IsDisposed) ShowText(UiText.T("Не удалось проверить архивы"), error.Message);
            return;
        }
        finally
        {
            busy = false;
            if (!IsDisposed) { UpdateButtons(); RefreshStatus(); }
        }
        if (IsDisposed || Disposing) return;
        var details = new System.Text.StringBuilder(UiText.T("Записи каталога сверены со списками файлов ZIP. Содержимое книг не проверялось."));
        details.Append("\r\n").AppendFormat(UiText.T("Сверено записей: {0} из {1}. Без файла: {2}."),
            inspection.CheckedRecords, catalog.Books.Count, inspection.MissingBookRecords);
        AppendArchiveList(details, UiText.T("Ошибка чтения"), inspection.Errors);
        AppendArchiveList(details, UiText.T("Читаемые архивы с недостающими файлами"), inspection.ArchivesWithMissingBooks);
        int examplesStart = details.Length;
        AppendArchiveList(details, UiText.T("Архив отсутствует"), inspection.Missing);
        AppendArchiveList(details, UiText.T("Список файлов читается"), inspection.Readable);
        string summary = details.ToString();
        if (inspection.MissingBooks.Count > 0)
        {
            var examples = inspection.MissingBooks.Take(8).Select(ArchiveInspection.DescribeMissingBook).ToList();
            var section = new System.Text.StringBuilder();
            AppendArchiveList(section, UiText.T("Примеры недостающих файлов"), examples);
            if (inspection.MissingBooks.Count > examples.Count)
                section.Append("\r\n").Append(UiText.T("Полный список можно сохранить в TXT."));
            details.Insert(examplesStart, section.ToString());
        }
        ShowText(UiText.T("Проверка архивов"), details.ToString(), size: new Size(790, 620),
            action: UiText.T("&Сохранить отчёт…"), runAction: owner => SaveArchiveReport(owner, inspection, summary));
        if (focused != null && focused.CanFocus) focused.Focus();
    }

    private static void AppendArchiveList(System.Text.StringBuilder report, string heading, List<string> archives)
    {
        report.Append("\r\n\r\n").Append(heading).Append(" (").Append(archives.Count).Append(")");
        foreach (string archive in archives) report.Append("\r\n").Append(archive);
    }

    private async Task SaveArchiveReport(Form owner, ArchiveInspection inspection, string summary)
    {
        string path;
        using (var picker = new SaveFileDialog { Title = UiText.T("Сохранение отчёта о проверке архивов"),
            Filter = UiText.T("Текстовый отчёт") + " (*.txt)|*.txt", DefaultExt = "txt", AddExtension = true,
            CheckPathExists = true, OverwritePrompt = false, FileName = "BookUnbox-archive-report.txt",
            InitialDirectory = directory })
        {
            if (picker.ShowDialog(owner) != DialogResult.OK) return;
            path = picker.FileName;
        }

        if (File.Exists(path))
        {
            ShowText(UiText.T("Отчёт не сохранён"), UiText.T("Файл уже существует. Выберите другое имя."), owner);
            return;
        }
        try
        {
            await Task.Run(() => inspection.SaveReport(path, summary));
            if (!owner.IsDisposed) ShowText(UiText.T("Отчёт сохранён"), path, owner);
        }
        catch (Exception error)
        {
            if (!owner.IsDisposed) ShowText(UiText.T("Отчёт не сохранён"), error.Message, owner);
        }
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

    private void ShowHelp()
    {
        string[] lines = {
            UiText.T("Клавиши"),
            UiText.T("Tab и Shift+Tab — перейти к следующему или предыдущему элементу."),
            UiText.T("Стрелки вверх и вниз — перейти к другой книге в списке."),
            UiText.T("Enter — открыть карточку. В поле поиска — искать."),
            UiText.T("Пробел — поставить или снять отметку в списке."),
            UiText.T("Ctrl+S — экспортировать отмеченные книги или текущую книгу."),
            UiText.T("F5 — обновить каталог. F6 — открыть сведения о загрузке."),
            UiText.T("Escape — закрыть диалог."),
            "",
            UiText.T("Работа с каталогом"),
            UiText.T("Поиск охватывает название, автора, серию и код жанра."),
            UiText.T("Расширенный поиск уточняет запрос по отдельным полям."),
            UiText.T("Кнопки «К странице…» и «Сортировка» доступны под списком."),
            UiText.T("Фильтр показывает записи из имеющихся ZIP. Карточка проверяет файл книги."),
            UiText.T("Копии книг сохраняются в папку Books рядом с BookUnbox.exe."),
            UiText.T("Размер текста можно изменить в нижней панели."),
            UiText.T("После добавления архивов нажмите F5, чтобы обновить каталог.")
        };
        ShowText(UiText.T("Справка BookUnbox"), string.Join("\r\n", lines), size: new Size(790, 620));
    }

    private void ChooseTextSize()
    {
        int original = Array.IndexOf(TextSizes, (int)Font.SizeInPoints);
        int chosen;
        string title = UiText.T("Размер текста");
        using (var dialog = new Form { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(390, 0), FormBorderStyle = FormBorderStyle.FixedDialog, ShowIcon = false,
            MinimizeBox = false, MaximizeBox = false, StartPosition = FormStartPosition.CenterParent })
        using (var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(18) })
        using (var sizes = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, AccessibleName = title })
        using (var preview = new Label { AutoSize = true, Text = UiText.T("Пример: название книги"),
            Margin = new Padding(3, 14, 3, 14) })
        using (var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false })
        using (var apply = new Button { DialogResult = DialogResult.OK })
        using (var cancel = new Button { DialogResult = DialogResult.Cancel })
        {
            foreach (int size in TextSizes)
                sizes.Items.Add(size + (size == TextSizes[0] ? UiText.T(" пт (обычный)") : UiText.T(" пт")));
            sizes.SelectedIndex = Math.Max(0, original);
            ConfigureComboAppearance(sizes);
            Configure(apply, UiText.T("&Применить"), delegate { });
            Configure(cancel, UiText.T("&Отменить"), delegate { });
            buttons.Controls.AddRange(new Control[] { apply, cancel });
            layout.Controls.AddRange(new Control[] { new Label { AutoSize = true, Text = title },
                new FieldFrame(sizes, new Padding(2)), preview, buttons });
            dialog.Controls.Add(layout);
            dialog.AcceptButton = apply;
            dialog.CancelButton = cancel;
            dialog.ActiveControl = sizes;
            StyleDialog(dialog);
            Font sample = null;
            Action updateSample = () => {
                var previous = sample;
                sample = new Font(Font.FontFamily, TextSizes[sizes.SelectedIndex]);
                preview.Font = sample;
                if (previous != null) previous.Dispose();
            };
            sizes.SelectedIndexChanged += delegate { updateSample(); };
            updateSample();
            try
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                chosen = sizes.SelectedIndex;
            }
            finally
            {
                preview.Font = Font;
                sample.Dispose();
            }
        }
        if (chosen == original) return;
        SetTextSize(TextSizes[chosen]);
        FitFooterButtons();
        FitMinimumWindow();
        textSizeButton.Focus();
        try { File.WriteAllText(fontPreferences, TextSizes[chosen].ToString()); }
        catch (IOException error) { ShowText(UiText.T("Размер текста применён на этот запуск"), error.Message); }
        catch (UnauthorizedAccessException error) { ShowText(UiText.T("Размер текста применён на этот запуск"), error.Message); }
    }

    private void ShowAbout()
    {
        using (var dialog = new Form { Text = UiText.T("О программе"), AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(460, 0),
            FormBorderStyle = FormBorderStyle.FixedDialog, ShowIcon = false, ShowInTaskbar = false,
            MinimizeBox = false, MaximizeBox = false, StartPosition = FormStartPosition.CenterParent })
        using (var layout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
            Padding = new Padding(24, 22, 24, 18), ColumnCount = 1, RowCount = 4 })
        using (var version = new Label { Text = "BookUnbox " + Application.ProductVersion, AutoSize = true,
            Anchor = AnchorStyles.None, Margin = new Padding(0, 0, 0, 18) })
        using (var github = new Button { Anchor = AnchorStyles.None, TabIndex = 0 })
        using (var copyright = new Label { Text = CopyrightText, AutoSize = true,
            Anchor = AnchorStyles.None, Margin = new Padding(0, 8, 0, 18) })
        using (var close = new Button { Anchor = AnchorStyles.None, TabIndex = 1 })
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
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int row = 0; row < layout.RowCount; row++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(version, 0, 0);
            layout.Controls.Add(github, 0, 1);
            layout.Controls.Add(copyright, 0, 2);
            layout.Controls.Add(close, 0, 3);
            dialog.Controls.Add(layout);
            dialog.CancelButton = close;
            dialog.ActiveControl = github;
            StyleDialog(dialog);
            using (var heading = new Font(Font.FontFamily, Math.Max(20, Font.SizeInPoints + 4), FontStyle.Bold))
            {
                version.Font = heading;
                dialog.ShowDialog(this);
            }
        }
    }
    private async void ShowBook()
    {
        var book = Current();
        if (busy || book == null) return;
        string information;
        busy = true;
        SetStatus(UiText.T("Проверяем файл книги…"));
        UpdateButtons();
        try { information = book.Details(await Task.Run(() => catalog.CheckBook(book))); }
        finally { busy = false; RefreshStatus(); UpdateButtons(); }
        if (IsDisposed || Disposing) return;
        using (var dialog = new Form { Text = UiText.T("Карточка книги"), Size = new Size(790, 620), ShowIcon = false,
            MinimumSize = new Size(420, 300), StartPosition = FormStartPosition.CenterParent })
        using (var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18),
            ColumnCount = 1, RowCount = 3 })
        using (var title = new Label { AutoSize = true, Text = book.Title })
        using (var body = new ScrollableTextPanel { Dock = DockStyle.Fill,
            AccessibleName = UiText.T("Сведения о книге"), Padding = new Padding(4) })
        using (var close = new Button { DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Right })
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.Controls.Add(title);
            title.UseMnemonic = false;
            foreach (string line in information.Split(new[] { "\r\n" }, StringSplitOptions.None))
                body.Controls.Add(new Label { AutoSize = true, Text = line, UseMnemonic = false, Margin = new Padding(3, 5, 3, 5) });
            body.SizeChanged += delegate {
                foreach (Control label in body.Controls)
                    label.MaximumSize = new Size(Math.Max(80, body.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 18), 0);
            };
            body.AccessibleDescription = book.Title + ". " + information.Replace("\r\n", ". ");
            Configure(close, UiText.T("&Закрыть"), delegate { dialog.Close(); });
            layout.Controls.Add(body, 0, 1);

            layout.Controls.Add(close, 0, 2);
            dialog.Controls.Add(layout);
            dialog.CancelButton = close;
            dialog.AcceptButton = close;
            dialog.ActiveControl = body;
            StyleDialog(dialog);
            using (var heading = new Font(Font.FontFamily, Font.SizeInPoints + 4, FontStyle.Bold))
            {
                title.Font = heading;
                dialog.ShowDialog(this);
            }
        }
        results.Focus();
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

    private DialogResult ShowText(string title, string text, Form owner = null, Size? size = null,
        string folder = null, string action = null, Func<Form, Task> runAction = null)
    {
        using (var dialog = new Form { Text = title, Size = size ?? new Size(700, 430), ShowIcon = false,
            MinimizeBox = false, StartPosition = FormStartPosition.CenterParent })
        using (var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 })
        using (var scroll = new ScrollableTextPanel { Dock = DockStyle.Fill,
            AccessibleName = title, AccessibleDescription = text, Padding = new Padding(14), Margin = Padding.Empty })
        using (var content = new Label { AutoSize = true, Text = text, UseMnemonic = false, Margin = Padding.Empty })
        using (var buttons = new FlowLayoutPanel { Anchor = AnchorStyles.Right, AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(8, 6, 14, 10) })
        using (var close = new Button { DialogResult = DialogResult.Cancel, TabIndex = 1 })
        using (var open = new Button { TabIndex = 0 })
        {
            Configure(close, UiText.T("&Закрыть"), delegate { dialog.Close(); });
            buttons.Controls.Add(close);
            if (folder != null && Directory.Exists(folder))
            {
                Configure(open, UiText.T("&Открыть папку Books"), delegate {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                            FileName = folder, UseShellExecute = true
                        });
                    }
                    catch (Exception error) { ShowText(UiText.T("Не удалось открыть папку"), error.Message, dialog); }
                });
                buttons.Controls.Add(open);
            }
            else if (action != null)
            {
                Configure(open, action, async delegate {
                    if (runAction == null)
                    {
                        dialog.DialogResult = DialogResult.Retry;
                        return;
                    }
                    open.Enabled = false;
                    try { await runAction(dialog); }
                    finally
                    {
                        if (!open.IsDisposed)
                        {
                            open.Enabled = true;
                            open.Focus();
                        }
                    }
                });
                buttons.Controls.Add(open);
            }
            scroll.Controls.Add(content);
            Action fitText = () => {
                int width = Math.Max(80, scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - scroll.Padding.Horizontal);
                content.MaximumSize = new Size(width, 0);
                int textHeight = content.GetPreferredSize(new Size(width, 0)).Height;
                scroll.AutoScrollMinSize = new Size(0, textHeight + scroll.Padding.Vertical);
            };
            scroll.SizeChanged += delegate { fitText(); };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(scroll, 0, 0);
            layout.Controls.Add(buttons, 0, 1);
            dialog.Controls.Add(layout);
            dialog.CancelButton = close;
            dialog.AcceptButton = close;
            dialog.ActiveControl = scroll;
            StyleDialog(dialog);
            fitText();
            return dialog.ShowDialog(owner ?? this);
        }
    }

    private void Export()
    {
        if (busy || exporting) return;
        var books = selected.Count > 0 ? selected.ToArray() : new[] { Current() };
        if (books[0] == null) return;
        exporting = true;
        try { ExportBooks(books); }
        finally { exporting = false; }
    }

    private void ExportBooks(Book[] books)
    {
        string destination = Path.Combine(directory, "Books");
        using (var cancel = new System.Threading.CancellationTokenSource())
        using (var dialog = new Form { Text = UiText.T("Экспорт книг"), Size = new Size(540, 245),
            MinimumSize = new Size(420, 210), MinimizeBox = false, ShowIcon = false,
            StartPosition = FormStartPosition.CenterParent })
        using (var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
            Padding = new Padding(16) })
        using (var counter = new StatusLabel { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 3, 12) })
        using (var meter = new ExportMeter { Anchor = AnchorStyles.Left | AnchorStyles.Right, Height = 16,
            AccessibleName = UiText.T("Ход экспорта"), Maximum = books.Length })
        using (var stop = new Button { Anchor = AnchorStyles.Right })
        using (var timer = new Timer { Interval = 250 })
        {
            var written = new List<Book>();
            string report = null;
            bool finished = false;
            var progress = new ExportProgress();
            var announcements = System.Diagnostics.Stopwatch.StartNew();
            int announcedCount = 0;
            Action<string, bool> setCounter = (message, announce) => {
                counter.Text = message;
                if (announce)
                {
                    counter.AccessibleName = message;
                    if (counter.IsHandleCreated) NotifyWinEvent(0x800C, counter.Handle, -4, 0);
                }
            };
            Action requestCancel = () => {
                if (cancel.IsCancellationRequested) return;
                cancel.Cancel();
                setCounter(UiText.T("Отмена…"), true);
                stop.Enabled = false;
                counter.Focus();
            };
            Configure(stop, UiText.T("&Отменить"), delegate { requestCancel(); });
            dialog.CancelButton = stop;
            dialog.FormClosing += delegate(object sender, FormClosingEventArgs args) {
                if (!finished) { args.Cancel = true; requestCancel(); }
            };
            timer.Tick += delegate {
                if (cancel.IsCancellationRequested) return;
                int count = Math.Min(progress.Count, books.Length);
                if (count != meter.Value)
                {
                    meter.Value = count;
                    meter.Invalidate();
                }
                bool announce = count != announcedCount && announcements.ElapsedMilliseconds >= 2000;
                setCounter(UiText.T("Обработано ") + count + UiText.T(" из ") + books.Length, announce);
                if (announce) { announcedCount = count; announcements.Restart(); }
            };
            counter.AccessibleRole = AccessibleRole.StatusBar;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(counter, 0, 0);
            layout.Controls.Add(meter, 0, 1);
            layout.Controls.Add(stop, 0, 3);
            dialog.Controls.Add(layout);
            dialog.ActiveControl = counter;
            setCounter(UiText.T("Подготовка экспорта"), true);
            dialog.Shown += async delegate {
                counter.Focus();
                timer.Start();
                try
                {
                    report = await Task.Run(() => catalog.ExportBatch(books, destination, cancel.Token, progress, written));
                }
                catch (Exception error) { report = UiText.T("Ошибка экспорта: ") + error.Message; }
                finally { timer.Stop(); finished = true; dialog.Close(); }
            };
            StyleDialog(dialog);
            dialog.ShowDialog(this);
            selected.ExceptWith(written);
            foreach (DataGridViewRow row in results.Rows) StyleMarkedRow(row);
            RefreshStatus();
            UpdateButtons();
            ShowText(UiText.T("Результат экспорта"), UiText.T("Папка: ") + destination + "\r\n\r\n" + report,
                folder: destination);
        }
    }
}
