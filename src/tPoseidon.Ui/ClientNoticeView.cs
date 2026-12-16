using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace tPoseidon.Ui;

public sealed class ClientNoticeView : StackPanel
{
    private const string LicenseResource = "LICENSE.txt";

    private static readonly UiStr[] Changes =
    [
        UiStr.UiClientNoticeChangeAddresses,
        UiStr.UiClientNoticeChangeText,
        UiStr.UiClientNoticeChangeFixes,
        UiStr.UiClientNoticeChangeHeader,
        UiStr.UiClientNoticeChangeLanguage,
        UiStr.UiClientNoticeChangeContent,
    ];

    private readonly TextBlock _heading = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBlock[] _items = new TextBlock[Changes.Length];
    private readonly TextBlock _safety = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _more = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };
    private readonly TextBlock _licenseHeading = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBox _license;
    private readonly CheckBox _accept = new();
    private readonly TextBlock _acceptText = new() { TextWrapping = TextWrapping.Wrap };

    public ClientNoticeView(double changesHeight = 170, double licenseHeight = 110)
    {
        Spacing = 8;
        var list = new StackPanel { Spacing = 5, Margin = new Thickness(0, 0, 14, 0) };
        list.Children.Add(_heading);
        for (var i = 0; i < _items.Length; i++)
        {
            _items[i] = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption + 1 };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("14,*") };
            row.Children.Add(new TextBlock { Text = "\u2022", Foreground = Tokens.TextSecondary });
            Grid.SetColumn(_items[i], 1);
            row.Children.Add(_items[i]);
            list.Children.Add(row);
        }

        _safety.FontSize = Tokens.FontSizeCaption + 1;
        _more.FontSize = Tokens.FontSizeCaption + 1;
        list.Children.Add(_safety);
        list.Children.Add(_more);
        Children.Add(new ScrollViewer { Height = changesHeight, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = list });

        _license = new TextBox
        {
            Text = LicenseText(),
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = licenseHeight,
            MinHeight = 0,
            FontFamily = Tokens.MonoFont,
            FontSize = Tokens.FontSizeCaption,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_license, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        Children.Add(_licenseHeading);
        Children.Add(_license);
        _accept.Content = _acceptText;
        _accept.IsCheckedChanged += (_, _) => AcceptedChanged?.Invoke();
        Children.Add(_accept);
        ShowTexts();
    }

    public event Action? AcceptedChanged;

    public CheckBox AcceptBox => _accept;

    public TextBox LicenseBox => _license;

    public bool Accepted => _accept.IsChecked == true;

    public static string LicenseText()
    {
        using var stream = typeof(ClientNoticeView).Assembly.GetManifestResourceStream(LicenseResource);
        if (stream is null)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public void ShowTexts()
    {
        _heading.Text = Loc.T(UiStr.UiClientNoticeChangesHeading);
        for (var i = 0; i < _items.Length; i++)
        {
            _items[i].Text = Loc.T(Changes[i]);
        }

        _safety.Text = Loc.T(UiStr.UiClientNoticeSafety);
        _more.Text = Loc.T(UiStr.UiClientNoticeMore);
        _licenseHeading.Text = Loc.T(UiStr.UiClientNoticeLicenseHeading);
        _acceptText.Text = Loc.T(UiStr.UiClientNoticeAccept);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Loc.Changed += ShowTexts;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Loc.Changed -= ShowTexts;
        base.OnDetachedFromVisualTree(e);
    }
}
