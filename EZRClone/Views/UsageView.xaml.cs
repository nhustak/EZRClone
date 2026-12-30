using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EZRClone.Helpers;
using EZRClone.Models;
using EZRClone.ViewModels;

namespace EZRClone.Views;

public partial class UsageView : UserControl
{
    private readonly ListViewSortHelper _sortHelper = new();

    public UsageView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is not RemoteUsageViewModel vm)
            return;

        await vm.EnsureInitializedAsync();
        if (vm.ConsumePendingAutoScan() && vm.ScanCommand.CanExecute(null))
            await vm.ScanCommand.ExecuteAsync(null);
    }

    private void OnTreeSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is RemoteUsageViewModel vm && e.NewValue is RemoteUsageNode node)
            vm.SelectedNode = node;
    }

    private void OnColumnHeaderClick(object sender, RoutedEventArgs e)
    {
        _sortHelper.OnColumnHeaderClick(sender, e);
    }

    private void OnChildDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ChildListView.SelectedItem is RemoteUsageNode node && DataContext is RemoteUsageViewModel vm)
            vm.SelectedNode = node;
    }
}
