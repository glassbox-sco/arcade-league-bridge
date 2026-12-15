using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ArcadeLeagueBridge;

/// <summary>
/// Corner pop-up listing the challenges that have just gone live. It sits on top without taking
/// focus (the game keeps running) and closes itself after a while unless the pointer is over it.
/// </summary>
public partial class ChallengeAlertWindow : Window
{
    internal const string WebsiteUrl = "https://arcadeleague.uk/";
    private const int MaxRows = 4;
    private static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(30);

    private readonly DispatcherTimer _closeTimer = new() { Interval = ShowFor };

    // Public parameterless constructor keeps this XAML class available to Avalonia's runtime loader.
    public ChallengeAlertWindow() : this([]) { }

    internal ChallengeAlertWindow(IReadOnlyList<BridgeChallenge> challenges)
    {
        InitializeComponent();
        Fill(challenges);
        _closeTimer.Tick += (_, _) => Close();
        PointerEntered += (_, _) => _closeTimer.Stop();
        PointerExited += (_, _) => _closeTimer.Start();
        Opened += (_, _) => _closeTimer.Start();
        Closed += (_, _) => _closeTimer.Stop();
    }

    private void Fill(IReadOnlyList<BridgeChallenge> challenges)
    {
        HeadlineText.Text = challenges.Count == 1 ? "NEW CHALLENGE IS LIVE!" : "NEW CHALLENGES ARE LIVE!";
        ChallengeRows.Children.Clear();
        foreach (var challenge in challenges.Take(MaxRows))
            ChallengeRows.Children.Add(Row(challenge));
        var more = challenges.Count - MaxRows;
        MoreText.IsVisible = more > 0;
        MoreText.Text = more > 0 ? $"+ {more} more" : "";
    }

    private static Control Row(BridgeChallenge challenge)
    {
        var accent = SeasonBrush(challenge.ChallengeType);
        var details = new List<string>();
        if (!string.IsNullOrWhiteSpace(challenge.Name) &&
            !string.Equals(challenge.Name, challenge.GameTitle, StringComparison.OrdinalIgnoreCase))
            details.Add(challenge.Name.Trim());
        details.Add(challenge.DisplayFormat);
        if (challenge.EndsAt.HasValue) details.Add($"ends {challenge.EndsAt.Value.ToLocalTime():ddd d MMM HH:mm}");

        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = SeasonLabel(challenge).ToUpperInvariant(),
            FontSize = 10,
            FontWeight = FontWeight.Black,
            LetterSpacing = 1,
            Foreground = accent
        });
        text.Children.Add(new TextBlock
        {
            Text = challenge.GameTitle,
            FontSize = 15,
            FontWeight = FontWeight.ExtraBold,
            Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        text.Children.Add(new TextBlock
        {
            Text = string.Join("  ·  ", details),
            FontSize = 11,
            Foreground = Brush.Parse("#AFC4E2"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 11 };
        grid.Children.Add(new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = accent });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        return new Border
        {
            Background = Brush.Parse("#0A1628"),
            BorderBrush = Brush.Parse("#23405F"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 8),
            Child = grid
        };
    }

    /// <summary>Season names and colours as on the Arcade League website.</summary>
    private static string SeasonLabel(BridgeChallenge challenge) =>
        !string.IsNullOrWhiteSpace(challenge.Category) ? challenge.Category : challenge.ChallengeType switch
        {
            "arcade" => "Arcade",
            "shoot_em_ups" => "Shoot 'em Ups",
            "light_gun" => "Light Gun Shootout",
            "racing" => "Racing",
            "fighting" => "Fighting",
            "golf" => "Golf",
            _ => "Challenge"
        };

    private static IBrush SeasonBrush(string type) => Brush.Parse(type switch
    {
        "shoot_em_ups" => "#A78BFA",
        "light_gun" => "#FF48BC",
        "racing" => "#55F39B",
        "fighting" => "#FF3B3B",
        "golf" => "#FFD24B",
        _ => "#27CFFF"
    });

    /// <summary>Shows the pop-up in the bottom-right corner of the main screen, without taking focus.</summary>
    internal void ShowInCorner()
    {
        WindowStartupLocation = WindowStartupLocation.Manual;
        Opacity = 0; // Placed once its height is known, so it never flashes at the wrong spot.
        Show();
        Dispatcher.UIThread.Post(() =>
        {
            var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
            if (screen is not null)
            {
                var scaling = screen.Scaling > 0 ? screen.Scaling : 1.0;
                var area = screen.WorkingArea;
                var width = (int)Math.Ceiling(Bounds.Width * scaling);
                var height = (int)Math.Ceiling(Bounds.Height * scaling);
                var margin = (int)(8 * scaling);
                Position = new PixelPoint(area.Right - width - margin, area.Bottom - height - margin);
            }
            Opacity = 1;
            var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            ScreenshotCapture.ShowOnTopWithoutActivating(handle);
        }, DispatcherPriority.Loaded);
    }

    private void Dismiss_Click(object? sender, RoutedEventArgs e) => Close();

    private void Open_Click(object? sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(WebsiteUrl) { UseShellExecute = true }); }
        catch (Exception ex) { BridgeLog.Warn($"Could not open the website: {ex.Message}"); }
        Close();
    }
}
