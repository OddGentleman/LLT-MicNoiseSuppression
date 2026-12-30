using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using LenovoLegionToolkit.Plugin.NoiseSuppression.Resources;
using Wpf.Ui.Common;
using Wpf.Ui.Controls;
using WpfButton = System.Windows.Controls.Button;
using WpfTextBlock = System.Windows.Controls.TextBlock;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

/// <summary>
/// Noise suppression cards. Used both as the dashboard section and on the plugin page
/// (<paramref name="showDetails"/> adds the startup option and engine information).
/// </summary>
public sealed class NoiseSuppressionControl : UserControl
{
    private readonly NoiseSuppressionEngine _engine;
    private readonly bool _showDetails;

    private readonly WpfTextBlock _unavailableText = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };

    private readonly CardControl _modeCard = new();
    private readonly WpfTextBlock _modeSubtitle = Subtitle();
    private readonly ComboBox _modeCombo = new() { MinWidth = 200 };

    private readonly CardControl _voiceIdCard = new();
    private readonly WpfTextBlock _voiceIdSubtitle = Subtitle();
    private readonly WpfButton _recordButton = new() { Content = Resource.VoiceId_Record, MinWidth = 100 };
    private readonly WpfButton _removeButton = new() { Content = Resource.VoiceId_Remove, MinWidth = 100, Margin = new Thickness(8, 0, 0, 0) };
    private readonly Border _recordPanel = new();
    private readonly ProgressBar _recordProgress = new() { Minimum = 0, Maximum = 1, Height = 4, Margin = new Thickness(0, 12, 0, 0) };
    private readonly WpfTextBlock _recordStatus = new() { Margin = new Thickness(0, 8, 0, 0), FontSize = 12 };
    private readonly WpfButton _cancelRecordButton = new() { Content = Resource.VoiceId_Cancel, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };

    private readonly CardControl _speakerCard = new();
    private readonly ToggleSwitch _speakerToggle = new();

    private readonly CardControl _reapplyCard = new();
    private readonly ToggleSwitch _reapplyToggle = new();

    private readonly CardControl _infoCard = new();
    private readonly WpfTextBlock _infoSubtitle = Subtitle();

    private NoiseSuppressionState? _state;
    private CancellationTokenSource? _recordCts;
    private bool _updating;
    private int _refreshVersion;

    public NoiseSuppressionControl(NoiseSuppressionEngine engine, bool showDetails)
    {
        _engine = engine;
        _showDetails = showDetails;

        var root = new StackPanel();
        root.Children.Add(_unavailableText);

        Setup(_modeCard, SymbolRegular.Mic24, Resource.Mic_Title, _modeSubtitle, _modeCombo);
        _modeSubtitle.Text = Resource.Mic_DefaultSubtitle;
        _modeCombo.SelectionChanged += ModeCombo_SelectionChanged;
        root.Children.Add(_modeCard);

        var voiceButtons = new StackPanel { Orientation = Orientation.Horizontal };
        voiceButtons.Children.Add(_recordButton);
        voiceButtons.Children.Add(_removeButton);
        Setup(_voiceIdCard, SymbolRegular.PersonVoice24, Resource.VoiceId_Title, _voiceIdSubtitle, voiceButtons);
        _recordButton.Click += RecordButton_Click;
        _removeButton.Click += RemoveButton_Click;
        root.Children.Add(_voiceIdCard);

        _recordPanel.Child = BuildRecordPanel();
        _recordPanel.Visibility = Visibility.Collapsed;
        _recordPanel.Margin = new Thickness(0, 0, 0, 8);
        _recordPanel.Padding = new Thickness(16);
        _recordPanel.CornerRadius = new CornerRadius(4);
        _recordPanel.SetResourceReference(Border.BackgroundProperty, "ControlFillColorDefaultBrush");
        root.Children.Add(_recordPanel);

        var speakerSubtitle = Subtitle();
        speakerSubtitle.Text = Resource.Speaker_Subtitle;
        Setup(_speakerCard, SymbolRegular.Speaker224, Resource.Speaker_Title, speakerSubtitle, _speakerToggle);
        _speakerToggle.Click += SpeakerToggle_Click;
        root.Children.Add(_speakerCard);

        if (_showDetails)
        {
            var reapplySubtitle = Subtitle();
            reapplySubtitle.Text = Resource.Reapply_Subtitle;
            Setup(_reapplyCard, SymbolRegular.ArrowSync24, Resource.Reapply_Title, reapplySubtitle, _reapplyToggle);
            _reapplyToggle.Click += ReapplyToggle_Click;
            root.Children.Add(_reapplyCard);

            Setup(_infoCard, SymbolRegular.Info24, Resource.Engine_Title, _infoSubtitle, null);
            root.Children.Add(_infoCard);
        }

        Content = root;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private UIElement BuildRecordPanel()
    {
        var panel = new StackPanel();
        panel.Children.Add(new WpfTextBlock
        {
            Text = string.Format(Resource.VoiceId_ReadAloud, NoiseSuppressionEngine.VoiceSampleLength.TotalSeconds.ToString("0")),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        panel.Children.Add(new WpfTextBlock
        {
            Text = $"\u201C{Resource.VoiceId_Prompt}\u201D",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 16,
            FontWeight = FontWeights.Medium,
            Margin = new Thickness(0, 8, 0, 0)
        });
        panel.Children.Add(_recordProgress);
        panel.Children.Add(_recordStatus);
        panel.Children.Add(new WpfTextBlock
        {
            Text = Resource.VoiceId_Privacy,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Opacity = 0.7,
            Margin = new Thickness(0, 8, 0, 0)
        });
        _cancelRecordButton.Click += (_, _) => _recordCts?.Cancel();
        panel.Children.Add(_cancelRecordButton);
        return panel;
    }

    private static WpfTextBlock Subtitle() => new()
    {
        FontSize = 12,
        Margin = new Thickness(0, 4, 0, 0),
        TextWrapping = TextWrapping.Wrap
    };

    private static void Setup(CardControl card, SymbolRegular icon, string title, WpfTextBlock subtitle, UIElement? content)
    {
        var header = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        header.Children.Add(new WpfTextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap });
        header.Children.Add(subtitle);
        subtitle.SetResourceReference(ForegroundProperty, "TextFillColorSecondaryBrush");

        card.Icon = icon;
        card.Header = header;
        card.Content = content;
        card.Margin = new Thickness(0, 0, 0, 8);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _engine.StateChanged += Engine_StateChanged;
        _ = RefreshAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _engine.StateChanged -= Engine_StateChanged;
    }

    private void Engine_StateChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() => _ = RefreshAsync());

    private async Task RefreshAsync()
    {
        var version = ++_refreshVersion;
        var state = await _engine.GetStateAsync();
        var reapply = _showDetails ? await _engine.GetReapplyOnStartupAsync() : true;

        if (version != _refreshVersion)
            return;

        _state = state;
        _updating = true;
        try
        {
            Apply(state, reapply);
        }
        finally
        {
            _updating = false;
        }
    }

    private void Apply(NoiseSuppressionState state, bool reapply)
    {
        var recording = _recordCts is not null;

        _unavailableText.Visibility = state.IsAvailable ? Visibility.Collapsed : Visibility.Visible;
        _unavailableText.Text = state.UnavailableReason ?? "";

        _modeCard.Visibility = state.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
        _modeCombo.Items.Clear();
        foreach (var option in state.Modes)
        {
            _modeCombo.Items.Add(new ComboBoxItem
            {
                Content = option.Title,
                Tag = option,
                IsEnabled = option.IsSelectable,
                ToolTip = option.Note is null ? option.Description : $"{option.Description} {option.Note}"
            });
        }

        var current = state.Modes.FirstOrDefault(m => m.Mode == state.CurrentMode);
        _modeCombo.SelectedIndex = current is null ? -1 : state.Modes.ToList().IndexOf(current);
        _modeCombo.IsEnabled = !recording;
        _modeSubtitle.Text = current?.Description
            ?? (state.CurrentMode is null ? Resource.Mic_UnknownMode : Resource.Mic_DefaultSubtitle);

        _voiceIdCard.Visibility = state.IsVoiceIdSupported ? Visibility.Visible : Visibility.Collapsed;
        _recordButton.Content = state.IsVoiceIdEnrolled ? Resource.VoiceId_ReRecord : Resource.VoiceId_Record;
        _recordButton.IsEnabled = state.CanEnrollVoiceId && !recording;
        _removeButton.Visibility = state.IsVoiceIdEnrolled ? Visibility.Visible : Visibility.Collapsed;
        _removeButton.IsEnabled = !recording;
        _voiceIdSubtitle.Text = state.IsVoiceIdEnrolled ? Resource.VoiceId_Enrolled : Resource.VoiceId_NotEnrolled;

        _speakerCard.Visibility = state.IsAvailable && state.IsSpeakerSupported ? Visibility.Visible : Visibility.Collapsed;
        _speakerToggle.IsChecked = state.IsSpeakerEnabled;

        if (_showDetails)
        {
            _reapplyCard.Visibility = state.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
            _reapplyToggle.IsChecked = reapply;

            _infoCard.Visibility = state.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
            _infoSubtitle.Text = string.Format(Resource.Engine_Info, state.MicrophoneName, state.SdkPath ?? Resource.Engine_NotLoaded);
        }
    }

    private async void ModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || _modeCombo.SelectedItem is not ComboBoxItem { Tag: MicModeOption option })
            return;

        if (_state?.CurrentMode == option.Mode)
            return;

        _modeSubtitle.Text = option.Description;
        _modeCombo.IsEnabled = false;
        var ok = await _engine.SetMicModeAsync(option.Mode);
        await RefreshAsync();
        if (!ok)
            _modeSubtitle.Text = string.Format(Resource.Mic_SwitchFailed, option.Title);
    }

    private async void SpeakerToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_updating)
            return;

        _speakerToggle.IsEnabled = false;
        await _engine.SetSpeakerAsync(_speakerToggle.IsChecked == true);
        _speakerToggle.IsEnabled = true;
        await RefreshAsync();
    }

    private async void ReapplyToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_updating)
            return;

        await _engine.SetReapplyOnStartupAsync(_reapplyToggle.IsChecked == true);
    }

    private async void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        _removeButton.IsEnabled = false;
        var ok = await _engine.RemoveVoiceIdAsync();
        await RefreshAsync();
        if (!ok)
            _voiceIdSubtitle.Text = Resource.VoiceId_RemoveFailed;
    }

    private async void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_recordCts is not null)
            return;

        _recordCts = new CancellationTokenSource();
        _recordButton.IsEnabled = false;
        _removeButton.IsEnabled = false;
        _modeCombo.IsEnabled = false;
        _recordProgress.Value = 0;
        _recordStatus.Text = Resource.VoiceId_Recording;
        _cancelRecordButton.Visibility = Visibility.Visible;
        _recordPanel.Visibility = Visibility.Visible;

        var progress = new Progress<double>(p =>
        {
            _recordProgress.Value = p;
            if (p >= 1)
            {
                _recordStatus.Text = Resource.VoiceId_Creating;
                _cancelRecordButton.Visibility = Visibility.Collapsed;
            }
        });

        string? error;
        try
        {
            error = await _engine.EnrollVoiceIdAsync(progress, _recordCts.Token);
        }
        finally
        {
            _recordCts.Dispose();
            _recordCts = null;
        }

        await RefreshAsync();

        if (error is null)
        {
            _recordPanel.Visibility = Visibility.Collapsed;
            _voiceIdSubtitle.Text = Resource.VoiceId_Enrolled;
        }
        else
        {
            _recordStatus.Text = error;
            _cancelRecordButton.Visibility = Visibility.Collapsed;
            _ = HideRecordPanelLaterAsync();
        }
    }

    private async Task HideRecordPanelLaterAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(8));
        if (_recordCts is null)
            _recordPanel.Visibility = Visibility.Collapsed;
    }
}
