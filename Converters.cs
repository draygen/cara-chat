using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace CaraChat;

/// <summary>user → right, assistant → left.</summary>
public sealed class RoleToAlignmentConverter : IValueConverter
{
    public object Convert(object value, System.Type t, object p, string l)
        => (value as bool? ?? false) ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    public object ConvertBack(object v, System.Type t, object p, string l) => throw new System.NotImplementedException();
}

/// <summary>Bubble fill: user = warm slate accent, assistant = soft cream card.</summary>
public sealed class RoleToBrushConverter : IValueConverter
{
    public object Convert(object value, System.Type t, object p, string l)
    {
        bool isUser = value as bool? ?? false;
        Color c = isUser ? Color.FromArgb(0xFF, 0x4E, 0x63, 0xA6)   // periwinkle-slate
                         : Color.FromArgb(0xFF, 0x2A, 0x31, 0x3E);  // dark card
        return new SolidColorBrush(c);
    }
    public object ConvertBack(object v, System.Type t, object p, string l) => throw new System.NotImplementedException();
}

/// <summary>Text color to match the bubble.</summary>
public sealed class RoleToTextBrushConverter : IValueConverter
{
    public object Convert(object value, System.Type t, object p, string l)
    {
        bool isUser = value as bool? ?? false;
        return new SolidColorBrush(isUser ? Colors.White : Color.FromArgb(0xFF, 0xEA, 0xEC, 0xF1));
    }
    public object ConvertBack(object v, System.Type t, object p, string l) => throw new System.NotImplementedException();
}
