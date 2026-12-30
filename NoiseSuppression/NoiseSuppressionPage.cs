using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

/// <summary>The plugin's navigation page. Works on any LLT build, with or without dashboard sections.</summary>
public sealed class NoiseSuppressionPage : UiPage
{
    public NoiseSuppressionPage()
    {
        Title = NoiseSuppressionProvider.DisplayName;
        Scrollable = true;

        var root = new StackPanel { Margin = new Thickness(0, 0, 16, 12) };

        if (NoiseSuppressionProvider.Engine is { } engine)
        {
            root.Children.Add(new NoiseSuppressionControl(engine, showDetails: true));
        }
        else
        {
            root.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = "The noise suppression plugin did not start. See the Legion Toolkit log for details.",
                TextWrapping = TextWrapping.Wrap
            });
        }

        Content = root;
    }
}
