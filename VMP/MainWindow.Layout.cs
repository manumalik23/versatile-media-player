using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace VMP
{
    // Layout options (Settings › Layout): full or icon-only sidebar, side panel on the right
    // or the left, and which optional buttons the control bar shows. Fullscreen, the mini
    // player and Hide UI still take over the window; they ask these helpers for the sizes.
    public partial class MainWindow
    {
        private const double SidePanelWidth = 310;
        private const double ScreenShare = 0.86;

        private LayoutSettings Layout => _settings.Layout;

        private bool PanelOnLeft => Layout.SidePanel == PanelSide.Left;

        private bool OnPlayerPage => _mainView == MainView.Player;
        // Redesign v2: navigation lives in the title bar, so there is no sidebar; the "Sidebar" setting
        // is kept in settings.json but no longer used.
        private double ShownSidebarWidth => 0;
        // The row above the page holds the Library sub-tabs, shown on the library pages only.
        private double TopBarHeight => _mainView is MainView.Videos or MainView.Music or MainView.Playlists or MainView.Network or MainView.Devices ? 60 : 0;

        private void ApplyPageChrome()
        {
            UpdateCapsuleVisibility();

            // Fullscreen, the mini player and Hide UI keep their own sizes until they end.
            if (_isFullscreen || _isMiniPlayer || _isUiHidden)
                return;

            SidebarColumn.Width = new GridLength(ShownSidebarWidth);
            MainPlayerLayout.RowDefinitions[0].Height = new GridLength(TopBarHeight);
        }

        // Away from the player with nothing loaded and an empty queue, the playback capsule has nothing to
        // control, so it goes (as in the mockup's Home). Once something is queued it returns, which also
        // brings back its status line ("Added 2 files to the queue"). Hide UI hides it too.
        private void UpdateCapsuleVisibility() =>
            PlaybackControlsBackdrop.Visibility = _isUiHidden ||
                                                  (!OnPlayerPage && _currentMedia == null && _queue.Count == 0)
                ? Visibility.Collapsed
                : Visibility.Visible;

        // The control bar and the queue drawer carry their own dark-glass colours. In Windows high
        // contrast those are taken out, so both follow the system colours like the rest of the app.
        private void WatchHighContrast()
        {
            ResourceDictionary bar = PlaybackControlsBackdrop.Resources, drawer = QueueDrawer.Resources;
            void Apply()
            {
                bool high = ThemeManager.IsHighContrast;
                PlaybackControlsBackdrop.Resources = high ? new ResourceDictionary() : bar;
                QueueDrawer.Resources = high ? new ResourceDictionary() : drawer;
            }

            Apply();
            SystemParameters.StaticPropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SystemParameters.HighContrast))
                    Dispatcher.BeginInvoke(Apply);
            };
        }

        // Opens a little smaller than the screen, so its title bar and what is behind it stay in view.
        private void FitWindowToScreen()
        {
            Rect area = SystemParameters.WorkArea;
            MinWidth = Math.Min(MinWidth, area.Width);
            MinHeight = Math.Min(MinHeight, area.Height);
            Width = Math.Min(Width, Math.Round(area.Width * ScreenShare));
            Height = Math.Min(Height, Math.Round(area.Height * ScreenShare));
        }

        // Columns: 0 sidebar, then panel and main in the chosen order.
        private ColumnDefinition SidebarColumn => RootLayout.ColumnDefinitions[0];
        private ColumnDefinition PanelColumn => RootLayout.ColumnDefinitions[PanelOnLeft ? 1 : 2];
        private ColumnDefinition MainColumn => RootLayout.ColumnDefinitions[PanelOnLeft ? 2 : 1];
        private int MainColumnIndex => PanelOnLeft ? 2 : 1;

        /// <summary>Arranges the window from the layout settings (at start and after Settings).</summary>
        private void ApplyLayout(bool startup)
        {
            // Side panel side: swap the panel and the player between columns 1 and 2.
            Grid.SetColumn(QueuePanel, PanelOnLeft ? 1 : 2);
            QueuePanel.BorderThickness = PanelOnLeft ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
            if (!_isFullscreen)
            {
                Grid.SetColumn(MainPlayerLayout, MainColumnIndex);
                Grid.SetColumnSpan(MainPlayerLayout, 1);
            }

            if (startup)
                _isQueuePanelHidden = !Layout.SidePanelOpenAtStart;

            ApplyBarButtons();
            ApplyPageChrome();

            // Fullscreen, the mini player and Hide UI keep their own sizes until they end.
            if (_isFullscreen || _isMiniPlayer || _isUiHidden)
                return;

            MainColumn.Width = new GridLength(1, GridUnitType.Star);
            ApplyQueuePanelVisibility();
        }

        // Optional buttons; the mini player hides more of them while it is on.
        private void ApplyBarButtons()
        {
            if (_isMiniPlayer)
                return;

            static Visibility Show(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
            PreviousTrackButton.Visibility = Show(Layout.ShowPreviousNext);
            NextTrackButton.Visibility = Show(Layout.ShowPreviousNext);
            BackTenButton.Visibility = Show(Layout.ShowSkipButtons);
            ForwardTenButton.Visibility = Show(Layout.ShowSkipButtons);
            SpeedButton.Visibility = Show(Layout.ShowSpeed);
            AudioBarButton.Visibility = Show(Layout.ShowTrackButtons);
            SubtitleBarButton.Visibility = Show(Layout.ShowTrackButtons);
            MiniPlayerButton.Visibility = Show(Layout.ShowMiniPlayerButton);
            FullscreenBarButton.Visibility = Visibility.Visible;
        }
    }
}
