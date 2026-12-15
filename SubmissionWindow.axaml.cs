using System.Globalization;
using System.Net;
using System.Numerics;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace ArcadeLeagueBridge;

public partial class SubmissionWindow : Window
{
    private static readonly Regex TimeResultPattern = new(@"^[0-9]+(?:\.[0-9]+)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex WholeNumberPattern = new(@"^[0-9]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly BigInteger JavaScriptSafeIntegerMaximum = new(9_007_199_254_740_991L);

    private readonly BridgeSettings _settings;
    private readonly BridgeApiClient _api = new();
    private DetectedGame? _detectedGame;
    private PopupKeyboardCapture? _keyboardCapture;

    /// <summary>The game's window, so keys are still captured while the game stays active.</summary>
    internal IntPtr GameWindow { get; set; }
    private ChallengeMatcher.MatchResult _detection = new([], false);
    private bool _challengesLoaded;
    private string? _mismatchConfirmedFor;

    /// <summary>The popup is a two-step flow: choose the Challenge, then enter the score.</summary>
    private enum Step { Challenge, Score }
    private Step _step = Step.Challenge;
    private string? _screenshotPath;
    private readonly List<BridgeChallenge> _challenges = [];
    private Bitmap? _previewBitmap;
    private string? _deviceToken;
    private string? _pendingProofPath;
    private Guid? _pendingIdempotencyKey;
    private string? _pendingChallengeKey;
    private string? _pendingResultValue;
    private BridgeChallenge? _restoredPendingChallenge;
    private bool _loadingChallenges;
    private bool _submitting;
    private bool _submissionUncertain;
    private bool _submissionSucceeded;
    private bool _pendingBelongsToDifferentDevice;
    private bool _formattingScoreInput;
    private bool _retaking;
    private bool _submitButtonHovered;
    private bool _submitButtonFocused;

    public string? CurrentScreenshotPath => _screenshotPath;

    // Public parameterless constructor keeps this XAML class available to Avalonia's runtime loader.
    // The normal application flow supplies the captured screenshot explicitly.
    public SubmissionWindow() : this(string.Empty, BridgeSettings.Load()) { }

    private readonly string? _captureWarning;
    private string? _activeCaptureWarning;

    public SubmissionWindow(string screenshotPath, BridgeSettings settings, string? captureWarning = null, DetectedGame? detectedGame = null)
    {
        _detectedGame = detectedGame;
        _captureWarning = captureWarning;
        _activeCaptureWarning = captureWarning;
        InitializeComponent();
        _settings = settings;
        _screenshotPath = screenshotPath;
        UpdateKeyLegend();
        UpdateDetectedDisplay();
        // Cabinet keys are read in the tunnelling phase, before the focused control sees them.
        // Otherwise a focused button or list could swallow ENTER (a focused Retake button
        // would "click" itself) and the arrows could move the list twice.
        AddHandler(KeyDownEvent, SubmissionWindow_KeyDown, RoutingStrategies.Tunnel);
        ResultInput.GotFocus += (_, _) => SetStep(Step.Score, focus: false);
        ChallengeList.GotFocus += (_, _) => SetStep(Step.Challenge, focus: false);

        RestorePendingSubmission();
        LoadPreviewIfAvailable();
        if (!string.IsNullOrWhiteSpace(_captureWarning)) SetStatus(_captureWarning, warning: true);
        Opened += SubmissionWindow_Opened;
        Opened += (_, _) => StartKeyboardCapture();
        Closed += (_, _) =>
        {
            _keyboardCapture?.Dispose();
            _keyboardCapture = null;
            _previewBitmap?.Dispose();
            _api.Dispose();
        };
        UpdateSubmitState();
    }

    private void RestorePendingSubmission()
    {
        var pending = _settings.GetPendingSubmission();
        if (pending is null) return;

        if (!string.IsNullOrWhiteSpace(_settings.DeviceId) &&
            string.Equals(pending.DeviceId, _settings.DeviceId, StringComparison.OrdinalIgnoreCase))
        {
            _restoredPendingChallenge = pending.GetChallenge();
            if (_restoredPendingChallenge is not null && Guid.TryParse(pending.IdempotencyKey, out var savedKey) &&
                !string.IsNullOrWhiteSpace(pending.ProofPath) && !string.IsNullOrWhiteSpace(pending.ResultValue))
            {
                _pendingProofPath = pending.ProofPath;
                _pendingIdempotencyKey = savedKey;
                _pendingChallengeKey = _restoredPendingChallenge.SelectionKey;
                _pendingResultValue = pending.ResultValue;
                _submissionUncertain = true;
            }
            else
            {
                _restoredPendingChallenge = null;
                _settings.ClearPendingSubmission();
                try { _settings.Save(); } catch { }
            }
        }
        else
        {
            _pendingBelongsToDifferentDevice = true;
        }
    }

    private void LoadPreviewIfAvailable()
    {
        var path = _screenshotPath;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                using var decoded = SKBitmap.Decode(path)
                    ?? throw new InvalidDataException("The captured screenshot could not be decoded.");
                using var png = decoded.Encode(SKEncodedImageFormat.Png, 100)
                    ?? throw new InvalidDataException("The screenshot preview could not be prepared.");
                using var stream = new MemoryStream(png.ToArray());
                _previewBitmap = new Bitmap(stream);
                ScreenshotPreview.Source = _previewBitmap;
                BackdropImage.Source = _previewBitmap;
            }
            catch (Exception ex)
            {
                SetStatus($"The screenshot file is still retained, but its preview could not be displayed: {ex.Message}", warning: true);
            }
        }
    }

    private async void SubmissionWindow_Opened(object? sender, EventArgs e)
    {
        try
        {
            _deviceToken = _settings.GetDeviceToken();
        }
        catch (Exception ex)
        {
            SetConnectionDisplay("ERROR", "· RECONNECT", connected: false);
            PlayerNameText.Text = _settings.PlayerDisplayName ?? "ACCOUNT CREDENTIAL UNAVAILABLE";
            AccountStatusText.Text = "Reconnect this machine from the Desktop Companion dashboard";
            SetStatus($"The saved machine credential could not be read: {ex.Message}", warning: true);
            UpdateSubmitState();
            return;
        }

        if (string.IsNullOrWhiteSpace(_deviceToken))
        {
            SetConnectionDisplay("NOT PAIRED", "· PAIR THIS PC", connected: false);
            PlayerNameText.Text = "ACCOUNT NOT PAIRED";
            AccountStatusText.Text = "Connect this PC to load live Challenges";
            ChallengeDetails.Text = "Connect this PC to an Arcade League player account before retrieving live Challenges.";
            SetStatus("This PC is not paired. Close this popup and choose Connect to Arcade League in the main Desktop Companion window.", warning: true);
            UpdateSubmitState();
            return;
        }

        if (_pendingBelongsToDifferentDevice)
        {
            SetConnectionDisplay("PENDING", "· ORIGINAL PC REQUIRED", connected: false);
            PlayerNameText.Text = _settings.PlayerDisplayName ?? "PLAYER ACCOUNT";
            AccountStatusText.Text = "Unconfirmed result is saved on another machine";
            ChallengeDetails.Text = "A previous unconfirmed submission belongs to a different paired machine. Reconnect the original machine to retry it safely.";
            SetStatus("A saved retry belongs to another machine. It has been preserved and will not be sent with this device.", warning: true);
            UpdateSubmitState();
            return;
        }

        SetConnectionDisplay("CONNECTED", $"· {(_settings.DeviceName ?? Environment.MachineName).ToUpperInvariant()}", connected: true);
        PlayerNameText.Text = _settings.PlayerDisplayName ?? "ARCADE LEAGUE PLAYER";
        AccountStatusText.Text = "Paired player account";
        await RefreshChallengesAsync(preserveSelection: true);
    }

    private async Task RefreshChallengesAsync(bool preserveSelection)
    {
        if (_loadingChallenges || _submitting) return;
        if (string.IsNullOrWhiteSpace(_deviceToken))
        {
            SetConnectionDisplay("NOT PAIRED", "· PAIR THIS PC", connected: false);
            SetStatus("This PC must be paired before it can retrieve Challenges.", warning: true);
            return;
        }

        _loadingChallenges = true;
        RefreshButton.IsEnabled = false;
        ChallengeList.IsEnabled = false;
        SetStatus("Retrieving live Challenges from Arcade League…");
        try
        {
            var rememberedKey = preserveSelection
                ? (ChallengeList.SelectedItem as BridgeChallenge)?.SelectionKey ?? _settings.LastChallengeKey
                : null;
            var result = await _api.GetLiveChallengesAsync(_deviceToken);
            if (!string.IsNullOrWhiteSpace(result.PlayerUsername))
            {
                _settings.PlayerDisplayName = result.PlayerUsername;
                try { _settings.Save(); } catch { }
            }
            PlayerNameText.Text = _settings.PlayerDisplayName ?? "ARCADE LEAGUE PLAYER";
            _challenges.Clear();
            _challenges.AddRange(result.Challenges
                .Where(challenge => BridgeChallenge.IsSupportedType(challenge.ChallengeType)
                    && !string.IsNullOrWhiteSpace(challenge.ChallengeIdOrId))
                .OrderBy(challenge => challenge.EndsAt ?? DateTimeOffset.MaxValue));

            if (_restoredPendingChallenge is not null &&
                !_challenges.Any(challenge => challenge.SelectionKey == _restoredPendingChallenge.SelectionKey))
                _challenges.Insert(0, _restoredPendingChallenge);

            // Match the detected game before binding, so the DETECTED badges render.
            ComputeDetection();
            _challengesLoaded = true;

            ChallengeList.ItemsSource = null;
            ChallengeList.ItemsSource = _challenges.ToList();
            BridgeChallenge? selected = _submissionUncertain
                ? _challenges.FirstOrDefault(challenge => challenge.SelectionKey == _pendingChallengeKey)
                : null;
            // A detected game beats the remembered Challenge from last time.
            if (selected is null && _detection.Matches.Count > 0)
                selected = _detection.Matches[0];
            if (selected is null && !string.IsNullOrWhiteSpace(rememberedKey))
                selected = _challenges.FirstOrDefault(challenge => challenge.SelectionKey == rememberedKey);
            selected ??= _challenges.FirstOrDefault();
            ChallengeList.SelectedItem = selected;

            SetConnectionDisplay("CONNECTED", $"· {(_settings.DeviceName ?? Environment.MachineName).ToUpperInvariant()}", connected: true);
            AccountStatusText.Text = "Arcade League player account · verified by Arcade League";
            RefreshButton.IsEnabled = true;
            ChallengeList.IsEnabled = _challenges.Count > 0 && !_submissionUncertain;

            if (_submissionUncertain && _restoredPendingChallenge is not null)
            {
                ChallengeList.SelectedItem = _challenges.FirstOrDefault(challenge => challenge.SelectionKey == _pendingChallengeKey)
                    ?? _restoredPendingChallenge;
                ResultInput.Text = _pendingResultValue ?? string.Empty;
                ResultInput.IsEnabled = false;
                SetStatus("A previous result has an uncertain status. Retry the exact same submission to check it safely.", warning: true);
            }
            else if (_challenges.Count == 0)
            {
                ChallengeDetails.Text = "No eligible live Challenges are currently available across Arcade, Racing, Shoot 'em Ups or Light Gun Shootout.";
                ResultInput.Text = string.Empty;
                ResultInput.IsEnabled = false;
                ResultLabel.Text = "ENTER SCORE OR TIME";
                ResultHint.Text = "When a Challenge goes live, use REFRESH CHALLENGES to load it.";
                RulesText.Text = "No live Challenge rules are available.";
                SetStatus("Connected successfully. No live Challenges are available right now.");
            }
            else if (_activeCaptureWarning is not null)
            {
                SetStatus(_activeCaptureWarning, warning: true);
            }
            else
            {
                SetStatus(DetectionStatusMessage(), warning: DetectedWithoutChallenge);
            }
            UpdateDetectedDisplay();
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            SetConnectionDisplay("CONNECTED", "· API NOT READY", connected: false);
            PlayerNameText.Text = _settings.PlayerDisplayName ?? "PLAYER ACCOUNT";
            AccountStatusText.Text = "The unified Challenge API could not be reached";
            ChallengeDetails.Text = "The unified Challenge API endpoint is not available. Check the Arcade League Desktop Companion API deployment.";
            SetStatus($"Challenge API not found. {ex.Message}", warning: true);
        }
        catch (Exception ex)
        {
            SetConnectionDisplay("OFFLINE", "· TRY AGAIN", connected: false);
            PlayerNameText.Text = _settings.PlayerDisplayName ?? "PLAYER ACCOUNT";
            AccountStatusText.Text = "Check the network connection and refresh";
            ChallengeDetails.Text = "Arcade League could not return the live Challenge list. Check the internet connection and try refreshing.";
            SetStatus($"Could not load Challenges: {ex.Message}", warning: true);
        }
        finally
        {
            _loadingChallenges = false;
            RefreshButton.IsEnabled = !string.IsNullOrWhiteSpace(_deviceToken) && !_submissionUncertain;
            UpdateSubmitState();
            // One matching Challenge: skip straight to score entry. Otherwise start on the list.
            var skipToScore = !_submissionUncertain && _detection.Matches.Count == 1 &&
                              ReferenceEquals(ChallengeList.SelectedItem, _detection.Matches[0]) && ResultInput.IsEnabled;
            SetStep(skipToScore ? Step.Score : Step.Challenge);
        }
    }

    private void ChallengeList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ChallengeList.SelectedItem is not BridgeChallenge challenge) { UpdateSubmitState(); return; }
        if (_submissionUncertain || _submissionSucceeded) return;

        _settings.LastChallengeKey = challenge.SelectionKey;
        try { _settings.Save(); } catch { }
        UpdateChallengeDetails(challenge);
        ResultInput.Text = string.Empty;
        ResultInput.IsEnabled = true;
        _mismatchConfirmedFor = null;
        if (!_loadingChallenges)
        {
            var warning = ChallengeMatcher.IsMismatch(_detectedGame, challenge);
            SetStatus(warning
                ? $"Heads up: you're playing {_detectedGame!.DisplayName}, but this Challenge is for {challenge.GameTitle}."
                : $"Selected {challenge.GameTitle}. Press {DisplayCabinetKey(_settings.CabinetConfirmKey)} to enter your {(challenge.IsTimeResult ? "time" : "score")}.",
                warning: warning);
        }
        ChallengeList.ScrollIntoView(challenge);
        UpdateSubmitState();
    }

    private void UpdateChallengeDetails(BridgeChallenge challenge)
    {
        var gameName = string.IsNullOrWhiteSpace(challenge.GameName) ? challenge.Name : challenge.GameName;
        var heading = string.Join("  •  ", new[] { challenge.Category, gameName }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var seasonParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(challenge.SeasonName)) seasonParts.Add(challenge.SeasonName);
        if (challenge.WeekNumber.HasValue) seasonParts.Add($"Week {challenge.WeekNumber.Value}");
        var formatLine = string.Join("  •  ", new[] { challenge.DisplayFormat, string.Join(" · ", seasonParts) }
            .Where(v => !string.IsNullOrWhiteSpace(v)));
        var contextParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(challenge.StartingPoint)) contextParts.Add($"Start: {challenge.StartingPoint}");
        if (!string.IsNullOrWhiteSpace(challenge.SpecificLevel)) contextParts.Add($"Level: {challenge.SpecificLevel}");
        if (challenge.EndsAt.HasValue) contextParts.Add($"Ends: {challenge.EndsAt.Value.ToLocalTime():ddd d MMM, HH:mm}");
        ChallengeDetails.Text = string.Join("\n", new[] { heading, formatLine, string.Join("  •  ", contextParts) }
            .Where(v => !string.IsNullOrWhiteSpace(v)));

        UpdatePersonalBestDisplay(challenge);
        ResultLabel.Text = challenge.IsTimeResult ? "ENTER TIME" : "ENTER SCORE";
        var decimals = challenge.IsTimeResult ? Math.Clamp(challenge.EffectiveDecimalPlaces, 0, 2) : 0;
        ResultHint.Text = challenge.IsTimeResult
            ? $"Enter seconds (92.35) or minutes:seconds (1:32.35), with up to {decimals} decimal places."
            : "Whole-number score · commas are inserted automatically (example: 123,456).";
        var direction = string.Equals(challenge.EffectiveRankingDirection, "lower", StringComparison.OrdinalIgnoreCase)
            ? "Lowest result wins." : "Highest result wins.";
        var ruleText = string.IsNullOrWhiteSpace(challenge.Rules) ? "" : challenge.Rules.Trim();
        RulesText.Text = string.IsNullOrWhiteSpace(ruleText) ? direction : $"{direction}  {ruleText}";
        ToolTip.SetTip(RulesText, string.IsNullOrWhiteSpace(ruleText) ? direction : $"{direction}\n\n{ruleText}");
    }

    private void UpdatePersonalBestDisplay(BridgeChallenge challenge)
    {
        // Null means the paired Edge Function is an older build and has not yet
        // returned the personal-best fields. False means this category is not
        // currently supported by the verified-score lookup.
        if (challenge.PersonalBestAvailable is null)
        {
            PersonalBestText.Text = "PERSONAL BEST · API UPDATE REQUIRED";
            PersonalBestText.Foreground = Brush.Parse("#FFBF69");
            return;
        }

        if (challenge.PersonalBestAvailable == false)
        {
            PersonalBestText.Text = "PERSONAL BEST · NOT AVAILABLE FOR THIS CHALLENGE TYPE";
            PersonalBestText.Foreground = Brush.Parse("#91A7C5");
            return;
        }

        if (!challenge.PersonalBest.HasValue)
        {
            PersonalBestText.Text = "YOUR CURRENT BEST · NO VERIFIED RESULT YET";
            PersonalBestText.Foreground = Brush.Parse("#FFD86B");
            return;
        }

        var displayCulture = CultureInfo.GetCultureInfo("en-GB");
        var value = challenge.IsTimeResult
            ? $"{challenge.PersonalBest.Value.ToString($"N{Math.Clamp(challenge.EffectiveDecimalPlaces, 0, 2)}", displayCulture)} SEC"
            : challenge.PersonalBest.Value.ToString("N0", displayCulture);
        PersonalBestText.Text = challenge.IsTimeResult
            ? $"YOUR BEST TIME · {value}"
            : $"YOUR CURRENT BEST · {value}";
        PersonalBestText.Foreground = Brush.Parse("#FFD86B");
    }

    private void ResultInput_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_formattingScoreInput && ChallengeList.SelectedItem is BridgeChallenge challenge && !challenge.IsTimeResult)
            FormatScoreInputThousands();
        UpdateSubmitState();
    }

    private void FormatScoreInputThousands()
    {
        var currentText = ResultInput.Text ?? string.Empty;
        if (string.IsNullOrEmpty(currentText)) return;
        if (currentText.Any(character => !(character is >= '0' and <= '9') && character != ',' && !char.IsWhiteSpace(character))) return;
        var digits = new string(currentText.Where(character => character is >= '0' and <= '9').ToArray());
        if (digits.Length <= 3) return;
        var formatted = AddThousandsSeparators(digits);
        if (string.Equals(currentText, formatted, StringComparison.Ordinal)) return;
        var oldCaret = Math.Clamp(ResultInput.CaretIndex, 0, currentText.Length);
        var digitsBeforeCaret = currentText.Take(oldCaret).Count(character => character is >= '0' and <= '9');
        _formattingScoreInput = true;
        try
        {
            ResultInput.Text = formatted;
            ResultInput.CaretIndex = GetCaretIndexAfterDigitCount(formatted, digitsBeforeCaret);
        }
        finally { _formattingScoreInput = false; }
    }

    private static string AddThousandsSeparators(string digits)
    {
        if (digits.Length <= 3) return digits;
        var firstGroupLength = digits.Length % 3;
        if (firstGroupLength == 0) firstGroupLength = 3;
        var builder = new System.Text.StringBuilder(digits.Length + (digits.Length - 1) / 3);
        builder.Append(digits.AsSpan(0, firstGroupLength));
        for (var index = firstGroupLength; index < digits.Length; index += 3)
        {
            builder.Append(',');
            builder.Append(digits.AsSpan(index, 3));
        }
        return builder.ToString();
    }

    private static int GetCaretIndexAfterDigitCount(string formatted, int digitCount)
    {
        if (digitCount <= 0) return 0;
        var seen = 0;
        for (var index = 0; index < formatted.Length; index++)
            if (formatted[index] is >= '0' and <= '9' && ++seen == digitCount) return index + 1;
        return formatted.Length;
    }

    private bool TryGetValidatedResult(out string resultText, out string validationMessage)
    {
        resultText = string.Empty;
        validationMessage = string.Empty;
        if (ChallengeList.SelectedItem is not BridgeChallenge challenge)
        {
            validationMessage = "Select a live Challenge first.";
            return false;
        }
        var input = (ResultInput.Text ?? string.Empty).Trim();
        if (!challenge.IsTimeResult)
        {
            var normalizedInput = Regex.Replace(input, @"[\s,\u00a0]", string.Empty);
            if (!WholeNumberPattern.IsMatch(normalizedInput) ||
                !BigInteger.TryParse(normalizedInput, NumberStyles.None, CultureInfo.InvariantCulture, out var integerValue) || integerValue <= BigInteger.Zero)
            {
                validationMessage = "Enter a positive whole-number score. Commas and spaces are allowed, for example 123,456.";
                return false;
            }
            if ((challenge.ChallengeType is "arcade" or "racing") && integerValue > JavaScriptSafeIntegerMaximum)
            {
                validationMessage = "This score must not exceed 9,007,199,254,740,991.";
                return false;
            }
            if (challenge.ChallengeType == "shoot_em_ups" && integerValue > long.MaxValue)
            {
                validationMessage = "Shoot 'em Ups scores must fit within the supported 64-bit score range.";
                return false;
            }
            resultText = integerValue.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        var allowedDecimalPlaces = Math.Clamp(challenge.EffectiveDecimalPlaces, 0, 2);
        if (!TryParseTimeInput(input, out var timeValue, out var enteredDecimalPlaces))
        {
            validationMessage = "Enter the time as seconds (92.35) or minutes:seconds (1:32.35).";
            return false;
        }
        if (enteredDecimalPlaces > allowedDecimalPlaces)
        {
            validationMessage = $"This Challenge accepts no more than {allowedDecimalPlaces} decimal places.";
            return false;
        }
        if (timeValue <= 0)
        {
            validationMessage = "Enter a time greater than zero.";
            return false;
        }
        resultText = timeValue.ToString("0.############################", CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>
    /// Accepts "92.35", "1:32.35" or "1:01:32.35" and returns the total in seconds.
    /// Minutes and seconds after a colon must be below 60.
    /// </summary>
    internal static bool TryParseTimeInput(string input, out decimal totalSeconds, out int decimalPlaces)
    {
        totalSeconds = 0;
        decimalPlaces = 0;
        if (string.IsNullOrWhiteSpace(input)) return false;
        var parts = input.Trim().Split(':');
        if (parts.Length > 3) return false;

        var secondsPart = parts[^1];
        if (!TimeResultPattern.IsMatch(secondsPart)) return false;
        var decimalPoint = secondsPart.IndexOf('.');
        decimalPlaces = decimalPoint < 0 ? 0 : secondsPart.Length - decimalPoint - 1;
        if (!decimal.TryParse(secondsPart, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds))
            return false;
        if (parts.Length > 1 && seconds >= 60) return false;

        decimal multiplier = 60;
        for (var index = parts.Length - 2; index >= 0; index--)
        {
            if (!WholeNumberPattern.IsMatch(parts[index]) ||
                !decimal.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out var unit))
                return false;
            // Minutes must be below 60 only when hours are also given.
            if (index > 0 && unit >= 60) return false;
            seconds += unit * multiplier;
            multiplier *= 60;
        }

        totalSeconds = seconds;
        return true;
    }

    private void UpdateSubmitState()
    {
        var hasChallenge = ChallengeList.SelectedItem is BridgeChallenge;
        var hasToken = !string.IsNullOrWhiteSpace(_deviceToken);
        var locked = _submissionUncertain || _submissionSucceeded;
        ChallengeList.IsEnabled = hasToken && _challenges.Count > 0 && !locked && !_loadingChallenges && !_submitting;
        ResultInput.IsEnabled = hasChallenge && hasToken && !locked && !_submitting;
        RefreshButton.IsEnabled = hasToken && !_loadingChallenges && !_submitting && !locked;
        RetakeButton.IsEnabled = !_submitting && !_submissionUncertain && !_submissionSucceeded;
        // Keep the button interactive while the form is incomplete so it can show its
        // hover/focus glow. Submit_Click performs the authoritative validation and
        // reports missing connection, challenge, or result details without uploading.
        SubmitButton.IsEnabled = !_submitting && !_submissionSucceeded;
        if (_submissionUncertain)
        {
            SubmitButtonTitle.Text = "RETRY";
            SubmitButtonSubtitle.Text = "SAME RESULT";
        }
        else if (_submissionSucceeded)
        {
            SubmitButtonTitle.Text = "SUBMITTED";
            SubmitButtonSubtitle.Text = "SUCCESSFULLY";
        }
        else
        {
            SubmitButtonTitle.Text = "SUBMIT";
            SubmitButtonSubtitle.Text = ChallengeList.SelectedItem is BridgeChallenge selected && selected.IsTimeResult ? "TIME" : "SCORE";
        }

        UpdateSubmitButtonGlow();
    }

    private void SubmitButton_PointerEntered(object? sender, PointerEventArgs e)
    {
        _submitButtonHovered = true;
        UpdateSubmitButtonGlow();
    }

    private void SubmitButton_PointerExited(object? sender, PointerEventArgs e)
    {
        _submitButtonHovered = false;
        UpdateSubmitButtonGlow();
    }

    private void SubmitButton_GotFocus(object? sender, FocusChangedEventArgs e)
    {
        _submitButtonFocused = true;
        UpdateSubmitButtonGlow();
    }

    private void SubmitButton_LostFocus(object? sender, FocusChangedEventArgs e)
    {
        _submitButtonFocused = false;
        UpdateSubmitButtonGlow();
    }

    private void UpdateSubmitButtonGlow()
    {
        // Hover/focus is a visual affordance, not an indication that the form is valid.
        // Keep it active even when the player has not entered a result yet.
        var shouldGlow = !_submitting && !_submissionSucceeded &&
                         (_submitButtonHovered || _submitButtonFocused);
        if (shouldGlow)
            SubmitGlowRing.Classes.Add("active");
        else
            SubmitGlowRing.Classes.Remove("active");
    }

    private async void Submit_Click(object? sender, RoutedEventArgs e)
    {
        if (_submitting || _submissionSucceeded) return;
        if (_loadingChallenges)
        {
            SetStatus("Live Challenges are still loading. Please wait.", warning: true);
            return;
        }
        if (string.IsNullOrWhiteSpace(_deviceToken))
        {
            SetStatus("Pair this PC with an Arcade League account before submitting.", warning: true);
            return;
        }
        if (ChallengeList.SelectedItem is not BridgeChallenge challenge)
        {
            SetStatus("Select a live Challenge before submitting.", warning: true);
            return;
        }
        if (!TryGetValidatedResult(out var resultText, out var validationMessage))
        {
            SetStatus(validationMessage, warning: true);
            if (_step != Step.Score) SetStep(Step.Score);
            return;
        }
        // Guard against sending a score to the wrong Challenge: if Bridge detected a
        // different game, the first press only warns and a second press confirms.
        if (!_submissionUncertain && ChallengeMatcher.IsMismatch(_detectedGame, challenge))
        {
            var confirmation = $"{challenge.SelectionKey}|{resultText}";
            if (_mismatchConfirmedFor != confirmation)
            {
                _mismatchConfirmedFor = confirmation;
                SetStatus($"Check the Challenge: you're playing {_detectedGame!.DisplayName}, but this Challenge is for {challenge.GameTitle}. Press SUBMIT again to send it anyway, or {DisplayCabinetKey(_settings.CabinetBackKey)} to choose another Challenge.", warning: true);
                return;
            }
        }
        if (string.IsNullOrWhiteSpace(_deviceToken) ||
            (string.IsNullOrWhiteSpace(_pendingProofPath) && string.IsNullOrWhiteSpace(_screenshotPath)))
        {
            SetStatus("The machine connection or screenshot is missing. Please reconnect and capture again.", warning: true);
            return;
        }
        if (_submissionUncertain)
        {
            if (_pendingChallengeKey != challenge.SelectionKey || _pendingResultValue != resultText ||
                string.IsNullOrWhiteSpace(_pendingProofPath) || !_pendingIdempotencyKey.HasValue)
            {
                SetStatus("The previous submission could not be confirmed. Retry the exact same result before changing anything.", warning: true);
                return;
            }
        }
        else if (_pendingProofPath is null)
        {
            _pendingIdempotencyKey = Guid.NewGuid();
            _pendingChallengeKey = challenge.SelectionKey;
            _pendingResultValue = resultText;
        }

        _submitting = true;
        UpdateSubmitState();
        try
        {
            if (string.IsNullOrWhiteSpace(_pendingProofPath))
            {
                var screenshotToUpload = _screenshotPath;
                if (string.IsNullOrWhiteSpace(screenshotToUpload) || !File.Exists(screenshotToUpload))
                    throw new FileNotFoundException("The screenshot is no longer available. Please retake it before submitting.", screenshotToUpload);
                SetStatus("Uploading screenshot evidence securely…");
                var upload = await _api.UploadProofAsync(_deviceToken, challenge.ChallengeType, screenshotToUpload);
                _pendingProofPath = upload.ProofPath;
                try
                {
                    _settings.SavePendingSubmission(challenge, resultText, _pendingProofPath, _pendingIdempotencyKey!.Value, screenshotToUpload);
                }
                catch
                {
                    await TryRemovePendingProofAsync();
                    throw new IOException("The uploaded screenshot could not be recorded as a safe retry on this PC. No score was submitted.");
                }
            }

            SetStatus("Submitting your result to the selected Arcade League Challenge…");
            var submitted = await _api.SubmitScoreAsync(_deviceToken, challenge, resultText, _pendingProofPath!, _pendingIdempotencyKey!.Value);
            _submissionSucceeded = true;
            _submissionUncertain = false;
            _pendingProofPath = null;
            _pendingIdempotencyKey = null;
            _pendingChallengeKey = null;
            _pendingResultValue = null;
            _restoredPendingChallenge = null;
            _settings.ClearPendingSubmission();
            var confirmation = string.IsNullOrWhiteSpace(submitted.Message) ? "Your result has been submitted successfully." : submitted.Message;
            try { _settings.Save(); }
            catch (Exception saveError) { confirmation += $" The result is published; a local retry marker could not be cleared ({saveError.Message})."; }
            ResultInput.IsEnabled = false;
            ChallengeList.IsEnabled = false;
            RefreshButton.IsEnabled = false;
            RetakeButton.IsEnabled = false;
            SetStatus(confirmation, success: true);
            UpdateSubmitState();
        }
        catch (Exception ex)
        {
            if (_pendingProofPath is not null && IsDefiniteRejection(ex))
            {
                await TryRemovePendingProofAsync();
                _pendingIdempotencyKey = null;
                _pendingChallengeKey = null;
                _pendingResultValue = null;
                _restoredPendingChallenge = null;
                _settings.ClearPendingSubmission();
                try { _settings.Save(); } catch { }
                _submissionUncertain = false;
                SetStatus($"Submission was rejected: {ex.Message}", warning: true);
            }
            else if (_pendingProofPath is not null)
            {
                _submissionUncertain = true;
                SetStatus($"Arcade League did not confirm the result. Do not change the Challenge or value. Press RETRY SAME RESULT to safely check again. Details: {ex.Message}", warning: true);
            }
            else
            {
                _pendingIdempotencyKey = null;
                _pendingChallengeKey = null;
                _pendingResultValue = null;
                SetStatus($"Submission could not be started: {ex.Message}", warning: true);
            }
        }
        finally
        {
            _submitting = false;
            UpdateSubmitState();
        }
    }

    private static bool IsDefiniteRejection(Exception ex)
    {
        if (ex is HttpRequestException http && http.StatusCode.HasValue)
        {
            var code = (int)http.StatusCode.Value;
            return code is 400 or 401 or 403 or 409 or 413 or 415 or 422;
        }
        return ex is InvalidDataException or FileNotFoundException;
    }

    private async Task TryRemovePendingProofAsync()
    {
        if (string.IsNullOrWhiteSpace(_pendingProofPath) || string.IsNullOrWhiteSpace(_deviceToken)) return;
        try { await _api.RemoveUnusedProofAsync(_deviceToken, _pendingProofPath); } catch { }
        _pendingProofPath = null;
        _settings.ClearPendingSubmission();
        try { _settings.Save(); } catch { }
    }

    private async void Retake_Click(object? sender, RoutedEventArgs e)
    {
        if (_retaking || _submitting || _submissionUncertain || _submissionSucceeded) return;
        _retaking = true;
        RetakeButton.IsEnabled = false;
        SetStatus("Hiding the popup and recapturing the game screen…");
        Hide();
        await Task.Delay(250);
        try
        {
            var capture = await ScreenshotCapture.CaptureActiveMonitorAsync(_settings.AutoDetectGame, _settings.RetroArchNetworkPort);
            _screenshotPath = capture.Path;
            _activeCaptureWarning = capture.Warning;
            LoadPreview(capture.Path);
            if (capture.DetectedGame is not null && !_submissionUncertain && !_submissionSucceeded)
            {
                _detectedGame = capture.DetectedGame;
                ApplyDetectionToList();
            }
            if (capture.Warning is not null)
                SetStatus(capture.Warning, warning: true);
            else
                SetStatus("New screenshot saved locally. Previous captures are kept. No data has been sent.", success: true);
        }
        catch (Exception ex) { SetStatus($"Retake failed: {ex.Message}", warning: true); }
        finally
        {
            _retaking = false;
            Show();
            var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (_settings.PopupTakesFocus)
            {
                Activate();
                ScreenshotCapture.BringToFront(handle);
            }
            else
            {
                ScreenshotCapture.ShowOnTopWithoutActivating(handle);
            }
            UpdateSubmitState();
        }
    }

    private void LoadPreview(string path)
    {
        _previewBitmap?.Dispose();
        using var decoded = SKBitmap.Decode(path) ?? throw new InvalidDataException("The recaptured screenshot could not be opened.");
        using var png = decoded.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidDataException("The screenshot preview could not be prepared.");
        using var stream = new MemoryStream(png.ToArray());
        _previewBitmap = new Bitmap(stream);
        ScreenshotPreview.Source = _previewBitmap;
        BackdropImage.Source = _previewBitmap;
    }

    private void SetConnectionDisplay(string status, string machine, bool connected)
    {
        ConnectionText.Text = status;
        MachineNameText.Text = machine;
        var color = Brush.Parse(connected ? "#12F33C" : "#FFB45C");
        ConnectionText.Foreground = color;
        MachineNameText.Foreground = Brush.Parse("#F1F7FF");
        ConnectionIndicator.Fill = color;
    }

    private void Refresh_Click(object? sender, RoutedEventArgs e) => _ = RefreshChallengesAsync(preserveSelection: true);
    private void SetStatus(string message, bool warning = false, bool success = false)
    {
        StatusText.Text = message;
        StatusText.Foreground = Brush.Parse(success ? "#7DFFB5" : warning ? "#FFD24B" : "#B5C0DD");
        StatusDot.Fill = Brush.Parse(success ? "#55F39B" : warning ? "#FFD24B" : "#27CFFF");
        StatusDot.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    /// <summary>
    /// Takes the keyboard exclusively while the popup is in front, so ESC and typed numbers
    /// never reach the emulator or the frontend's exit hotkey behind it.
    /// </summary>
    private void StartKeyboardCapture()
    {
        if (_keyboardCapture is not null) return;
        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (!_settings.PopupTakesFocus) ScreenshotCapture.ShowOnTopWithoutActivating(handle);
        _keyboardCapture = PopupKeyboardCapture.TryStart(handle, GameWindow,
            (vk, text) => Avalonia.Threading.Dispatcher.UIThread.Post(() => HandleCapturedKey(vk, text)));
        BridgeLog.Info(_keyboardCapture is null
            ? "Exclusive keyboard capture unavailable; keys may also reach the game."
            : "Exclusive keyboard capture on: keys go only to the popup.");
    }

    private void SubmissionWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        if (HandleKey(e.Key, text: null, captured: false)) e.Handled = true;
    }

    private void HandleCapturedKey(uint virtualKey, string? text)
    {
        var key = VirtualKeyToKey(virtualKey);
        if (key != Key.None) HandleKey(key, text, captured: true);
    }

    /// <summary>
    /// Cabinet key handling shared by normal keyboard events and exclusively captured keys.
    /// Captured keys never reach the score box by themselves, so typing is applied here.
    /// Returns true when the key was handled.
    /// </summary>
    private bool HandleKey(Key pressed, string? text, bool captured)
    {
        if (_submitting || _retaking) return captured;
        var key = pressed.ToString();

        // While typing a score, number, separator and editing keys always go to the text box,
        // even if they are also assigned as cabinet buttons (many encoders send "1" for Start).
        if (_step == Step.Score && ResultInput.IsEnabled && (captured || ResultInput.IsFocused) && IsScoreTypingKey(pressed))
        {
            if (!captured) return false;   // the TextBox handles it itself
            EditScoreText(pressed, text);
            return true;
        }

        if (KeyMatches(key, _settings.CabinetBackKey, "Escape"))
        {
            // Back steps out of score entry first; from the Challenge list it closes the popup.
            // Bridge stays in the tray and the shortcut opens a fresh popup next time.
            if (_step == Step.Score && !_submissionUncertain && !_submissionSucceeded) SetStep(Step.Challenge);
            else Close();
            return true;
        }
        if (KeyMatches(key, _settings.CabinetRetakeKey, "R"))
        {
            Retake_Click(this, new RoutedEventArgs());
            return true;
        }
        if (KeyMatches(key, _settings.CabinetRefreshKey, "F5"))
        {
            _ = RefreshChallengesAsync(true);
            return true;
        }
        if (KeyMatches(key, _settings.CabinetPreviousKey, "Up"))
        {
            if (_step == Step.Score) SetStep(Step.Challenge);
            else NavigateChallenge(-1);
            return true;
        }
        if (KeyMatches(key, _settings.CabinetNextKey, "Down"))
        {
            if (_step == Step.Challenge) NavigateChallenge(1);
            return true;
        }
        if (KeyMatches(key, _settings.CabinetConfirmKey, "Enter"))
        {
            if (_step == Step.Challenge && !_submissionUncertain && !_submissionSucceeded)
            {
                if (ChallengeList.SelectedItem is BridgeChallenge challenge && ResultInput.IsEnabled)
                {
                    SetStep(Step.Score);
                    SetStatus($"Type your {(challenge.IsTimeResult ? "time" : "score")} on the keyboard, then press {DisplayCabinetKey(_settings.CabinetConfirmKey)} to submit.");
                }
            }
            else if (SubmitButton.IsEnabled)
            {
                Submit_Click(this, new RoutedEventArgs());
            }
            return true;
        }

        // Typing a number while on the Challenge list jumps straight to score entry.
        if (_step == Step.Challenge && IsDigitKey(pressed) && ResultInput.IsEnabled)
        {
            SetStep(Step.Score);
            if (!captured) return false;   // the character itself lands in the focused score box
            EditScoreText(pressed, text);
            return true;
        }
        return captured;
    }

    /// <summary>Applies a captured key to the score box (insert, delete, caret movement).</summary>
    private void EditScoreText(Key key, string? text)
    {
        var current = ResultInput.Text ?? string.Empty;
        var start = Math.Clamp(Math.Min(ResultInput.SelectionStart, ResultInput.SelectionEnd), 0, current.Length);
        var end = Math.Clamp(Math.Max(ResultInput.SelectionStart, ResultInput.SelectionEnd), 0, current.Length);
        if (start == end) start = end = Math.Clamp(ResultInput.CaretIndex, 0, current.Length);

        void Replace(int from, int to, string insert)
        {
            ResultInput.Text = current[..from] + insert + current[to..];
            MoveCaret(from + insert.Length);
        }

        void MoveCaret(int position)
        {
            var length = (ResultInput.Text ?? string.Empty).Length;
            var caret = Math.Clamp(position, 0, length);
            ResultInput.CaretIndex = caret;
            ResultInput.SelectionStart = caret;
            ResultInput.SelectionEnd = caret;
        }

        switch (key)
        {
            case Key.Back:
                if (start != end) Replace(start, end, string.Empty);
                else if (start > 0) Replace(start - 1, start, string.Empty);
                break;
            case Key.Delete:
                if (start != end) Replace(start, end, string.Empty);
                else if (start < current.Length) Replace(start, start + 1, string.Empty);
                break;
            case Key.Left: MoveCaret(start == end ? start - 1 : start); break;
            case Key.Right: MoveCaret(start == end ? end + 1 : end); break;
            case Key.Home: MoveCaret(0); break;
            case Key.End: MoveCaret(current.Length); break;
            default:
                if (!string.IsNullOrEmpty(text) && !char.IsControl(text[0])) Replace(start, end, text);
                break;
        }
    }

    /// <summary>Windows virtual-key code to Avalonia key (the keys Bridge uses).</summary>
    private static Key VirtualKeyToKey(uint vk) => vk switch
    {
        >= 0x30 and <= 0x39 => Key.D0 + (int)(vk - 0x30),
        >= 0x41 and <= 0x5A => Key.A + (int)(vk - 0x41),
        >= 0x60 and <= 0x69 => Key.NumPad0 + (int)(vk - 0x60),
        >= 0x70 and <= 0x87 => Key.F1 + (int)(vk - 0x70),
        0x08 => Key.Back,
        0x09 => Key.Tab,
        0x0D => Key.Enter,
        0x13 => Key.Pause,
        0x1B => Key.Escape,
        0x20 => Key.Space,
        0x21 => Key.PageUp,
        0x22 => Key.PageDown,
        0x23 => Key.End,
        0x24 => Key.Home,
        0x25 => Key.Left,
        0x26 => Key.Up,
        0x27 => Key.Right,
        0x28 => Key.Down,
        0x2D => Key.Insert,
        0x2E => Key.Delete,
        0x5D => Key.Apps,
        0x6A => Key.Multiply,
        0x6B => Key.Add,
        0x6D => Key.Subtract,
        0x6E => Key.Decimal,
        0x6F => Key.Divide,
        0x91 => Key.Scroll,
        0xBA => Key.OemSemicolon,
        0xBB => Key.OemPlus,
        0xBC => Key.OemComma,
        0xBD => Key.OemMinus,
        0xBE => Key.OemPeriod,
        0xBF => Key.OemQuestion,
        0xC0 => Key.OemTilde,
        0xDB => Key.OemOpenBrackets,
        0xDC => Key.OemPipe,
        0xDD => Key.OemCloseBrackets,
        0xDE => Key.OemQuotes,
        _ => Key.None
    };

    private void SetStep(Step step, bool focus = true)
    {
        if (step == Step.Score && !ResultInput.IsEnabled) step = Step.Challenge;
        _step = step;
        StepChallengeCard.Classes.Set("active", step == Step.Challenge);
        StepScoreCard.Classes.Set("active", step == Step.Score);
        if (!focus) return;

        if (step == Step.Score)
        {
            ResultInput.Focus();
            ResultInput.CaretIndex = (ResultInput.Text ?? string.Empty).Length;
        }
        else
        {
            FocusChallengeList();
        }
    }

    private void NavigateChallenge(int direction)
    {
        if (_challenges.Count == 0) { _ = RefreshChallengesAsync(true); return; }
        if (!ChallengeList.IsEnabled) return;
        var index = Math.Max(ChallengeList.SelectedIndex, 0);
        index = (index + direction + _challenges.Count) % _challenges.Count;
        ChallengeList.SelectedIndex = index;
        FocusChallengeList();
    }

    /// <summary>Puts keyboard focus on the selected Challenge card (not a button).</summary>
    private void FocusChallengeList()
    {
        if (!ChallengeList.IsEnabled) { Focus(); return; }
        if (ChallengeList.SelectedItem is { } selected)
        {
            ChallengeList.ScrollIntoView(selected);
            if (ChallengeList.ContainerFromItem(selected) is Control container && container.Focus()) return;
        }
        if (!ChallengeList.Focus()) Focus();
    }

    private static bool KeyMatches(string pressed, string? configured, string fallback)
    {
        var wanted = string.IsNullOrWhiteSpace(configured) ? fallback : configured.Trim();
        return string.Equals(NormaliseKeyName(pressed), NormaliseKeyName(wanted), StringComparison.OrdinalIgnoreCase);
    }

    // Avalonia reports Enter as "Return" (the two names share a value).
    private static string NormaliseKeyName(string key) => key.Equals("Return", StringComparison.OrdinalIgnoreCase) ? "Enter" : key;

    private static bool IsDigitKey(Key key) => key is >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.NumPad9;

    private bool IsScoreTypingKey(Key key)
    {
        if (IsDigitKey(key)) return true;
        if (key is Key.OemPeriod or Key.Decimal or Key.OemComma or Key.OemSemicolon or Key.Delete
            or Key.Left or Key.Right or Key.Home or Key.End) return true;
        // Backspace edits the score; only on an empty box can it act as a cabinet Back key.
        return key == Key.Back && !string.IsNullOrEmpty(ResultInput.Text);
    }

    private void UpdateKeyLegend()
    {
        LegendPrevKey.Text = DisplayKey(_settings.CabinetPreviousKey, "Up");
        LegendNextKey.Text = DisplayKey(_settings.CabinetNextKey, "Down");
        LegendConfirmKey.Text = DisplayKey(_settings.CabinetConfirmKey, "Enter");
        LegendRetakeKey.Text = DisplayKey(_settings.CabinetRetakeKey, "R");
        QuitKeyText.Text = DisplayKey(_settings.CabinetBackKey, "Escape");
        RetakeKeyText.Text = LegendRetakeKey.Text;
        RefreshKeyText.Text = DisplayKey(_settings.CabinetRefreshKey, "F5");
        SubmitKeyText.Text = LegendConfirmKey.Text;
    }

    private static string DisplayKey(string? key, string fallback)
    {
        var value = (string.IsNullOrWhiteSpace(key) ? fallback : key.Trim()).ToUpperInvariant();
        return value switch
        {
            "ESCAPE" => "ESC",
            "RETURN" or "ENTER" => "ENTER",
            "UP" => "▲",
            "DOWN" => "▼",
            "LEFT" => "◀",
            "RIGHT" => "▶",
            "PAGEUP" => "PG UP",
            "PAGEDOWN" => "PG DN",
            "BACK" => "BKSP",
            "SPACE" => "SPACE",
            _ when value.Length == 2 && value[0] == 'D' && char.IsDigit(value[1]) => value[1..],
            _ when value.StartsWith("NUMPAD", StringComparison.Ordinal) => "NUM " + value[6..],
            _ => value
        };
    }

    // Messages use the same key names as the on-screen legend.
    private static string DisplayCabinetKey(string key) => DisplayKey(key, key);

    /// <summary>Used only by tools/UiPreview to render this popup with sample data.</summary>
    internal void ShowPreview(IReadOnlyList<BridgeChallenge> challenges, string playerName, string? machineName = null, string? scoreText = null)
    {
        _deviceToken = "preview";
        SetConnectionDisplay("CONNECTED", $"· {(machineName ?? "ARCADE CABINET").ToUpperInvariant()}", connected: true);
        PlayerNameText.Text = playerName;
        AccountStatusText.Text = "Arcade League player account · verified by Arcade League";
        _challenges.Clear();
        _challenges.AddRange(challenges);
        ComputeDetection();
        _challengesLoaded = true;
        ChallengeList.ItemsSource = _challenges.ToList();
        ChallengeList.SelectedItem = _detection.Matches.Count > 0 ? _detection.Matches[0] : _challenges.FirstOrDefault();
        UpdateDetectedDisplay();
        SetStatus(DetectionStatusMessage(), warning: DetectedWithoutChallenge);
        UpdateSubmitState();
        SetStep(_detection.Matches.Count == 1 ? Step.Score : Step.Challenge);
        if (!string.IsNullOrEmpty(scoreText) && ResultInput.IsEnabled)
        {
            ResultInput.Text = scoreText;
            SetStatus("Ready to submit. Press ENTER or the SUBMIT button to send your score and screenshot.", success: true);
        }
    }

    // ===== Game detection =====

    private void ComputeDetection()
    {
        foreach (var challenge in _challenges) challenge.IsDetected = false;
        _detection = ChallengeMatcher.Match(_settings.AutoDetectGame ? _detectedGame : null, _challenges);
        foreach (var challenge in _detection.Matches) challenge.IsDetected = true;
    }

    /// <summary>Re-applies detection after a Retake found a different game.</summary>
    private void ApplyDetectionToList()
    {
        if (!_challengesLoaded) { UpdateDetectedDisplay(); return; }
        var previous = ChallengeList.SelectedItem as BridgeChallenge;
        ComputeDetection();
        ChallengeList.ItemsSource = null;
        ChallengeList.ItemsSource = _challenges.ToList();
        ChallengeList.SelectedItem = _detection.Matches.Count > 0 ? _detection.Matches[0] : previous;
        UpdateDetectedDisplay();
    }

    private void UpdateDetectedDisplay()
    {
        string title, detail, pill, pillBackground, pillForeground, band;
        var game = _detectedGame;
        if (!_settings.AutoDetectGame)
        {
            (title, detail) = ("Auto-detect is off", "Choose your Challenge from the list. Turn detection on in Desktop Companion Settings.");
            (pill, pillBackground, pillForeground, band) = ("CHOOSE MANUALLY", "#16213D", "#B5C0DD", "#6F7CA3");
        }
        else if (game is null)
        {
            (title, detail) = ("No game detected", "The Companion recognises MAME, HBMAME, FinalBurn Neo and RetroArch. Choose your Challenge from the list.");
            (pill, pillBackground, pillForeground, band) = ("CHOOSE MANUALLY", "#16213D", "#B5C0DD", "#6F7CA3");
        }
        else if (!game.HasRom && string.IsNullOrWhiteSpace(game.GameTitle))
        {
            title = $"{game.EmulatorLabel} is running";
            detail = game.Emulator == EmulatorKind.RetroArch
                ? "Couldn't tell which game is loaded. Turn on Network Commands in RetroArch (Settings › Network) so the Companion can ask it."
                : "Couldn't tell which game is loaded. Choose your Challenge from the list.";
            (pill, pillBackground, pillForeground, band) = ("CHOOSE MANUALLY", "#16213D", "#B5C0DD", "#6F7CA3");
        }
        else
        {
            title = game.DisplayName;
            var parts = new List<string> { game.EmulatorLabel };
            if (game.HasRom) parts.Add($"ROM {game.RomName}");
            parts.Add($"read from {game.Source}");
            detail = string.Join("  ·  ", parts);

            if (!_challengesLoaded)
                (pill, pillBackground, pillForeground, band) = ("CHECKING LIVE CHALLENGES", "#16213D", "#B5C0DD", "#27CFFF");
            else if (_detection.Matches.Count == 1)
                (pill, pillBackground, pillForeground, band) = ("CHALLENGE SELECTED AUTOMATICALLY", "#0F3B2A", "#7DFFB5", "#55F39B");
            else if (_detection.Matches.Count > 1)
                (pill, pillBackground, pillForeground, band) = ($"{_detection.Matches.Count} CHALLENGES FOR THIS GAME · CHOOSE ONE", "#0B2A3A", "#6FDCFF", "#27CFFF");
            else
                (pill, pillBackground, pillForeground, band) = ("NO LIVE CHALLENGE FOR THIS GAME", "#3A2A0B", "#FFD24B", "#FFD24B");
        }

        var move = $"{DisplayKey(_settings.CabinetPreviousKey, "Up")} {DisplayKey(_settings.CabinetNextKey, "Down")}";
        DetectedHintText.Text = _challengesLoaded && _detection.Matches.Count > 0
            ? $"Not the right Challenge? Go back with {DisplayKey(_settings.CabinetBackKey, "Escape")} and use {move} to choose another."
            : $"Use {move} to choose the Challenge you played.";
        DetectedTitleText.Text = title;
        DetectedDetailText.Text = detail;
        DetectedPillText.Text = pill;
        DetectedPill.Background = Brush.Parse(pillBackground);
        DetectedPillText.Foreground = Brush.Parse(pillForeground);
        var colour = Color.Parse(band);
        DetectedBand.Background = new LinearGradientBrush
        {
            StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
            EndPoint = new Avalonia.RelativePoint(1, 0, Avalonia.RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, colour.R, colour.G, colour.B), 0),
                new GradientStop(colour, 0.5),
                new GradientStop(Color.FromArgb(0, colour.R, colour.G, colour.B), 1)
            }
        };
    }

    private bool DetectedWithoutChallenge =>
        _detectedGame is not null && _detection.Matches.Count == 0 &&
        (_detectedGame.HasRom || !string.IsNullOrWhiteSpace(_detectedGame.GameTitle));

    private string DetectionStatusMessage()
    {
        var confirm = DisplayCabinetKey(_settings.CabinetConfirmKey);
        if (_detectedGame is not null && _detection.Matches.Count == 1)
            return $"{_detection.Matches[0].GameTitle} selected for you. Type your score and press {confirm}.";
        if (_detection.Matches.Count > 1)
            return $"More than one Challenge uses this game. Pick the right one, then press {confirm}.";
        if (_detectedGame is not null && (_detectedGame.HasRom || !string.IsNullOrWhiteSpace(_detectedGame.GameTitle)))
            return $"{_detectedGame.DisplayName} has no live Challenge right now. Choose a Challenge if you meant a different one.";
        return $"Choose your Challenge, then press {confirm}.";
    }
}
