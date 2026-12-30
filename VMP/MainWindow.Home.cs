using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VMP
{
    // The big "Continue watching" banner at the top of Home, and the short page fade.
    public partial class MainWindow
    {
        private const int HeroImageWidth = 1280;

        private LibraryItem? _heroItem;
        private CancellationTokenSource? _heroCts;

        private async Task ShowHomeHero(LibraryItem? item)
        {
            try { _heroCts?.Cancel(); } catch (ObjectDisposedException) { }
            _heroItem = item;
            HomeHero.Visibility = item != null ? Visibility.Visible : Visibility.Collapsed;
            HomeIntro.Visibility = item != null ? Visibility.Collapsed : Visibility.Visible;
            if (item == null)
                return;

            HomeHeroTitle.Text = ReadableTitle(item.Path);
            // Episodes open their season's folder; films just their folder.
            HomeHeroFolderButton.Content = MediaLibrary.EpisodeName.IsMatch(System.IO.Path.GetFileName(item.Path))
                ? "Season Episodes" : "Open folder";
            HomeHeroDetail.Text = item.Detail;
            HomeHeroProgressScale.ScaleX = item.Progress;
            HomeHeroBrush.ImageSource = item.Thumbnail;
            HomeHeroFacts.Text = HomeHeroFactLabels.Text = string.Empty;
            _ = FillHeroFactsAsync(item);

            if (!FrameGrabber.IsAvailable)
                return;

            var cts = new CancellationTokenSource();
            _heroCts = cts;
            try
            {
                var image = await FrameGrabber.GetLibraryThumbnailAsync(item.Path, HeroImageWidth, cts.Token);
                if (!cts.IsCancellationRequested && image != null)
                    HomeHeroBrush.ImageSource = image;
            }
            catch (OperationCanceledException)
            {
                // Home was refreshed or left; a newer banner takes over.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[VMP.Home] banner picture failed: " + ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_heroCts, cts))
                    _heroCts = null;
                cts.Dispose();
            }
        }

        // "IronMan.2008.1080p.Hindi.mkv" becomes "IronMan (2008)"; plain names stay as they are.
        private static string ReadableTitle(string path) => MediaTitle.Readable(path);

        private void HomeHeroPicture_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) =>
            HomeHeroResume_Click(sender, e);

        private void HomeHeroResume_Click(object sender, RoutedEventArgs e)
        {
            if (_heroItem != null)
                PlayFromLibrary(_heroItem.Path);
        }

        private void HomeHeroFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_heroItem == null)
                return;

            _libraryFolder = System.IO.Path.GetDirectoryName(_heroItem.Path);
            _libraryKind = MediaKind.Video;
            ShowMainView(MainView.Videos);
        }

        private void HomeStream_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is SavedStream stream)
                PlayStream(stream.Url, stream.Name);
        }

        private void FadeInLibrary() =>
            LibraryArea.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, ThemeManager.AnimationDuration(160))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }
}
