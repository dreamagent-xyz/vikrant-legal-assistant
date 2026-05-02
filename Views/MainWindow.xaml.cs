using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VikrantLegal.Services;

namespace VikrantLegal.Views;

public partial class MainWindow : Window
{
    public ObservableCollection<ChatMessage> Messages { get; } = new();
    private readonly LlmService _llm = new();
    private CancellationTokenSource? _genCts;

    public MainWindow()
    {
        InitializeComponent();
        MessagesList.ItemsSource = Messages;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _llm.Status += UpdateStatus;
        SetStatus("Locating model…", StatusKind.Busy);

        var modelPath = LocateModel();
        if (modelPath == null)
        {
            ShowFatal(
                "Model file not found",
                "Could not find 'vikrant-legal-assistant.gguf' next to VikrantLegal.exe.\n\n" +
                "Please copy the .gguf file into the same folder as VikrantLegal.exe (typically " +
                "C:\\Program Files\\VikrantLegal\\) and re-launch the app.");
            return;
        }

        try
        {
            await Task.Run(() => _llm.LoadModel(modelPath));
            SetStatus("Ready", StatusKind.Ready);
            InputBox.IsEnabled = true;
            SendButton.IsEnabled = true;
            InputBox.Focus();
            AddMessage("assistant",
                "Namaste. I'm Vikrant Legal Assistant — your offline AI guide to Indian law. " +
                "Ask me about IPC, CrPC, CPC, constitutional provisions, consumer law, bail, FIR, " +
                "property disputes, or contracts. Replies are general information only and not " +
                "legal advice.");
        }
        catch (Exception ex)
        {
            ShowFatal("Failed to load model",
                ex.Message +
                "\n\nA detailed log has been written to:\n" +
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "VikrantLegal", "llm_load.log"));
        }
    }

    private static string? LocateModel()
    {
        const string name = "vikrant-legal-assistant.gguf";
        // 1) Next to the exe
        var exeDir = AppContext.BaseDirectory;
        var p1 = Path.Combine(exeDir, name);
        if (File.Exists(p1)) return p1;
        // 2) Parent (single-file self-extract sometimes runs from temp dir)
        try
        {
            var procPath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(procPath))
            {
                var procDir = Path.GetDirectoryName(procPath);
                if (procDir != null)
                {
                    var p2 = Path.Combine(procDir, name);
                    if (File.Exists(p2)) return p2;
                }
            }
        }
        catch { }
        return null;
    }

    private void AddMessage(string role, string text)
    {
        Messages.Add(new ChatMessage(role, text));
        SuggestionsPanel.Visibility = Visibility.Collapsed;
        Dispatcher.InvokeAsync(() => ChatScroll.ScrollToEnd(), System.Windows.Threading.DispatcherPriority.Background);
    }

    private async void SendButton_Click(object sender, RoutedEventArgs e)
    {
        await SendAsync();
    }

    private async Task SendAsync()
    {
        var text = InputBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        if (!_llm.IsReady) return;

        InputBox.Text = "";
        InputBox.IsEnabled = false;
        SendButton.IsEnabled = false;
        StopButton.Visibility = Visibility.Visible;
        SetStatus("Thinking…", StatusKind.Busy);

        AddMessage("user", text);
        var assistant = new ChatMessage("assistant", "");
        Messages.Add(assistant);
        Dispatcher.InvokeAsync(() => ChatScroll.ScrollToEnd());

        _genCts = new CancellationTokenSource();
        try
        {
            await foreach (var tok in _llm.ChatAsync(text, _genCts.Token))
            {
                assistant.AppendText(tok);
                if (Messages.Count > 0)
                {
                    // trigger refresh
                    var idx = Messages.IndexOf(assistant);
                    if (idx >= 0)
                    {
                        Messages[idx] = assistant;
                    }
                }
                ChatScroll.ScrollToEnd();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            assistant.AppendText($"\n\n[error: {ex.Message}]");
        }
        finally
        {
            _genCts?.Dispose();
            _genCts = null;
            InputBox.IsEnabled = true;
            SendButton.IsEnabled = true;
            StopButton.Visibility = Visibility.Collapsed;
            SetStatus("Ready", StatusKind.Ready);
            InputBox.Focus();
        }
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        _genCts?.Cancel();
    }

    private void Suggestion_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Content is string s)
        {
            InputBox.Text = s;
            InputBox.CaretIndex = s.Length;
            InputBox.Focus();
        }
    }

    private async void InputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
        {
            e.Handled = true;
            await SendAsync();
        }
    }

    private enum StatusKind { Busy, Ready, Error }

    private void SetStatus(string text, StatusKind kind)
    {
        Dispatcher.Invoke(() =>
        {
            StatusText.Text = text;
            StatusDot.Fill = kind switch
            {
                StatusKind.Ready => new SolidColorBrush(Color.FromRgb(0x3E, 0xD6, 0x6B)),
                StatusKind.Error => new SolidColorBrush(Color.FromRgb(0xE5, 0x3E, 0x3E)),
                _ => new SolidColorBrush(Color.FromRgb(0xE6, 0xB1, 0x00)),
            };
        });
    }

    private void UpdateStatus(string message) => SetStatus(message, StatusKind.Busy);

    private void ShowFatal(string title, string body)
    {
        SetStatus("Error", StatusKind.Error);
        MessageBox.Show(this, body, $"Vikrant Legal — {title}", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
