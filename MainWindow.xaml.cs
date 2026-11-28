using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using Point = System.Windows.Point;

namespace RADYJKO;

public partial class MainWindow : Window
{
    private readonly AudioPlayer _player = new();
    private readonly StreamRecorder _recorder = new();
    private readonly SleepTimer _sleepTimer = new();
    private readonly DiscordRpcService _discordRpc = new();
    private readonly WebRemoteServer _webRemote = new();
    private readonly GlobalHotkeys _hotkeys = new();
    private readonly WindowsSmtcService _smtc = new();
    private readonly UserSettings _settings = new();
    private readonly DispatcherTimer _alarmTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer _timeShiftUiTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _marqueeTimer = new() { Interval = TimeSpan.FromMilliseconds(35) };
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    private string _lastAlarmTriggeredMinute = string.Empty;
    private string _lastDvrTriggeredMinute = string.Empty;
    private double _marqueeOffset = 0;
    private bool _isSnapping = false;

    private ObservableCollection<Station> _favorites = new();
    private ObservableCollection<HistoryEntry> _history = new();
    private ObservableCollection<HistoryEntry> _likedTracks = new();
    private ObservableCollection<ScheduledRecording> _schedules = new();
    private ObservableCollection<CustomEqPreset> _userPresets = new();
    private ObservableCollection<PodcastFeed> _podcastFeeds = new();
    private ObservableCollection<PodcastEpisode> _podcastEpisodes = new();

    private Station? _currentStation;
    private string _currentTrack = string.Empty;
    private string? _currentCoverUrl;
    private bool _isToolsDrawerOpen = false;
    private MicroWindow? _microWindow;
    private BitmapImage? _currentCover;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private bool _isInitializing = true;
    private float _previousVolume = 0.75f;
    private bool _isMuted = false;

    public MainWindow()
    {
        _settings = SettingsManager.Load();
        InitializeComponent();

        try
        {
            // _settings już wczytane przed InitializeComponent()
            ChkAlarmEnabled.IsChecked = _settings.AlarmEnabled;
            TxtAlarmTime.Text = string.IsNullOrWhiteSpace(_settings.AlarmTime) ? "07:00" : _settings.AlarmTime;
            ChkDvrAutoSplit.IsChecked = _settings.DvrAutoSplitTracks;
            _recorder.AutoSplitOnTrackChange = _settings.DvrAutoSplitTracks;
            ChkAutostart.IsChecked = _settings.AutostartEnabled;
            ChkResumeStartup.IsChecked = _settings.ResumeOnStartup;
            ChkNightCompressor.IsChecked = _settings.EnableNightCompressor;
            ChkAlwaysOnTop.IsChecked = _settings.AlwaysOnTop;
            ChkEdgeSnap.IsChecked = _settings.EnableEdgeSnap;
            TxtCustomChassisHex.Text = _settings.CustomChassisHex;
            TxtCustomLedHex.Text = _settings.CustomLedHex;

            Topmost = _settings.AlwaysOnTop;
            Opacity = Math.Clamp(_settings.WindowOpacity, 0.45, 1.0);
            SliderOpacity.Value = Opacity;
            TxtOpacityVal.Text = $"{(int)(Opacity * 100)}%";

            int langIdx = _settings.Language switch
            {
                "EN" => 1,
                "LT" => 2,
                "DE" => 3,
                _ => 0
            };

            ComboLangOptions.SelectedIndex = langIdx;
            ComboSkinOptions.SelectedIndex = Math.Clamp((int)_settings.SelectedSkin, 0, 3);

            // _isInitializing zostanie wyłączone po wczytaniu suwaków i przełączników
            ApplyLocalization(_settings.Language);
            ApplyWinampSkin(_settings.SelectedSkin);
            ApplyVisualizerMode(_settings.VisualizerMode, false);
            SetToolsDrawerState(_settings.IsToolsDrawerOpen, false);

            InitializeTray();
            InitializeWebRemote();
            InitializeSmtc();

            _favorites = new ObservableCollection<Station>(StationStorage.LoadFavorites());
            _schedules = new ObservableCollection<ScheduledRecording>(_settings.Schedules);
            _history = new ObservableCollection<HistoryEntry>(_settings.TrackHistory);
            _likedTracks = new ObservableCollection<HistoryEntry>(_settings.LikedTracks);
            _userPresets = new ObservableCollection<CustomEqPreset>(_settings.UserEqPresets);
            _podcastFeeds = new ObservableCollection<PodcastFeed>(_settings.PodcastFeeds);

            ListFavorites.ItemsSource = _favorites;
            ComboAlarmStation.ItemsSource = _favorites;
            ListHistory.ItemsSource = _history;
            ListLikedTracks.ItemsSource = _likedTracks;
            ListSchedules.ItemsSource = _schedules;
            ComboUserPresets.ItemsSource = _userPresets;
            ComboPodcastFeeds.ItemsSource = _podcastFeeds;
            ListPodcastEpisodes.ItemsSource = _podcastEpisodes;

            if (_podcastFeeds.Count > 0) ComboPodcastFeeds.SelectedIndex = 0;

            if (!string.IsNullOrEmpty(_settings.AlarmStationUrl))
                ComboAlarmStation.SelectedItem = _favorites.FirstOrDefault(s => s.StreamUrl == _settings.AlarmStationUrl);
            if (ComboAlarmStation.SelectedItem == null && _favorites.Count > 0)
                ComboAlarmStation.SelectedIndex = 0;

            _player.SetVolume(_settings.Volume);
            SliderVolume.Value = _settings.Volume;

            SliderEq0.Value = _settings.EqGains[0];
            SliderEq1.Value = _settings.EqGains[1];
            SliderEq2.Value = _settings.EqGains[2];
            SliderEq3.Value = _settings.EqGains[3];
            SliderEq4.Value = _settings.EqGains[4];
            SliderEq5.Value = _settings.EqGains[5];
            SliderEq6.Value = _settings.EqGains[6];
            SliderEq7.Value = _settings.EqGains[7];
            SliderEq8.Value = _settings.EqGains[8];
            SliderEq9.Value = _settings.EqGains[9];
            SliderEq10.Value = _settings.EqGains[10];
            SliderEq11.Value = _settings.EqGains[11];

            for (int i = 0; i < 12; i++) _player.ApplyBandGain(i, _settings.EqGains[i]);

            _player.SetAutoLeveler(_settings.EnableAutoLeveler);
            _player.SetNightCompressor(_settings.EnableNightCompressor);
            ChkAutoLeveler.IsChecked = _settings.EnableAutoLeveler;
            ChkCoverArt.IsChecked = _settings.EnableCoverArt;

            _isInitializing = false;

            _player.PlaybackStateChanged += status => Dispatcher.Invoke(() => TxtStatus.Text = status);
            _player.TrackChanged += OnTrackChanged;
            _player.DiagnosticsChanged += diag => Dispatcher.Invoke(() =>
            {
                TxtDiagCodec.Text = diag.Codec;
                TxtDiagBitrate.Text = diag.Bitrate;
            });
            _player.SpectrumData += bands => Dispatcher.Invoke(() => UpdateVisualizer(bands));
            _player.WaveformData += wave => Dispatcher.Invoke(() => UpdateOscilloscope(wave));
            _player.VuMeterData += (l, r) => Dispatcher.Invoke(() =>
            {
                VuLeft.Value = Math.Clamp(l * 1.4, 0, 1);
                VuRight.Value = Math.Clamp(r * 1.4, 0, 1);
            });

            _recorder.RecordingStateChanged += (isRec, path) => Dispatcher.Invoke(() =>
            {
                if (isRec)
                {
                    BtnRecord.Content = "⏹ STOP";
                    BtnRecord.Foreground = Brushes.White;
                    BtnRecord.Background = Brushes.Red;
                    TxtRecordingIndicator.Text = "● REC";
                }
                else
                {
                    var pal = SkinManager.GetPalette(_settings.SelectedSkin, _settings.CustomChassisHex, _settings.CustomLedHex);
                    BtnRecord.Content = "⏺ REC";
                    BtnRecord.Foreground = Brushes.Red;
                    BtnRecord.Background = SkinManager.ToBrush(pal.ButtonBg);
                    TxtRecordingIndicator.Text = string.Empty;
                }
            });

            _sleepTimer.Tick += secs => Dispatcher.Invoke(() =>
            {
                if (secs > 0)
                {
                    var ts = TimeSpan.FromSeconds(secs);
                    TxtSleepStatus.Text = $"⏱ {ts.Minutes:D2}:{ts.Seconds:D2}";
                }
                else { TxtSleepStatus.Text = string.Empty; }
            });
            _sleepTimer.Elapsed += () => Dispatcher.Invoke(() =>
            {
                _player.Stop();
                BtnTogglePlay.Content = Localization.Get(_settings.Language, "Play");
            });

            _alarmTimer.Tick += SchedulerAndAlarm_Tick;
            _alarmTimer.Start();

            _timeShiftUiTimer.Tick += (s, e) => UpdateTimeShiftUi();
            _timeShiftUiTimer.Start();

            _marqueeTimer.Tick += MarqueeTimer_Tick;
            _marqueeTimer.Start();

            _statsTimer.Tick += StatsTimer_Tick;
            _statsTimer.Start();
            UpdateListeningStatsUi();

            Loaded += (s, e) =>
            {
                DwmHelper.ApplyWindowTheme(this, true);
                _hotkeys.Register(this);
                _hotkeys.OnPlayPause = TogglePlay;
                _hotkeys.OnNextStation = PlayNextStation;
                _hotkeys.OnPrevStation = PlayPrevStation;
                _hotkeys.OnPresetStation = idx => Dispatcher.Invoke(() =>
                {
                    if (idx >= 0 && idx < _favorites.Count) PlayStation(_favorites[idx]);
                });

                if (_settings.ResumeOnStartup && !string.IsNullOrEmpty(_settings.LastStationUrl))
                {
                    var last = _favorites.FirstOrDefault(st => st.StreamUrl == _settings.LastStationUrl);
                    if (last != null) PlayStation(last);
                }
            };
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Błąd interfejsu: " + ex.Message);
        }
    }

