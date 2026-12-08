// Copyright © 2026 xqoobfort-dev. Licensed under GNU GPLv3.
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LeanBrowser;

internal sealed class BrowserForm : Form
{
    private static Color ChromeBackground = Color.FromArgb(32, 33, 36); // #202124
    private static Color ChromeSurface = Color.FromArgb(41, 42, 45);    // #292A2D
    private static Color ChromeSelectedTab = Color.FromArgb(60, 60, 60);
    private static Color ChromeHover = Color.FromArgb(60, 64, 67);
    private static Color ChromeForeground = Color.FromArgb(232, 234, 237); // #E8EAED
    private static Color ChromeMuted = Color.FromArgb(95, 99, 104);       // #5F6368

    private static readonly string[] BlockedHosts =
    [
        "doubleclick.net", "googlesyndication.com", "googleadservices.com",
        "googletagmanager.com", "googletagservices.com", "adservice.google.com",
        "adnxs.com", "adsrvr.org", "taboola.com", "outbrain.com",
        "scorecardresearch.com", "pixel.facebook.com", "connect.facebook.net"
    ];

    private const string TurboScriptTemplate = """
        (() => {
          const id = "leanbrowser-turbo-style";
          const css = "html.leanbrowser-turbo *,html.leanbrowser-turbo *::before,html.leanbrowser-turbo *::after{animation:none!important;transition:none!important;scroll-behavior:auto!important}";
          const addStyle = () => {
            if (!document.documentElement || document.getElementById(id)) return;
            const style = document.createElement("style");
            style.id = id;
            style.textContent = css;
            document.documentElement.appendChild(style);
          };
          if (!addStyle()) {
            const observer = new MutationObserver(() => {
              if (addStyle()) observer.disconnect();
            });
            observer.observe(document, { childList: true, subtree: true });
          }
        })();
        """;

    private const string NewTabHtmlTemplate = """
        <!doctype html>
        <html lang="__LANGUAGE__">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>__NEW_TAB_TITLE__</title>
          <style>
            * { box-sizing: border-box; }
            html, body { width: 100%; height: 100%; margin: 0; }
            body { background: __PAGE_BG__; color: __TEXT__; font: 16px "Segoe UI", sans-serif; }
            .links { position: absolute; top: 26px; right: 34px; color: __MUTED__; font-size: 14px; }
            main { position: absolute; left: 50%; top: 43%; width: min(720px, calc(100% - 40px)); transform: translate(-50%, -50%); text-align: center; }
            .logo { margin: 0 0 32px; font-size: clamp(42px, 7vw, 72px); font-weight: 500; letter-spacing: -3px; color: __TEXT__; }
            form { display: flex; align-items: center; height: 56px; padding: 0 18px; border-radius: 32px; background: __SURFACE__; box-shadow: 0 1px 6px #00000030; }
            input { flex: 1; min-width: 0; height: 100%; border: 0; outline: 0; background: transparent; color: __TEXT__; font: 16px "Segoe UI", sans-serif; }
            input::placeholder { color: __MUTED__; }
            button { border: 0; border-radius: 22px; padding: 10px 18px; background: __HOVER__; color: __TEXT__; font: 14px "Segoe UI", sans-serif; cursor: pointer; }
            .shortcuts { display: grid; grid-template-columns: repeat(auto-fit, minmax(92px, 1fr)); gap: 8px; margin: 20px auto 0; max-width: 650px; }
            .bookmark { position: relative; min-width: 0; border-radius: 12px; }
            .shortcut { display: flex; min-width: 0; flex-direction: column; align-items: center; gap: 8px; padding: 10px 4px; border-radius: 12px; color: __TEXT__; text-decoration: none; font-size: 13px; }
            .shortcut:hover, button:hover { background: __HOVER__; }
            .bookmark-actions { position: absolute; top: 3px; right: 3px; display: flex; gap: 2px; opacity: 0; pointer-events: none; transition: opacity .12s ease; }
            .bookmark:hover .bookmark-actions, .bookmark:focus-within .bookmark-actions { opacity: 1; pointer-events: auto; }
            .bookmark-action { display: grid; width: 23px; height: 23px; padding: 0; place-items: center; border: 0; border-radius: 50%; background: __HOVER__; color: __TEXT__; cursor: pointer; font: 14px "Segoe UI", sans-serif; }
            .icon { display: grid; width: 44px; height: 44px; place-items: center; border-radius: 50%; color: white; font-weight: 600; }
            .label { width: 100%; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
            .add-bookmark { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 8px; border: 0; background: transparent; color: __TEXT__; cursor: pointer; }
            .add-bookmark .icon { background: __HOVER__; font-size: 22px; font-weight: 400; }
          </style>
        </head>
        <body>
          <div class="links">__FAST_SEARCH__ __ENGINE__</div>
          <main>
            <div class="logo">__ENGINE__</div>
            <form action="__SEARCH_URL__" method="get">
              <input name="__QUERY_KEY__" type="search" placeholder="__SEARCH_PLACEHOLDER__" autofocus>
              <button type="submit">__SEARCH_BUTTON__</button>
            </form>
            <div class="shortcuts">__FAVORITES__
              <button class="add-bookmark" id="add-bookmark" type="button"><span class="icon">+</span><span class="label">__ADD_BOOKMARK__</span></button>
            </div>
          </main>
          <script>
            document.getElementById('add-bookmark').addEventListener('click', () => window.chrome.webview.postMessage('add-bookmark'));
            document.querySelectorAll('[data-bookmark-action]').forEach(button => button.addEventListener('click', event => {
              event.preventDefault(); event.stopPropagation();
              window.chrome.webview.postMessage(button.dataset.bookmarkAction + '|' + button.dataset.bookmarkIndex);
            }));
          </script>
        </body>
        </html>
        """;

    private readonly string _settingsPath;
    private readonly BrowserSettings _settings;

