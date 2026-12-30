using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace VMP
{
    // Offline Devices page (Library › Devices): USB sticks, external drives, and optical discs.
    public partial class MainWindow
    {
        private readonly ObservableCollection<ConnectedDevice> _devices = new();
        private int _devicesLoadVersion;

        private void NavDevices_Click(object sender, RoutedEventArgs e) => ShowMainView(MainView.Devices);

        private void RefreshDevicesButton_Click(object sender, RoutedEventArgs e) => _ = RefreshDevicesAsync();

        private async Task RefreshDevicesAsync()
        {
            int version = ++_devicesLoadVersion;
            if (DevicesList.ItemsSource == null)
                DevicesList.ItemsSource = _devices;

            DevicesCountLabel.Text = "Scanning connected drives…";
            List<ConnectedDevice> found;
            try
            {
                found = await Task.Run(DeviceScanner.Scan);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[VMP.Devices] scan failed: " + ex.Message);
                return;
            }

            if (version != _devicesLoadVersion || _mainView != MainView.Devices)
                return;

            _devices.Clear();
            foreach (ConnectedDevice device in found)
                _devices.Add(device);

            DevicesCountLabel.Text = _devices.Count == 1
                ? "1 connected drive"
                : $"{_devices.Count} connected drives";
            DevicesEmptyHint.Visibility = _devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BrowseDeviceVideosButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ConnectedDevice device)
                OpenDeviceInLibrary(device, MediaKind.Video);
        }

        private void BrowseDeviceMusicButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ConnectedDevice device)
                OpenDeviceInLibrary(device, MediaKind.Music);
        }

        private void DeviceCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ConnectedDevice device)
                OpenDeviceInLibrary(device, MediaKind.Video);
        }

        private void OpenDeviceInLibrary(ConnectedDevice device, MediaKind kind)
        {
            _libraryFolder = device.RootPath;
            _libraryKind = kind;
            if (kind == MediaKind.Music)
                _musicGrouping = MusicGrouping.Folders;
            ShowMainView(kind == MediaKind.Music ? MainView.Music : MainView.Videos);
        }
    }
}
