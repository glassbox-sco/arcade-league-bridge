using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using ArcadeLeagueBridge;
using SkiaSharp;

// Renders the real SubmissionWindow off-screen with sample Challenges, so layout changes can
// be checked on a build machine without a display.

var outputFolder = Path.GetFullPath(args.Length > 0 ? args[0] : "ui-preview");
Directory.CreateDirectory(outputFolder);

AppBuilder.Configure<PreviewApp>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

var screenshot = FakeGameScreen.Create(Path.Combine(outputFolder, "sample-game-screen.png"));

var challenges = new List<BridgeChallenge>
{
    Sample("arcade", "Arcade", "Ms. Pac-Man", "High Score", "mspacman", days: 3, best: 48210),
    Sample("racing", "Racing", "Out Run", "Fastest Completion Time", "outrun", days: 5, kind: "time"),
    Sample("shoot_em_ups", "Shoot 'em Ups", "DoDonPachi", "High Score", "ddonpach", days: 6),
    Sample("light_gun", "Light Gun", "Time Crisis", "High Score", "timecris", days: 9),
    Sample("arcade", "Arcade", "Galaga", "High Score", "galaga", days: 12),
};

Render("1-game-detected.png",
    new DetectedGame(EmulatorKind.Mame, "MAME", "mspacman", "Ms. Pac-Man", "window title"));
Render("2-no-game-detected.png", null);
Render("3-game-without-challenge.png",
    new DetectedGame(EmulatorKind.RetroArch, "RetroArch · FBNeo core", "sf2", null, "command line"));

// Larger render used for the Bridge page on the Arcade League website.
Render("website-bridge-in-action.png",
    new DetectedGame(EmulatorKind.Mame, "MAME", "mspacman", "Ms. Pac-Man", "window title"),
    width: 1600, height: 1000, player: "VirtualPostman", machine: "Arcade Cabinet", score: "103450");

// Backdrop check: a brightly coloured "game" so the blurred backdrop is clearly visible.
var brightScreen = FakeGameScreen.CreateBright(Path.Combine(outputFolder, "sample-bright-screen.png"));
Render("4-backdrop-check.png",
    new DetectedGame(EmulatorKind.Mame, "MAME", "mspacman", "Ms. Pac-Man", "window title"),
    width: 1600, height: 900, screenshotPath: brightScreen);

// New-challenge alert pop-up (corner of the screen when the weekly line-up changes over).
RenderAlert("5-challenge-alert.png", [
    Sample("arcade", "Arcade", "Galaga", "High Score", "galaga", days: 7),
    Sample("shoot_em_ups", "Shoot 'em Ups", "DoDonPachi", "High Score", "ddonpach", days: 7),
    Sample("light_gun", "Light Gun Shootout", "Time Crisis", "fastest_time", "timecris", days: 7, kind: "time"),
]);
RenderAlert("6-challenge-alert-many.png", [
    Sample("arcade", "Arcade", "Ms. Pac-Man", "High Score", "mspacman", days: 7),
    Sample("arcade", "Arcade", "Donkey Kong", "High Score", "dkong", days: 7),
    Sample("fighting", "Fighting", "Street Fighter II", "High Score", "sf2", days: 7),
    Sample("golf", "Golf", "Golden Tee 2026", "To Par", "", days: 30),
    Sample("racing", "Racing", "Out Run", "Time Trial", "outrun", days: 7, kind: "time"),
    Sample("light_gun", "Light Gun Shootout", "Virtua Cop", "High Score", "vcop", days: 7),
]);
RenderAlert("7-challenge-alert-one.png", [
    Sample("arcade", "Arcade", "Bubble Bobble", "High Score", "bublbobl", days: 7),
]);

// Main window: dashboard and Settings (checks the app name and the alerts switch fit).
RenderMain("8-dashboard.png", settingsPage: false);
RenderMain("9-settings.png", settingsPage: true);
RenderMain("10-settings-buttons.png", settingsPage: true, section: ArcadeLeagueBridge.Views.SettingsView.Section.Controls);
RenderMain("11-settings-games.png", settingsPage: true, section: ArcadeLeagueBridge.Views.SettingsView.Section.Capture);

Console.WriteLine($"Previews written to {outputFolder}");
return 0;

void Render(string fileName, DetectedGame? detected, int width = 1280, int height = 800,
    string player = "PACMANIAC", string? machine = null, string? score = null, string? screenshotPath = null)
{
    var window = new SubmissionWindow(screenshotPath ?? screenshot, new BridgeSettings(), null, detected)
    {
        Width = width,
        Height = height
    };
    window.Show();
    Pump();
    window.ShowPreview(challenges.Select(Clone).ToList(), player, machine, score);
    Pump();
    using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nothing was rendered.");
    frame.Save(Path.Combine(outputFolder, fileName));
    window.Close();
    Pump();
}