    private readonly TableLayoutPanel _root = new()
    {
        Dock = DockStyle.Fill,
        ColumnCount = 1,
        RowCount = 3,
        BackColor = ChromeBackground,
        Margin = Padding.Empty,
        Padding = Padding.Empty
    };
    private readonly FlowLayoutPanel _tabStrip = new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = false,
        WrapContents = false,
        FlowDirection = FlowDirection.LeftToRight,
        BackColor = ChromeBackground,
        Padding = new Padding(8, 1, 8, 1),
        Margin = Padding.Empty
    };
    private readonly TableLayoutPanel _toolbar = new()
    {
        Dock = DockStyle.Fill,
        ColumnCount = 7,
        RowCount = 1,
        BackColor = ChromeBackground,
        Padding = new Padding(4, 4, 6, 4),
        Margin = Padding.Empty
    };
    private readonly Panel _contentHost = new() { Dock = DockStyle.Fill, BackColor = ChromeBackground, Margin = Padding.Empty };
    private readonly RoundedAddressPanel _addressFrame = new() { Dock = DockStyle.Fill, Margin = new Padding(6, 2, 8, 2) };
    private readonly TextBox _address = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        Margin = Padding.Empty,
        BackColor = ChromeBackground,
        ForeColor = Color.White,
        Font = new Font("Segoe UI", 10f),
        ShortcutsEnabled = true,
        PlaceholderText = "Enter a website address or search"
    };
    private readonly ChromeButton _back = MakeButton("←");
    private readonly ChromeButton _forward = MakeButton("→");
    private readonly ChromeButton _reload = MakeButton("↻");
    private readonly ChromeButton _home = MakeButton("⌂");
    private readonly ChromeButton _newTab = MakeButton("+");
    private readonly ChromeButton _settingsButton = MakeButton("⚙");
    private readonly ChromeButton _turbo = MakeButton("Turbo: off");
    private readonly System.Windows.Forms.Timer _sleepTimer = new() { Interval = 15_000 };
    private readonly List<TabState> _tabStates = [];
    private readonly string _profilePath;
    private Task<CoreWebView2Environment>? _environmentTask;
    private TabState? _activeState;
    private bool _closing;

    public BrowserForm()
    {
        _settingsPath = Path.Combine(AppContext.BaseDirectory, "LeanBrowser.settings.json");
        _settings = LoadSettings(_settingsPath);
        ApplyPalette(_settings.Theme);
        _address.PlaceholderText = T("addressPlaceholder");
        var iconPath = Path.Combine(AppContext.BaseDirectory, "app.ico");
        if (File.Exists(iconPath))
        {
            try { Icon = new Icon(iconPath); }
            catch (Exception) { /* Keep the default window icon if the optional file is invalid. */ }
        }
        Text = "LeanBrowser";
        Width = 1100;
        Height = 720;
        MinimumSize = new Size(640, 420);
        BackColor = ChromeBackground;
        ForeColor = ChromeForeground;
        KeyPreview = true;

        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _root.Controls.Add(_tabStrip, 0, 0);
        _root.Controls.Add(_toolbar, 0, 1);
        _root.Controls.Add(_contentHost, 0, 2);
        Controls.Add(_root);

        _toolbar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        _toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        _toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        _toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        _toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
        _toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        _addressFrame.Controls.Add(_address);
        _address.Enter += (_, _) => _addressFrame.Invalidate();
        _address.Leave += (_, _) => _addressFrame.Invalidate();
        _toolbar.Controls.Add(_back, 0, 0);
        _toolbar.Controls.Add(_forward, 1, 0);
        _toolbar.Controls.Add(_reload, 2, 0);
        _toolbar.Controls.Add(_home, 3, 0);
        _toolbar.Controls.Add(_addressFrame, 4, 0);
        _toolbar.Controls.Add(_settingsButton, 5, 0);
        _toolbar.Controls.Add(_turbo, 6, 0);

        foreach (var button in new[] { _back, _forward, _reload, _home, _newTab, _settingsButton, _turbo })
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = ChromeHover;
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(80, 83, 87);
            button.ForeColor = ChromeForeground;
            button.BackColor = ChromeBackground;
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(1);
            button.UseVisualStyleBackColor = false;
        }
        foreach (var button in new[] { _back, _forward, _reload, _home, _settingsButton, _turbo })
            button.Margin = Padding.Empty;
        _turbo.Font = new Font("Segoe UI", 8.5f);
        foreach (var iconButton in new[] { _back, _forward, _reload, _home })
        {
            iconButton.Font = new Font("Segoe UI Symbol", 13f);
            iconButton.TextAlign = ContentAlignment.MiddleCenter;
            iconButton.Padding = Padding.Empty;
            iconButton.ForeColor = ChromeForeground;
        }
        _settingsButton.Font = new Font("Segoe UI Symbol", 13f);
        _settingsButton.TextAlign = ContentAlignment.MiddleCenter;
        _newTab.Font = new Font("Segoe UI", 14f);
        _newTab.Dock = DockStyle.None;
        _newTab.Size = new Size(32, 32);
        _newTab.Margin = new Padding(4, 0, 0, 0);

        _tabStrip.Controls.Add(_newTab);
        _tabStrip.SizeChanged += (_, _) => ResizeTabHeaders();
        _profilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LeanBrowser", "WebView2");
        _back.Click += (_, _) => ActiveView?.GoBack();
        _forward.Click += (_, _) => ActiveView?.GoForward();
        _reload.Click += (_, _) => ReloadActive();
        _home.Click += (_, _) => Navigate(GetSearchBaseUrl());
        _newTab.Click += async (_, _) => await CreateNewTabAsync();
        _settingsButton.Click += (_, _) => ShowSettingsMenu();
        _turbo.Click += async (_, _) => await ToggleTurboAsync();
        _address.KeyDown += AddressKeyDown;
        _sleepTimer.Tick += (_, _) => SleepInactiveTabs();
        _sleepTimer.Enabled = _settings.MemorySaver;
        KeyDown += BrowserKeyDown;
        FormClosing += (_, _) =>
        {
            _closing = true;
            _sleepTimer.Stop();
            foreach (var state in _tabStates)
            {
                state.View?.Dispose();
                state.View = null;
            }
        };
        Shown += async (_, _) => await CreateNewTabAsync();
        ApplyThemeToControls();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDarkTitleBar();
    }

    private void ApplyDarkTitleBar()
    {
        try
        {
            var enabled = _settings.Theme == "Light" ? 0 : 1;
            var result = DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int));
            if (result != 0) DwmSetWindowAttribute(Handle, 19, ref enabled, sizeof(int));

            var captionColor = unchecked((int)(ChromeBackground.R | (ChromeBackground.G << 8) | (ChromeBackground.B << 16)));
            var captionText = unchecked((int)(ChromeForeground.R | (ChromeForeground.G << 8) | (ChromeForeground.B << 16)));
            DwmSetWindowAttribute(Handle, 35, ref captionColor, sizeof(int));
            DwmSetWindowAttribute(Handle, 36, ref captionText, sizeof(int));
            DwmSetWindowAttribute(Handle, 34, ref captionColor, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, uint attribute, ref int value, uint valueSize);

    private WebView2? ActiveView => _activeState?.View;

    private static ChromeButton MakeButton(string text) => new() { Text = text, FlatStyle = FlatStyle.Flat };

    private static void SetRoundedRegion(Control control, int radius)
    {
        if (control.Width < 2 || control.Height < 2) return;
        using var path = CreateRoundedPath(new Rectangle(0, 0, control.Width, control.Height), radius);
        var oldRegion = control.Region;
        control.Region = new Region(path);
        oldRegion?.Dispose();
    }

    private static GraphicsPath CreateRoundedPath(Rectangle bounds, int radius)
    {
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private async Task CreateNewTabAsync()
    {
        if (_closing) return;
        var state = new TabState(T("newTab"), "about:blank") { IsNewTab = true };
        CreateTabHeader(state);
        _tabStates.Add(state);
        _tabStrip.Controls.Remove(_newTab);
        _tabStrip.Controls.Add(state.Header);
        _tabStrip.Controls.Add(_newTab);
        ResizeTabHeaders();
        _tabStrip.ScrollControlIntoView(state.Header);
        await SelectTabAsync(state);
    }

    private void ResizeTabHeaders()
    {
        if (_tabStates.Count == 0) return;
        var available = _tabStrip.ClientSize.Width - _tabStrip.Padding.Horizontal -
            _newTab.Width - _newTab.Margin.Horizontal - 4;
        var tabWidth = Math.Clamp(available / _tabStates.Count, 36, 230);
        foreach (var state in _tabStates)
        {
            state.Header.Width = tabWidth;
            state.Header.ColumnStyles[1].Width = Math.Clamp(tabWidth / 4f, 18f, 30f);
        }
    }

    private void CreateTabHeader(TabState state)
    {
        var header = new TableLayoutPanel
        {
            Width = 230,
            Height = 32,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 3, 0),
            Padding = Padding.Empty,
            BackColor = ChromeSurface
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
        header.SizeChanged += (_, _) => SetRoundedRegion(header, 10);
        SetRoundedRegion(header, 10);
        var title = MakeButton(state.Title);
        title.TextAlign = ContentAlignment.MiddleLeft;
        title.Padding = new Padding(8, 0, 2, 0);
        title.Font = new Font("Segoe UI", 9f);
        title.AutoEllipsis = true;
        title.Margin = new Padding(3, 2, 0, 0);
        title.Click += async (_, _) => await SelectTabAsync(state);
        var close = MakeButton("×");
        close.Font = new Font("Segoe UI", 11f);
        close.Margin = new Padding(0, 2, 3, 0);
        close.Click += (_, _) => CloseTab(state);
        foreach (var button in new[] { title, close })
        {
            button.Dock = DockStyle.Fill;
            button.ForeColor = ChromeForeground;
            button.BackColor = ChromeSurface;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = ChromeHover;
            button.UseVisualStyleBackColor = false;
        }
        header.Controls.Add(title, 0, 0);
        header.Controls.Add(close, 1, 0);
        state.Header = header;
        state.TitleButton = title;
        state.CloseButton = close;
    }

    private async Task SelectTabAsync(TabState state)
    {
        if (_closing || !_tabStates.Contains(state)) return;
        if (ReferenceEquals(_activeState, state))
        {
            state.LastActiveUtc = DateTime.UtcNow;
            return;
        }

        if (_activeState?.View is { } oldView && oldView.Parent is { } oldParent)
            oldParent.Controls.Remove(oldView);
        _activeState = state;
        state.LastActiveUtc = DateTime.UtcNow;
        _tabStrip.ScrollControlIntoView(state.Header);
        UpdateTabHeaderColors();
        UpdateTurboButton(state);
        UpdateAddress();
        UpdateButtons();

        if (state.View is null)
            await WakeAsync(state);
        else if (!state.View.IsDisposed && state.View.Parent is null)
            _contentHost.Controls.Add(state.View);

        if (!ReferenceEquals(_activeState, state) || IsDisposed) return;
        UpdateAddress();
        UpdateButtons();
    }

    private async Task WakeAsync(TabState state)
    {
        if (_closing || state.View is not null) return;
        var view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = ChromeBackground };
        state.View = view;
        if (ReferenceEquals(_activeState, state)) _contentHost.Controls.Add(view);

        try
        {
            await view.EnsureCoreWebView2Async(await GetEnvironmentAsync());
            if (_closing || state.View != view || view.IsDisposed) return;
            await ConfigureWebViewAsync(view, state);

            view.CoreWebView2.DocumentTitleChanged += (_, _) =>
            {
                if (state.View == view && !view.IsDisposed)
                {
                    state.Title = state.IsNewTab ? T("newTab") : ShortTitle(view.CoreWebView2.DocumentTitle);
                    state.TitleButton.Text = state.Title;
                }
            };
            view.CoreWebView2.NavigationStarting += (_, args) =>
            {
                if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri)) return;
                if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                {
                    state.IsNewTab = false;
                    state.Url = args.Uri;
                    state.Title = T("loading");
                    state.TitleButton.Text = state.Title;
                    if (ReferenceEquals(_activeState, state)) UpdateAddress();
                }
                else if (uri.AbsoluteUri.Equals("about:blank", StringComparison.OrdinalIgnoreCase))
                {
                    state.IsNewTab = true;
                    state.Url = "about:blank";
                    state.Title = T("newTab");
                    state.TitleButton.Text = state.Title;
                    if (ReferenceEquals(_activeState, state)) UpdateAddress();
                }
            };
            view.CoreWebView2.SourceChanged += (_, _) =>
            {
                if (ReferenceEquals(_activeState, state)) UpdateAddress();
            };
            view.CoreWebView2.WebMessageReceived += (_, args) =>
            {
                if (!state.IsNewTab) return;
                try
                {
                    var message = args.TryGetWebMessageAsString();
                    if (message == "add-bookmark")
                    {
                        ShowAddBookmarkDialog(state);
                    }
                    else if (message.StartsWith("delete-bookmark|", StringComparison.Ordinal) &&
                        int.TryParse(message.AsSpan("delete-bookmark|".Length), out var deleteIndex))
                    {
                        DeleteBookmark(state, deleteIndex);
                    }
                    else if (message.StartsWith("edit-bookmark|", StringComparison.Ordinal) &&
                        int.TryParse(message.AsSpan("edit-bookmark|".Length), out var editIndex))
                    {
                        ShowAddBookmarkDialog(state, editIndex);
                    }
                }
                catch (InvalidOperationException) { }
            };
            view.NavigationCompleted += async (_, _) =>
            {
                var turboEnabled = state.TurboMode ? "true" : "false";
                try
                {
                    await view.CoreWebView2.ExecuteScriptAsync($"document.documentElement.classList.toggle('leanbrowser-turbo', {turboEnabled});");
                }
                catch (Exception) { }
                if (ReferenceEquals(_activeState, state))
                {
                    UpdateAddress();
                    UpdateButtons();
                }
            };

            if (state.IsNewTab)
                view.CoreWebView2.NavigateToString(BuildNewTabHtml());
            else if (Uri.TryCreate(state.Url, UriKind.Absolute, out var target))
                view.Source = target;
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(state.View, view)) state.View = null;
            if (view.Parent is not null) view.Parent.Controls.Remove(view);
            if (!view.IsDisposed) view.Dispose();
            if (!_closing && ReferenceEquals(_activeState, state))
                MessageBox.Show(this, $"{T("runtimeError")}\n\n{ex.Message}", "LeanBrowser", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private Task<CoreWebView2Environment> GetEnvironmentAsync() =>
        _environmentTask ??= CreateEnvironmentAsync();

    private async Task<CoreWebView2Environment> CreateEnvironmentAsync()
    {
        Directory.CreateDirectory(_profilePath);
        var options = new CoreWebView2EnvironmentOptions("--disable-gpu --disk-cache-size=10485760 --media-cache-size=1048576");
        return await CoreWebView2Environment.CreateAsync(null, _profilePath, options);
    }

    private async Task ConfigureWebViewAsync(WebView2 view, TabState state)
    {
        var core = view.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.Settings.IsWebMessageEnabled = true;
        core.Profile.PreferredTrackingPreventionLevel = CoreWebView2TrackingPreventionLevel.Balanced;

        await core.AddScriptToExecuteOnDocumentCreatedAsync(TurboScriptTemplate);
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Image);
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Media);
        foreach (var host in BlockedHosts)
        {
            core.AddWebResourceRequestedFilter($"http://{host}/*", CoreWebView2WebResourceContext.All);
            core.AddWebResourceRequestedFilter($"https://{host}/*", CoreWebView2WebResourceContext.All);
            core.AddWebResourceRequestedFilter($"http://*.{host}/*", CoreWebView2WebResourceContext.All);
            core.AddWebResourceRequestedFilter($"https://*.{host}/*", CoreWebView2WebResourceContext.All);
        }

        core.WebResourceRequested += (_, args) =>
        {
            var isImageOrMedia = args.ResourceContext == CoreWebView2WebResourceContext.Image ||
                args.ResourceContext == CoreWebView2WebResourceContext.Media;
            if ((state.TurboMode && isImageOrMedia) || (_settings.BlockImages && args.ResourceContext == CoreWebView2WebResourceContext.Image))
            {
                args.Response = core.Environment.CreateWebResourceResponse(null, 204, "Turbo blocked", "Content-Length: 0");
                return;
            }
            if (!Uri.TryCreate(args.Request.Uri, UriKind.Absolute, out var uri)) return;
            var host = uri.Host;
            foreach (var blocked in BlockedHosts)
            {
                if (host.Equals(blocked, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + blocked, StringComparison.OrdinalIgnoreCase))
                {
                    args.Response = core.Environment.CreateWebResourceResponse(null, 204, "Blocked", "Content-Length: 0");
                    return;
                }
            }
        };
    }

    private void AddressKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter) return;
        e.SuppressKeyPress = true;
        var input = _address.Text.Trim();
        if (input.Length == 0) return;
        Navigate(ResolveAddress(input));
    }

    private string ResolveAddress(string input)
    {
        if (Uri.TryCreate(input, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            return uri.ToString();

        var looksLikeHost = !input.Any(char.IsWhiteSpace) &&
            (input.Contains('.') || input.Equals("localhost", StringComparison.OrdinalIgnoreCase));
        if (looksLikeHost && Uri.TryCreate("https://" + input, UriKind.Absolute, out uri))
            return uri.ToString();

        return BuildSearchUrl(input);
    }

    private string BuildSearchUrl(string query)
    {
        var escaped = Uri.EscapeDataString(query);
        return _settings.SearchEngine switch
        {
            "DuckDuckGo Lite" => "https://lite.duckduckgo.com/lite/?q=" + escaped,
            "Google" => "https://www.google.com/search?q=" + escaped,
            "Яндекс" => "https://yandex.com/search/?text=" + escaped,
            _ => "https://www.bing.com/search?q=" + escaped
        };
    }

    private string GetSearchBaseUrl() => _settings.SearchEngine switch
    {
        "DuckDuckGo Lite" => "https://lite.duckduckgo.com/lite/",
        "Google" => "https://www.google.com/",
        "Яндекс" => "https://yandex.com/",
        _ => "https://www.bing.com/"
    };

    private string GetSearchQueryKey() => _settings.SearchEngine == "Яндекс" ? "text" : "q";

    private string GetSearchEngineDisplayName() => _settings.SearchEngine switch
    {
        "Яндекс" => T("engineYandex"),
        "DuckDuckGo Lite" => T("engineDuckDuckGo"),
        _ => _settings.SearchEngine
    };

    private string BuildNewTabHtml()
    {
        var iconColors = new[] { "#4285F4", "#00897B", "#229ED9", "#EA4335", "#6B7280", "#8E44AD", "#D97706" };
        var favorites = string.Join(Environment.NewLine, _settings.Favorites.Select((favorite, index) =>
        {
            var name = WebUtility.HtmlEncode(GetFavoriteDisplayName(favorite));
            var url = WebUtility.HtmlEncode(favorite.Url);
            var icon = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(favorite.Icon) ? MakeBookmarkIcon(favorite.Name) : favorite.Icon);
            var color = iconColors[index % iconColors.Length];
            return $"<div class=\"bookmark\"><a class=\"shortcut\" href=\"{url}\"><span class=\"icon\" style=\"background:{color}\">{icon}</span><span class=\"label\">{name}</span></a><div class=\"bookmark-actions\"><button class=\"bookmark-action\" type=\"button\" title=\"{WebUtility.HtmlEncode(T("edit"))}\" aria-label=\"{WebUtility.HtmlEncode(T("editBookmark"))}\" data-bookmark-action=\"edit-bookmark\" data-bookmark-index=\"{index}\">✎</button><button class=\"bookmark-action\" type=\"button\" title=\"{WebUtility.HtmlEncode(T("delete"))}\" aria-label=\"{WebUtility.HtmlEncode(T("deleteBookmark"))}\" data-bookmark-action=\"delete-bookmark\" data-bookmark-index=\"{index}\">×</button></div></div>";
        }));

        return NewTabHtmlTemplate
            .Replace("__NEW_TAB_TITLE__", WebUtility.HtmlEncode(T("newTab")), StringComparison.Ordinal)
            .Replace("__LANGUAGE__", _settings.Language, StringComparison.Ordinal)
            .Replace("__FAST_SEARCH__", WebUtility.HtmlEncode(T("fastSearch")), StringComparison.Ordinal)
            .Replace("__ENGINE__", WebUtility.HtmlEncode(GetSearchEngineDisplayName()), StringComparison.Ordinal)
            .Replace("__SEARCH_PLACEHOLDER__", WebUtility.HtmlEncode(string.Format(CultureInfo.CurrentCulture, T("searchPlaceholder"), GetSearchEngineDisplayName())), StringComparison.Ordinal)
            .Replace("__SEARCH_BUTTON__", WebUtility.HtmlEncode(T("search")), StringComparison.Ordinal)
            .Replace("__ADD_BOOKMARK__", WebUtility.HtmlEncode(T("addBookmark")), StringComparison.Ordinal)
            .Replace("__SEARCH_URL__", WebUtility.HtmlEncode(GetSearchBaseUrl()), StringComparison.Ordinal)
            .Replace("__QUERY_KEY__", GetSearchQueryKey(), StringComparison.Ordinal)
            .Replace("__PAGE_BG__", ToCss(ChromeSelectedTab), StringComparison.Ordinal)
            .Replace("__SURFACE__", ToCss(ChromeSurface), StringComparison.Ordinal)
            .Replace("__HOVER__", ToCss(ChromeHover), StringComparison.Ordinal)
            .Replace("__TEXT__", ToCss(ChromeForeground), StringComparison.Ordinal)
            .Replace("__MUTED__", ToCss(ChromeMuted), StringComparison.Ordinal)
            .Replace("__FAVORITES__", favorites, StringComparison.Ordinal);
    }

    private string GetFavoriteDisplayName(BrowserFavorite favorite)
    {
        if (favorite.Url.Contains("youtube.com", StringComparison.OrdinalIgnoreCase)) return "YouTube";
        if (favorite.Url.Contains("vk.com", StringComparison.OrdinalIgnoreCase)) return T("vk");
        if (favorite.Url.Contains("web.telegram.org", StringComparison.OrdinalIgnoreCase)) return "Telegram Web";
        if (favorite.Url.Contains("mail.google.com", StringComparison.OrdinalIgnoreCase)) return T("mail");
        if (favorite.Url.Contains("wikipedia.org", StringComparison.OrdinalIgnoreCase)) return T("wikipedia");
        return favorite.Name;
    }

    private static string ToCss(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static string MakeBookmarkIcon(string name)
    {
        var letters = new string(name.Where(char.IsLetterOrDigit).Take(2).ToArray());
        return string.IsNullOrWhiteSpace(letters) ? "+" : letters.ToUpperInvariant();
    }

    private void Navigate(string url)
    {
        var state = _activeState;
        if (state is null) return;
        state.IsNewTab = false;
        state.Url = url;
        state.LastActiveUtc = DateTime.UtcNow;
        state.Title = T("loading");
        state.TitleButton.Text = state.Title;
        if (state.View is not null)
            state.View.Source = new Uri(url);
        else
            _ = WakeAsync(state);
    }

    private void ReloadActive()
    {
        if (_activeState is { } state) ReloadTab(state);
    }

    private void ReloadTab(TabState state)
    {
        if (state.IsNewTab)
        {
            if (state.View?.CoreWebView2 is { } core) core.NavigateToString(BuildNewTabHtml());
            else _ = WakeAsync(state);
        }
        else if (state.View is not null)
            state.View.Reload();
    }

    private async Task ToggleTurboAsync()
    {
        var state = _activeState;
        if (state is null) return;
        state.TurboMode = !state.TurboMode;
        UpdateTurboButton(state);
        if (state.View?.CoreWebView2 is not { } core) return;

        var enabled = state.TurboMode ? "true" : "false";
        try
        {
            await core.ExecuteScriptAsync($"document.documentElement.classList.toggle('leanbrowser-turbo', {enabled});");
        }
        catch (Exception) { }
        ReloadTab(state);
    }

    private void UpdateAddress()
    {
        var state = _activeState;
        if (state is null) return;
        _address.Text = state.IsNewTab ? string.Empty : state.View?.Source?.ToString() ?? state.Url;
    }

    private void UpdateTurboButton(TabState state)
    {
        _turbo.Text = state.TurboMode ? T("turboOn") : T("turboOff");
        _turbo.BackColor = state.TurboMode ? ChromeHover : ChromeBackground;
        _turbo.ForeColor = ChromeForeground;
    }

    private void UpdateButtons()
    {
        _back.Enabled = ActiveView?.CanGoBack == true;
        _forward.Enabled = ActiveView?.CanGoForward == true;
        _back.ForeColor = _back.Enabled ? ChromeForeground : ChromeMuted;
        _forward.ForeColor = _forward.Enabled ? ChromeForeground : ChromeMuted;
    }

    private void UpdateTabHeaderColors()
    {
        foreach (var state in _tabStates)
        {
            var color = ReferenceEquals(state, _activeState) ? ChromeSelectedTab : ChromeSurface;
            state.Header.BackColor = color;
            state.TitleButton.BackColor = color;
            state.CloseButton.BackColor = color;
        }
    }

    private void ShowSettingsMenu()
    {
        var renderer = new BrowserMenuRenderer(ChromeBackground, ChromeSurface, ChromeHover, ChromeForeground);
        var menu = new ContextMenuStrip
        {
            Renderer = renderer,
            BackColor = ChromeBackground,
            ForeColor = ChromeForeground,
            Font = new Font("Segoe UI", 9f),
            ShowImageMargin = false,
            Padding = new Padding(3)
        };

        var themes = new ToolStripMenuItem(T("theme"));
        AddOption(themes.DropDownItems, T("themeChrome"), _settings.Theme == "Chrome", () => SetTheme("Chrome"));
        AddOption(themes.DropDownItems, T("themeOled"), _settings.Theme == "OLED", () => SetTheme("OLED"));
        AddOption(themes.DropDownItems, T("themeLight"), _settings.Theme == "Light", () => SetTheme("Light"));
        AddOption(themes.DropDownItems, T("themeBlue"), _settings.Theme == "Blue", () => SetTheme("Blue"));

        var search = new ToolStripMenuItem(T("searchEngine"));
        AddOption(search.DropDownItems, "Bing", _settings.SearchEngine == "Bing", () => SetSearchEngine("Bing"));
        AddOption(search.DropDownItems, T("engineDuckDuckGo"), _settings.SearchEngine == "DuckDuckGo Lite", () => SetSearchEngine("DuckDuckGo Lite"));
        AddOption(search.DropDownItems, "Google", _settings.SearchEngine == "Google", () => SetSearchEngine("Google"));
        AddOption(search.DropDownItems, T("engineYandex"), _settings.SearchEngine == "Яндекс", () => SetSearchEngine("Яндекс"));

        var language = new ToolStripMenuItem(T("language"));
        AddOption(language.DropDownItems, "English", _settings.Language == "en", () => SetLanguage("en"));
        AddOption(language.DropDownItems, "Русский", _settings.Language == "ru", () => SetLanguage("ru"));
        AddOption(language.DropDownItems, "Українська", _settings.Language == "uk", () => SetLanguage("uk"));
        AddOption(language.DropDownItems, "Español", _settings.Language == "es", () => SetLanguage("es"));
        AddOption(language.DropDownItems, "Deutsch", _settings.Language == "de", () => SetLanguage("de"));

        foreach (var subMenu in new[] { themes, search, language })
        {
            subMenu.ForeColor = ChromeForeground;
            subMenu.BackColor = ChromeBackground;
            subMenu.DropDown.Renderer = renderer;
            subMenu.DropDown.BackColor = ChromeBackground;
            subMenu.DropDown.ForeColor = ChromeForeground;
        }

        var memory = new ToolStripMenuItem(T("memorySaver"))
        {
            Checked = _settings.MemorySaver,
            CheckOnClick = true,
            ForeColor = ChromeForeground,
            BackColor = ChromeBackground
        };
        memory.Click += (_, _) =>
        {
            _settings.MemorySaver = memory.Checked;
            _sleepTimer.Enabled = _settings.MemorySaver;
            SaveSettings();
        };
        var images = new ToolStripMenuItem(T("blockImages"))
        {
            Checked = _settings.BlockImages,
            CheckOnClick = true,
            ForeColor = ChromeForeground,
            BackColor = ChromeBackground
        };
        images.Click += (_, _) =>
        {
            _settings.BlockImages = images.Checked;
            SaveSettings();
            ReloadActive();
        };

        menu.Items.Add(themes);
        menu.Items.Add(search);
        menu.Items.Add(language);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(memory);
        menu.Items.Add(images);
        menu.Items.Add(new ToolStripSeparator());
        var author = new ToolStripMenuItem("LeanBrowser v1.0 • by xqoobfort-dev")
        {
            ForeColor = ChromeMuted,
            BackColor = ChromeBackground,
            ToolTipText = "https://github.com/xqoobfort-dev"
        };
        author.Click += (_, _) => OpenAuthorPage();
        menu.Items.Add(author);
        menu.Show(_settingsButton, new Point(0, _settingsButton.Height));
    }

    private static void OpenAuthorPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/xqoobfort-dev") { UseShellExecute = true });
        }
        catch (Exception) { }
    }

    private ToolStripMenuItem AddOption(ToolStripItemCollection parent, string text, bool isChecked, Action action, bool checkOnClick = false)
    {
        var item = new ToolStripMenuItem(text)
        {
            Checked = isChecked,
            CheckOnClick = checkOnClick,
            ForeColor = ChromeForeground,
            BackColor = ChromeBackground
        };
        item.Click += (_, _) => action();
        parent.Add(item);
        return item;
    }

    private void SetTheme(string theme)
    {
        _settings.Theme = theme;
        ApplyPalette(theme);
        ApplyThemeToControls();
        SaveSettings();
        RefreshNewTabPage();
    }

    private void SetSearchEngine(string engine)
    {
        _settings.SearchEngine = engine;
        SaveSettings();
        RefreshNewTabPage();
    }

    private void SetLanguage(string language)
    {
        _settings.Language = language;
        SaveSettings();
        _address.PlaceholderText = T("addressPlaceholder");
        foreach (var state in _tabStates)
        {
            if (state.IsNewTab)
            {
                state.Title = T("newTab");
                state.TitleButton.Text = state.Title;
                if (state.View?.CoreWebView2 is { } core) core.NavigateToString(BuildNewTabHtml());
            }
            if (state.View is null && state.Url == "about:blank")
            {
                state.Title = T("newTab");
                state.TitleButton.Text = state.Title;
            }
        }
        if (_activeState is not null) UpdateTurboButton(_activeState);
        UpdateAddress();
    }

    private string T(string key) => BrowserText.Get(_settings.Language, key);

    private void RefreshNewTabPage()
    {
        foreach (var state in _tabStates)
            if (state.IsNewTab && state.View?.CoreWebView2 is { } core)
                core.NavigateToString(BuildNewTabHtml());
    }

    private void ApplyThemeToControls()
    {
        BackColor = ChromeBackground;
        ForeColor = ChromeForeground;
        _root.BackColor = ChromeBackground;
        _tabStrip.BackColor = ChromeBackground;
        _toolbar.BackColor = ChromeBackground;
        _contentHost.BackColor = ChromeBackground;
        _addressFrame.BackColor = ChromeBackground;
        _address.BackColor = ChromeBackground;
        _address.ForeColor = ChromeForeground;

        foreach (var button in new[] { _back, _forward, _reload, _home, _newTab, _settingsButton, _turbo })
        {
            button.BackColor = ChromeBackground;
            button.ForeColor = ChromeForeground;
            button.FlatAppearance.MouseOverBackColor = ChromeHover;
            button.FlatAppearance.MouseDownBackColor = ChromeSelectedTab;
        }
        foreach (var state in _tabStates)
        {
            state.Header.BackColor = ReferenceEquals(state, _activeState) ? ChromeSelectedTab : ChromeSurface;
            state.TitleButton.BackColor = state.Header.BackColor;
            state.CloseButton.BackColor = state.Header.BackColor;
            state.TitleButton.FlatAppearance.MouseOverBackColor = ChromeHover;
            state.CloseButton.FlatAppearance.MouseOverBackColor = ChromeHover;
        }
        UpdateButtons();
        if (_activeState is not null) UpdateTurboButton(_activeState);
        _addressFrame.Invalidate();
        if (IsHandleCreated) ApplyDarkTitleBar();
    }

    private static void ApplyPalette(string theme)
    {
        (ChromeBackground, ChromeSurface, ChromeSelectedTab, ChromeHover, ChromeForeground, ChromeMuted) = theme switch
        {
            "OLED" => (Color.Black, Color.FromArgb(16, 16, 16), Color.FromArgb(26, 26, 26), Color.FromArgb(38, 38, 38), Color.White, Color.FromArgb(110, 110, 110)),
            "Light" => (Color.FromArgb(241, 243, 244), Color.White, Color.FromArgb(232, 234, 237), Color.FromArgb(218, 220, 224), Color.FromArgb(32, 33, 36), Color.FromArgb(95, 99, 104)),
            "Blue" => (Color.FromArgb(11, 31, 58), Color.FromArgb(23, 52, 90), Color.FromArgb(36, 74, 117), Color.FromArgb(49, 90, 140), Color.FromArgb(232, 240, 254), Color.FromArgb(175, 195, 221)),
            _ => (Color.FromArgb(32, 33, 36), Color.FromArgb(41, 42, 45), Color.FromArgb(60, 60, 60), Color.FromArgb(60, 64, 67), Color.FromArgb(232, 234, 237), Color.FromArgb(95, 99, 104))
        };
    }

    private static BrowserSettings LoadSettings(string path)
    {
        try
        {
            var settings = File.Exists(path)
                ? JsonSerializer.Deserialize<BrowserSettings>(File.ReadAllText(path)) ?? new BrowserSettings()
                : new BrowserSettings();
            if (settings.Theme is not ("Chrome" or "OLED" or "Light" or "Blue")) settings.Theme = "Chrome";
            if (settings.Language is not ("en" or "ru" or "uk" or "es" or "de")) settings.Language = BrowserText.DetectLanguage();
            if (settings.SearchEngine is not ("Bing" or "DuckDuckGo Lite" or "Google" or "Яндекс")) settings.SearchEngine = "Bing";
            settings.Favorites ??= DefaultFavorites();
            settings.Favorites = settings.Favorites
                .Where(f => !string.IsNullOrWhiteSpace(f.Name) &&
                    Uri.TryCreate(f.Url, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                .Take(32)
                .ToList();
            foreach (var favorite in settings.Favorites)
                if (string.IsNullOrWhiteSpace(favorite.Icon)) favorite.Icon = MakeBookmarkIcon(favorite.Name);
            return settings;
        }
        catch
        {
            return new BrowserSettings();
        }
    }

    private void SaveSettings()
    {
        try
        {
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(_settings));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"{T("settingsWriteError")}\n\n{ex.Message}", "LeanBrowser", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static List<BrowserFavorite> DefaultFavorites() =>
    [
        new() { Name = "YouTube", Url = "https://www.youtube.com/", Icon = "YT" },
        new() { Name = "ВКонтакте", Url = "https://vk.com/", Icon = "VK" },
        new() { Name = "Telegram Web", Url = "https://web.telegram.org/", Icon = "TG" },
        new() { Name = "Почта", Url = "https://mail.google.com/", Icon = "@" },
        new() { Name = "Википедия", Url = "https://ru.wikipedia.org/", Icon = "W" }
    ];

    private void ShowAddBookmarkDialog(TabState state)
        => ShowBookmarkDialog(state, null);

    private void ShowAddBookmarkDialog(TabState state, int editIndex)
        => ShowBookmarkDialog(state, editIndex);

    private void ShowBookmarkDialog(TabState state, int? editIndex)
    {
        var existing = editIndex is { } requestedIndex && requestedIndex >= 0 && requestedIndex < _settings.Favorites.Count
            ? _settings.Favorites[requestedIndex]
            : null;
        if (editIndex is not null && existing is null) return;
        if (editIndex is null && _settings.Favorites.Count >= 32)
        {
            MessageBox.Show(this, T("maxBookmarks"), "LeanBrowser", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new Form
        {
            Text = existing is null ? T("addBookmarkTitle") : T("editBookmarkTitle"),
            ClientSize = new Size(380, 174),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ChromeBackground,
            ForeColor = ChromeForeground,
            Font = new Font("Segoe UI", 9f)
        };
        var nameLabel = new Label { Text = T("name"), Bounds = new Rectangle(14, 12, 90, 22), ForeColor = ChromeForeground };
        var nameBox = new TextBox { Bounds = new Rectangle(104, 10, 260, 25), BackColor = ChromeSurface, ForeColor = ChromeForeground, Text = existing?.Name ?? T("newBookmark") };
        var urlLabel = new Label { Text = T("address"), Bounds = new Rectangle(14, 48, 90, 22), ForeColor = ChromeForeground };
        var urlBox = new TextBox { Bounds = new Rectangle(104, 46, 260, 25), BackColor = ChromeSurface, ForeColor = ChromeForeground, Text = existing?.Url ?? "https://" };
        var addButton = new Button { Text = existing is null ? T("add") : T("save"), Bounds = new Rectangle(188, 112, 84, 32), DialogResult = DialogResult.OK, BackColor = ChromeHover, ForeColor = ChromeForeground, FlatStyle = FlatStyle.Flat };
        var cancelButton = new Button { Text = T("cancel"), Bounds = new Rectangle(280, 112, 84, 32), DialogResult = DialogResult.Cancel, BackColor = ChromeSurface, ForeColor = ChromeForeground, FlatStyle = FlatStyle.Flat };
        addButton.FlatAppearance.BorderSize = 0;
        cancelButton.FlatAppearance.BorderSize = 0;
        dialog.Controls.AddRange([nameLabel, nameBox, urlLabel, urlBox, addButton, cancelButton]);
        dialog.AcceptButton = addButton;
        dialog.CancelButton = cancelButton;

        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var name = nameBox.Text.Trim();
        var urlText = urlBox.Text.Trim();
        if (name.Length == 0 || urlText.Length == 0) return;
        if (!urlText.Contains("://", StringComparison.Ordinal)) urlText = "https://" + urlText;
        if (!Uri.TryCreate(urlText, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            MessageBox.Show(this, T("invalidUrl"), "LeanBrowser", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var updated = new BrowserFavorite { Name = name, Url = uri.ToString(), Icon = MakeBookmarkIcon(name) };
        if (editIndex is { } index) _settings.Favorites[index] = updated;
        else _settings.Favorites.Add(updated);
        SaveSettings();
        if (state.View?.CoreWebView2 is { } core) core.NavigateToString(BuildNewTabHtml());
    }

    private void DeleteBookmark(TabState state, int index)
    {
        if (index < 0 || index >= _settings.Favorites.Count) return;
        _settings.Favorites.RemoveAt(index);
        SaveSettings();
        if (state.View?.CoreWebView2 is { } core) core.NavigateToString(BuildNewTabHtml());
    }

    private static class BrowserText
    {
        private static readonly IReadOnlyDictionary<string, string> English = new Dictionary<string, string>
        {
            ["settings"] = "Settings", ["theme"] = "Theme", ["themeChrome"] = "Chrome Dark", ["themeOled"] = "OLED Black", ["themeLight"] = "Light", ["themeBlue"] = "Blue", ["engineYandex"] = "Yandex", ["engineDuckDuckGo"] = "DuckDuckGo Lite", ["vk"] = "VK",
            ["searchEngine"] = "Search engine", ["language"] = "Language", ["memorySaver"] = "Memory saver: sleep inactive tabs", ["blockImages"] = "Block images",
            ["addressPlaceholder"] = "Enter a website address or search", ["turboOn"] = "Turbo: on ✓", ["turboOff"] = "Turbo: off", ["newTab"] = "New tab", ["loading"] = "Loading…", ["tab"] = "Tab",
            ["fastSearch"] = "Search with", ["searchPlaceholder"] = "Search with {0} or enter a website", ["search"] = "Search", ["addBookmark"] = "Add bookmark",
            ["edit"] = "Edit", ["editBookmark"] = "Edit bookmark", ["delete"] = "Delete", ["deleteBookmark"] = "Delete bookmark", ["mail"] = "Mail", ["wikipedia"] = "Wikipedia",
            ["addBookmarkTitle"] = "Add bookmark", ["editBookmarkTitle"] = "Edit bookmark", ["name"] = "Name", ["newBookmark"] = "New bookmark", ["address"] = "Address",
            ["add"] = "Add", ["save"] = "Save", ["cancel"] = "Cancel", ["maxBookmarks"] = "You can save up to 32 bookmarks.",
            ["invalidUrl"] = "Enter a website address starting with http:// or https://.", ["runtimeError"] = "Could not start WebView2. Install the Microsoft Edge WebView2 Runtime.",
            ["settingsWriteError"] = "Could not save settings beside the EXE. Check folder permissions."
        };

        private static readonly IReadOnlyDictionary<string, string> Russian = new Dictionary<string, string>
        {
            ["settings"] = "Настройки", ["theme"] = "Тема оформления", ["themeChrome"] = "Тёмная Chrome", ["themeOled"] = "Чёрная OLED", ["themeLight"] = "Светлая", ["themeBlue"] = "Синяя", ["engineYandex"] = "Яндекс", ["engineDuckDuckGo"] = "DuckDuckGo Lite", ["vk"] = "ВКонтакте",
            ["searchEngine"] = "Поисковая система", ["language"] = "Язык", ["memorySaver"] = "Экономия памяти: выгружать вкладки", ["blockImages"] = "Блокировать изображения",
            ["addressPlaceholder"] = "Введите адрес сайта или поисковый запрос", ["turboOn"] = "Турбо: вкл. ✓", ["turboOff"] = "Турбо: выкл.", ["newTab"] = "Новая вкладка", ["loading"] = "Загрузка…", ["tab"] = "Вкладка",
            ["fastSearch"] = "Быстрый поиск", ["searchPlaceholder"] = "Поиск в {0} или введите адрес", ["search"] = "Поиск", ["addBookmark"] = "Добавить закладку",
            ["edit"] = "Изменить", ["editBookmark"] = "Изменить закладку", ["delete"] = "Удалить", ["deleteBookmark"] = "Удалить закладку", ["mail"] = "Почта", ["wikipedia"] = "Википедия",
            ["addBookmarkTitle"] = "Добавить закладку", ["editBookmarkTitle"] = "Изменить закладку", ["name"] = "Название", ["newBookmark"] = "Новая закладка", ["address"] = "Адрес",
            ["add"] = "Добавить", ["save"] = "Сохранить", ["cancel"] = "Отмена", ["maxBookmarks"] = "Можно сохранить не более 32 закладок.",
            ["invalidUrl"] = "Введите адрес сайта, начинающийся с http:// или https://.", ["runtimeError"] = "Не удалось запустить WebView2. Установите Microsoft Edge WebView2 Runtime.",
            ["settingsWriteError"] = "Не удалось сохранить настройки рядом с EXE. Проверьте права на папку."
        };

        private static readonly IReadOnlyDictionary<string, string> Ukrainian = new Dictionary<string, string>
        {
            ["settings"] = "Налаштування", ["theme"] = "Тема оформлення", ["themeChrome"] = "Темна Chrome", ["themeOled"] = "Чорна OLED", ["themeLight"] = "Світла", ["themeBlue"] = "Синя", ["engineYandex"] = "Яндекс", ["engineDuckDuckGo"] = "DuckDuckGo Lite", ["vk"] = "ВКонтакті",
            ["searchEngine"] = "Пошукова система", ["language"] = "Мова", ["memorySaver"] = "Економія пам’яті: вивантажувати вкладки", ["blockImages"] = "Блокувати зображення",
            ["addressPlaceholder"] = "Введіть адресу сайту або пошуковий запит", ["turboOn"] = "Турбо: увімк. ✓", ["turboOff"] = "Турбо: вимк.", ["newTab"] = "Нова вкладка", ["loading"] = "Завантаження…", ["tab"] = "Вкладка",
            ["fastSearch"] = "Швидкий пошук", ["searchPlaceholder"] = "Пошук у {0} або введіть адресу", ["search"] = "Пошук", ["addBookmark"] = "Додати закладку",
            ["edit"] = "Змінити", ["editBookmark"] = "Змінити закладку", ["delete"] = "Видалити", ["deleteBookmark"] = "Видалити закладку", ["mail"] = "Пошта", ["wikipedia"] = "Вікіпедія",
            ["addBookmarkTitle"] = "Додати закладку", ["editBookmarkTitle"] = "Змінити закладку", ["name"] = "Назва", ["newBookmark"] = "Нова закладка", ["address"] = "Адреса",
            ["add"] = "Додати", ["save"] = "Зберегти", ["cancel"] = "Скасувати", ["maxBookmarks"] = "Можна зберегти не більше 32 закладок.",
            ["invalidUrl"] = "Введіть адресу сайту, що починається з http:// або https://.", ["runtimeError"] = "Не вдалося запустити WebView2. Встановіть Microsoft Edge WebView2 Runtime.",
            ["settingsWriteError"] = "Не вдалося зберегти налаштування поруч із EXE. Перевірте права доступу до папки."
        };

        private static readonly IReadOnlyDictionary<string, string> Spanish = new Dictionary<string, string>
        {
            ["settings"] = "Configuración", ["theme"] = "Tema", ["themeChrome"] = "Oscuro de Chrome", ["themeOled"] = "Negro OLED", ["themeLight"] = "Claro", ["themeBlue"] = "Azul", ["engineYandex"] = "Yandex", ["engineDuckDuckGo"] = "DuckDuckGo Lite", ["vk"] = "VK",
            ["searchEngine"] = "Motor de búsqueda", ["language"] = "Idioma", ["memorySaver"] = "Ahorro de memoria: suspender pestañas", ["blockImages"] = "Bloquear imágenes",
            ["addressPlaceholder"] = "Escribe una dirección o una búsqueda", ["turboOn"] = "Turbo: activado ✓", ["turboOff"] = "Turbo: desactivado", ["newTab"] = "Nueva pestaña", ["loading"] = "Cargando…", ["tab"] = "Pestaña",
            ["fastSearch"] = "Búsqueda rápida", ["searchPlaceholder"] = "Buscar en {0} o escribe una dirección", ["search"] = "Buscar", ["addBookmark"] = "Añadir marcador",
            ["edit"] = "Editar", ["editBookmark"] = "Editar marcador", ["delete"] = "Eliminar", ["deleteBookmark"] = "Eliminar marcador", ["mail"] = "Correo", ["wikipedia"] = "Wikipedia",
            ["addBookmarkTitle"] = "Añadir marcador", ["editBookmarkTitle"] = "Editar marcador", ["name"] = "Nombre", ["newBookmark"] = "Nuevo marcador", ["address"] = "Dirección",
            ["add"] = "Añadir", ["save"] = "Guardar", ["cancel"] = "Cancelar", ["maxBookmarks"] = "Puedes guardar hasta 32 marcadores.",
            ["invalidUrl"] = "Introduce una dirección que empiece por http:// o https://.", ["runtimeError"] = "No se pudo iniciar WebView2. Instala Microsoft Edge WebView2 Runtime.",
            ["settingsWriteError"] = "No se pudo guardar la configuración junto al EXE. Comprueba los permisos de la carpeta."
        };

        private static readonly IReadOnlyDictionary<string, string> German = new Dictionary<string, string>
        {
            ["settings"] = "Einstellungen", ["theme"] = "Design", ["themeChrome"] = "Chrome dunkel", ["themeOled"] = "OLED Schwarz", ["themeLight"] = "Hell", ["themeBlue"] = "Blau", ["engineYandex"] = "Yandex", ["engineDuckDuckGo"] = "DuckDuckGo Lite", ["vk"] = "VK",
            ["searchEngine"] = "Suchmaschine", ["language"] = "Sprache", ["memorySaver"] = "Speicher sparen: inaktive Tabs entladen", ["blockImages"] = "Bilder blockieren",
            ["addressPlaceholder"] = "Webadresse oder Suchbegriff eingeben", ["turboOn"] = "Turbo: an ✓", ["turboOff"] = "Turbo: aus", ["newTab"] = "Neuer Tab", ["loading"] = "Wird geladen…", ["tab"] = "Tab",
            ["fastSearch"] = "Schnellsuche", ["searchPlaceholder"] = "Mit {0} suchen oder Adresse eingeben", ["search"] = "Suchen", ["addBookmark"] = "Lesezeichen hinzufügen",
            ["edit"] = "Bearbeiten", ["editBookmark"] = "Lesezeichen bearbeiten", ["delete"] = "Löschen", ["deleteBookmark"] = "Lesezeichen löschen", ["mail"] = "E-Mail", ["wikipedia"] = "Wikipedia",
            ["addBookmarkTitle"] = "Lesezeichen hinzufügen", ["editBookmarkTitle"] = "Lesezeichen bearbeiten", ["name"] = "Name", ["newBookmark"] = "Neues Lesezeichen", ["address"] = "Adresse",
            ["add"] = "Hinzufügen", ["save"] = "Speichern", ["cancel"] = "Abbrechen", ["maxBookmarks"] = "Du kannst bis zu 32 Lesezeichen speichern.",
            ["invalidUrl"] = "Gib eine Webadresse ein, die mit http:// oder https:// beginnt.", ["runtimeError"] = "WebView2 konnte nicht gestartet werden. Installiere die Microsoft Edge WebView2 Runtime.",
            ["settingsWriteError"] = "Einstellungen konnten nicht neben der EXE gespeichert werden. Prüfe die Ordnerberechtigungen."
        };

        public static string DetectLanguage() => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
        {
            "ru" => "ru", "uk" => "uk", "es" => "es", "de" => "de", _ => "en"
        };

        public static string Get(string language, string key)
        {
            var dictionary = language switch
            {
                "ru" => Russian, "uk" => Ukrainian, "es" => Spanish, "de" => German, _ => English
            };
            return dictionary.TryGetValue(key, out var value) ? value : English.GetValueOrDefault(key, key);
        }
    }

    private sealed class BrowserSettings
    {
        public BrowserSettings() { }

        public string Language { get; set; } = BrowserText.DetectLanguage();
        public string Theme { get; set; } = "Chrome";
        public string SearchEngine { get; set; } = "Bing";
        public bool MemorySaver { get; set; } = true;
        public bool BlockImages { get; set; }
        public List<BrowserFavorite> Favorites { get; set; } = DefaultFavorites();
    }

    private sealed class BrowserFavorite
    {
        public BrowserFavorite() { }

        public string Name { get; set; } = "";
        public string Url { get; set; } = "";
        public string Icon { get; set; } = "";
    }

    private sealed class BrowserMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Color _background;
        private readonly Color _hover;

        public BrowserMenuRenderer(Color background, Color surface, Color hover, Color foreground)
            : base(new ProfessionalColorTable())
        {
            _background = background;
            _hover = hover;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(_background);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            using var brush = new SolidBrush(e.Item.Selected ? _hover : _background);
            e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.Height / 2;
            using var pen = new Pen(_hover);
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(_hover);
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }
    }

    private void CloseTab(TabState state)
    {
        var index = _tabStates.IndexOf(state);
        if (index < 0) return;
        if (_tabStates.Count == 1)
        {
            state.IsNewTab = true;
            state.Url = "about:blank";
            state.Title = T("newTab");
            state.TitleButton.Text = state.Title;
            state.TurboMode = false;
            UpdateTurboButton(state);
            UpdateAddress();
            UpdateButtons();
            if (state.View?.CoreWebView2 is { } core) core.NavigateToString(BuildNewTabHtml());
            else _ = WakeAsync(state);
            return;
        }

        var wasActive = ReferenceEquals(_activeState, state);
        _tabStrip.Controls.Remove(state.Header);
        state.Header.Dispose();
        _tabStates.RemoveAt(index);
        ResizeTabHeaders();
        if (state.View is not null)
        {
            if (state.View.Parent is not null) state.View.Parent.Controls.Remove(state.View);
            state.View.Dispose();
            state.View = null;
        }
        if (wasActive)
        {
            _activeState = null;
            _ = SelectTabAsync(_tabStates[Math.Min(index, _tabStates.Count - 1)]);
        }
    }

    private void SleepInactiveTabs()
    {
        if (!_settings.MemorySaver) return;
        var now = DateTime.UtcNow;
        foreach (var state in _tabStates)
        {
            if (state.View is null || ReferenceEquals(state, _activeState) || now - state.LastActiveUtc < TimeSpan.FromMinutes(3)) continue;
            if (!state.IsNewTab && state.View.Source is not null) state.Url = state.View.Source.ToString();
            if (state.View.Parent is not null) state.View.Parent.Controls.Remove(state.View);
            state.View.Dispose();
            state.View = null;
        }
    }

    private void BrowserKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.L)
        {
            _address.Focus();
            _address.SelectAll();
            e.SuppressKeyPress = true;
        }
        else if (e.Control && e.KeyCode == Keys.T)
        {
            _ = CreateNewTabAsync();
            e.SuppressKeyPress = true;
        }
        else if (e.Control && e.KeyCode == Keys.W && _activeState is not null)
        {
            CloseTab(_activeState);
            e.SuppressKeyPress = true;
        }
        else if (e.Alt && e.KeyCode == Keys.Left) ActiveView?.GoBack();
        else if (e.Alt && e.KeyCode == Keys.Right) ActiveView?.GoForward();
    }

    private string ShortTitle(string title) =>
        string.IsNullOrWhiteSpace(title) ? T("tab") : title.Length > 24 ? title[..24] + "…" : title;

    private sealed class RoundedAddressPanel : Panel
    {
        public RoundedAddressPanel()
        {
            BackColor = ChromeBackground;
            Padding = new Padding(14, 2, 12, 2);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width < 2 || Height < 2) return;
            SetRoundedRegion(this, 15);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = CreateRoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 15);
            using var fill = new SolidBrush(ChromeBackground);
            using var outline = new Pen(ContainsFocus ? Color.FromArgb(138, 180, 248) : Color.FromArgb(60, 64, 67), ContainsFocus ? 2f : 1f);
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(outline, path);
            base.OnPaint(e);
        }
    }

    private sealed class ChromeButton : Button
    {
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            SetRoundedRegion(this, 8);
        }
    }

    private sealed class TabState(string title, string url)
    {
        public string Title { get; set; } = title;
        public string Url { get; set; } = url;
        public bool IsNewTab { get; set; }
        public bool TurboMode { get; set; }
        public DateTime LastActiveUtc { get; set; } = DateTime.UtcNow;
        public WebView2? View { get; set; }
        public TableLayoutPanel Header { get; set; } = null!;
        public Button TitleButton { get; set; } = null!;
        public Button CloseButton { get; set; } = null!;
    }
}
