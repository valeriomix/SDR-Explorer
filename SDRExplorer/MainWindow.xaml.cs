#nullable disable
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System;
using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SDRExplorer
{
    public class SdrNode : INotifyPropertyChanged
    {
        public string Name { get; set; } = "";
        public string Country { get; set; } = "";
        public string AutonomousCommunity { get; set; } = "";
        public string Province { get; set; } = "";
        public string Url { get; set; } = "";
        public string BandsText { get; set; } = "";

        private Brush _statusColor = Brushes.Gray;
        public Brush StatusColor
        {
            get => _statusColor;
            set
            {
                _statusColor = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusColor)));
            }
        }

        public bool? IsOnline { get; set; } = null;
        public string MetaLabel => $"{Country} · {AutonomousCommunity} · {Province} · {BandsText}";

        public event PropertyChangedEventHandler PropertyChanged;
    }

    public partial class MainWindow : Window
    {
        private SdrNode[] _allReceivers = Array.Empty<SdrNode>();
        private TextBox _searchBox;
        private ComboBox _countryComboBox;
        private ComboBox _communityComboBox;
        private ComboBox _provinceComboBox;
        private ComboBox _bandComboBox;
        private CheckBox _onlyOnlineCheckBox;
        private TextBlock _statusText;
        private ListBox _sdrListBox;
        private WebView2 _sdrWebView;
        private TextBlock _browserStatusText;
        private Button _btnToggleProtocol;
        private string _currentUrl = "";
        private bool _triedProtocolFallback = false;
        private bool _webViewConfigured = false;
        private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };

        public MainWindow()
        {
            InitializeComponent();
            BuildInterface();
            _ = LoadAllGlobalNetworksAsync();
        }

        private void BuildInterface()
        {
            Title = "SDR Explorer - Directorio Mundial en Vivo (HTTP / HTTPS)";
            Width = 1380;
            Height = 840;
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E1E1E"));

            var mainGrid = new Grid();
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(365) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftBorder = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#252526")),
                Padding = new Thickness(15)
            };
            Grid.SetColumn(leftBorder, 0);

            var dockPanel = new DockPanel();

            var lblSearch = CreateLabel("Buscar:");
            DockPanel.SetDock(lblSearch, Dock.Top);

            _searchBox = new TextBox { Margin = new Thickness(0, 0, 0, 7), Padding = new Thickness(6) };
            _searchBox.TextChanged += (s, e) => ApplyFilters();
            DockPanel.SetDock(_searchBox, Dock.Top);

            var lblCountry = CreateLabel("País:");
            DockPanel.SetDock(lblCountry, Dock.Top);

            _countryComboBox = new ComboBox { Margin = new Thickness(0, 0, 0, 7), Padding = new Thickness(6) };
            _countryComboBox.SelectionChanged += CountryComboBox_SelectionChanged;
            DockPanel.SetDock(_countryComboBox, Dock.Top);

            var lblCommunity = CreateLabel("Comunidad Autónoma:");
            DockPanel.SetDock(lblCommunity, Dock.Top);

            _communityComboBox = new ComboBox { Margin = new Thickness(0, 0, 0, 7), Padding = new Thickness(6) };
            _communityComboBox.SelectionChanged += CommunityComboBox_SelectionChanged;
            DockPanel.SetDock(_communityComboBox, Dock.Top);

            var lblProvince = CreateLabel("Provincia:");
            DockPanel.SetDock(lblProvince, Dock.Top);

            _provinceComboBox = new ComboBox { Margin = new Thickness(0, 0, 0, 7), Padding = new Thickness(6) };
            _provinceComboBox.SelectionChanged += (s, e) => ApplyFilters();
            DockPanel.SetDock(_provinceComboBox, Dock.Top);

            var lblBand = CreateLabel("Banda / Servicio:");
            DockPanel.SetDock(lblBand, Dock.Top);

            var bandOptions = new ArrayList
            {
                "Todas las bandas",
                "HF (Onda Corta)",
                "VHF",
                "UHF",
                "PMR446",
                "Banda Aérea"
            };
            _bandComboBox = new ComboBox
            {
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(6),
                ItemsSource = bandOptions,
                SelectedIndex = 0
            };
            _bandComboBox.SelectionChanged += (s, e) => ApplyFilters();
            DockPanel.SetDock(_bandComboBox, Dock.Top);

            _onlyOnlineCheckBox = new CheckBox
            {
                Content = "Ocultar receptores Offline (caídos)",
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 8)
            };
            _onlyOnlineCheckBox.Checked += (s, e) => ApplyFilters();
            _onlyOnlineCheckBox.Unchecked += (s, e) => ApplyFilters();
            DockPanel.SetDock(_onlyOnlineCheckBox, Dock.Top);

            _statusText = new TextBlock
            {
                Text = "Cargando receptores mundiales...",
                Foreground = Brushes.LightSkyBlue,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            DockPanel.SetDock(_statusText, Dock.Top);

            _sdrListBox = new ListBox
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D2D30")),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };
            _sdrListBox.SelectionChanged += SdrListBox_SelectionChanged;

            var factoryStack = new FrameworkElementFactory(typeof(StackPanel));
            factoryStack.SetValue(StackPanel.MarginProperty, new Thickness(5));

            var rowHeader = new FrameworkElementFactory(typeof(StackPanel));
            rowHeader.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

            var dot = new FrameworkElementFactory(typeof(Ellipse));
            dot.SetValue(Ellipse.WidthProperty, 10.0);
            dot.SetValue(Ellipse.HeightProperty, 10.0);
            dot.SetValue(Ellipse.MarginProperty, new Thickness(0, 2, 8, 0));
            dot.SetValue(Ellipse.VerticalAlignmentProperty, VerticalAlignment.Top);
            dot.SetBinding(Ellipse.FillProperty, new Binding("StatusColor"));

            var factoryName = new FrameworkElementFactory(typeof(TextBlock));
            factoryName.SetBinding(TextBlock.TextProperty, new Binding("Name"));
            factoryName.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            factoryName.SetValue(TextBlock.FontSizeProperty, 13.0);
            factoryName.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            factoryName.SetValue(TextBlock.MaxWidthProperty, 295.0);

            rowHeader.AppendChild(dot);
            rowHeader.AppendChild(factoryName);

            var factoryMeta = new FrameworkElementFactory(typeof(TextBlock));
            factoryMeta.SetBinding(TextBlock.TextProperty, new Binding("MetaLabel"));
            factoryMeta.SetValue(TextBlock.ForegroundProperty, Brushes.LightGreen);
            factoryMeta.SetValue(TextBlock.FontSizeProperty, 11.0);
            factoryMeta.SetValue(TextBlock.MarginProperty, new Thickness(18, 2, 0, 0));

            factoryStack.AppendChild(rowHeader);
            factoryStack.AppendChild(factoryMeta);
            _sdrListBox.ItemTemplate = new DataTemplate { VisualTree = factoryStack };

            dockPanel.Children.Add(lblSearch);
            dockPanel.Children.Add(_searchBox);
            dockPanel.Children.Add(lblCountry);
            dockPanel.Children.Add(_countryComboBox);
            dockPanel.Children.Add(lblCommunity);
            dockPanel.Children.Add(_communityComboBox);
            dockPanel.Children.Add(lblProvince);
            dockPanel.Children.Add(_provinceComboBox);
            dockPanel.Children.Add(lblBand);
            dockPanel.Children.Add(_bandComboBox);
            dockPanel.Children.Add(_onlyOnlineCheckBox);
            dockPanel.Children.Add(_statusText);
            dockPanel.Children.Add(_sdrListBox);
            leftBorder.Child = dockPanel;

            var rightPanel = new DockPanel();
            Grid.SetColumn(rightPanel, 1);

            var topBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D2D30")),
                Height = 38
            };
            DockPanel.SetDock(topBar, Dock.Top);

            var btnReload = new Button
            {
                Content = "↻ Recargar",
                Margin = new Thickness(8, 5, 5, 5),
                Padding = new Thickness(10, 2, 10, 2)
            };
            btnReload.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_currentUrl))
                    NavigateToUrl(_currentUrl, false);
            };

            _btnToggleProtocol = new Button
            {
                Content = "🔒 Cambiar HTTP / HTTPS",
                Margin = new Thickness(5),
                Padding = new Thickness(10, 2, 10, 2)
            };
            _btnToggleProtocol.Click += (s, e) =>
            {
                if (string.IsNullOrEmpty(_currentUrl)) return;
                string toggled = ToggleHttpHttps(_currentUrl);
                NavigateToUrl(toggled, false);
            };
            var btnExternal = new Button
            {
                Content = "🌐 Abrir en navegador",
                Margin = new Thickness(5),
                Padding = new Thickness(10, 2, 10, 2)
            };
            btnExternal.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_currentUrl))
                    Process.Start(new ProcessStartInfo(_currentUrl) { UseShellExecute = true });
            };
            _browserStatusText = new TextBlock
            {
                Text = "Selecciona un receptor de la lista izquierda",
                Foreground = Brushes.LightGray,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            topBar.Children.Add(btnReload);
            topBar.Children.Add(_btnToggleProtocol);
            topBar.Children.Add(btnExternal);
            topBar.Children.Add(_browserStatusText);
            _sdrWebView = new WebView2();
            rightPanel.Children.Add(topBar);
            rightPanel.Children.Add(_sdrWebView);
            mainGrid.Children.Add(leftBorder);
            mainGrid.Children.Add(rightPanel);
            Content = mainGrid;
        }
        private string ToggleHttpHttps(string url)
        {
            string pHttps = "https" + "://";
            string pHttp = "http" + "://";
            if (url.StartsWith(pHttps, StringComparison.OrdinalIgnoreCase))
                return pHttp + url.Substring(pHttps.Length);
            if (url.StartsWith(pHttp, StringComparison.OrdinalIgnoreCase))
                return pHttps + url.Substring(pHttp.Length);
            return pHttp + url;
        }
        private TextBlock CreateLabel(string text) => new TextBlock
        {
            Text = text,
            Foreground = Brushes.White,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 2)
        };
        private async Task LoadAllGlobalNetworksAsync()
        {
            string protoHttp = "http" + "://";
            string protoHttps = "https" + "://";
            if (!_http.DefaultRequestHeaders.Contains("User-Agent"))
            {
                _http.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) SDRExplorer/2.0");
            }
            var master = new ArrayList();
            master.Add(new SdrNode
            {
                Name = "University of Twente WebSDR (Referencia Mundial HF)",
                Country = "Países Bajos",
                AutonomousCommunity = "Overijssel",
                Province = "Enschede",
                Url = protoHttp + "websdr.ewi.utwente.nl" + ":8901",
                BandsText = "HF (Onda Corta)"
            });
            await FetchKiwiNetworkAsync(master, protoHttp);
            await FetchClassicWebSdrAsync(master, protoHttp);
            await FetchRxTxTableAsync(master, protoHttps, "OpenWebRX");
            await FetchRxTxTableAsync(master, protoHttps, "Web-888");
            await FetchSdrListApiAsync(master, protoHttp, protoHttps);
            SdrNode[] finalArray = new SdrNode[master.Count];
            master.CopyTo(finalArray);
            _allReceivers = finalArray;
            var countryList = new ArrayList { "Todos los países" };
            foreach (var c in _allReceivers.Select(r => r.Country).Distinct().OrderBy(x => x))
            {
                countryList.Add(c);
            }
            _countryComboBox.ItemsSource = countryList;
            _countryComboBox.SelectedIndex = 0;
            UpdateCommunityComboBox();
            UpdateProvinceComboBox();
            ApplyFilters();
        }
        private void AddIfUnique(ArrayList master, SdrNode node)
        {
            string cleanIncoming = node.Url.TrimEnd('/').ToLowerInvariant();
            foreach (SdrNode existing in master)
            {
                if (existing.Url.TrimEnd('/').ToLowerInvariant() == cleanIncoming) return;
            }
            master.Add(node);
        }
        private async Task FetchKiwiNetworkAsync(ArrayList master, string protoHttp)
        {
            try
            {
                _statusText.Text = "Cargando red mundial KiwiSDR...";
                string jsUrl = protoHttp + "rx.linkfanel.net" + "/kiwisdr_com.js";
                string jsText = await _http.GetStringAsync(jsUrl);
                int startIdx = jsText.IndexOf('[');
                int endIdx = jsText.LastIndexOf(']');
                if (startIdx >= 0 && endIdx > startIdx)
                {
                    string jsonArray = jsText.Substring(startIdx, endIdx - startIdx + 1);
                    var options = new JsonDocumentOptions { AllowTrailingCommas = true };
                    using var doc = JsonDocument.Parse(jsonArray, options);
                    foreach (var rx in doc.RootElement.EnumerateArray())
                    {
                        if (rx.ValueKind != JsonValueKind.Object) continue;
                        string offline = rx.TryGetProperty("offline", out var off) ? off.ToString() : "no";
                        if (offline == "yes" || offline == "true") continue;
                        string name = rx.TryGetProperty("name", out var n) ? n.GetString() : "KiwiSDR";
                        string url = rx.TryGetProperty("url", out var u) ? u.GetString() : "";
                        string loc = rx.TryGetProperty("loc", out var l) ? l.GetString() : "";
                        string grid = rx.TryGetProperty("grid", out var g) ? g.GetString() : "";
                        if (string.IsNullOrWhiteSpace(url)) continue;
                        string country = DetectGlobalCountry(loc, name, url, grid);
                        string community = DetectCommunity(country, loc, name, grid);
                        string province = DetectProvince(country, loc, name, grid);
                        AddIfUnique(master, new SdrNode
                        {
                            Name = string.IsNullOrWhiteSpace(loc) ? name : $"{name} ({loc})",
                            Country = country,
                            AutonomousCommunity = community,
                            Province = province,
                            Url = url,
                            BandsText = "HF (Onda Corta)"
                        });
                    }
                }
            }
            catch { }
        }
        private async Task FetchClassicWebSdrAsync(ArrayList master, string protoHttp)
        {
            try
            {
                _statusText.Text = $"Cargados {master.Count} nodos. Añadiendo WebSDR.org...";
                string wsUrl = protoHttp + "websdr.org" + "/";
                string html = await _http.GetStringAsync(wsUrl);
                string[] blocks = html.Split(new[] { "href=" }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string b in blocks)
                {
                    if (b.Length < 10) continue;
                    char quote = b[0];
                    if (quote != (char)34 && quote != (char)39) continue;
                    int endQuote = b.IndexOf(quote, 1);
                    if (endQuote <= 5) continue;
                    string url = b.Substring(1, endQuote - 1);
                    if (!url.StartsWith("http")) continue;
                    if (url.Contains("websdr.org") || url.Contains("google") || url.Contains("wikipedia")) continue;
                    string snippet = StripHtmlTags(b.Substring(endQuote + 1, Math.Min(350, b.Length - endQuote - 1)));
                    string title = snippet.Split('\n').FirstOrDefault()?.Trim() ?? url;
                    if (title.Length > 85) title = title.Substring(0, 85) + "...";
                    string country = DetectGlobalCountry(snippet, title, url, "");
                    string community = DetectCommunity(country, snippet, title, "");
                    string province = DetectProvince(country, snippet, title, "");
                    AddIfUnique(master, new SdrNode
                    {
                        Name = string.IsNullOrWhiteSpace(title) ? url : title,
                        Country = country,
                        AutonomousCommunity = community,
                        Province = province,
                        Url = url,
                        BandsText = ParseTextBandsString(snippet + " HF")
                    });
                }
            }
            catch { }
        }
        private async Task FetchRxTxTableAsync(ArrayList master, string protoHttps, string sdrType)
        {
            try
            {
                _statusText.Text = $"Cargados {master.Count} nodos. Añadiendo {sdrType}...";
                string rxTxUrl = protoHttps + "rx-tx.info" + $"/table-sdr-points?band=All&country=All&type={sdrType}";
                string html = await _http.GetStringAsync(rxTxUrl);
                string[] rows = html.Split(new[] { "<tr" }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string row in rows)
                {
                    int hrefIdx = row.IndexOf("href=");
                    if (hrefIdx < 0 || row.Length < hrefIdx + 12) continue;
                    char quote = row[hrefIdx + 5];
                    if (quote != (char)34 && quote != (char)39) continue;
                    int urlStart = hrefIdx + 6;
                    int urlEnd = row.IndexOf(quote, urlStart);
                    if (urlEnd <= urlStart) continue;
                    string url = row.Substring(urlStart, urlEnd - urlStart);
                    if (!url.StartsWith("http") || url.Contains("rx-tx.info")) continue;
                    string[] cols = row.Split(new[] { "<td" }, StringSplitOptions.RemoveEmptyEntries);
                    if (cols.Length < 6) continue;
                    string title = StripHtmlTags("<td" + cols[2]);
                    string bandText = StripHtmlTags("<td" + cols[3]);
                    string rawCountry = StripHtmlTags("<td" + cols[4]);
                    string city = StripHtmlTags("<td" + cols[5]);
                    string country = DetectGlobalCountry(rawCountry, title, url, "");
                    string community = DetectCommunity(country, city, title, "");
                    string province = DetectProvince(country, city, title, "");
                    AddIfUnique(master, new SdrNode
                    {
                        Name = string.IsNullOrWhiteSpace(city) ? title : $"{title} ({city})",
                        Country = country,
                        AutonomousCommunity = community,
                        Province = province,
                        Url = url,
                        BandsText = ParseTextBandsString(bandText)
                    });
                }
            }
            catch { }
        }
        private async Task FetchSdrListApiAsync(ArrayList master, string protoHttp, string protoHttps)
        {
            try
            {
                string apiUrl = protoHttps + "sdr-list.xyz" + "/api/v1/receivers";
                string json = await _http.GetStringAsync(apiUrl);
                using var doc = JsonDocument.Parse(json);
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    string name = item.TryGetProperty("name", out var n) ? n.GetString() : "PhantomSDR";
                    string host = item.TryGetProperty("hostname", out var h) ? h.GetString() : "";
                    int port = item.TryGetProperty("port", out var p) ? p.GetInt32() : 8073;
                    string grid = item.TryGetProperty("grid_locator", out var g) ? g.GetString() : "";
                    if (string.IsNullOrWhiteSpace(host)) continue;
                    string url = host.StartsWith("http") ? host : $"{protoHttp}{host}:{port}";
                    string country = DetectGlobalCountry("", name, url, grid);
                    string community = DetectCommunity(country, "", name, grid);
                    string province = DetectProvince(country, "", name, grid);
                    AddIfUnique(master, new SdrNode
                    {
                        Name = name,
                        Country = country,
                        AutonomousCommunity = community,
                        Province = province,
                        Url = url,
                        BandsText = "HF (Onda Corta) · VHF"
                    });
                }
            }
            catch { }
        }
        private string StripHtmlTags(string html)
        {
            var sb = new System.Text.StringBuilder(html.Length);
            bool inside = false;
            foreach (char let in html)
            {
                if (let == '<') { inside = true; continue; }
                if (let == '>') { inside = false; continue; }
                if (!inside) sb.Append(let);
            }
            return System.Net.WebUtility.HtmlDecode(sb.ToString()).Trim();
        }
        private string ParseTextBandsString(string text)
        {
            var bands = new ArrayList();
            string upper = (text ?? "").ToUpperInvariant();
            if (upper.Contains("HF") || upper.Contains("MF") || upper.Contains("LF") || upper.Contains("80M") || upper.Contains("40M") || upper.Contains("20M")) bands.Add("HF (Onda Corta)");
            if (upper.Contains("VHF") || upper.Contains("144") || upper.Contains("145") || upper.Contains("2M")) bands.Add("VHF");
            if (upper.Contains("UHF") || upper.Contains("433") || upper.Contains("430") || upper.Contains("446") || upper.Contains("70CM")) bands.Add("UHF");
            if (upper.Contains("446") || upper.Contains("PMR")) bands.Add("PMR446");
            if (upper.Contains("AIR") || upper.Contains("118") || upper.Contains("121") || upper.Contains("136")) bands.Add("Banda Aérea");
            if (bands.Count == 0) bands.Add("HF (Onda Corta)");
            string[] arr = new string[bands.Count];
            bands.CopyTo(arr);
            return string.Join(" · ", arr);
        }
        private string DetectGlobalCountry(string loc, string name, string url, string grid = "")
        {
            string combined = $"{loc} {name} {url}".ToUpperInvariant();
            string g = (grid ?? "").ToUpperInvariant();
            string host = "";
            try { host = new Uri(url).Host.ToLowerInvariant(); } catch { }
            if (combined.Contains("SPAIN") || combined.Contains("ESPAÑA") || combined.Contains("ESPANA") ||
            combined.Contains("CATALUNYA") || combined.Contains("CATALUÑA") || combined.Contains("GALICIA") ||
            combined.Contains("ANDALUCIA") || combined.Contains("ANDALUCÍA") || combined.Contains("EUSKADI") ||
            combined.Contains("MADRID") || combined.Contains("BARCELONA") || combined.Contains("VALENCIA") ||
            combined.Contains("SEVILLA") || combined.Contains("MALAGA") || combined.Contains("MÁLAGA") ||
            combined.Contains("ALICANTE") || combined.Contains("BILBAO") || combined.Contains("ZARAGOZA") ||
            combined.Contains("MURCIA") || combined.Contains("ASTURIAS") || combined.Contains("VIGO") ||
            combined.Contains("CORUÑA") || combined.Contains("MALLORCA") || combined.Contains("TENERIFE") ||
            combined.Contains("GRAN CANARIA") || combined.Contains("GIRONA") || combined.Contains("TARRAGONA") ||
            combined.Contains("LLEIDA") || combined.Contains("CADIZ") || combined.Contains("GRANADA") ||
            host.EndsWith(".es"))
            {
                return "España";
            }
            for (int d = 1; d <= 9; d++)
            {
                if (combined.Contains($"EA{d}") || combined.Contains($"EB{d}") || combined.Contains($"EC{d}"))
                    return "España";
            }
            if (g.StartsWith("IN5") || g.StartsWith("IN6") || g.StartsWith("IN7") || g.StartsWith("IN8") || g.StartsWith("IN9") ||
            g.StartsWith("IM6") || g.StartsWith("IM7") || g.StartsWith("IM8") || g.StartsWith("IM9") ||
            g.StartsWith("JN0") || g.StartsWith("JN11") || g.StartsWith("JN12") || g.StartsWith("IL17") || g.StartsWith("IL18") || g.StartsWith("IL28"))
            {
                return "España";
            }
            if (combined.Contains("UNITED STATES") || combined.Contains("USA") || combined.Contains(", US") || host.EndsWith(".us") || host.EndsWith(".edu")) return "Estados Unidos";
            if (combined.Contains("UNITED KINGDOM") || combined.Contains("ENGLAND") || combined.Contains("SCOTLAND") || combined.Contains("WALES") || host.EndsWith(".uk")) return "Reino Unido";
            if (combined.Contains("GERMANY") || combined.Contains("DEUTSCHLAND") || host.EndsWith(".de")) return "Alemania";
            if (combined.Contains("FRANCE") || combined.Contains("FRANCIA") || host.EndsWith(".fr")) return "Francia";
            if (combined.Contains("ITALY") || combined.Contains("ITALIA") || host.EndsWith(".it")) return "Italia";
            if (combined.Contains("NETHERLANDS") || combined.Contains("HOLLAND") || host.EndsWith(".nl")) return "Países Bajos";
            if (combined.Contains("SWITZERLAND") || combined.Contains("SUIZA") || host.EndsWith(".ch")) return "Suiza";
            if (combined.Contains("AUSTRIA") || host.EndsWith(".at")) return "Austria";
            if (combined.Contains("BELGIUM") || combined.Contains("BÉLGICA") || host.EndsWith(".be")) return "Bélgica";
            if (combined.Contains("PORTUGAL") || host.EndsWith(".pt")) return "Portugal";
            if (combined.Contains("SWEDEN") || combined.Contains("SUECIA") || host.EndsWith(".se")) return "Suecia";
            if (combined.Contains("NORWAY") || combined.Contains("NORUEGA") || host.EndsWith(".no")) return "Noruega";
            if (combined.Contains("FINLAND") || combined.Contains("FINLANDIA") || host.EndsWith(".fi")) return "Finlandia";
            if (combined.Contains("DENMARK") || combined.Contains("DINAMARCA") || host.EndsWith(".dk")) return "Dinamarca";
            if (combined.Contains("POLAND") || combined.Contains("POLONIA") || host.EndsWith(".pl")) return "Polonia";
            if (combined.Contains("CZECH") || host.EndsWith(".cz")) return "República Checa";
            if (combined.Contains("GREECE") || combined.Contains("GRECIA") || host.EndsWith(".gr")) return "Grecia";
            if (combined.Contains("RUSSIA") || combined.Contains("RUSIA") || host.EndsWith(".ru")) return "Rusia";
            if (combined.Contains("UKRAINE") || combined.Contains("UCRANIA") || host.EndsWith(".ua")) return "Ucrania";
            if (combined.Contains("JAPAN") || combined.Contains("JAPÓN") || host.EndsWith(".jp")) return "Japón";
            if (combined.Contains("CHINA") || host.EndsWith(".cn")) return "China";
            if (combined.Contains("SOUTH KOREA") || combined.Contains("KOREA") || host.EndsWith(".kr")) return "Corea del Sur";
            if (combined.Contains("TAIWAN") || host.EndsWith(".tw")) return "Taiwán";
            if (combined.Contains("INDIA") || host.EndsWith(".in")) return "India";
            if (combined.Contains("AUSTRALIA") || host.EndsWith(".au")) return "Australia";
            if (combined.Contains("NEW ZEALAND") || combined.Contains("NUEVA ZELANDA") || host.EndsWith(".nz")) return "Nueva Zelanda";
            if (combined.Contains("CANADA") || combined.Contains("CANADÁ") || host.EndsWith(".ca")) return "Canadá";
            if (combined.Contains("MEXICO") || combined.Contains("MÉXICO") || host.EndsWith(".mx")) return "México";
            if (combined.Contains("BRAZIL") || combined.Contains("BRASIL") || host.EndsWith(".br")) return "Brasil";
            if (combined.Contains("ARGENTINA") || host.EndsWith(".ar")) return "Argentina";
            if (combined.Contains("CHILE") || host.EndsWith(".cl")) return "Chile";
            if (combined.Contains("COLOMBIA") || host.EndsWith(".co")) return "Colombia";
            if (combined.Contains("PERU") || combined.Contains("PERÚ") || host.EndsWith(".pe")) return "Perú";
            if (combined.Contains("URUGUAY") || host.EndsWith(".uy")) return "Uruguay";
            if (combined.Contains("SOUTH AFRICA") || combined.Contains("SUDÁFRICA") || host.EndsWith(".za")) return "Sudáfrica";
            if (combined.Contains("ICELAND") || combined.Contains("ISLANDIA") || host.EndsWith(".is")) return "Islandia";
            if (combined.Contains("IRELAND") || combined.Contains("IRLANDA") || host.EndsWith(".ie")) return "Irlanda";
            if (combined.Contains("HUNGARY") || combined.Contains("HUNGRÍA") || host.EndsWith(".hu")) return "Hungría";
            if (combined.Contains("ROMANIA") || combined.Contains("RUMANÍA") || host.EndsWith(".ro")) return "Rumanía";
            if (combined.Contains("TURKEY") || combined.Contains("TURQUÍA") || host.EndsWith(".tr")) return "Turquía";
            if (combined.Contains("ISRAEL") || host.EndsWith(".il")) return "Israel";
            if (combined.Contains("THAILAND") || combined.Contains("TAILANDIA") || host.EndsWith(".th")) return "Tailandia";
            if (!string.IsNullOrWhiteSpace(loc) && loc.Contains(","))
            {
                string rawCountry = loc.Split(',').Last().Trim();
                if (rawCountry.Length >= 3 && rawCountry.Length <= 25) return rawCountry;
            }
            return "Otros / Sin especificar";
        }
        private string DetectCommunity(string country, string loc, string name, string grid)
        {
            string upper = $"{name} {loc}".ToUpperInvariant();
            string g = (grid ?? "").ToUpperInvariant();
            if (country == "España")
            {
                if (upper.Contains("BARCELONA") || upper.Contains("GIRONA") || upper.Contains("TARRAGONA") || upper.Contains("LLEIDA") || upper.Contains("CATALUNYA") || upper.Contains("CATALUÑA") || upper.Contains("EA3") || g.StartsWith("JN11") || g.StartsWith("JN12") || g.StartsWith("JN01") || g.StartsWith("JN02"))
                    return "Cataluña";
                if (upper.Contains("MADRID") || upper.Contains("EA4") || g.StartsWith("IN80"))
                    return "Comunidad de Madrid";
                if (upper.Contains("SEVILLA") || upper.Contains("MALAGA") || upper.Contains("MÁLAGA") || upper.Contains("CADIZ") || upper.Contains("GRANADA") || upper.Contains("CORDOBA") || upper.Contains("ALMERIA") || upper.Contains("HUELVA") || upper.Contains("JAEN") || upper.Contains("ANDALUCIA"))
                    return "Andalucía";
                if (upper.Contains("VALENCIA") || upper.Contains("ALICANTE") || upper.Contains("CASTELLON"))
                    return "Comunidad Valenciana";
                if (upper.Contains("CORUÑA") || upper.Contains("PONTEVEDRA") || upper.Contains("VIGO") || upper.Contains("LUGO") || upper.Contains("OURENSE") || upper.Contains("GALICIA") || upper.Contains("EA1"))
                    return "Galicia";
                if (upper.Contains("BILBAO") || upper.Contains("BIZKAIA") || upper.Contains("GIPUZKOA") || upper.Contains("SAN SEBASTIAN") || upper.Contains("VITORIA") || upper.Contains("ALAVA"))
                    return "País Vasco";
                if (upper.Contains("ZARAGOZA") || upper.Contains("HUESCA") || upper.Contains("TERUEL") || upper.Contains("ARAGON"))
                    return "Aragón";
                if (upper.Contains("ASTURIAS") || upper.Contains("OVIEDO") || upper.Contains("GIJON"))
                    return "Principado de Asturias";
                if (upper.Contains("SANTANDER") || upper.Contains("CANTABRIA"))
                    return "Cantabria";
                if (upper.Contains("PAMPLONA") || upper.Contains("NAVARRA"))
                    return "Comunidad Foral de Navarra";
                if (upper.Contains("LOGROÑO") || upper.Contains("RIOJA"))
                    return "La Rioja";
                if (upper.Contains("MURCIA") || upper.Contains("CARTAGENA"))
                    return "Región de Murcia";
                if (upper.Contains("BALEARES") || upper.Contains("MALLORCA") || upper.Contains("IBIZA") || upper.Contains("MENORCA"))
                    return "Illes Balears";
                if (upper.Contains("CANARIAS") || upper.Contains("TENERIFE") || upper.Contains("GRAN CANARIA") || upper.Contains("LAS PALMAS"))
                    return "Canarias";
                if (upper.Contains("BADAJOZ") || upper.Contains("CACERES") || upper.Contains("EXTREMADURA"))
                    return "Extremadura";
                if (upper.Contains("VALLADOLID") || upper.Contains("SALAMANCA") || upper.Contains("LEON") || upper.Contains("BURGOS"))
                    return "Castilla y León";
                if (upper.Contains("TOLEDO") || upper.Contains("ALBACETE") || upper.Contains("CIUDAD REAL") || upper.Contains("CUENCA") || upper.Contains("GUADALAJARA"))
                    return "Castilla-La Mancha";
            }
            if (!string.IsNullOrWhiteSpace(loc) && loc.Contains(","))
            {
                string[] parts = loc.Split(',');
                if (parts.Length > 2 && parts[1].Trim().Length >= 2) return parts[1].Trim();
            }
            return "Todas / General";
        }
        private string DetectProvince(string country, string loc, string name, string grid)
        {
            string upper = $"{name} {loc}".ToUpperInvariant();
            string g = (grid ?? "").ToUpperInvariant();
            if (country == "España")
            {
                if (upper.Contains("BARCELONA") || upper.Contains("SABADELL") || upper.Contains("TERRASSA") || upper.Contains("BADALONA") || upper.Contains("MATARO") || upper.Contains("BAIX LLOBREGAT") || upper.Contains("SANT FELIU") || upper.Contains("SANTA COLOMA") || g.StartsWith("JN11")) return "Barcelona";
                if (upper.Contains("GIRONA") || upper.Contains("GERONA") || upper.Contains("FIGUERES") || g.StartsWith("JN12")) return "Girona";
                if (upper.Contains("TARRAGONA") || upper.Contains("REUS") || upper.Contains("TORTOSA") || g.StartsWith("JN01")) return "Tarragona";
                if (upper.Contains("LLEIDA") || upper.Contains("LERIDA") || g.StartsWith("JN02")) return "Lleida";
                if (upper.Contains("MADRID") || upper.Contains("ALCALA") || upper.Contains("GETAFE") || g.StartsWith("IN80")) return "Madrid";
                if (upper.Contains("SEVILLA")) return "Sevilla";
                if (upper.Contains("MALAGA") || upper.Contains("MÁLAGA")) return "Málaga";
                if (upper.Contains("CADIZ") || upper.Contains("CÁDIZ")) return "Cádiz";
                if (upper.Contains("GRANADA")) return "Granada";
                if (upper.Contains("VALENCIA")) return "Valencia";
                if (upper.Contains("ALICANTE") || upper.Contains("ELCHE")) return "Alicante";
                if (upper.Contains("CASTELLON") || upper.Contains("CASTELLÓN")) return "Castellón";
                if (upper.Contains("CORUÑA") || upper.Contains("SANTIAGO")) return "A Coruña";
                if (upper.Contains("PONTEVEDRA") || upper.Contains("VIGO")) return "Pontevedra";
                if (upper.Contains("BILBAO") || upper.Contains("BIZKAIA")) return "Bizkaia";
                if (upper.Contains("SAN SEBASTIAN") || upper.Contains("GIPUZKOA")) return "Gipuzkoa";
                if (upper.Contains("ZARAGOZA")) return "Zaragoza";
                if (upper.Contains("ASTURIAS") || upper.Contains("OVIEDO") || upper.Contains("GIJON")) return "Asturias";
                if (upper.Contains("MURCIA")) return "Murcia";
                if (upper.Contains("MALLORCA") || upper.Contains("BALEARES")) return "Illes Balears";
                if (upper.Contains("TENERIFE") || upper.Contains("GRAN CANARIA") || upper.Contains("CANARIAS")) return "Canarias";
            }
            if (!string.IsNullOrWhiteSpace(loc) && loc.Contains(","))
            {
                string city = loc.Split(',')[0].Trim();
                if (city.Length >= 2 && city.Length <= 30) return city;
            }
            return "General";
        }
        private void CountryComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateCommunityComboBox();
            UpdateProvinceComboBox();
            ApplyFilters();
        }
        private void CommunityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateProvinceComboBox();
            ApplyFilters();
        }
        private void UpdateCommunityComboBox()
        {
            if (_countryComboBox == null || _communityComboBox == null) return;
            string selectedCountry = _countryComboBox.SelectedItem?.ToString() ?? "Todos los países";
            var communities = new ArrayList { "Todas las comunidades" };
            var matching = selectedCountry == "Todos los países"
            ? _allReceivers
            : _allReceivers.Where(r => r.Country == selectedCountry);
            foreach (var com in matching.Select(r => r.AutonomousCommunity).Distinct().OrderBy(x => x))
            {
                communities.Add(com);
            }
            _communityComboBox.ItemsSource = communities;
            _communityComboBox.SelectedIndex = 0;
        }
        private void UpdateProvinceComboBox()
        {
            if (_countryComboBox == null || _communityComboBox == null || _provinceComboBox == null) return;
            string selectedCountry = _countryComboBox.SelectedItem?.ToString() ?? "Todos los países";
            string selectedCommunity = _communityComboBox.SelectedItem?.ToString() ?? "Todas las comunidades";
            var provinces = new ArrayList { "Todas las provincias" };
            var matching = _allReceivers.Where(r =>
            (selectedCountry == "Todos los países" || r.Country == selectedCountry) &&
            (selectedCommunity == "Todas las comunidades" || r.AutonomousCommunity == selectedCommunity)
            );
            foreach (var prov in matching.Select(r => r.Province).Distinct().OrderBy(x => x))
            {
                provinces.Add(prov);
            }
            _provinceComboBox.ItemsSource = provinces;
            _provinceComboBox.SelectedIndex = 0;
        }
        private void ApplyFilters(bool runHealthCheck = true)
        {
            if (_countryComboBox == null || _communityComboBox == null || _provinceComboBox == null || _bandComboBox == null) return;
            string country = _countryComboBox.SelectedItem?.ToString() ?? "Todos los países";
            string community = _communityComboBox.SelectedItem?.ToString() ?? "Todas las comunidades";
            string province = _provinceComboBox.SelectedItem?.ToString() ?? "Todas las provincias";
            string band = _bandComboBox.SelectedItem?.ToString() ?? "Todas las bandas";
            bool onlyOnline = _onlyOnlineCheckBox?.IsChecked == true;
            string query = (_searchBox.Text ?? "").Trim().ToLowerInvariant();
            var filtered = _allReceivers.Where(r =>
            (country == "Todos los países" || r.Country == country) &&
            (community == "Todas las comunidades" || r.AutonomousCommunity == community) &&
            (province == "Todas las provincias" || r.Province == province) &&
            (band == "Todas las bandas" || r.BandsText.Contains(band)) &&
            (!onlyOnline || r.IsOnline != false) &&
            (string.IsNullOrEmpty(query) || r.Name.ToLowerInvariant().Contains(query) || r.Country.ToLowerInvariant().Contains(query) || r.AutonomousCommunity.ToLowerInvariant().Contains(query) || r.Province.ToLowerInvariant().Contains(query))
            ).ToArray();
            _sdrListBox.ItemsSource = filtered;
            _statusText.Text = $"Mostrando {filtered.Length} de {_allReceivers.Length} receptores";
            if (runHealthCheck)
            {
                _ = CheckReceiversHealthAsync(filtered);
            }
        }
        private async Task CheckReceiversHealthAsync(IEnumerable nodesList)
        {
            int checkedCount = 0;
            foreach (SdrNode node in nodesList)
            {
                if (node.IsOnline != null) continue;
                if (checkedCount >= 40) break;
                checkedCount++;
                _ = Task.Run(async () =>
                {
                    bool alive = false;
                    try
                    {
                        var uri = new Uri(node.Url);
                        int port = uri.Port > 0 ? uri.Port : (uri.Scheme == "https" ? 443 : 80);
                        using var tcp = new TcpClient();
                        var connectTask = tcp.ConnectAsync(uri.Host, port);
                        var finished = await Task.WhenAny(connectTask, Task.Delay(2500));
                        alive = (finished == connectTask && tcp.Connected);
                    }
                    catch
                    {
                        alive = false;
                    }
                    Dispatcher.Invoke(() =>
                    {
                        node.IsOnline = alive;
                        node.StatusColor = alive ? Brushes.LimeGreen : Brushes.Tomato;
                        if (_onlyOnlineCheckBox?.IsChecked == true && !alive)
                        {
                            ApplyFilters(false);
                        }
                    });
                });
            }
            await Task.CompletedTask;
        }
        private async Task InitializePermissiveWebViewAsync()
        {
            if (_webViewConfigured) return;
            string args = "--allow-running-insecure-content " +
            "--ignore-certificate-errors " +
            "--ignore-ssl-errors=yes " +
            "--disable-web-security " +
            "--disable-features=HttpsUpgrades,AutoupgradeMixedContent,BlockInsecurePrivateNetworkRequests,HttpsFirstBalancedModeAutoEnable " +
            "--autoplay-policy=no-user-gesture-required " +
            "--use-gl=angle --use-angle=d3d11 " +
            "--explicitly-allowed-ports=8073,8074,8075,8076,8080,8081,8088,8090,8095,8901,8902,9000";
            var options = new CoreWebView2EnvironmentOptions(args);
            var env = await CoreWebView2Environment.CreateAsync(null, null, options);
            await _sdrWebView.EnsureCoreWebView2Async(env);
            _sdrWebView.CoreWebView2.Settings.UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
            _sdrWebView.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = true;
            _sdrWebView.CoreWebView2.Settings.IsScriptEnabled = true;
            _sdrWebView.CoreWebView2.Settings.IsWebMessageEnabled = true;
            _sdrWebView.CoreWebView2.ServerCertificateErrorDetected += (sender, argsCert) =>
            {
                argsCert.Action = CoreWebView2ServerCertificateErrorAction.AlwaysAllow;
            };
            _sdrWebView.NavigationCompleted += OnWebNavigationCompleted;
            _webViewConfigured = true;
        }
        private async void NavigateToUrl(string url, bool allowFallback)
        {
            _currentUrl = url;
            _triedProtocolFallback = !allowFallback;
            _browserStatusText.Text = $"Conectando: {_currentUrl}";
            _browserStatusText.Foreground = Brushes.LightSkyBlue;
            await InitializePermissiveWebViewAsync();
            _sdrWebView.CoreWebView2.Navigate(_currentUrl);
        }
        private void SdrListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_sdrListBox.SelectedItem is SdrNode selectedSdr)
            {
                NavigateToUrl(selectedSdr.Url, true);
            }
        }
        private void OnWebNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess)
            {
                _browserStatusText.Text = $"Conectado: {_currentUrl}";
                _browserStatusText.Foreground = Brushes.LightGreen;
            }
            else if (!_triedProtocolFallback && !string.IsNullOrEmpty(_currentUrl))
            {
                string altUrl = ToggleHttpHttps(_currentUrl);
                _browserStatusText.Text = $"Reintentando con {altUrl}...";
                _browserStatusText.Foreground = Brushes.Gold;
                NavigateToUrl(altUrl, false);
            }
            else
            {
                _browserStatusText.Text = $"No responde ({e.WebErrorStatus}). Prueba 'Cambiar HTTP/HTTPS' o 'Abrir en navegador'.";
                _browserStatusText.Foreground = Brushes.OrangeRed;
            }
        }
    }
}