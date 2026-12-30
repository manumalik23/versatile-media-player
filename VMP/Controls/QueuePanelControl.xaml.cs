using System;
using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace VMP.Controls
{
    /// <summary>
    /// Stage 1 extraction from MainWindow (MAINWINDOW-SPLIT-PLAN.md): owns the Queue list
    /// template and forwards selection, click, and remove interactions back to MainWindow.
    /// Keeps the inner ListBox AutomationId ("QueueList") intact for UIA tests.
    /// </summary>
    public partial class QueuePanelControl : UserControl
    {
        public QueuePanelControl()
        {
            InitializeComponent();
        }

        public ListBox QueueListBox => QueueList;

        public IEnumerable? ItemsSource
        {
            get => QueueList.ItemsSource;
            set => QueueList.ItemsSource = value;
        }

        public int SelectedIndex
        {
            get => QueueList.SelectedIndex;
            set => QueueList.SelectedIndex = value;
        }

        public object? SelectedItem
        {
            get => QueueList.SelectedItem;
            set => QueueList.SelectedItem = value;
        }

        public event SelectionChangedEventHandler? SelectionChanged;
        public event MouseButtonEventHandler? ItemPreviewMouseLeftButtonDown;
        public event EventHandler<MainWindow.QueueEntry>? RemoveItemRequested;

        private void QueueList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            SelectionChanged?.Invoke(sender, e);

        private void QueueItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
            ItemPreviewMouseLeftButtonDown?.Invoke(sender, e);

        private void RemoveQueueItemButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: MainWindow.QueueEntry entry })
                RemoveItemRequested?.Invoke(this, entry);
        }
    }
}
