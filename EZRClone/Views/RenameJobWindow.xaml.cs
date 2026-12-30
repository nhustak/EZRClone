using System.Windows;

namespace EZRClone.Views;

public partial class RenameJobWindow : Window
{
    public string JobName { get; private set; } = string.Empty;

    public RenameJobWindow(string currentName)
    {
        InitializeComponent();
        JobName = currentName;
        CurrentNameText.Text = $"Current name: {currentName}";
        NameTextBox.Text = currentName;
        Loaded += (_, _) =>
        {
            NameTextBox.Focus();
            NameTextBox.SelectAll();
        };
    }

    private void OnRenameClick(object sender, RoutedEventArgs e)
    {
        JobName = NameTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(JobName))
        {
            MessageBox.Show(
                this,
                "Job name is required.",
                "Rename Job",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
