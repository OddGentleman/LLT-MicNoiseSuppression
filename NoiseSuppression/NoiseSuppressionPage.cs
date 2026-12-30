using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using LenovoLegionToolkit.Plugin.NoiseSuppression.Resources;
using Wpf.Ui.Controls;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

/// <summary>The plugin's page in LLT's navigation menu.</summary>
public sealed class NoiseSuppressionPage : UiPage
{
    public NoiseSuppressionPage()
    {
        NoiseSuppressionProvider.SyncCulture();
        if (Resource.Culture is { } culture)
            Language = XmlLanguage.GetLanguage(culture.IetfLanguageTag);

        Title = Resource.PluginTitle;
        Scrollable = true;

        var root = new StackPanel { Margin = new Thickness(16) }; // same page padding as CustomFanCurve

        if (NoiseSuppressionProvider.Engine is { } engine)
        {
            root.Children.Add(new NoiseSuppressionControl(engine));
        }
        else
        {
            root.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = Resource.Page_NotStarted,
                TextWrapping = TextWrapping.Wrap
            });
        }

        Content = root;
    }
}
