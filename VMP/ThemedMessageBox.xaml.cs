using System.Windows;
using System.Windows.Controls;

namespace VMP
{
    /// <summary>
    /// A theme-aware replacement for the standard Windows MessageBox, styled with
    /// ThemeManager brushes and DialogStyles so Dark, Light, and High Contrast all match.
    /// </summary>
    public partial class ThemedMessageBox : Window
    {
        public MessageBoxResult Result { get; private set; } = MessageBoxResult.None;

        private ThemedMessageBox(string message, string title, MessageBoxButton buttons, MessageBoxImage icon)
        {
            InitializeComponent();
            Title = title;
            TitleText.Text = title;
            MessageText.Text = message;
            ConfigureIcon(icon);
            ConfigureButtons(buttons);
        }

        public static MessageBoxResult Show(
            Window? owner,
            string message,
            string title = "VMP",
            MessageBoxButton buttons = MessageBoxButton.OK,
            MessageBoxImage icon = MessageBoxImage.None)
        {
            var dialog = new ThemedMessageBox(message, title, buttons, icon);
            if (owner != null && owner.IsLoaded)
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            dialog.ShowDialog();
            return dialog.Result != MessageBoxResult.None ? dialog.Result : DefaultCancelResult(buttons);
        }

        private void ConfigureIcon(MessageBoxImage icon)
        {
            string? glyph = icon switch
            {
                MessageBoxImage.Warning => "\uE7BA",
                MessageBoxImage.Error => "\uEA39",
                MessageBoxImage.Information => "\uE946",
                MessageBoxImage.Question => "\uE897",
                _ => null
            };

            if (glyph == null)
                return;

            IconGlyph.Text = glyph;
            IconBadge.Visibility = Visibility.Visible;
        }

        private void ConfigureButtons(MessageBoxButton buttons)
        {
            switch (buttons)
            {
                case MessageBoxButton.OK:
                    AddButton("OK", MessageBoxResult.OK, primary: true, isDefault: true, isCancel: true);
                    break;
                case MessageBoxButton.OKCancel:
                    AddButton("Cancel", MessageBoxResult.Cancel, primary: false, isDefault: false, isCancel: true);
                    AddButton("OK", MessageBoxResult.OK, primary: true, isDefault: true, isCancel: false);
                    break;
                case MessageBoxButton.YesNo:
                    AddButton("No", MessageBoxResult.No, primary: false, isDefault: false, isCancel: true);
                    AddButton("Yes", MessageBoxResult.Yes, primary: true, isDefault: true, isCancel: false);
                    break;
                case MessageBoxButton.YesNoCancel:
                    AddButton("Cancel", MessageBoxResult.Cancel, primary: false, isDefault: false, isCancel: true);
                    AddButton("No", MessageBoxResult.No, primary: false, isDefault: false, isCancel: false);
                    AddButton("Yes", MessageBoxResult.Yes, primary: true, isDefault: true, isCancel: false);
                    break;
            }
        }

        private void AddButton(string label, MessageBoxResult result, bool primary, bool isDefault, bool isCancel)
        {
            var button = new Button
            {
                Content = label,
                Style = (Style)FindResource("DialogButton"),
                IsDefault = isDefault,
                IsCancel = isCancel
            };

            if (primary)
            {
                button.SetResourceReference(BackgroundProperty, "Accent");
                button.SetResourceReference(BorderBrushProperty, "Accent");
                button.SetResourceReference(ForegroundProperty, "OnAccent");
                button.FontWeight = FontWeights.SemiBold;
            }

            button.Click += (_, _) =>
            {
                Result = result;
                DialogResult = true;
            };
            ButtonPanel.Children.Add(button);
        }

        private static MessageBoxResult DefaultCancelResult(MessageBoxButton buttons) => buttons switch
        {
            MessageBoxButton.OK => MessageBoxResult.OK,
            MessageBoxButton.YesNo => MessageBoxResult.No,
            _ => MessageBoxResult.Cancel
        };
    }
}
