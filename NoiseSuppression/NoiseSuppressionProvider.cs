using System;
using System.Threading;
using System.Threading.Tasks;
using LenovoLegionToolkit.Lib.Station.Core;
using LenovoLegionToolkit.Lib.Station.Services;
using LenovoLegionToolkit.Plugin.NoiseSuppression.Resources;
using HostResource = LenovoLegionToolkit.Lib.Resources.Resource;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

public sealed class NoiseSuppressionProvider : IExtensionProvider
{
    public const string PluginId = "NoiseSuppression";
    public const string PageTag = "noiseSuppression";

    internal static NoiseSuppressionEngine? Engine { get; private set; }

    /// <summary>Uses LLT's selected language for the plugin's strings.</summary>
    internal static void SyncCulture() => Resource.Culture = HostResource.Culture ?? Thread.CurrentThread.CurrentUICulture;

    public void Initialize(IExtensionContext context)
    {
        var engine = new NoiseSuppressionEngine(context, context.GetPluginStoragePath(PluginId));
        Engine = engine;

        context.Navigation.Register(new ExtensionNavigationItem
        {
            Id = "noise-suppression",
            TitleGetter = () =>
            {
                SyncCulture();
                return Resource.PluginTitle;
            },
            PageTag = PageTag,
            PageType = typeof(NoiseSuppressionPage),
            Icon = ExtensionIcon.None
        });

        _ = context.UiDispatcher.InvokeAsync(() =>
        {
            try
            {
                NavigationIconPatcher.Register(PageTag, Wpf.Ui.Common.SymbolRegular.Mic24);
            }
            catch (Exception ex)
            {
                context.Logger.Error("Could not set the menu icon", ex);
            }
        });

        _ = engine.InitializeAsync();
    }

    public Task ExecuteAsync(string action, params object[] args) => Task.CompletedTask;

    public object? GetData(string key) => key switch
    {
        nameof(ExtensionDataKey.Capability) => "NoiseSuppression",
        nameof(ExtensionDataKey.Version) => "1.0.0",
        _ => null
    };

    public void SetData(string key, object? value) { }

    public async ValueTask DisposeAsync()
    {
        if (Engine is { } engine)
        {
            Engine = null;
            await engine.DisposeAsync().ConfigureAwait(false);
        }
    }
}