    // ==================== MARQUEE LED TICKER ====================
    private void MarqueeTimer_Tick(object? sender, EventArgs e)
    {
        double textW = TxtTrackInfo.ActualWidth;
        double canvasW = TickerCanvas.ActualWidth;
        if (canvasW <= 10 || textW <= canvasW)
        {
            _marqueeOffset = 0;
            Canvas.SetLeft(TxtTrackInfo, 0);
            return;
        }

        _marqueeOffset -= 1.25;
        if (_marqueeOffset < -textW - 20)
            _marqueeOffset = canvasW;

        Canvas.SetLeft(TxtTrackInfo, _marqueeOffset);
    }

    // ==================== MAGNETIC EDGE SNAPPING ====================
    private void Window_LocationChanged(object? sender, EventArgs e)
    {
        if (_isInitializing || _isSnapping || !_settings.EnableEdgeSnap || WindowState != WindowState.Normal)
            return;

        const double snapThreshold = 18.0;
        var area = SystemParameters.WorkArea;
        double newLeft = Left;
        double newTop = Top;

        if (Math.Abs(Left - area.Left) <= snapThreshold) newLeft = area.Left;
        else if (Math.Abs((Left + ActualWidth) - area.Right) <= snapThreshold) newLeft = area.Right - ActualWidth;

        if (Math.Abs(Top - area.Top) <= snapThreshold) newTop = area.Top;
        else if (Math.Abs((Top + ActualHeight) - area.Bottom) <= snapThreshold) newTop = area.Bottom - ActualHeight;

        if (Math.Abs(newLeft - Left) > 0.5 || Math.Abs(newTop - Top) > 0.5)
        {
            _isSnapping = true;
            Left = newLeft;
            Top = newTop;
            _isSnapping = false;
        }
    }

    // ==================== VISUALIZER MODES (FFT / OSCILLOSCOPE / ECO) ====================
    private void ApplyVisualizerMode(int mode, bool save = true)
    {
        _settings.VisualizerMode = mode % 3;
        SpectrumBarsGrid.Visibility = _settings.VisualizerMode == 0 ? Visibility.Visible : Visibility.Collapsed;
        OscilloscopeCanvas.Visibility = _settings.VisualizerMode == 1 ? Visibility.Visible : Visibility.Collapsed;
        VisualizerOffBox.Visibility = _settings.VisualizerMode == 2 ? Visibility.Visible : Visibility.Collapsed;

        if (save) SettingsManager.Save(_settings);
    }