void RenderMain(string fileName, bool settingsPage, ArcadeLeagueBridge.Views.SettingsView.Section section = ArcadeLeagueBridge.Views.SettingsView.Section.General)
{
    var window = new MainWindow(new BridgeSettings()) { Width = 1320, Height = 880 };
    window.Show();
    Pump();
    if (settingsPage) window.NavigateToSettings(section);
    Pump();
    using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nothing was rendered.");
    frame.Save(Path.Combine(outputFolder, fileName));
    window.CloseForApplicationExit();
    Pump();
}

void RenderAlert(string fileName, List<BridgeChallenge> sample)
{
    var window = new ChallengeAlertWindow(sample);
    window.Show();
    Pump();
    using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nothing was rendered.");
    frame.Save(Path.Combine(outputFolder, fileName));
    window.Close();
    Pump();
}

static void Pump()
{
    for (var i = 0; i < 8; i++)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }
}

static BridgeChallenge Sample(string type, string category, string game, string format, string rom,
    int days, decimal? best = null, string kind = "score") => new()
{
    Id = Guid.NewGuid().ToString(),
    ChallengeId = Guid.NewGuid().ToString(),
    ChallengeType = type,
    Category = category,
    Name = game,
    GameName = game,
    Format = format,
    ResultKind = kind,
    RankingDirection = kind == "time" ? "lower" : "higher",
    DecimalPlaces = kind == "time" ? 2 : 0,
    EndsAt = DateTimeOffset.Now.AddDays(days),
    SeasonName = "Season 4",
    WeekNumber = 7,
    Rules = "Default DIP switches. One credit, no continues.",
    PersonalBestAvailable = true,
    PersonalBest = best,
    RomName = rom,
};

static BridgeChallenge Clone(BridgeChallenge source) => Sample(source.ChallengeType, source.Category,
    source.GameName, source.Format, source.RomName ?? "", (int)Math.Round(((source.EndsAt ?? DateTimeOffset.Now) - DateTimeOffset.Now).TotalDays),
    source.PersonalBest, source.ResultKind);

internal sealed class PreviewApp : Application
{
    public override void Initialize()
    {
        var baseUri = new Uri("avares://ArcadeLeagueBridge/");
        Resources.MergedDictionaries.Add(new ResourceInclude(baseUri)
        {
            Source = new Uri("avares://ArcadeLeagueBridge/Styles/ArcadeResources.axaml")
        });
        Styles.Add(new Avalonia.Themes.Fluent2.Fluent2Theme());
        Styles.Add(new StyleInclude(baseUri)
        {
            Source = new Uri("avares://ArcadeLeagueBridge/Styles/ArcadeStyles.axaml")
        });
    }
}

/// <summary>Draws a stand-in "game screen" so the preview has something in the screenshot panel.</summary>
internal static class FakeGameScreen
{
    public static string CreateBright(string path)
    {
        const int width = 1920, height = 1080;
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var canvas = surface.Canvas;
        using var paint = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, height),
                [new SKColor(255, 72, 188), new SKColor(255, 210, 75), new SKColor(39, 207, 255)], SKShaderTileMode.Clamp)
        };
        canvas.DrawRect(0, 0, width, height, paint);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    public static string Create(string path)
    {
        const int width = 1280, height = 720;
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(0, 0, 0));
        using var wall = new SKPaint { Color = new SKColor(33, 33, 222), Style = SKPaintStyle.Stroke, StrokeWidth = 10, IsAntialias = true };
        for (var i = 0; i < 6; i++)
            canvas.DrawRoundRect(new SKRect(140 + i * 30, 120 + i * 30, width - 140 - i * 30, height - 60 - i * 30), 24, 24, wall);
        using var dot = new SKPaint { Color = new SKColor(255, 184, 151), IsAntialias = true };
        for (var x = 360; x < width - 360; x += 40) canvas.DrawCircle(x, 360, 5, dot);
        using var hero = new SKPaint { Color = new SKColor(255, 230, 0), IsAntialias = true };
        canvas.DrawArc(new SKRect(560, 320, 640, 400), 30, 300, true, hero);
        using var font = new SKFont(SKTypeface.Default, 44);
        using var text = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawText("1UP   48210          HIGH SCORE   103450", 120, 70, font, text);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }
}
