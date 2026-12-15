using Avalonia.Input;
using Avalonia.Interactivity;
using NMCInjector.Injection;

namespace NMCInjector;

public partial class MainWindow : Window
{
    private readonly GitHubReleaseClient _releases = new();
    private readonly LiveInjector _injector = new();

    public MainWindow()
    {
        InitializeComponent();
        Opened += async (_, _) => await LoadDescriptionAsync();
    }

    private async Task LoadDescriptionAsync()
    {
        try
        {
            DescriptionText.Text = await _releases.GetLatestDescriptionAsync();
        }
        catch (Exception exception)
        {
            DescriptionText.Text = $"Could not load the release: {exception.Message}";
        }
    }

    private async void Inject_Click(object? sender, RoutedEventArgs e)
    {
        InjectButton.IsEnabled = false;

        try
        {
            StatusText.Text = "Downloading...";
            DownloadedPlugin plugin = await _releases.DownloadLatestPluginAsync();

            StatusText.Text = "Injecting...";
            StatusText.Text = await Task.Run(() => _injector.Inject(plugin.FilePath));
        }
        catch (Exception exception)
        {
            StatusText.Text = exception.Message;
        }
        finally
        {
            InjectButton.IsEnabled = true;
        }
    }

    private void OpenGame_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            GameLauncher.Launch();
            StatusText.Text = "Opening Gorilla Tag...";
        }
        catch (Exception exception)
        {
            StatusText.Text = exception.Message;
        }
    }

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void Minimize_Click(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