    private void VisualizerContainer_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        ApplyVisualizerMode((_settings.VisualizerMode + 1) % 3, true);
    }

    private void MenuCycleVisualizer_Click(object sender, RoutedEventArgs e)
    {
        ApplyVisualizerMode((_settings.VisualizerMode + 1) % 3, true);
    }

    private void UpdateVisualizer(float[] bands)
    {
        if (_settings.VisualizerMode != 0 || bands.Length < 12) return;
        Bar0.Value = bands[0]; Bar1.Value = bands[1]; Bar2.Value = bands[2]; Bar3.Value = bands[3];
        Bar4.Value = bands[4]; Bar5.Value = bands[5]; Bar6.Value = bands[6]; Bar7.Value = bands[7];
        Bar8.Value = bands[8]; Bar9.Value = bands[9]; Bar10.Value = bands[10]; Bar11.Value = bands[11];
    }

    private void UpdateOscilloscope(float[] wave)
    {
        if (_settings.VisualizerMode != 1 || wave.Length == 0) return;
        double w = OscilloscopeCanvas.ActualWidth;
        double h = OscilloscopeCanvas.ActualHeight;
        if (w <= 10 || h <= 4) return;

        var pts = new PointCollection(wave.Length);
        double stepX = w / (wave.Length - 1);
        double midY = h / 2.0;

        for (int i = 0; i < wave.Length; i++)
        {
            double y = midY - (wave[i] * (midY - 2));
            pts.Add(new Point(i * stepX, Math.Clamp(y, 1, h - 1)));
        }
        OscilloscopeLine.Points = pts;
    }

    // ==================== LISTENING STATS ====================
    private void StatsTimer_Tick(object? sender, EventArgs e)
    {
        if (!_player.IsPlaying) return;
        _settings.TotalListeningSeconds += 5;
        string stName = _currentStation?.Name ?? "Radio";
        if (_settings.StationListeningSeconds.ContainsKey(stName))
            _settings.StationListeningSeconds[stName] += 5;
        else
            _settings.StationListeningSeconds[stName] = 5;

        if (_settings.TotalListeningSeconds % 30 == 0)
            SettingsManager.Save(_settings);

        UpdateListeningStatsUi();
    }

    private void UpdateListeningStatsUi()
    {
        var ts = TimeSpan.FromSeconds(_settings.TotalListeningSeconds);
        string timeStr = ts.TotalHours >= 1 ? $"{(int)ts.TotalHours}h {ts.Minutes}m" : $"{ts.Minutes}m {ts.Seconds}s";
        string topStation = _settings.StationListeningSeconds.Count > 0
            ? _settings.StationListeningSeconds.OrderByDescending(kv => kv.Value).First().Key
            : "brak";

        string topArtist = _history
            .Select(h => h.Track.Contains(" - ") ? h.Track.Split(" - ")[0].Trim() : "")
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .GroupBy(a => a)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefault() ?? "brak";

        TxtListeningStats.Text = $"📈 Czas z radiem: {timeStr} • Top stacja: {topStation} • Top artysta: {topArtist} • ❤️ {_likedTracks.Count}";
    }

    // ==================== SKINS (3 WINAMP + 4TH CUSTOM LED) ====================
    public void ApplyWinampSkin(WinampSkinType skin)
    {
        var p = SkinManager.GetPalette(skin, _settings.CustomChassisHex, _settings.CustomLedHex);
        _settings.SelectedSkin = skin;
        if (!_isInitializing) SettingsManager.Save(_settings);

        var winBg = SkinManager.ToBrush(p.WindowBg);
        var chassisBorder = SkinManager.ToBrush(p.ChassisBorder);
        var headerBg = SkinManager.ToBrush(p.HeaderBg);
        var lcdBg = SkinManager.ToBrush(p.LcdBg);
        var lcdBorder = SkinManager.ToBrush(p.LcdBorder);
        var lcdPrimary = SkinManager.ToBrush(p.LcdPrimaryText);
        var lcdSecondary = SkinManager.ToBrush(p.LcdSecondaryText);
        var accent = SkinManager.ToBrush(p.Accent);
        var accentText = SkinManager.ToBrush(p.AccentText);
        var btnBg = SkinManager.ToBrush(p.ButtonBg);
        var btnBorder = SkinManager.ToBrush(p.ButtonBorder);
        var btnFg = SkinManager.ToBrush(p.ButtonFg);
        var panelBg = SkinManager.ToBrush(p.PanelBg);
        var primaryText = SkinManager.ToBrush(p.PrimaryText);
        var mutedText = SkinManager.ToBrush(p.MutedText);

        var specLow = SkinManager.ToBrush(p.SpectrumLow);
        var specMid = SkinManager.ToBrush(p.SpectrumMid);
        var specHigh = SkinManager.ToBrush(p.SpectrumHigh);

        Background = winBg;
        Foreground = primaryText;
        FontFamily = new FontFamily(p.FontFamilyName);

        OuterChassis.Background = winBg;
        OuterChassis.BorderBrush = chassisBorder;

        WinampHeaderBar.Background = headerBg;
        WinampHeaderBar.BorderBrush = lcdBorder;
        TxtBrandTitle.Foreground = lcdPrimary;
        SkinBadgeBorder.Background = btnBg;
        SkinBadgeBorder.BorderBrush = btnBorder;
        TxtActiveSkinName.Foreground = lcdSecondary;
        TxtActiveSkinName.Text = skin switch
        {
            WinampSkinType.WinampClassic1998 => "WINAMP 1998",
            WinampSkinType.NeonStudioMatrix => "NEON OGŚ",
            WinampSkinType.VintageTubeBrass => "TUBE & BRASS",
            WinampSkinType.CustomLed => "CUSTOM LED",
            _ => "WINAMP 1998"
        };

        BtnMainMenu.Background = accent;
        BtnMainMenu.Foreground = accentText;

        BannerCard.Background = lcdBg;
        BannerCard.BorderBrush = lcdBorder;
        TrackTickerBox.Background = headerBg;
        TrackTickerBox.BorderBrush = lcdBorder;
        OscilloscopeCanvas.Background = headerBg;
        OscilloscopeLine.Stroke = lcdPrimary;
        VisualizerOffBox.Background = headerBg;

        TxtCurrentStation.Foreground = lcdPrimary;
        TxtTrackInfo.Foreground = lcdSecondary;
        TxtStatus.Foreground = lcdSecondary;
        TxtDiagBitrate.Foreground = lcdPrimary;
        TxtDiagCodec.Foreground = lcdSecondary;
        LblVuL.Foreground = lcdPrimary;
        LblVuR.Foreground = lcdPrimary;

        TransportDeck.Background = panelBg;
        TransportDeck.BorderBrush = lcdBorder;

        BtnTogglePlay.Background = accent;
        BtnTogglePlay.Foreground = accentText;
        TxtVolume.Foreground = lcdSecondary;

        Button[] deckButtons = { BtnPrevStation, BtnTimeShiftPause, BtnNextStation, BtnMute, BtnCycleSkin, BtnMicroPlayer, BtnToggleDrawer, BtnLikeTrack };
        foreach (var b in deckButtons)
        {
            b.Background = btnBg;
            b.BorderBrush = btnBorder;
            if (b != BtnLikeTrack) b.Foreground = btnFg;
        }
        if (!_recorder.IsRecording)
        {
            BtnRecord.Background = btnBg;
            BtnRecord.BorderBrush = btnBorder;
        }

        ProgressBar[] bars = { Bar0, Bar1, Bar2, Bar3, Bar4, Bar5, Bar6, Bar7, Bar8, Bar9, Bar10, Bar11 };
        for (int i = 0; i < bars.Length; i++)
        {
            bars[i].Background = headerBg;
            bars[i].Foreground = i < 6 ? specLow : (i < 9 ? specMid : specHigh);
        }

        FooterBar.Background = headerBg;
        FooterBar.BorderBrush = lcdBorder;
        TxtHintMenu.Foreground = mutedText;
        TxtFooterVersion.Foreground = lcdSecondary;

        // Safe context menu checkmark sync (no x:Name in Resources!)
        if (OuterChassis.ContextMenu?.Items[0] is MenuItem skinMenu && skinMenu.Items.Count >= 4)
        {
            if (skinMenu.Items[0] is MenuItem m0) m0.IsChecked = skin == WinampSkinType.WinampClassic1998;
            if (skinMenu.Items[1] is MenuItem m1) m1.IsChecked = skin == WinampSkinType.NeonStudioMatrix;
            if (skinMenu.Items[2] is MenuItem m2) m2.IsChecked = skin == WinampSkinType.VintageTubeBrass;
            if (skinMenu.Items[3] is MenuItem m3) m3.IsChecked = skin == WinampSkinType.CustomLed;
        }

        if (!_isInitializing)
        {
            _isInitializing = true;
            ComboSkinOptions.SelectedIndex = (int)skin;
            // _isInitializing zostanie wyłączone po wczytaniu suwaków i przełączników
        }
    }

    private void BtnMainMenu_Click(object sender, RoutedEventArgs e)
    {
        if (OuterChassis.ContextMenu != null)
        {
            OuterChassis.ContextMenu.PlacementTarget = BtnMainMenu;
            OuterChassis.ContextMenu.Placement = PlacementMode.Bottom;
            OuterChassis.ContextMenu.IsOpen = true;
        }
    }

    private void MenuSkinClassic_Click(object sender, RoutedEventArgs e) => ApplyWinampSkin(WinampSkinType.WinampClassic1998);
    private void MenuSkinNeon_Click(object sender, RoutedEventArgs e) => ApplyWinampSkin(WinampSkinType.NeonStudioMatrix);
    private void MenuSkinVintage_Click(object sender, RoutedEventArgs e) => ApplyWinampSkin(WinampSkinType.VintageTubeBrass);
    private void MenuSkinCustom_Click(object sender, RoutedEventArgs e) => ApplyWinampSkin(WinampSkinType.CustomLed);

    private void BtnApplyCustomSkin_Click(object sender, RoutedEventArgs e)
    {
        string cHex = TxtCustomChassisHex.Text.Trim();
        string lHex = TxtCustomLedHex.Text.Trim();
        if (SkinManager.IsValidHex(cHex)) _settings.CustomChassisHex = cHex;
        if (SkinManager.IsValidHex(lHex)) _settings.CustomLedHex = lHex;
        ApplyWinampSkin(WinampSkinType.CustomLed);
    }

    private void BtnQuickLedColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex)
        {
            TxtCustomLedHex.Text = hex;
            _settings.CustomLedHex = hex;
            ApplyWinampSkin(WinampSkinType.CustomLed);
        }
    }

    private void ComboSkinOptions_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (ComboSkinOptions.SelectedIndex >= 0 && ComboSkinOptions.SelectedIndex <= 3)
            ApplyWinampSkin((WinampSkinType)ComboSkinOptions.SelectedIndex);
    }

    // ==================== OPACITY, TOPMOST, EDGE SNAP ====================
    private void SliderOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing || _settings == null) return;
        Opacity = Math.Clamp(e.NewValue, 0.45, 1.0);
        if (TxtOpacityVal != null) TxtOpacityVal.Text = $"{(int)(Opacity * 100)}%";
        _settings.WindowOpacity = Opacity;
        SettingsManager.Save(_settings);
    }

    private void MenuSetOpacity_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && double.TryParse(mi.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
        {
            SliderOpacity.Value = Math.Clamp(val, 0.45, 1.0);
        }
    }

    private void ChkAlwaysOnTop_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _settings == null) return;
        _settings.AlwaysOnTop = ChkAlwaysOnTop.IsChecked == true;
        Topmost = _settings.AlwaysOnTop;
        SettingsManager.Save(_settings);
    }

    private void MenuToggleTopmost_Click(object sender, RoutedEventArgs e)
    {
        ChkAlwaysOnTop.IsChecked = !Topmost;
    }

    private void ChkEdgeSnap_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _settings == null) return;
        _settings.EnableEdgeSnap = ChkEdgeSnap.IsChecked == true;
        SettingsManager.Save(_settings);
    }

    // ==================== LIKED TRACKS (❤️ PEREŁKI) ====================
    private void BtnLikeTrack_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentTrack) || _currentTrack == "Ładowanie...")
        {
            TxtStatus.Text = "Brak utworu";
            return;
        }

        if (!_likedTracks.Any(x => x.Track.Equals(_currentTrack, StringComparison.OrdinalIgnoreCase)))
        {
            _likedTracks.Insert(0, new HistoryEntry
            {
                Timestamp = DateTime.Now,
                Station = _currentStation?.Name ?? "Radio",
                Track = _currentTrack
            });
            _settings.LikedTracks = _likedTracks.ToList();
            SettingsManager.Save(_settings);
            UpdateListeningStatsUi();
            TxtStatus.Text = "❤️ Zapisano!";
        }
        else
        {
            TxtStatus.Text = "❤️ Już na liście";
        }
    }

    private void BtnLikedShop_Click(object sender, RoutedEventArgs e)
    {
        if (ListLikedTracks.SelectedItem is HistoryEntry item)
        {
            SetToolsDrawerState(true);
            MainTabControl.SelectedIndex = 6;
            PerformShoppingSearch(item.Track, true);
        }
    }

    private void BtnLikedYt_Click(object sender, RoutedEventArgs e)
    {
        if (ListLikedTracks.SelectedItem is HistoryEntry item)
            Process.Start(new ProcessStartInfo($"https://www.youtube.com/results?search_query={Uri.EscapeDataString(item.Track)}") { UseShellExecute = true });
    }

    private async void BtnLikedLyrics_Click(object sender, RoutedEventArgs e)
    {
        if (ListLikedTracks.SelectedItem is HistoryEntry item)
        {
            SetToolsDrawerState(true);
            MainTabControl.SelectedIndex = 8;
            await FetchLyricsForQueryAsync(item.Track);
        }
    }

    private void BtnLikedExport_Click(object sender, RoutedEventArgs e)
    {
        var sfd = new SaveFileDialog { Filter = "Text Files (*.txt)|*.txt", FileName = $"radyjko_polubione_{DateTime.Now:yyyyMMdd}.txt" };
        if (sfd.ShowDialog() == true)
        {
            File.WriteAllLines(sfd.FileName, _likedTracks.Select(h => h.DisplayText), Encoding.UTF8);
            System.Windows.MessageBox.Show("Wyeksportowano listę polubionych utworów!", "RADYJKO PRO");
        }
    }

    private void BtnLikedDelete_Click(object sender, RoutedEventArgs e)
    {
        if (ListLikedTracks.SelectedItem is HistoryEntry item)
        {
            _likedTracks.Remove(item);
            _settings.LikedTracks = _likedTracks.ToList();
            SettingsManager.Save(_settings);
            UpdateListeningStatsUi();
        }
    }

    // ==================== LYRICS (LRCLIB) ====================
    private async void MenuOpenLyrics_Click(object sender, RoutedEventArgs e)
    {
        SetToolsDrawerState(true);
        MainTabControl.SelectedIndex = 8;
        if (!string.IsNullOrWhiteSpace(_currentTrack) && _currentTrack != "Ładowanie...")
            await FetchLyricsForQueryAsync(_currentTrack);
    }

    private async void BtnFetchLyrics_Click(object sender, RoutedEventArgs e)
    {
        string q = TxtLyricsQuery.Text.Trim();
        if (string.IsNullOrWhiteSpace(q)) q = _currentTrack;
        await FetchLyricsForQueryAsync(q);
    }

    private async Task FetchLyricsForQueryAsync(string query)
    {
        TxtLyricsQuery.Text = query;
        TxtLyricsTitle.Text = "⏳ Pobieranie tekstu piosenki...";
        TxtLyricsBody.Text = "";
        BtnFetchLyrics.IsEnabled = false;

        var res = await LyricsService.FetchLyricsAsync(query);
        TxtLyricsTitle.Text = res.Found ? $"📝 {res.Title}" : "📝 Teksty piosenek (LRCLIB)";
        TxtLyricsBody.Text = res.Lyrics;
        BtnFetchLyrics.IsEnabled = true;
    }

    // ==================== PODCASTS (RSS) ====================
    private async void ComboPodcastFeeds_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ComboPodcastFeeds.SelectedItem is PodcastFeed feed)
            await LoadSelectedPodcastFeedAsync(feed);
    }

    private async void BtnRefreshPodcast_Click(object sender, RoutedEventArgs e)
    {
        if (ComboPodcastFeeds.SelectedItem is PodcastFeed feed)
            await LoadSelectedPodcastFeedAsync(feed);
    }

    private async Task LoadSelectedPodcastFeedAsync(PodcastFeed feed)
    {
        TxtStatus.Text = "🎙 RSS...";
        var (title, eps) = await PodcastService.LoadEpisodesAsync(feed.FeedUrl, feed.Name);
        _podcastEpisodes.Clear();
        foreach (var ep in eps) _podcastEpisodes.Add(ep);
        TxtStatus.Text = $"🎙 {eps.Count} odc.";
    }

    private async void BtnAddPodcastFeed_Click(object sender, RoutedEventArgs e)
    {
        string url = TxtNewPodcastRss.Text.Trim();
        if (!SecurityManager.IsSafeStreamUrl(url))
        {
            System.Windows.MessageBox.Show("Podaj poprawny adres RSS (http:// lub https://).", "RADYJKO PRO");
            return;
        }

        TxtStatus.Text = "🎙 Sprawdzanie RSS...";
        var (title, eps) = await PodcastService.LoadEpisodesAsync(url, "Nowy Podcast");
        if (eps.Count == 0)
        {
            System.Windows.MessageBox.Show("Nie znaleziono odcinków audio w tym kanale RSS.", "RADYJKO PRO");
            TxtStatus.Text = "Gotowy";
            return;
        }

        var nf = new PodcastFeed { Name = title, FeedUrl = url };
        _podcastFeeds.Insert(0, nf);
        _settings.PodcastFeeds = _podcastFeeds.ToList();
        SettingsManager.Save(_settings);
        ComboPodcastFeeds.SelectedItem = nf;
        TxtNewPodcastRss.Text = string.Empty;
    }

    private void BtnDeletePodcastFeed_Click(object sender, RoutedEventArgs e)
    {
        if (ComboPodcastFeeds.SelectedItem is PodcastFeed feed)
        {
            _podcastFeeds.Remove(feed);
            _settings.PodcastFeeds = _podcastFeeds.ToList();
            SettingsManager.Save(_settings);
            _podcastEpisodes.Clear();
        }
    }

    private void ListPodcastEpisodes_MouseDoubleClick(object sender, MouseButtonEventArgs e) => PlaySelectedPodcastEpisode();
    private void BtnPlayEpisode_Click(object sender, RoutedEventArgs e) => PlaySelectedPodcastEpisode();

    private async void PlaySelectedPodcastEpisode()
    {
        if (ListPodcastEpisodes.SelectedItem is PodcastEpisode ep && !string.IsNullOrWhiteSpace(ep.AudioUrl))
        {
            _currentStation = new Station(ep.FeedName, ep.AudioUrl, "Podcast");
            TxtCurrentStation.Text = $"🎙 {ep.FeedName}";
            BtnTogglePlay.Content = Localization.Get(_settings.Language, "Pause");
            await _player.PlayAsync(ep.AudioUrl, true, ep.Title);
            _smtc.UpdateMetadata(ep.FeedName, ep.Title, true, null);
        }
    }

    // ==================== DRAWER & NAVIGATION ====================
    private void SetToolsDrawerState(bool open, bool save = true)
    {
        _isToolsDrawerOpen = open;
        ToolsDrawer.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Height = open ? 680 : 276;
        BtnToggleDrawer.Content = open ? "▲ ZWIŃ" : "▼ PANEL";
        if (save && _settings != null)
        {
            _settings.IsToolsDrawerOpen = open;
            SettingsManager.Save(_settings);
        }
    }

    private void BtnToggleDrawer_Click(object sender, RoutedEventArgs e) => SetToolsDrawerState(!_isToolsDrawerOpen);

    private void MenuOpenTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && int.TryParse(mi.Tag?.ToString(), out int tabIndex))
        {
            SetToolsDrawerState(true);
            if (tabIndex >= 0 && tabIndex < MainTabControl.Items.Count)
                MainTabControl.SelectedIndex = tabIndex;
        }
    }

    private void MenuSetLang_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && int.TryParse(mi.Tag?.ToString(), out int idx))
            ComboLangOptions.SelectedIndex = idx;
    }

    private void BtnCycleSkin_Click(object sender, RoutedEventArgs e)
    {
        int next = ((int)_settings.SelectedSkin + 1) % 4;
        ApplyWinampSkin((WinampSkinType)next);
    }

    private void BtnPrevStation_Click(object sender, RoutedEventArgs e) => PlayPrevStation();
    private void BtnNextStation_Click(object sender, RoutedEventArgs e) => PlayNextStation();
    private void MenuExit_Click(object sender, RoutedEventArgs e) => ExitApp();

    // ==================== TIME-SHIFT & SONG ID ====================
    private void UpdateTimeShiftUi()
    {
        var p = SkinManager.GetPalette(_settings.SelectedSkin, _settings.CustomChassisHex, _settings.CustomLedHex);
        if (!_player.IsPlaying)
        {
            TxtTimeShiftStatus.Text = "● OFF";
            TxtTimeShiftStatus.Foreground = Brushes.Gray;
            BtnTimeShiftPause.Content = "⏸";
            return;
        }

        if (_player.IsTimeShiftPaused)
        {
            TxtTimeShiftStatus.Text = $"⏸ BUFOR (-{_player.TimeShiftSecondsBehind}s)";
            TxtTimeShiftStatus.Foreground = Brushes.Orange;
            BtnTimeShiftPause.Content = "▶";
        }
        else if (_player.IsTimeShifted && _player.TimeShiftSecondsBehind > 0)
        {
            TxtTimeShiftStatus.Text = $"⏪ -{_player.TimeShiftSecondsBehind}s";
            TxtTimeShiftStatus.Foreground = Brushes.DeepSkyBlue;
            BtnTimeShiftPause.Content = "⏸";
        }
        else
        {
            TxtTimeShiftStatus.Text = "● LIVE";
            TxtTimeShiftStatus.Foreground = SkinManager.ToBrush(p.LcdPrimaryText);
            BtnTimeShiftPause.Content = "⏸";
        }
    }

    private void BtnRewind30_Click(object sender, RoutedEventArgs e) { _player.RewindSeconds(30); UpdateTimeShiftUi(); }
    private void BtnRewind15_Click(object sender, RoutedEventArgs e) { _player.RewindSeconds(15); UpdateTimeShiftUi(); }
    private void BtnForward15_Click(object sender, RoutedEventArgs e) { _player.ForwardSeconds(15); UpdateTimeShiftUi(); }
    private void BtnTimeShiftPause_Click(object sender, RoutedEventArgs e) { _player.ToggleTimeShiftPause(); UpdateTimeShiftUi(); }
    private void BtnJumpLive_Click(object sender, RoutedEventArgs e) { _player.JumpToLive(); UpdateTimeShiftUi(); }

    private async void BtnRecognizeSong_Click(object sender, RoutedEventArgs e)
    {
        TxtStatus.Text = "🎙 Nasłuch...";
        var result = await SongRecognitionService.RecognizeFromLoopbackAsync();
        TxtStatus.Text = "Gotowy";

        if (!string.IsNullOrEmpty(result.Title))
        {
            OnTrackChanged(result.Title);
        }
        else
        {
            string defaultText = !string.IsNullOrWhiteSpace(_currentTrack) && _currentTrack != "Ładowanie..." ? _currentTrack : "";
            string input = Microsoft.VisualBasic.Interaction.InputBox(
                result.Message + "\n\nPodaj tytuł lub fragment tekstu utworu do dopasowania okładki i zapisu w historii:",
                "RADYJKO PRO • Rozpoznawanie utworu",
                defaultText);

            if (!string.IsNullOrWhiteSpace(input))
            {
                var found = await SongRecognitionService.SearchTrackMetadataAsync(input);
                OnTrackChanged(!string.IsNullOrEmpty(found.FullTitle) ? found.FullTitle : input.Trim());
            }
        }
    }

    private void InitializeSmtc()
    {
        _smtc.Initialize();
        _smtc.OnPlay = () => Dispatcher.Invoke(() => { if (!_player.IsPlaying && _currentStation != null) PlayStation(_currentStation); });
        _smtc.OnPause = () => Dispatcher.Invoke(() => { if (_player.IsPlaying) TogglePlay(); });
        _smtc.OnNext = () => Dispatcher.Invoke(PlayNextStation);
        _smtc.OnPrevious = () => Dispatcher.Invoke(PlayPrevStation);
    }

    private void UpdateWindowsStartupRegistry(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
            if (key == null) return;
            if (enable)
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath))
                    key.SetValue("RADYJKO_PRO", $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue("RADYJKO_PRO", false);
            }
        }
        catch { }
    }

    private void SchedulerAndAlarm_Tick(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        string nowStr = now.ToString("HH:mm");

        if (_settings.AlarmEnabled && !string.IsNullOrWhiteSpace(_settings.AlarmTime) && nowStr == _settings.AlarmTime.Trim() && _lastAlarmTriggeredMinute != nowStr)
        {
            _lastAlarmTriggeredMinute = nowStr;
            var targetStation = _favorites.FirstOrDefault(s => s.StreamUrl == _settings.AlarmStationUrl) ?? _favorites.FirstOrDefault();
            if (targetStation != null)
            {
                ShowAndRestore();
                PlayStation(targetStation);
                TxtStatus.Text = "⏰ Budzik!";
            }
        }

        if (_lastDvrTriggeredMinute != nowStr)
        {
            foreach (var task in _schedules.Where(t => t.IsEnabled))
            {
                bool dayMatches = task.EveryDay || task.Day == now.DayOfWeek;
                string taskTimeStr = $"{task.StartTime.Hours:D2}:{task.StartTime.Minutes:D2}";
                if (dayMatches && taskTimeStr == nowStr)
                {
                    _lastDvrTriggeredMinute = nowStr;
                    _recorder.StartRecording(task.StreamUrl, task.StationName, $"DVR_{now:yyyyMMdd_HHmm}");
                    int durMin = Math.Clamp(task.DurationMinutes, 1, 360);
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(TimeSpan.FromMinutes(durMin));
                        Dispatcher.Invoke(() => { if (_recorder.IsRecording) _recorder.StopRecording(); });
                    });
                    break;
                }
            }
        }
    }

    private void ApplyLocalization(string lang)
    {
        Title = Localization.Get(lang, "AppTitle");
        TabStationsHeader.Header = Localization.Get(lang, "TabStations");
        TabSearchHeader.Header = Localization.Get(lang, "TabSearch");
        TabEqHeader.Header = Localization.Get(lang, "TabEq");
        TabRemoteHeader.Header = Localization.Get(lang, "TabRemote");
        TabPlannerHeader.Header = Localization.Get(lang, "TabPlanner");
        TabHistoryHeader.Header = Localization.Get(lang, "TabHistory");
        TabTimerHeader.Header = Localization.Get(lang, "TabTimer");
        TabOptionsHeader.Header = Localization.Get(lang, "TabOptions");

        BtnTogglePlay.Content = _player.IsPlaying ? Localization.Get(lang, "Pause") : Localization.Get(lang, "Play");
        TxtStatus.Text = Localization.Get(lang, "Ready");
        if (_currentStation == null) TxtCurrentStation.Text = Localization.Get(lang, "SelectStation");
        if (string.IsNullOrEmpty(_currentTrack)) TxtTrackInfo.Text = Localization.Get(lang, "NoTrack");

        LblAddCustom.Text = Localization.Get(lang, "AddCustom");
        TxtCustomName.Text = Localization.Get(lang, "CustomName");
        TxtCustomUrl.Text = Localization.Get(lang, "CustomUrl");
        BtnAddCustom.Content = Localization.Get(lang, "AddToList");
        BtnDelFav.Content = Localization.Get(lang, "DeleteSelected");

        BtnSearchAction.Content = Localization.Get(lang, "SearchBtn");
        BtnPlaySearched.Content = Localization.Get(lang, "Play");
        BtnAddSearched.Content = Localization.Get(lang, "AddToFav");

        ChkAutoLeveler.Content = Localization.Get(lang, "AutoLeveler");
        BtnResetEq.Content = Localization.Get(lang, "ResetEq");
        BtnElecEq.Content = Localization.Get(lang, "ElectronicEq");
        BtnVocalEq.Content = Localization.Get(lang, "VocalEq");
        BtnRockEq.Content = Localization.Get(lang, "RockEq");
        BtnBassEq.Content = Localization.Get(lang, "BassEq");
        BtnPopEq.Content = Localization.Get(lang, "PopEq");
        BtnJazzEq.Content = Localization.Get(lang, "JazzEq");
        BtnMetalEq.Content = Localization.Get(lang, "MetalEq");
        BtnClassicalEq.Content = Localization.Get(lang, "ClassicalEq");
        BtnHipHopEq.Content = Localization.Get(lang, "HipHopEq");
        BtnAcousticEq.Content = Localization.Get(lang, "AcousticEq");
        BtnClubEq.Content = Localization.Get(lang, "ClubEq");
        BtnSaveUserEq.Content = Localization.Get(lang, "SaveUserEq");
        BtnDelUserEq.Content = Localization.Get(lang, "DelUserEq");

        LblRemoteDesc.Text = Localization.Get(lang, "RemoteDesc");
        BtnCopyRemote.Content = Localization.Get(lang, "CopyUrl");
        BtnOpenRemote.Content = Localization.Get(lang, "OpenBrowser");

        BtnSearchYT.Content = Localization.Get(lang, "SearchYouTube");
        BtnExportHistCsv.Content = Localization.Get(lang, "ExportHistCsv");
        BtnExportHistTxt.Content = Localization.Get(lang, "ExportHistTxt");
        BtnClearHist.Content = Localization.Get(lang, "ClearHist");

        LblTimerTitle.Text = Localization.Get(lang, "TimerTitle");
        ChkShutdownPc.Content = Localization.Get(lang, "ShutdownPc");
        BtnCancelTimer.Content = Localization.Get(lang, "CancelTimer");

        ChkAutostart.Content = Localization.Get(lang, "AutostartWin");
        ChkResumeStartup.Content = Localization.Get(lang, "ResumeStartup");
        ChkCoverArt.Content = Localization.Get(lang, "CoverArt");
        BtnOpenRecs.Content = Localization.Get(lang, "OpenRecords");
        BtnExportFavs.Content = Localization.Get(lang, "ExportFavs");
        BtnImportFavs.Content = Localization.Get(lang, "ImportFavs");
    }

    private void ComboLang_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        int idx = ComboLangOptions.SelectedIndex;
        string lang = idx switch { 1 => "EN", 2 => "LT", 3 => "DE", _ => "PL" };
        _settings.Language = lang;
        SettingsManager.Save(_settings);
        ApplyLocalization(lang);
    }

    private void InitializeWebRemote()
    {
        _webRemote.Port = _settings.WebRemotePort;
        _webRemote.OnTogglePlay = () => Dispatcher.Invoke(TogglePlay);
        _webRemote.OnNextStation = () => Dispatcher.Invoke(PlayNextStation);
        _webRemote.OnPrevStation = () => Dispatcher.Invoke(PlayPrevStation);
        _webRemote.OnSelectStationIndex = idx => Dispatcher.Invoke(() =>
        {
            if (idx >= 0 && idx < _favorites.Count) PlayStation(_favorites[idx]);
        });
        _webRemote.OnSetVolume = vol => Dispatcher.Invoke(() => SliderVolume.Value = vol);
        _webRemote.OnGetFullState = () => Dispatcher.Invoke(() => new
        {
            station = _currentStation?.Name ?? "RADYJKO PRO",
            track = _currentTrack,
            playing = _player.IsPlaying,
            volume = _player.CurrentVolume,
            coverUrl = _currentCoverUrl ?? "",
            stations = _favorites.Select(s => new { name = s.Name, genre = s.Genre }).ToList()
        });
        _webRemote.Start();
        TxtRemoteUrl.Text = $"http://{_webRemote.GetLocalIpAddress()}:{_webRemote.Port}";
    }

    private async void OnTrackChanged(string track)
    {
        await Dispatcher.InvokeAsync(async () =>
        {
            bool changed = _currentTrack != track && !string.IsNullOrWhiteSpace(track) && track != "Ładowanie...";
            _currentTrack = track;
            _marqueeOffset = 0;
            Canvas.SetLeft(TxtTrackInfo, 0);
            TxtTrackInfo.Text = string.IsNullOrWhiteSpace(track) ? Localization.Get(_settings.Language, "NoTrack") : track;
            _discordRpc.UpdatePresence(_currentStation?.Name ?? "RADYJKO", track, _player.IsPlaying);

            if (changed)
            {
                _recorder.OnTrackChangedDuringRecording(track);
                PerformShoppingSearch(track);
            }

            if (!string.IsNullOrWhiteSpace(track) && track != "Ładowanie...")
            {
                var latest = _history.FirstOrDefault();
                if (latest == null || latest.Track != track)
                {
                    _history.Insert(0, new HistoryEntry
                    {
                        Timestamp = DateTime.Now,
                        Station = _currentStation?.Name ?? "Radio",
                        Track = track
                    });
                    if (_history.Count > 500) _history.RemoveAt(_history.Count - 1);
                    _settings.TrackHistory = _history.ToList();
                    SettingsManager.Save(_settings);
                    UpdateListeningStatsUi();
                }
            }

            if (_settings.EnableCoverArt && !string.IsNullOrWhiteSpace(track) && track != "Ładowanie...")
            {
                var artUrl = await CoverArtService.FetchCoverArtUrlAsync(track);
                _currentCoverUrl = artUrl;
                if (!string.IsNullOrEmpty(artUrl))
                {
                    try
                    {
                        _currentCover = new BitmapImage(new Uri(artUrl, UriKind.Absolute));
                        ImgCoverArt.Source = _currentCover;
                        _microWindow?.UpdateInfo(_currentStation?.Name ?? "", track, _currentCover);
                        _smtc.UpdateMetadata(_currentStation?.Name ?? "RADYJKO", track, _player.IsPlaying, artUrl);
                        return;
                    }
                    catch { }
                }
            }
            _currentCoverUrl = null;
            ImgCoverArt.Source = null;
            _currentCover = null;
            _microWindow?.UpdateInfo(_currentStation?.Name ?? "", track, null);
            _smtc.UpdateMetadata(_currentStation?.Name ?? "RADYJKO", track, _player.IsPlaying, null);
        });
    }

    private void InitializeTray()
    {
        try
        {
            _trayIcon = new System.Windows.Forms.NotifyIcon { Text = "RADYJKO PRO 6.0.0 FINAL", Visible = true };
            _trayIcon.Icon = System.Drawing.SystemIcons.Application;
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Otwórz RADYJKO", null, (s, e) => ShowAndRestore());
            menu.Items.Add("Zakończ", null, (s, e) => ExitApp());
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (s, e) => ShowAndRestore();
        }
        catch { }
    }

    private async void PlayStation(Station station)
    {
        _currentStation = station;
        TxtCurrentStation.Text = station.Name;
        BtnTogglePlay.Content = Localization.Get(_settings.Language, "Pause");
        _settings.LastStationUrl = station.StreamUrl;
        SettingsManager.Save(_settings);

        await _player.PlayAsync(station.StreamUrl, false, null);
        _discordRpc.UpdatePresence(station.Name, "", true);
        _microWindow?.UpdateInfo(station.Name, _currentTrack, _currentCover);
        _smtc.UpdateMetadata(station.Name, _currentTrack, true, _currentCoverUrl);
    }

    private void TogglePlay()
    {
        if (_player.IsPlaying)
        {
            _player.Stop();
            BtnTogglePlay.Content = Localization.Get(_settings.Language, "Play");
            _recorder.StopRecording();
            VuLeft.Value = 0;
            VuRight.Value = 0;
            _smtc.SetStopped();
        }
        else if (_currentStation != null) PlayStation(_currentStation);
        else if (_favorites.Count > 0) PlayStation(_favorites[0]);
    }

    private void BtnTogglePlay_Click(object sender, RoutedEventArgs e) => TogglePlay();

    private void BtnRecord_Click(object sender, RoutedEventArgs e)
    {
        if (_recorder.IsRecording) _recorder.StopRecording();
        else if (_currentStation != null && _player.IsPlaying) _recorder.StartRecording(_currentStation.StreamUrl, _currentStation.Name, _currentTrack);
        else System.Windows.MessageBox.Show("Włącz stację przed nagrywaniem!");
    }

    private void BtnMute_Click(object sender, RoutedEventArgs e)
    {
        if (!_isMuted)
        {
            _previousVolume = (float)SliderVolume.Value;
            SliderVolume.Value = 0;
            BtnMute.Content = "🔇";
            _isMuted = true;
        }
        else
        {
            SliderVolume.Value = _previousVolume > 0 ? _previousVolume : 0.5f;
            BtnMute.Content = "🔊";
            _isMuted = false;
        }
    }

    private void PlayNextStation()
    {
        if (_favorites.Count == 0) return;
        int idx = _currentStation != null ? _favorites.IndexOf(_currentStation) : -1;
        PlayStation(_favorites[(idx + 1) % _favorites.Count]);
    }

    private void PlayPrevStation()
    {
        if (_favorites.Count == 0) return;
        int idx = _currentStation != null ? _favorites.IndexOf(_currentStation) : 0;
        PlayStation(_favorites[(idx - 1 < 0) ? _favorites.Count - 1 : idx - 1]);
    }

    private void BtnMicroPlayer_Click(object sender, RoutedEventArgs e)
    {
        if (_microWindow == null) _microWindow = new MicroWindow(this);
        _microWindow.UpdateInfo(_currentStation?.Name ?? "RADYJKO", _currentTrack, _currentCover);
        _microWindow.Show(); Hide();
    }

    public void RestoreFromMicroMode() { _microWindow?.Hide(); Show(); WindowState = WindowState.Normal; Activate(); }

    private void TxtCustom_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox t && (t.Text.StartsWith("Nazwa") || t.Text.StartsWith("Adres") || t.Text.StartsWith("Wklej link") || t.Text.StartsWith("http") || t.Text.StartsWith("Station") || t.Text.StartsWith("Stoties") || t.Text.StartsWith("Srauto") || t.Text.StartsWith("Sender") || t.Text.StartsWith("Mój profil")))
        {
            t.Text = string.Empty;
            t.Foreground = Brushes.White;
        }
    }

    private void BtnAddCustomStation_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtCustomName.Text.Trim();
        var url = TxtCustomUrl.Text.Trim();
        if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(url))
        {
            _favorites.Insert(0, new Station(name, url, "Własna", true));
            StationStorage.SaveFavorites(_favorites);
            TxtStatus.Text = "OK";
        }
    }

    private void TxtFilterStations_TextChanged(object sender, TextChangedEventArgs e)
    {
        var filter = TxtFilterStations.Text.Trim().ToLower();
        TxtFilterPlaceholder.Visibility = string.IsNullOrEmpty(filter) ? Visibility.Visible : Visibility.Collapsed;
        ListFavorites.ItemsSource = string.IsNullOrEmpty(filter)
            ? _favorites
            : _favorites.Where(s => s.Name.ToLower().Contains(filter) || s.Genre.ToLower().Contains(filter)).ToList();
    }

    private void SliderVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        if (TxtVolume != null) TxtVolume.Text = $"{(int)(e.NewValue * 100)}%";
        _player?.SetVolume((float)e.NewValue);
        if (_settings != null) _settings.Volume = (float)e.NewValue;
    }

    private void ChkAutoLeveler_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _settings == null || _player == null) return;

        if (true)
        {
            _settings.EnableAutoLeveler = ChkAutoLeveler.IsChecked == true;
            _player.SetAutoLeveler(_settings.EnableAutoLeveler);
            SettingsManager.Save(_settings);
        }
    }

    private void ChkNightCompressor_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _settings == null || _player == null) return;

        if (true)
        {
            _settings.EnableNightCompressor = ChkNightCompressor.IsChecked == true;
            _player.SetNightCompressor(_settings.EnableNightCompressor);
            SettingsManager.Save(_settings);
        }
    }

    private void EqSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        if (sender is Slider s && s.Name.StartsWith("SliderEq") && int.TryParse(s.Name.Substring(8), out int idx))
        {
            float val = (float)s.Value;
            _player.ApplyBandGain(idx, val);
            _settings.EqGains[idx] = val;
            SettingsManager.Save(_settings);
        }
    }

    private void SetEqValues(params double[] v)
    {
        if (v.Length < 12) return;
        SliderEq0.Value = v[0]; SliderEq1.Value = v[1]; SliderEq2.Value = v[2]; SliderEq3.Value = v[3];
        SliderEq4.Value = v[4]; SliderEq5.Value = v[5]; SliderEq6.Value = v[6]; SliderEq7.Value = v[7];
        SliderEq8.Value = v[8]; SliderEq9.Value = v[9]; SliderEq10.Value = v[10]; SliderEq11.Value = v[11];
    }

    private void PresetFlat_Click(object sender, RoutedEventArgs e) => SetEqValues(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    private void PresetElectronic_Click(object sender, RoutedEventArgs e) => SetEqValues(4, 5, 3, 1, -1, 0, 2, 4, 5, 5, 4, 3);
    private void PresetVocal_Click(object sender, RoutedEventArgs e) => SetEqValues(-2, -3, -1, 2, 5, 6, 6, 4, 1, -1, -2, -3);
    private void PresetRock_Click(object sender, RoutedEventArgs e) => SetEqValues(5, 4, 2, -1, -2, 0, 2, 4, 5, 6, 5, 4);
    private void PresetBass_Click(object sender, RoutedEventArgs e) => SetEqValues(8, 7, 6, 3, 1, 0, 0, 0, 0, 1, 2, 2);
    private void PresetPop_Click(object sender, RoutedEventArgs e) => SetEqValues(-1, 1, 4, 5, 4, 2, 0, 1, 3, 4, 3, 2);
    private void PresetJazz_Click(object sender, RoutedEventArgs e) => SetEqValues(3, 4, 2, 1, -1, -2, 0, 2, 3, 4, 4, 3);
    private void PresetMetal_Click(object sender, RoutedEventArgs e) => SetEqValues(6, 5, 3, 0, -4, -5, -2, 2, 5, 7, 7, 6);
    private void PresetClassical_Click(object sender, RoutedEventArgs e) => SetEqValues(4, 3, 2, 0, -1, -1, 0, 2, 3, 4, 5, 5);
    private void PresetHipHop_Click(object sender, RoutedEventArgs e) => SetEqValues(8, 7, 5, 2, -1, -2, 0, 1, 3, 4, 3, 2);
    private void PresetAcoustic_Click(object sender, RoutedEventArgs e) => SetEqValues(2, 3, 2, 1, 1, 2, 3, 4, 4, 3, 2, 2);
    private void PresetClub_Click(object sender, RoutedEventArgs e) => SetEqValues(6, 6, 4, 2, 0, 1, 3, 4, 5, 5, 4, 3);

    private void BtnSaveUserEq_Click(object sender, RoutedEventArgs e)
    {
        string pName = TxtNewPresetName.Text.Trim();
        if (string.IsNullOrWhiteSpace(pName) || pName == "Mój profil...")
            pName = $"Profil {_userPresets.Count + 1}";

        var gains = new float[12];
        Array.Copy(_settings.EqGains, gains, 12);

        var existing = _userPresets.FirstOrDefault(p => p.Name.Equals(pName, StringComparison.OrdinalIgnoreCase));
        if (existing != null) existing.Gains = gains;
        else
        {
            var np = new CustomEqPreset { Name = pName, Gains = gains };
            _userPresets.Add(np);
            ComboUserPresets.SelectedItem = np;
        }

        _settings.UserEqPresets = _userPresets.ToList();
        SettingsManager.Save(_settings);
        TxtStatus.Text = $"EQ: {pName}";
    }

    private void ComboUserPresets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ComboUserPresets.SelectedItem is CustomEqPreset preset && preset.Gains.Length == 12)
            SetEqValues(preset.Gains.Select(g => (double)g).ToArray());
    }

    private void BtnDelUserEq_Click(object sender, RoutedEventArgs e)
    {
        if (ComboUserPresets.SelectedItem is CustomEqPreset preset)
        {
            _userPresets.Remove(preset);
            _settings.UserEqPresets = _userPresets.ToList();
            SettingsManager.Save(_settings);
        }
    }

    private void Timer15_Click(object sender, RoutedEventArgs e) => _sleepTimer.Start(15, v => _player.SetVolume(v), _player.CurrentVolume, ChkShutdownPc.IsChecked == true);
    private void Timer30_Click(object sender, RoutedEventArgs e) => _sleepTimer.Start(30, v => _player.SetVolume(v), _player.CurrentVolume, ChkShutdownPc.IsChecked == true);
    private void Timer45_Click(object sender, RoutedEventArgs e) => _sleepTimer.Start(45, v => _player.SetVolume(v), _player.CurrentVolume, ChkShutdownPc.IsChecked == true);
    private void Timer60_Click(object sender, RoutedEventArgs e) => _sleepTimer.Start(60, v => _player.SetVolume(v), _player.CurrentVolume, ChkShutdownPc.IsChecked == true);
    private void BtnCancelTimer_Click(object sender, RoutedEventArgs e) => _sleepTimer.Stop();

    private async void PerformShoppingSearch(string query, bool isManual = false)
    {
        if (string.IsNullOrWhiteSpace(query) || query == "Ładowanie...") return;
        try
        {
            var resolved = await ShoppingSearchService.ResolveAlbumFromStreamTitleAsync(query, isManual);
            if (resolved.IsIgnoredBroadcastText || string.IsNullOrWhiteSpace(resolved.Artist))
                return;

            TxtShopQuery.Text = resolved.SearchBoxText;
            TxtResolvedAlbumInfo.Text = $"✅ {resolved.DisplaySummary} — kliknij 2x ofertę";

            var offers = ShoppingSearchService.BuildStoreOffers(resolved);
            var sorted = offers.OrderBy(o => !o.IsNew).ThenBy(o => o.SortPriority).ToList();
            ListShopOffers.ItemsSource = sorted;
        }
        catch { }
    }

    private void BtnShopSearch_Click(object sender, RoutedEventArgs e) => PerformShoppingSearch(TxtShopQuery.Text.Trim(), true);

    private void ListShopOffers_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ListShopOffers.SelectedItem is ProductOffer offer && !string.IsNullOrEmpty(offer.Url))
        {
            try { Process.Start(new ProcessStartInfo(offer.Url) { UseShellExecute = true }); } catch { }
        }
    }

    private void BtnQuickYouTube_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_currentTrack) && _currentTrack != "Ładowanie...")
            Process.Start(new ProcessStartInfo($"https://www.youtube.com/results?search_query={Uri.EscapeDataString(_currentTrack)}") { UseShellExecute = true });
    }

    private void TxtFilterHistory_TextChanged(object sender, TextChangedEventArgs e)
    {
        var q = TxtFilterHistory.Text.Trim().ToLower();
        TxtHistoryPlaceholder.Visibility = string.IsNullOrEmpty(q) ? Visibility.Visible : Visibility.Collapsed;
        ListHistory.ItemsSource = string.IsNullOrEmpty(q)
            ? _history
            : _history.Where(h => h.DisplayText.ToLower().Contains(q)).ToList();
    }

    private void BtnSearchYouTube_Click(object sender, RoutedEventArgs e)
    {
        if (ListHistory.SelectedItem is HistoryEntry item && !string.IsNullOrWhiteSpace(item.Track))
            Process.Start(new ProcessStartInfo($"https://www.youtube.com/results?search_query={Uri.EscapeDataString(item.Track)}") { UseShellExecute = true });
    }

    private void BtnExportHistoryCsv_Click(object sender, RoutedEventArgs e)
    {
        var sfd = new SaveFileDialog { Filter = "CSV Files (*.csv)|*.csv", FileName = $"radyjko_historia_{DateTime.Now:yyyyMMdd}.csv" };
        if (sfd.ShowDialog() == true)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Data_i_Czas;Stacja;Utwor");
            foreach (var h in _history)
                sb.AppendLine($"\"{h.Timestamp:yyyy-MM-dd HH:mm:ss}\";\"{h.Station.Replace("\"", "\"\"")}\";\"{h.Track.Replace("\"", "\"\"")}\"");
            File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
            System.Windows.MessageBox.Show("Wyeksportowano historię do CSV!", "RADYJKO PRO");
        }
    }

    private void BtnExportHistoryTxt_Click(object sender, RoutedEventArgs e)
    {
        var sfd = new SaveFileDialog { Filter = "Text Files (*.txt)|*.txt", FileName = $"radyjko_historia_{DateTime.Now:yyyyMMdd}.txt" };
        if (sfd.ShowDialog() == true)
        {
            File.WriteAllLines(sfd.FileName, _history.Select(h => h.DisplayText), Encoding.UTF8);
            System.Windows.MessageBox.Show("Wyeksportowano historię do TXT!", "RADYJKO PRO");
        }
    }

    private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _history.Clear();
        _settings.TrackHistory.Clear();
        SettingsManager.Save(_settings);
        UpdateListeningStatsUi();
    }

    private void BtnOpenRecordsFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "RADYJKO"));
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "RADYJKO")) { UseShellExecute = true });
    }

    private void BtnCopyRemoteUrl_Click(object sender, RoutedEventArgs e) { System.Windows.Clipboard.SetText(TxtRemoteUrl.Text); TxtStatus.Text = "OK"; }
    private void BtnOpenBrowserRemote_Click(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo(TxtRemoteUrl.Text) { UseShellExecute = true });

    private void ChkAlarm_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _settings == null) return;
        _settings.AlarmEnabled = ChkAlarmEnabled.IsChecked == true;
        SettingsManager.Save(_settings);
    }

    private void BtnSaveAlarm_Click(object sender, RoutedEventArgs e)
    {
        _settings.AlarmEnabled = ChkAlarmEnabled.IsChecked == true;
        _settings.AlarmTime = TxtAlarmTime.Text.Trim();
        if (ComboAlarmStation.SelectedItem is Station st) _settings.AlarmStationUrl = st.StreamUrl;
        SettingsManager.Save(_settings);
        TxtStatus.Text = $"⏰ {_settings.AlarmTime}";
    }

    private void ChkDvrAutoSplit_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _settings == null) return;
        _settings.DvrAutoSplitTracks = ChkDvrAutoSplit.IsChecked == true;
        _recorder.AutoSplitOnTrackChange = _settings.DvrAutoSplitTracks;
        SettingsManager.Save(_settings);
    }

    private void BtnAddScheduleCurrent_Click(object sender, RoutedEventArgs e)
    {
        if (_currentStation == null)
        {
            System.Windows.MessageBox.Show("Najpierw wybierz stację radiową z listy!", "RADYJKO PRO");
            return;
        }

        TimeSpan startT = TimeSpan.TryParse(TxtDvrTime.Text.Trim(), out var parsedT) ? parsedT : new TimeSpan(20, 0, 0);
        int durMin = int.TryParse(TxtDvrDuration.Text.Trim(), out var parsedDur) ? Math.Clamp(parsedDur, 1, 360) : 60;

        string dayTag = (ComboDvrDay.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "EVERYDAY";
        bool everyDay = dayTag == "EVERYDAY";
        DayOfWeek dow = DayOfWeek.Friday;
        if (!everyDay && int.TryParse(dayTag, out int dInt)) dow = (DayOfWeek)dInt;

        var rec = new ScheduledRecording
        {
            StationName = _currentStation.Name,
            StreamUrl = _currentStation.StreamUrl,
            EveryDay = everyDay,
            Day = dow,
            StartTime = startT,
            DurationMinutes = durMin,
            IsEnabled = true
        };

        _schedules.Add(rec);
        _settings.Schedules = _schedules.ToList();
        SettingsManager.Save(_settings);
    }

    private void BtnDeleteSchedule_Click(object sender, RoutedEventArgs e)
    {
        if (ListSchedules.SelectedItem is ScheduledRecording sr)
        {
            _schedules.Remove(sr);
            _settings.Schedules = _schedules.ToList();
            SettingsManager.Save(_settings);
        }
    }

    private async void BtnSearch_Click(object sender, RoutedEventArgs e)
    {
        var q = TxtSearchQuery.Text.Trim();
        string country = (ComboSearchCountry.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
        string tag = (ComboSearchTag.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
        int minBr = int.TryParse((ComboSearchBitrate.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out int br) ? br : 0;

        BtnSearchAction.IsEnabled = false;
        ListSearchResults.ItemsSource = await RadioBrowserApi.SearchStationsAsync(q, country, tag, minBr);
        BtnSearchAction.IsEnabled = true;
    }

    private void TxtSearchQuery_KeyDown(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == Key.Enter) BtnSearch_Click(sender, e); }
    private void BtnPlaySearched_Click(object sender, RoutedEventArgs e) { if (ListSearchResults.SelectedItem is Station s) PlayStation(s); }
    private void BtnAddSearchedToFavorites_Click(object sender, RoutedEventArgs e)
    {
        if (ListSearchResults.SelectedItem is Station s)
        {
            string cleanName = s.Name.Replace("🟢 ", "").Replace("🟡 ", "").Trim();
            _favorites.Add(new Station(cleanName, s.StreamUrl, s.Genre, true));
            StationStorage.SaveFavorites(_favorites);
        }
    }
    private void BtnDeleteFavorite_Click(object sender, RoutedEventArgs e) { if (ListFavorites.SelectedItem is Station s) { _favorites.Remove(s); StationStorage.SaveFavorites(_favorites); } }

    private void BtnExportFavorites_Click(object sender, RoutedEventArgs e)
    {
        var sfd = new SaveFileDialog { Filter = "JSON Files (*.json)|*.json", FileName = "radyjko_stacje_backup.json" };
        if (sfd.ShowDialog() == true)
        {
            File.WriteAllText(sfd.FileName, System.Text.Json.JsonSerializer.Serialize(_favorites, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            System.Windows.MessageBox.Show("Wyeksportowano pomyślnie!", "RADYJKO PRO");
        }
    }

    private void BtnImportFavorites_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog { Filter = "JSON Files (*.json)|*.json" };
        if (ofd.ShowDialog() == true)
        {
            try
            {
                var imported = System.Text.Json.JsonSerializer.Deserialize<List<Station>>(File.ReadAllText(ofd.FileName));
                if (imported != null)
                {
                    _favorites.Clear();
                    foreach (var s in imported) _favorites.Add(s);
                    StationStorage.SaveFavorites(_favorites);
                    System.Windows.MessageBox.Show("Zaimportowano stacje!", "RADYJKO PRO");
                }
            }
            catch (Exception ex) { System.Windows.MessageBox.Show("Błąd importu: " + ex.Message); }
        }
    }

    private void ChkAutostart_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _settings == null) return;
        _settings.AutostartEnabled = ChkAutostart.IsChecked == true;
        UpdateWindowsStartupRegistry(_settings.AutostartEnabled);
        SettingsManager.Save(_settings);
    }

    private void ChkResumeStartup_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _settings == null) return;
        _settings.ResumeOnStartup = ChkResumeStartup.IsChecked == true;
        SettingsManager.Save(_settings);
    }

    private void ChkCoverArt_Changed(object sender, RoutedEventArgs e) { if (_isInitializing) return; if (_settings != null) { _settings.EnableCoverArt = ChkCoverArt.IsChecked == true; SettingsManager.Save(_settings); } }
    private void ListFavorites_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (ListFavorites.SelectedItem is Station s) PlayStation(s); }

    private void ShowAndRestore() { Show(); WindowState = WindowState.Normal; Activate(); }
    protected override void OnStateChanged(EventArgs e) { if (WindowState == WindowState.Minimized && _microWindow == null) Hide(); base.OnStateChanged(e); }
    private void ExitApp()
    {
        _marqueeTimer.Stop();
        _statsTimer.Stop();
        _timeShiftUiTimer.Stop();
        _smtc.Dispose();
        _alarmTimer.Stop();
        _hotkeys.Dispose();
        _microWindow?.Close();
        _webRemote.Dispose();
        _recorder.Dispose();
        _sleepTimer.Dispose();
        _discordRpc.Dispose();
        _trayIcon?.Dispose();
        _player?.Dispose();
        SettingsManager.Save(_settings);
        System.Windows.Application.Current.Shutdown();
    }
    protected override void OnClosed(EventArgs e) { ExitApp(); base.OnClosed(e); }
}
