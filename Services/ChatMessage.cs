using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace VikrantLegal.Services;

public class ChatMessage : INotifyPropertyChanged
{
    public string RoleKey { get; }
    public string Role { get; }
    private string _text;

    public string Text
    {
        get => _text;
        set { _text = value; OnPropertyChanged(); }
    }

    public HorizontalAlignment Alignment => RoleKey == "user" ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    public Brush BgBrush => RoleKey == "user"
        ? new SolidColorBrush(Color.FromArgb(0xFF, 0x1C, 0x1C, 0x26))
        : new SolidColorBrush(Color.FromArgb(0xFF, 0x14, 0x14, 0x1C));
    public Brush BorderBrushColor => RoleKey == "user"
        ? new SolidColorBrush(Color.FromArgb(0x66, 0xD4, 0xAF, 0x37))
        : new SolidColorBrush(Color.FromArgb(0xFF, 0x26, 0x26, 0x2F));
    public Brush RoleBrush => RoleKey == "user"
        ? new SolidColorBrush(Color.FromArgb(0xFF, 0xD4, 0xAF, 0x37))
        : new SolidColorBrush(Color.FromArgb(0xFF, 0x8A, 0x8A, 0x98));

    public ChatMessage(string roleKey, string text)
    {
        RoleKey = roleKey;
        Role = roleKey == "user" ? "You" : "Vikrant";
        _text = text;
    }

    public void AppendText(string delta)
    {
        Text = _text + delta;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name!));
}
